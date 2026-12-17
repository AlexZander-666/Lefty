#include "ui.h"
#include "surface.h"
#include "jump.h"
#include "icons.h"
#include "tour.h"
#include "avatar.h"

#include <algorithm>
#include <array>
#include <optional>
#include <string_view>
#include <commctrl.h>
#include <shellscalingapi.h>
#include <d2d1.h>
#include <dwmapi.h>
#include <dwrite.h>
#include <imm.h>
#include <windowsx.h>
#include <wrl/client.h>

#pragma comment(lib, "comctl32")
#pragma comment(lib, "shcore")
#pragma comment(lib, "d2d1")
#pragma comment(lib, "dwrite")
#pragma comment(lib, "dwmapi")
#pragma comment(lib, "imm32")
#pragma comment(lib, "user32")
#pragma comment(lib, "gdi32")
#pragma comment(lib, "advapi32")

namespace lefty::ui {
namespace {
using Microsoft::WRL::ComPtr;
constexpr wchar_t className[] = L"Lefty.Native.Workspace";
constexpr int buttonBase = 200;
constexpr int maxPreview = 160;
constexpr UINT_PTR editId = 1;
constexpr UINT_PTR listId = 2;
constexpr UINT_PTR buttonId = 3;
constexpr UINT resizeQuick = WM_APP + 210;
constexpr auto count = actionCount;
constexpr wchar_t optionsPath[]=L"Software\\Luobi\\LeftyNativePreview";
constexpr auto bit(Action a) {return 1ull<<static_cast<unsigned>(a);}
constexpr auto menuDefaults=bit(Action::VoiceSettings)|bit(Action::Confirm)|bit(Action::Character)|
    bit(Action::Tutorial)|bit(Action::Updates)|bit(Action::Reset)|bit(Action::ClearRecent);

struct Order {
    std::array<Action,22> items{Action::FileSearch, Action::Theme, Action::Pin, Action::Translate, Action::StartTyping,
        Action::Voice, Action::Capture, Action::Scroll, Action::Record, Action::Quick, Action::History, Action::Search,
        Action::Favorites, Action::Hotkeys, Action::Apps, Action::VoiceSettings, Action::Confirm, Action::Character,
        Action::Tutorial, Action::Updates, Action::Reset, Action::ClearRecent};
    DWORD split=5;
    DWORD reserved{};
    ULONGLONG inMenu=menuDefaults;
    bool valid() const {
        auto sorted=items, expected=Order{}.items;
        std::sort(sorted.begin(),sorted.end());
        std::sort(expected.begin(),expected.end());
        if (sorted!=expected || split>items.size() || reserved) return false;
        auto extra=inMenu;
        for (auto a:items) extra&=~bit(a);
        return !extra;
    }
    bool read(const BYTE* bytes,DWORD size) {
        Order candidate;
        if (size==sizeof(candidate)) memcpy(&candidate,bytes,sizeof(candidate));
        else {
            // Versions 1 and 2 stored 14 or 15 IDs and the header length.
            if (size!=14*sizeof(Action)+sizeof(DWORD) && size!=15*sizeof(Action)+sizeof(DWORD)) return false;
            auto n=(size-sizeof(DWORD))/sizeof(Action);
            memcpy(candidate.items.data(),bytes,n*sizeof(Action));
            memcpy(&candidate.split,bytes+n*sizeof(Action),sizeof(DWORD));
            if (candidate.split>n) return false;
        }
        if (!candidate.valid()) return false;
        *this=candidate;
        return true;
    }
    bool move(Action a,bool home,bool top,Action before=Action::Changed) {
        auto from=std::find(items.begin(),items.end(),a);
        if (from==items.end()) return false;
        if (!home) {inMenu|=bit(a);return true;}
        inMenu&=~bit(a);
        if (a==before) return true;
        const auto original=static_cast<size_t>(from-items.begin());
        DWORD boundary=split-(original<split?1u:0u);
        auto pos=std::find(items.begin(),items.end(),before);
        if (pos!=items.end()) top=static_cast<DWORD>(pos-items.begin())<split;
        auto dest=pos==items.end()?(top?items.begin()+boundary:items.end()-1):pos-(from<pos?1:0);
        if (from<dest) std::rotate(from,from+1,dest+1);
        else if (from>dest) std::rotate(dest,from,from+1);
        split=boundary+(top?1u:0u);
        return true;
    }
};

struct Palette {
    COLORREF paper, layer, ink, secondary, edge, selected, onSelected;
};
constexpr Palette palettes[] = {
    { RGB(244,248,253), RGB(255,255,255), RGB(29,39,54), RGB(79,94,115), RGB(190,204,220), RGB(40,56,78), RGB(255,255,255) },
    { RGB(35,39,48), RGB(48,54,65), RGB(244,246,250), RGB(190,200,217), RGB(83,94,112), RGB(220,232,248), RGB(25,33,46) },
    { RGB(247,243,232), RGB(255,253,247), RGB(48,45,38), RGB(102,95,82), RGB(209,196,171), RGB(66,57,43), RGB(255,255,255) }
};

constexpr const char* mark[] = {
    "         ##                 ",
    "        ##    ###           ",
    "##           ##   ##        ",
    "##     ###   ##   ##  ##  ##",
    "##    ## ## #### #### ##  ##",
    "##    #####  ##   ##  ##  ##",
    "##    ##     ##   ##  ##  ##",
    "##### ## ##  ##   ##  ##  ##",
    "#####  ###   ##   ###  #####",
    "                          ##",
    "                      ##  ##",
    "                       #### "
};

void fill(HDC dc, RECT r, COLORREF value) {
    SetDCBrushColor(dc, value);
    FillRect(dc, &r, GetStockBrush(DC_BRUSH));
}

void rim(HDC dc,RECT r,int radius,const Palette& c,bool contrast) {
    surface::outline(dc,r,radius,c.edge);
    if (contrast) return;
    const int light=GetRValue(c.paper)<100?12:80;
    InflateRect(&r,-1,-1);
    surface::outline(dc,r,radius-1,surface::mix(c.paper,RGB(255,255,255),light));
    // A short highlight remains visible on borderless windows without a
    // compositor backdrop. Paint only the rim, never the input surface.
    int state=SaveDC(dc);
    if (!state) return;
    const int depth=radius/2;
    IntersectClipRect(dc,r.left,r.top,r.right,r.top+depth);
    for (int i=1;i<depth;++i) {
        InflateRect(&r,-1,-1);
        surface::outline(dc,r,radius-i-1,surface::mix(c.paper,RGB(255,255,255),light*(depth-i)/depth));
    }
    RestoreDC(dc,state);
}

void label(HDC dc, RECT r, const wchar_t* value, COLORREF color, HFONT font, UINT align = DT_LEFT) {
    auto old = SelectObject(dc, font);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, color);
    DrawTextW(dc, value, -1, &r, align | DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS | DT_NOPREFIX);
    SelectObject(dc, old);
}

std::wstring preview(const std::wstring& text) {
    auto pos = text.find_first_not_of(L" \r\n\t");
    if (pos == std::wstring::npos) return {};
    auto value = text.substr(pos, maxPreview);
    if (IS_HIGH_SURROGATE(value.back())) value.pop_back();
    for (auto& c : value) if (c == L'\n' || c == L'\r' || c == L'\t') c = L' ';
    if (text.size() - pos > value.size()) value += L"…";
    return value;
}

D2D1_COLOR_F rgb(COLORREF c) {
    return D2D1::ColorF(GetRValue(c)/255.f, GetGValue(c)/255.f, GetBValue(c)/255.f);
}

// Keep the graphics objects on the UI thread and lazily initialize at first paint.
// The GDI path also serves remote sessions where D2D cannot create a target.
struct Canvas {
    ComPtr<ID2D1Factory> factory;
    ComPtr<ID2D1DCRenderTarget> target;
    ComPtr<IDWriteFactory> write;
    ComPtr<IDWriteTextFormat> body;
    ComPtr<ID2D1SolidColorBrush> brush;

    void release() {
        brush.Reset();
        target.Reset();
        body.Reset();
    }

    bool bind(HDC dc, const RECT& r, int fontSize,bool needsText) {
        if (!factory && FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, factory.GetAddressOf()))) return false;
        if (needsText && !write && FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory),
                reinterpret_cast<IUnknown**>(write.GetAddressOf())))) return false;
        if (needsText && !body) {
            if (FAILED(write->CreateTextFormat(L"Microsoft YaHei UI", nullptr, DWRITE_FONT_WEIGHT_NORMAL,
                    DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, static_cast<float>(fontSize),
                    L"", body.GetAddressOf()))) return false;
            body->SetWordWrapping(DWRITE_WORD_WRAPPING_WRAP);
            body->SetParagraphAlignment(DWRITE_PARAGRAPH_ALIGNMENT_CENTER);
        }
        if (!target) {
            const auto props = D2D1::RenderTargetProperties(D2D1_RENDER_TARGET_TYPE_SOFTWARE,
                D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE), 96, 96);
            if (FAILED(factory->CreateDCRenderTarget(&props, target.GetAddressOf()))) return false;
        }
        if (!brush && FAILED(target->CreateSolidColorBrush(D2D1::ColorF(0U), brush.GetAddressOf()))) return false;
        return SUCCEEDED(target->BindDC(dc, &r));
    }
};

// Keep native menu behavior (including keyboard navigation and dismissal),
// but render shortcut labels, check states and pixel glyphs in the selected theme.
struct CommandMenu {
    struct Row {
        UINT id{};
        Action action{};
        UINT flags{};
        std::wstring title, keys;
        int keyWidth{};
        bool separator{};
    };
    std::vector<Row> rows;
    HMENU menu{};
    HBRUSH brush{};
    Palette colors;
    HFONT normal{},smallText{};
    int dpi{},width{};
    bool home{};
    Action dragged{};
    ~CommandMenu() {
        if (menu) DestroyMenu(menu);
        if (brush) DeleteObject(brush);
        if (!home) {
            if (normal) DeleteObject(normal);
            if (smallText) DeleteObject(smallText);
        }
    }
    int px(int n) const { return MulDiv(n,dpi,96); }

    int height(const Row& row) const {
        return px(home ? (row.separator?9:33) : (row.separator?5:26));
    }
    bool build(HMENU source,const std::vector<std::pair<UINT,Action>>& mapping,RECT work) {
        const auto n=GetMenuItemCount(source);
        if (n<=0 || n>100) return false;
        rows.reserve(n);
        menu=CreatePopupMenu();
        if (!menu) return false;
        brush=CreateSolidBrush(colors.paper);
        MENUINFO info{sizeof(info)};
        info.fMask=MIM_BACKGROUND;
        info.hbrBack=brush;
        if (home) { info.fMask|=MIM_STYLE;info.dwStyle=MNS_DRAGDROP; }
        if (!SetMenuInfo(menu,&info)) return false;
        width=px(home?246:166);
        int split=0;
        for (int i=0;i<n;++i) {
            wchar_t text[256]{};
            MENUITEMINFOW item{sizeof(item)};
            item.fMask=MIIM_STRING|MIIM_ID|MIIM_STATE|MIIM_FTYPE|MIIM_SUBMENU;
            item.dwTypeData=text;
            item.cch=static_cast<UINT>(std::size(text));
            if (!GetMenuItemInfoW(source,i,TRUE,&item) || item.hSubMenu || item.cch>=std::size(text)-1) return false;
            auto& row=rows.emplace_back();
            row.id=item.wID;
            row.flags=item.fState;
            row.separator=(item.fType&MFT_SEPARATOR)!=0;
            if (row.separator && abs(i-n/2)<abs(split-n/2)) split=i;
            auto tab=wcschr(text,L'\t');
            if (tab) { *tab=0; row.keys=tab+1; }
            row.title=text;
            for (auto& [id,a] : mapping) if (id==row.id) row.action=a;
        }
        bool wide=false;
        if (!home) {
            auto make=[&](int size) {
                return CreateFontW(-px(size),0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,
                    CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Microsoft YaHei UI");
            };
            normal=make(13);
            smallText=make(11);
            if (!normal || !smallText) return false;
            auto dc=CreateCompatibleDC(nullptr);
            if (!dc) return false;
            auto extent=[&](HFONT font,const std::wstring& text) {
                auto old=SelectObject(dc,font);
                RECT bounds{};
                DrawTextW(dc,text.c_str(),-1,&bounds,DT_CALCRECT|DT_SINGLELINE|DT_NOPREFIX);
                SelectObject(dc,old);
                return static_cast<int>(bounds.right);
            };
            int total=px(16);
            for (auto& row:rows) {
                total+=height(row);
                if (row.separator) continue;
                if (!row.keys.empty()) row.keyWidth=extent(smallText,row.keys)+px(2);
                width=std::max(width,px(30)+extent(normal,row.title)+px(10)+
                    (row.keys.empty()?0:px(12)+row.keyWidth));
            }
            DeleteDC(dc);
            wide=total>work.bottom-work.top && 2*width+px(64)<=work.right-work.left;
        }
        for (int i=0;i<n;++i) {
            auto& row=rows[i];
            if (wide && split && i==split) continue;
            MENUITEMINFOW item{sizeof(item)};
            item.fMask=MIIM_FTYPE|MIIM_ID|MIIM_STATE|MIIM_DATA|MIIM_STRING;
            item.wID=row.id;
            item.fType=MFT_OWNERDRAW;
            if (row.separator) item.fType|=MFT_SEPARATOR;
            if (wide && split && i==split+1) item.fType|=MFT_MENUBARBREAK;
            item.fState=row.flags;
            item.dwItemData=static_cast<ULONG_PTR>(i+1);
            item.dwTypeData=row.title.data();
            if (!InsertMenuItemW(menu,UINT(-1),TRUE,&item)) return false;
        }
        return true;
    }
    void paint(const DRAWITEMSTRUCT& draw, const Row& row) {
        auto r=draw.rcItem;
        auto dc=draw.hDC;
        bool marked=(draw.itemState&ODS_SELECTED)!=0 && !row.separator;
        const auto fg=marked?colors.onSelected:colors.ink;
        const int cy=(r.top+r.bottom)/2;
        fill(dc,r,colors.paper);
        if (marked) {
            auto highlight=r;
            InflateRect(&highlight,-px(2),-px(1));
            surface::roundBox(dc,highlight,px(7),colors.selected);
        }
        if (row.separator) {
            fill(dc,{r.left+px(10),cy,r.right-px(10),cy+1},colors.edge);
            return;
        }
        if (row.flags&MFS_CHECKED)
            label(dc,{r.left+px(4),r.top,r.left+px(31),r.bottom},L"✓",fg,normal,DT_CENTER);
        else if (row.action!=Action::Changed)
            icons::glyph(dc,row.action,r.left+px(home?10:7),cy-px(8),px(16),
                row.action==Action::Thanks?RGB(242,56,79):fg);
        int end=r.right-px(home?12:9);
        int start=end-(row.keys.empty()?0:home?px(82):row.keyWidth);
        label(dc,{r.left+px(home?36:30),r.top,start,r.bottom},row.title.c_str(),fg,normal);
        if (!row.keys.empty()) label(dc,{start,r.top,end,r.bottom},row.keys.c_str(),
            marked?fg:colors.secondary,smallText,DT_RIGHT);
    }
    static LRESULT CALLBACK dispatch(HWND h,UINT m,WPARAM w,LPARAM l,UINT_PTR id,DWORD_PTR data) noexcept {
        auto self=reinterpret_cast<CommandMenu*>(data);
        if (m==WM_MENUDRAG && self->home && reinterpret_cast<HMENU>(l)==self->menu) {
            MENUITEMINFOW info{sizeof(info)};
            info.fMask=MIIM_DATA|MIIM_STATE;
            if (GetMenuItemInfoW(self->menu,static_cast<UINT>(w),TRUE,&info) && info.dwItemData &&
                    info.dwItemData<=self->rows.size() && !(info.fState&MFS_DISABLED))
                self->dragged=self->rows[info.dwItemData-1].action;
            return MND_ENDMENU;
        }
        if (m==WM_MEASUREITEM && !w) {
            auto d=reinterpret_cast<MEASUREITEMSTRUCT*>(l);
            if (d->CtlType==ODT_MENU && d->itemData && d->itemData<=self->rows.size()) {
                d->itemWidth=self->width;
                d->itemHeight=self->height(self->rows[d->itemData-1]);
                return TRUE;
            }
        }
        if (m==WM_DRAWITEM && !w) {
            auto d=reinterpret_cast<DRAWITEMSTRUCT*>(l);
            if (d->CtlType==ODT_MENU && d->itemData && d->itemData<=self->rows.size() &&
                    reinterpret_cast<HMENU>(d->hwndItem)==self->menu) {
                self->paint(*d,self->rows[d->itemData-1]);
                return TRUE;
            }
        }
        if (m==WM_NCDESTROY) RemoveWindowSubclass(h,dispatch,id);
        return DefSubclassProc(h,m,w,l);
    }
};

struct AppearancePanel {
    bool english{};
    int theme{},dpi=96;
    HFONT font{},heading{};
    HWND hwnd{};
    bool contrast{};
    ~AppearancePanel() {
        if (font) DeleteObject(font);
        if (heading) DeleteObject(heading);
    }
    int px(int n) const { return MulDiv(n,dpi,96); }
    const wchar_t* tr(const wchar_t* cn,const wchar_t* us) const { return english?us:cn; }
    Palette palette() const {
        auto colors=palettes[theme];
        if (contrast) {
            colors.paper=GetSysColor(COLOR_WINDOW);
            colors.layer=GetSysColor(COLOR_BTNFACE);
            colors.ink=colors.secondary=colors.edge=GetSysColor(COLOR_WINDOWTEXT);
            colors.selected=GetSysColor(COLOR_HIGHLIGHT);
            colors.onSelected=GetSysColor(COLOR_HIGHLIGHTTEXT);
        }
        return colors;
    }
    int selection(int row) const {
        switch (row) {
        case 1: return english?1:0;
        case 2: return theme;
        default: return -1;
        }
    }
    void update() {
        constexpr const wchar_t* names[][5][2]={
            {{L"中文",L"中文"},{L"English",L"English"}},
            {{L"明亮",L"Light"},{L"暗黑",L"Dark"},{L"米白",L"Ivory"}},
        };
        SetWindowTextW(hwnd,tr(L"左助 · 语言与主题",L"Lefty · Language and theme"));
        for (int i=0;i<2;++i) for (int j=0;j<5 && names[i][j][english];++j)
            SetDlgItemTextW(hwnd,10*(i+1)+j,names[i][j][english]);
        SetDlgItemTextW(hwnd,IDOK,tr(L"应用",L"Apply"));
        SetDlgItemTextW(hwnd,IDCANCEL,tr(L"取消",L"Cancel"));
        SetDlgItemTextW(hwnd,3,tr(L"重置主题",L"Reset theme"));
        surface::panel(hwnd,theme==1,contrast);
        RedrawWindow(hwnd,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    bool layout(const RECT* suggested=nullptr) {
        MONITORINFO monitor{sizeof(monitor)};
        auto target=suggested ? MonitorFromRect(suggested,MONITOR_DEFAULTTONEAREST) :
            MonitorFromWindow(GetWindow(hwnd,GW_OWNER),MONITOR_DEFAULTTONEAREST);
        if (!GetMonitorInfoW(target,&monitor)) return false;
        const auto& area=monitor.rcWork;
        int w=px(560),h=px(344);
        LONG left=suggested?suggested->left:(area.left+area.right-w)/2;
        LONG top=suggested?suggested->top:(area.top+area.bottom-h)/2;
        constexpr UINT flags=SWP_NOZORDER|SWP_NOACTIVATE;
        SetWindowPos(hwnd,nullptr,std::max(area.left,std::min(left,area.right-w)),
            std::max(area.top,std::min(top,area.bottom-h)),w,h,flags);
        surface::corners(hwnd,w,h,px(16));
        auto place=[&](int id,int x,int y,int width) {
            SetWindowPos(GetDlgItem(hwnd,id),nullptr,px(x),px(y),px(x+width)-px(x),px(34),flags);
        };
        for (int i=0;i<3;++i) place(20+i,20+96*i,230,92);
        for (int i=0;i<2;++i) place(10+i,324+110*i,230,106);
        place(3,20,294,112);
        place(IDCANCEL,358,294,86);
        place(IDOK,452,294,88);
        auto make=[&](int size,int weight) {
            return CreateFontW(-px(size),0,0,0,weight,0,0,0,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,
                CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Microsoft YaHei UI");
        };
        if (font) DeleteObject(font);
        if (heading) DeleteObject(heading);
        font=make(13,FW_NORMAL);
        heading=make(20,FW_SEMIBOLD);
        update();
        return true;
    }
    void readContrast() {
        HIGHCONTRASTW hc{sizeof(hc)};
        contrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0) && (hc.dwFlags&HCF_HIGHCONTRASTON);
    }
    bool init() {
        for (int id:{20,21,22,10,11,3,IDCANCEL,IDOK}) {
            if (!CreateWindowExW(0,L"BUTTON",L"",WS_CHILD|WS_TABSTOP|WS_VISIBLE|BS_OWNERDRAW,
                0,0,1,1,hwnd,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),
                GetModuleHandleW(nullptr),nullptr)) return false;
        }
        dpi=static_cast<int>(GetDpiForWindow(hwnd));
        readContrast();
        return layout();
    }
    void paint(HDC dc) {
        RECT r{};
        GetClientRect(hwnd,&r);
        auto c=palette();
        fill(dc,r,c.paper);
        rim(dc,r,px(16),c,contrast);
        label(dc,{px(20),px(10),px(422),px(46)},tr(L"语言与主题",L"Language and theme"),c.ink,heading);
        label(dc,{px(425),px(10),px(540),px(46)},tr(L"实时预览",L"Live preview"),c.secondary,font,DT_RIGHT);
        surface::roundBox(dc,{px(20),px(54),px(540),px(194)},px(13),c.layer);
        RECT previewBox{px(107),px(68),px(453),px(180)};
        surface::roundBox(dc,previewBox,px(11),c.paper);
        rim(dc,previewBox,px(11),c,contrast);
        int i=0;
        for (auto a:{Action::Character,Action::Theme,Action::Pin,Action::Translate})
            icons::glyph(dc,a,px(122+26*i++),px(84),px(15),c.ink);
        icons::glyph(dc,Action::StartTyping,px(295),px(84),px(15),c.ink);
        surface::roundBox(dc,{px(319),px(80),px(385),px(103)},px(8),c.layer);
        label(dc,{px(321),px(79),px(383),px(104)},tr(L"赏你了",L"Tip"),c.ink,font,DT_CENTER);
        icons::glyph(dc,Action::Menu,px(396),px(84),px(15),c.ink);
        icons::glyph(dc,Action::Hide,px(421),px(84),px(15),c.ink);
        label(dc,{px(122),px(108),px(408),px(140)},tr(L"写下此刻的想法…",L"Write a thought…"),c.secondary,font);
        icons::glyph(dc,Action::Voice,px(122),px(149),px(16),c.ink);
        icons::glyph(dc,Action::Capture,px(150),px(149),px(16),c.ink);
        label(dc,{px(20),px(199),px(304),px(228)},tr(L"主题",L"Theme"),c.secondary,font);
        label(dc,{px(324),px(199),px(540),px(228)},tr(L"语言",L"Language"),c.secondary,font);
        fill(dc,{px(20),px(279),px(540),px(279)+1},c.edge);
    }
    static INT_PTR CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l) noexcept {
        auto self=reinterpret_cast<AppearancePanel*>(GetWindowLongPtrW(h,DWLP_USER));
        if (m==WM_INITDIALOG) {
            self=reinterpret_cast<AppearancePanel*>(l);
            self->hwnd=h;
            SetWindowLongPtrW(h,DWLP_USER,l);
            if (!self->init()) EndDialog(h,IDCANCEL);
            return TRUE;
        }
        if (!self) return FALSE;
        if (m==WM_DPICHANGED) {
            self->dpi=static_cast<int>(HIWORD(w));
            self->layout(reinterpret_cast<const RECT*>(l));
            return TRUE;
        }
        if (m==WM_SETTINGCHANGE || m==WM_THEMECHANGED || m==WM_SYSCOLORCHANGE) {
            const bool previous=self->contrast;
            self->readContrast();
            if (self->contrast!=previous) self->update();
            else RedrawWindow(h,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
            return TRUE;
        }
        if (m==WM_LBUTTONDOWN && GET_Y_LPARAM(l)<self->px(51)) {
            SendMessageW(h,WM_NCLBUTTONDOWN,HTCAPTION,GetMessagePos());
            return TRUE;
        }
        if (m==WM_COMMAND) {
            int id=LOWORD(w);
            int cell=id%10;
            if (id==IDOK || id==IDCANCEL) { EndDialog(h,id); return TRUE; }
            if (id==3) {
                self->theme=0;
            }
            switch (id/10) {
            case 1: self->english=cell!=0; break;
            case 2: self->theme=cell; break;
            }
            self->theme=std::clamp(self->theme,0,2);
            self->update();
            return TRUE;
        }
        if (m==WM_DRAWITEM) {
            auto& d=*reinterpret_cast<DRAWITEMSTRUCT*>(l);
            auto c=self->palette();
            int id=static_cast<int>(d.CtlID);
            const bool chosen=id%10==self->selection(id/10);
            bool active=id==IDOK || chosen;
            if (d.itemState&ODS_SELECTED) active=!active;
            fill(d.hDC,d.rcItem,c.paper);
            surface::roundBox(d.hDC,d.rcItem,self->px(9),active?c.selected:c.layer);
            auto ink=active?c.onSelected:self->contrast?GetSysColor(COLOR_BTNTEXT):c.ink;
            auto area=d.rcItem;
            if (!active) surface::outline(d.hDC,area,self->px(9),self->contrast?ink:c.edge);
            if (id>=20 && id<=22 && !self->contrast) {
                const auto sample=palettes[id-20];
                RECT swatch{self->px(9),self->px(9),self->px(25),self->px(25)};
                surface::roundBox(d.hDC,swatch,self->px(8),sample.paper);
                surface::outline(d.hDC,swatch,self->px(8),sample.edge);
                area.left+=self->px(27);
            }
            if (id>=10) {
                area.right-=self->px(19);
                if (id<20 || self->contrast) area.left+=self->px(19);
                if (chosen) label(d.hDC,{area.right,area.top,d.rcItem.right-self->px(3),area.bottom},
                    L"✓",ink,self->font,DT_CENTER);
            }
            wchar_t s[40]{};
            GetWindowTextW(d.hwndItem,s,40);
            label(d.hDC,area,s,ink,self->font,DT_CENTER);
            if (d.itemState&ODS_FOCUS) {
                RECT focus=d.rcItem;
                InflateRect(&focus,-self->px(3),-self->px(3));
                surface::outline(d.hDC,focus,self->px(6),ink);
            }
            return TRUE;
        }
        if (m==WM_PAINT) {
            PAINTSTRUCT ps{};
            HDC dc=BeginPaint(h,&ps);
            self->paint(dc);
            EndPaint(h,&ps);
            return TRUE;
        }
        if (m==WM_PRINTCLIENT) { self->paint(reinterpret_cast<HDC>(w)); return TRUE; }
        if (m==WM_ERASEBKGND) return TRUE;
        return FALSE;
    }
    struct alignas(DWORD) Template {
        DLGTEMPLATE dialog{DS_CENTER|WS_POPUP|WS_CLIPCHILDREN,0,0,0,0,240,195};
        WORD menu{},cls{},title{};
    };
};
struct Button {
    Action key;
    const wchar_t* zh;
    const wchar_t* en;
};
constexpr Button captions[] = {
    {Action::Save,L"保存",L"Save"}, {Action::Restore,L"复制所选",L"Copy Selected"},
    {Action::Back,L"返回",L"Back"}, {Action::Hide,L"收起",L"Hide"},
    {Action::Quick,L"说写就写",L"Jot It Down"}, {Action::Desk,L"闪现",L"Peekaboo"},
    {Action::History,L"最近",L"Memory Lane"}, {Action::Language,L"English",L"中文"},
    {Action::Theme,L"皮肤",L"Make It Mine"}, {Action::Menu,L"还有呢",L"More Goodies"},
    {Action::FileSearch,L"找个东西",L"Where’s My File?"}, {Action::Pin,L"钉住",L"Pin It"},
    {Action::Capture,L"截个der",L"Snap It"}, {Action::ClearRecent,L"清空最近",L"Clear Recent"},
    {Action::Translate,L"啥意思",L"What’s That Mean?"},
    {Action::StartTyping,L"不让粘贴？",L"Type for Me"},
    {Action::Voice,L"听我说",L"Talk to Type"},
    {Action::Thanks,L"赏你了",L"Tip"},
    {Action::Scroll,L"一截到底",L"The Long Shot"},
    {Action::Record,L"开录",L"Roll Camera"},
    {Action::Favorites,L"好喜欢",L"My Faves"},
    {Action::Hotkeys,L"一键搞定",L"Hotkeys"},
    {Action::Tutorial,L"动画教程",L"Animated Tour"},
    {Action::Character,L"小左",L"Lefty"},
    {Action::Search,L"搜它",L"Look It Up"},
    {Action::CopyTranslation,L"复制译文",L"Copy translation"},
    {Action::ReverseTranslation,L"切换翻译方向",L"Reverse translation"},
    {Action::Apps,L"滚",L"Good Riddance"},
    {Action::VoiceSettings,L"语音设置",L"Voice Settings"},
    {Action::Confirm,L"真敲了啊",L"Go for It"},
    {Action::Updates,L"有新活吗",L"What’s New?"},
    {Action::Reset,L"打回原形",L"Back to Basics"}
};
}

struct View::Impl {
    HWND hwnd{}, desk{}, quick{}, list{}, active{};
    HWND translated{}, closeTranslation{};
    bool translateOpen{}, toChinese{}, translating{};
    int previewHeight() const { return translateOpen && current!=Page::History ? 105 : 0; }
    std::array<HWND, count> buttons{};
    std::vector<std::pair<UINT,Action>> menuIcons;
    std::array<std::optional<std::wstring>, count> bindings;
    std::array<std::wstring, count> names;
    std::array<std::optional<bool>, count> showButton;
    std::function<void(Action)> callback;
    std::wstring message;
    std::wstring quickKey=L"Ctrl+1", recentKey=L"Ctrl+2", snapKey=L"Ctrl+4";
    std::wstring recordKey=L"Ctrl+Shift+3", scrollKey=L"Ctrl+Shift+4";
    std::array<std::wstring,count> tips;
    HWND tipWindow{};
    Order order;
    bool persist{};
    HWND dragSource{}, dragTarget{};
    HCURSOR dragIcon{};
    POINT down{};
    bool dragging{},fromMenu{},confirmClear{};
    HWND hovered{};
    int quickHeight = 30, overflowHeight{}, headerOverflow{};
    int historyWheel{};
    bool sizingPosted{};
    bool manualSize{},bindingsDirty{};
    Page current = Page::Desk;
    bool english{}, pin{}, muted{}, composing{}, highContrast{}, defaultEnglish{};
    int theme{}, dpi = 96;
    unsigned favorites = 15;
    SIZE deskSize{580,183};
    RECT sizingOrigin{};
    SIZE dragClient{};
    bool dragResized{};
    Palette colors = palettes[0];
    HFONT smallFont{}, largeFont{}, keyFont{};
    HBRUSH paper{};
    HICON icon{};
    Canvas canvas;
    Jump jump;
    LaunchLight splash;
    ULONGLONG launchStart{};
    bool launched{};
    static constexpr UINT_PTR jumpTimer = 741;
    static constexpr UINT_PTR splashTimer = 742;
    static constexpr UINT refreshBindings=WM_APP+211;
    static constexpr int searchId=743;
    UINT searchMods{},searchKey{};
    bool searchRegistered{};
    void bindSearch(bool activeWindow) {
        if (searchRegistered) UnregisterHotKey(hwnd,searchId);
        searchRegistered=activeWindow && current!=Page::History && searchKey &&
            RegisterHotKey(hwnd,searchId,searchMods,searchKey)!=FALSE;
    }

    ~Impl() {
        bindSearch(false);
        releaseDrag();
        splash.stop();
        jump.stop();
        if (tipWindow) DestroyWindow(tipWindow);
        if (hwnd) DestroyWindow(hwnd);
        if (smallFont) DeleteObject(smallFont);
        if (largeFont) DeleteObject(largeFont);
        if (keyFont) DeleteObject(keyFont);
        if (paper) DeleteObject(paper);
    }
    int px(int dip) const { return MulDiv(dip, dpi, 96); }
    HWND button(Action action) const { return buttons[static_cast<size_t>(action)]; }
    HWND field() const { return current == Page::History ? list : active; }
    HWND next(HWND origin,bool back) const {
        struct Entry { HWND h; int x,y; };
        std::array<Entry,count+6> entries{};
        size_t used{};
        for (auto h=GetWindow(hwnd,GW_CHILD);h && used<entries.size();h=GetWindow(h,GW_HWNDNEXT)) {
            if (!(GetWindowLongW(h,GWL_STYLE)&WS_VISIBLE) || !IsWindowEnabled(h)) continue;
            RECT r{};
            GetWindowRect(h,&r);
            entries[used++]={h,r.left,r.top};
        }
        if (!used) return nullptr;
        std::sort(entries.begin(),entries.begin()+used,[](const Entry& a,const Entry& b){
            return a.y==b.y?a.x<b.x:a.y<b.y;
        });
        for (size_t i=0;i<used;++i) if (entries[i].h==origin)
            return entries[(i+(back?used-1:1))%used].h;
        return field();
    }
    void bindingsChanged() {
        if (!hwnd || bindingsDirty) return;
        bindingsDirty=PostMessageW(hwnd,refreshBindings,0,0)!=FALSE;
    }
    void interruptLaunch() {
        if (!launchStart) return;
        KillTimer(hwnd,splashTimer);
        launchStart=0;
        splash.stop();
    }
    const wchar_t* local(const wchar_t* zh, const wchar_t* en) const { return english ? en : zh; }
    const wchar_t* key(Action a) const {
        auto& assigned=bindings[static_cast<size_t>(a)];
        if (assigned) return assigned->c_str();
        switch (a) {
        case Action::Quick: return quickKey.c_str();
        case Action::History: return recentKey.c_str();
        case Action::Capture: return snapKey.c_str();
        case Action::Record: return recordKey.c_str();
        case Action::Scroll: return scrollKey.c_str();
        case Action::Save: return L"Ctrl+S";
        case Action::FileSearch: return L"Ctrl+G";
        case Action::Theme: return L"Ctrl+R";
        case Action::Pin: return L"Ctrl+T";
        case Action::Translate: return L"Ctrl+Q";
        case Action::StartTyping: return L"Ctrl+Shift+D";
        case Action::Voice: return L"Ctrl+W";
        case Action::Favorites: return L"Ctrl+B";
        case Action::Hotkeys: return L"Ctrl+Shift+Q";
        case Action::Menu: return L"Ctrl+Shift+E";
        case Action::Search: return L"Ctrl+Shift+F";
        case Action::Apps: return L"Ctrl+Shift+G";
        case Action::VoiceSettings: return L"Ctrl+Shift+W";
        case Action::Confirm: return L"Ctrl+F";
        case Action::Tutorial: return L"Ctrl+Shift+1";
        case Action::Updates: return L"Ctrl+Shift+5";
        case Action::Character: return L"Ctrl+Shift+A";
        case Action::Reset: return L"Ctrl+Shift+R";
        case Action::Back:
        case Action::Hide: return L"Esc";
        case Action::Restore: return L"Ctrl+D";
        case Action::ClearRecent: return L"Ctrl+Shift+2";
        default: return L"";
        }
    }
    const wchar_t* title(Action a) const {
        auto& name=names.at(static_cast<size_t>(a));
        if (!name.empty()) return name.c_str();
        for (auto& cap:captions) if (cap.key==a) return local(cap.zh,cap.en);
        return L"";
    }
    void updateTitle() {
        std::wstring text=local(L"左助",L"Lefty");
        if (current!=Page::Desk) {text+=L" · ";text+=title(current==Page::History?Action::History:Action::Quick);}
        SetWindowTextW(hwnd,text.c_str());
    }
    void updateGuidance() {
        for (auto& cap : captions) {
            auto& tip=tips[static_cast<size_t>(cap.key)];
            auto caption=title(cap.key);
            std::wstring next=caption;
            if (auto k=key(cap.key); *k) { next+=L"    "; next+=k; }
            if (next==tip) continue;
            SetWindowTextW(button(cap.key),caption);
            tip=std::move(next);
            if (!tipWindow) continue;
            TOOLINFOW tool{sizeof(tool)};
            tool.hwnd=hwnd;
            tool.uFlags=TTF_IDISHWND|TTF_SUBCLASS;
            tool.uId=reinterpret_cast<UINT_PTR>(button(cap.key));
            tool.lpszText=tip.data();
            SendMessageW(tipWindow,TTM_DELTOOLW,0,reinterpret_cast<LPARAM>(&tool));
            SendMessageW(tipWindow,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&tool));
        }
    }
    void saveOrder() {
        if (persist) RegSetKeyValueW(HKEY_CURRENT_USER,optionsPath,L"HomeLayout",REG_BINARY,&order,sizeof(order));
    }
    bool enabled(Action a) const {
        if (auto assigned=showButton[static_cast<size_t>(a)];assigned) return *assigned;
        return !(a==Action::FileSearch && !(favorites&1)) && !(a==Action::Theme && !(favorites&2)) &&
               !(a==Action::Pin && !(favorites&4)) && !(a==Action::Capture && !(favorites&8));
    }
    bool onHome(Action a) const {
        if (a==Action::Thanks || a==Action::Menu || a==Action::Hide) return true;
        if (std::find(order.items.begin(),order.items.end(),a)==order.items.end() || !enabled(a)) return false;
        if (a==Action::Scroll && enabled(Action::Capture)) return false;
        if (a==Action::Record && (enabled(Action::Capture)||enabled(Action::Scroll))) return false;
        if ((a==Action::Confirm || a==Action::StartTyping) && (!enabled(Action::Confirm)||!enabled(Action::StartTyping)))
            return false;
        return !(order.inMenu&bit(a));
    }
    int extraRows(int width) const {
        int top{},bottom{};
        for (size_t i=0;i<order.items.size();++i) if (onHome(order.items[i])) {
            if (i<order.split) ++top; else ++bottom;
        }
        const int support=width<440?34:english?61:82;
        const int capacity=std::max(1,(width-33)/37);
        const int first=std::max(0,(width-support-93-115)/37);
        const int upper=std::max(0,top-first);
        return ((upper+capacity-1)/capacity+std::max(0,bottom-1)/capacity)*36;
    }
    int minimumHeight(int width) const {
        return 183+extraRows(width)+previewHeight()+(message.empty()?0:30);
    }
    void reflow() {
        RECT r{};
        GetClientRect(hwnd,&r);
        auto width=MulDiv(r.right,96,dpi);
        if (current==Page::Desk && r.bottom<px(minimumHeight(width))) {
            SetWindowPos(hwnd,nullptr,0,0,r.right,px(minimumHeight(width)),
                SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOCOPYBITS);
        }
        layout();
    }
    void requestClear() {
        if (current!=Page::History || SendMessageW(list,LB_GETCOUNT,0,0)<=0 || !enabled(Action::ClearRecent)) return;
        confirmClear=true;
        layout();
        if (GetForegroundWindow()==hwnd) SetFocus(button(Action::ClearRecent));
    }
    auto tile(HWND h) {
        return std::find_if(order.items.begin(),order.items.end(),[&](Action a){ return button(a)==h; });
    }
    void highlight(HWND h) {
        if (dragTarget==h) return;
        if (dragTarget) InvalidateRect(dragTarget,nullptr,FALSE);
        dragTarget=h;
        if (h) InvalidateRect(h,nullptr,FALSE);
    }
    // Attach the dragged glyph to a private cursor. The editor surface never
    // contains a painted drag ghost that could survive a partial repaint.
    void showDragIcon() {
        auto source=tile(dragSource);
        if (!dragIcon && source!=order.items.end()) {
            const auto glyph=icons::icon(*source);
            const int w=GetSystemMetrics(SM_CXCURSOR),h=GetSystemMetrics(SM_CYCURSOR);
            if (w>=16 && h>=16 && w<=256 && h<=256) {
                const int span=((w+15)/16)*2;
                std::vector<BYTE> mask(span*h,0xff),image(span*h);
                int n=std::min(w,h)/14, x0=(w-11*n)/2, y0=(h-11*n)/2;
                for (int y=y0-1;y<=y0+11*n;++y) for (int x=x0-1;x<=x0+11*n;++x) {
                    int index=y*span+x/8;
                    auto flag=static_cast<BYTE>(0x80u>>(x%8));
                    mask[index]&=static_cast<BYTE>(~flag);
                    bool outside=x<x0 || y<y0 || x>=x0+11*n || y>=y0+11*n;
                    if (outside || !(glyph[(y-y0)/n]&(1u<<(10-(x-x0)/n)))) image[index]|=flag;
                }
                dragIcon=CreateCursor(GetModuleHandleW(nullptr),w/2,h/2,w,h,mask.data(),image.data());
            }
        }
        SetCursor(dragIcon?dragIcon:LoadCursorW(nullptr,IDC_SIZEALL));
    }
    void repaintFrame() {
        if (hwnd && IsWindowVisible(hwnd))
            RedrawWindow(hwnd,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN|RDW_UPDATENOW);
    }
    void releaseDrag() {
        const bool repaint=dragging;
        if (dragSource) InvalidateRect(dragSource,nullptr,FALSE);
        highlight(nullptr);
        dragSource=nullptr;
        dragging=false;
        const bool release=fromMenu && GetCapture()==hwnd;
        fromMenu=false;
        if (release) ReleaseCapture();
        if (dragIcon) {
            if (GetCursor()==dragIcon) SetCursor(LoadCursorW(nullptr,IDC_ARROW));
            DestroyCursor(dragIcon);
            dragIcon=nullptr;
        }
        if (repaint) repaintFrame();
    }
    void drop(POINT position) {
        auto end=order.items.end();
        auto from=tile(dragSource), to=tile(dragTarget);
        if (from==end) return;
        RECT bounds{};
        GetClientRect(hwnd,&bounds);
        if (!PtInRect(&bounds,position)) return;
        if (dragTarget==button(Action::Menu)) {
            if (fromMenu) return;
            order.move(*from,false,false);
        } else if (fromMenu) {
            order.move(*from,true,position.y<bounds.bottom/2,to==end?Action::Changed:*to);
        } else if (to!=end) {
            std::iter_swap(from,to);
        } else {
            order.move(*from,true,position.y<bounds.bottom/2);
        }
        saveOrder();
        reflow();
    }
    int pendingHeight() const {
        if (current==Page::History || (current==Page::Desk && manualSize)) return 0;
        const auto lines=std::clamp(static_cast<int>(SendMessageW(active,EM_GETLINECOUNT,0,0)),1,16);
        if (current==Page::Desk) {
            int height=std::max(183,141+lines*24);
            return height==deskSize.cy ? 0 : height;
        }
        int height=std::min(192,lines*24+6);
        return height==quickHeight ? 0 : height;
    }
    void updateQuick() {
        // EDIT already tracks wrapped lines. Do not post work for same-line keystrokes.
        if (!sizingPosted && pendingHeight())
            sizingPosted=PostMessageW(hwnd,resizeQuick,0,0)!=FALSE;
    }
    void growQuick() {
        // A paste or page switch may have superseded the queued height.
        int height=pendingHeight();
        if (!height) return;
        if (current==Page::Desk) deskSize.cy=height;
        else quickHeight=height;
        prepare(current);
        SendMessageW(active,EM_SCROLLCARET,0,0);
    }

    void refreshStyle() {
        updateTheme();
        RECT r{};
        GetClientRect(hwnd,&r);
        SendMessageW(hwnd,WM_SIZE,SIZE_RESTORED,MAKELPARAM(r.right,r.bottom));
    }
    void updateTheme() {
        jump.stop();
        HIGHCONTRASTW hc{sizeof(hc)};
        highContrast = SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(hc), &hc, 0)
            && (hc.dwFlags & HCF_HIGHCONTRASTON);
        colors = palettes[theme];
        if (highContrast) {
            colors = {GetSysColor(COLOR_WINDOW), GetSysColor(COLOR_BTNFACE), GetSysColor(COLOR_WINDOWTEXT),
                GetSysColor(COLOR_WINDOWTEXT), GetSysColor(COLOR_WINDOWTEXT), GetSysColor(COLOR_HIGHLIGHT),
                GetSysColor(COLOR_HIGHLIGHTTEXT)};
        }
        auto newPaper = CreateSolidBrush(colors.paper);
        if (paper) DeleteObject(paper);
        paper = newPaper;
        // Never animate or alpha-blend the live editor, IME or caret.
        surface::panel(hwnd,theme==1,highContrast);
        SetWindowTextW(closeTranslation,local(L"关闭翻译",L"Close translation"));
        updateGuidance();
        updateTitle();
        RedrawWindow(hwnd, nullptr, nullptr, RDW_INVALIDATE | RDW_ALLCHILDREN);
    }
    void updateDpi(int value) {
        jump.stop();
        dpi = value;
        canvas.release();
        auto make = [&](int height) {
            return CreateFontW(-px(height), 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Microsoft YaHei UI");
        };
        auto s = make(13), l = make(17);
        for (HWND h : {desk, quick, list}) SendMessageW(h, WM_SETFONT, reinterpret_cast<WPARAM>(l), FALSE);
        SendMessageW(translated,WM_SETFONT,reinterpret_cast<WPARAM>(s),FALSE);
        SendMessageW(list, LB_SETITEMHEIGHT, 0, px(40));
        if (smallFont) DeleteObject(smallFont);
        if (largeFont) DeleteObject(largeFont);
        smallFont = s;
        largeFont = l;
        if (keyFont) DeleteObject(keyFont);
        keyFont=make(11);
        icon = static_cast<HICON>(LoadImageW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101),
            IMAGE_ICON, px(24), px(24), LR_SHARED));
    }
    static LRESULT CALLBACK proc(HWND h, UINT m, WPARAM w, LPARAM l) noexcept {
        auto* self = reinterpret_cast<Impl*>(GetWindowLongPtrW(h, GWLP_USERDATA));
        if (m == WM_NCCREATE) {
            self = static_cast<Impl*>(reinterpret_cast<CREATESTRUCTW*>(l)->lpCreateParams);
            self->hwnd = h;
            SetWindowLongPtrW(h, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        }
        if (m == WM_NCDESTROY && self) {
            SetWindowLongPtrW(h, GWLP_USERDATA, 0);
            self->hwnd = nullptr;
            self = nullptr;
        }
        try { if (self) return self->handle(m, w, l); }
        catch (...) { return 0; }
        return DefWindowProcW(h, m, w, l);
    }
    static LRESULT CALLBACK childProc(HWND h, UINT m, WPARAM w, LPARAM l, UINT_PTR id, DWORD_PTR data) noexcept {
        auto* self = reinterpret_cast<Impl*>(data);
        try {
            if (m == WM_NCDESTROY) RemoveWindowSubclass(h, childProc, id);
            if (id == editId) {
                if (m==WM_CHAR || m==WM_IME_STARTCOMPOSITION || m==WM_LBUTTONDOWN) {
                    self->interruptLaunch();
                    self->launched=true;
                }
                // Multiline EDIT omits EN_CHANGE for WM_SETTEXT.
                if (m == WM_SETTEXT && !self->muted && self->active == h) {
                    self->muted = true;
                    auto result = DefSubclassProc(h, m, w, l);
                    self->muted = false;
                    self->updateQuick();
                    if (result) self->callback(Action::Changed);
                    return result;
                }
                if (m == WM_IME_STARTCOMPOSITION) self->composing = true;
                if (m == WM_IME_ENDCOMPOSITION || m == WM_KILLFOCUS) self->composing = false;
                if (m == WM_SETFOCUS && self->defaultEnglish) {
                    self->defaultEnglish = false;
                    if (auto ctx = ImmGetContext(h)) {
                        ImmSetOpenStatus(ctx, FALSE);
                        ImmReleaseContext(h, ctx);
                    }
                }
                if (m == WM_PAINT || m == WM_PRINTCLIENT) {
                    auto result = DefSubclassProc(h, m, w, l);
                    if (GetWindowTextLengthW(h) == 0 && !self->composing) {
                        HDC dc = w ? reinterpret_cast<HDC>(w) : GetDC(h);
                        RECT r{};
                        SendMessageW(h, EM_GETRECT, 0, reinterpret_cast<LPARAM>(&r));
                        r.left += self->px(2);
                        r.bottom = r.top + self->px(24);
                        auto hint = h == self->desk ? self->local(L"写下此刻的想法…", L"Write a thought…")
                            : self->local(L"此刻想记下什么？", L"What’s on your mind?");
                        label(dc, r, hint, self->colors.secondary, self->largeFont);
                        if (!w) ReleaseDC(h, dc);
                    }
                    return result;
                }
            } else if (id == buttonId) {
                if (m==WM_LBUTTONDOWN && self->current==Page::Desk && self->tile(h)!=self->order.items.end()) {
                    self->dragSource=h;
                    self->down={GET_X_LPARAM(l),GET_Y_LPARAM(l)};
                }
                if (m==WM_MOUSEMOVE && self->dragSource==h && (w&MK_LBUTTON)) {
                    POINT now{GET_X_LPARAM(l),GET_Y_LPARAM(l)};
                    if (!self->dragging && (abs(now.x-self->down.x)>self->px(5) ||
                            abs(now.y-self->down.y)>self->px(5))) {
                        self->dragging=true;
                        if (self->tipWindow) SendMessageW(self->tipWindow,TTM_POP,0,0);
                        InvalidateRect(h,nullptr,FALSE);
                    }
                    if (self->dragging) {
                        MapWindowPoints(h,self->hwnd,&now,1);
                        auto hit=ChildWindowFromPointEx(self->hwnd,now,CWP_SKIPINVISIBLE);
                        self->highlight(hit==self->button(Action::Menu) || self->tile(hit)!=self->order.items.end()?hit:nullptr);
                        self->showDragIcon();
                        return 0;
                    }
                }
                if (m==WM_LBUTTONUP && self->dragSource==h && self->dragging) {
                    POINT now{GET_X_LPARAM(l),GET_Y_LPARAM(l)};
                    MapWindowPoints(h,self->hwnd,&now,1);
                    self->drop(now);
                    self->releaseDrag();
                    SendMessageW(h,WM_CANCELMODE,0,0);
                    if (GetCapture()==h) ReleaseCapture();
                    if (GetForegroundWindow()==self->hwnd) SetFocus(self->field());
                    return 0;
                }
                if ((m==WM_LBUTTONUP || m==WM_CAPTURECHANGED || m==WM_CANCELMODE) && self->dragSource==h)
                    self->releaseDrag();
                if (m == WM_MOUSEMOVE && self->hovered != h) {
                    TRACKMOUSEEVENT track{sizeof(track), TME_LEAVE, h, 0};
                    TrackMouseEvent(&track);
                    self->hovered = h;
                    InvalidateRect(h, nullptr, FALSE);
                }
                if (m == WM_MOUSELEAVE && self->hovered == h) {
                    self->hovered = nullptr;
                    InvalidateRect(h, nullptr, FALSE);
                }
                if (m == WM_SETCURSOR && self->dragging) {self->showDragIcon();return TRUE;}
                if (m == WM_SETCURSOR) {
                    SetCursor(LoadCursorW(nullptr, IDC_HAND));
                    return TRUE;
                }
            } else if (id==listId && m==WM_MOUSEWHEEL) {
                int n=static_cast<int>(SendMessageW(h,LB_GETCOUNT,0,0));
                if (n>0) {
                    self->historyWheel+=GET_WHEEL_DELTA_WPARAM(w);
                    int offset=self->historyWheel/WHEEL_DELTA;
                    self->historyWheel%=WHEEL_DELTA;
                    if (offset) {
                        int cursor=static_cast<int>(SendMessageW(h,LB_GETCURSEL,0,0));
                        SendMessageW(h,LB_SETCURSEL,std::clamp(cursor-offset,0,n-1),0);
                        if (self->confirmClear) {self->confirmClear=false;self->layout();}
                        InvalidateRect(self->hwnd,nullptr,FALSE);
                    }
                }
                return 0;
            } else if (id == listId && m == WM_LBUTTONUP) {
                const auto hit = SendMessageW(h, LB_ITEMFROMPOINT, 0, l);
                auto result = DefSubclassProc(h, m, w, l);
                RECT bounds{};
                POINT pt{GET_X_LPARAM(l), GET_Y_LPARAM(l)};
                if (self->enabled(Action::Restore) && HIWORD(hit) == 0 && LOWORD(hit) == SendMessageW(h, LB_GETCURSEL, 0, 0)
                    && SendMessageW(h, LB_GETITEMRECT, LOWORD(hit), reinterpret_cast<LPARAM>(&bounds)) != LB_ERR
                    && PtInRect(&bounds, pt))
                    self->callback(Action::Restore);
                return result;
            }
        } catch (...) { return 0; }
        return DefSubclassProc(h, m, w, l);
    }

    bool create() {
        WNDCLASSW cls{};
        cls.lpfnWndProc = proc;
        cls.hInstance = GetModuleHandleW(nullptr);
        cls.lpszClassName = className;
        cls.hCursor = LoadCursorW(nullptr, IDC_ARROW);
        cls.hIcon = LoadIconW(cls.hInstance, MAKEINTRESOURCEW(101));
        cls.style = CS_DROPSHADOW|CS_DBLCLKS|CS_HREDRAW|CS_VREDRAW;
        if (!RegisterClassW(&cls) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;
        if (!CreateWindowExW(WS_EX_TOOLWINDOW, className, L"Lefty", WS_POPUP | WS_CLIPCHILDREN,
            0, 0, 540, 254, nullptr, nullptr, cls.hInstance, this)) return false;
        auto child = [&](const wchar_t* type, DWORD style, int id) {
            return CreateWindowExW(0, type, L"", WS_CHILD | WS_TABSTOP | WS_CLIPSIBLINGS | style, 0, 0, 1, 1,
                hwnd, reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), cls.hInstance, nullptr);
        };
        const DWORD editStyle = ES_MULTILINE | ES_WANTRETURN | ES_AUTOVSCROLL | ES_NOHIDESEL;
        active = desk = child(L"EDIT", editStyle, 100);
        quick = child(L"EDIT", editStyle, 101);
        list = child(L"LISTBOX", LBS_NOTIFY | LBS_OWNERDRAWFIXED | LBS_HASSTRINGS | LBS_NOINTEGRALHEIGHT | WS_VSCROLL, 102);
        translated=child(L"EDIT",ES_MULTILINE|ES_AUTOVSCROLL|ES_READONLY|WS_VSCROLL,103);
        closeTranslation=child(L"BUTTON",BS_OWNERDRAW,104);
        if (!desk || !quick || !list || !translated || !closeTranslation) return false;
        for (auto edit : {desk, quick}) {
            SendMessageW(edit, EM_SETLIMITTEXT, 1048576, 0);
            if (!SetWindowSubclass(edit, childProc, editId, reinterpret_cast<DWORD_PTR>(this))) return false;
        }
        if (!SetWindowSubclass(list, childProc, listId, reinterpret_cast<DWORD_PTR>(this))) return false;
        for (auto& cap : captions) {
            auto h = child(L"BUTTON", BS_OWNERDRAW, buttonBase + static_cast<int>(cap.key));
            if (!h) return false;
            buttons[static_cast<size_t>(cap.key)] = h;
            if (!SetWindowSubclass(h, childProc, buttonId, reinterpret_cast<DWORD_PTR>(this))) return false;
        }
        tipWindow=CreateWindowExW(WS_EX_TOPMOST|WS_EX_NOACTIVATE,TOOLTIPS_CLASSW,nullptr,
            WS_POPUP|TTS_ALWAYSTIP|TTS_NOPREFIX,0,0,0,0,hwnd,nullptr,cls.hInstance,nullptr);
        if (tipWindow) SendMessageW(tipWindow,TTM_SETDELAYTIME,TTDT_INITIAL,260);
        updateDpi(static_cast<int>(GetDpiForWindow(hwnd)));
        updateTheme();
        return true;
    }
    struct Placement {
        HWND h{};
        int x{}, y{}, width{}, height{};
        bool visible{};
    };
    void layout() {
        if (!list || !smallFont) return;
        ++layoutPass;
        RECT r{};
        GetClientRect(hwnd,&r);
        const int width=MulDiv(r.right,96,dpi),height=MulDiv(r.bottom,96,dpi);
        std::array<Placement,count+5> plan{};
        size_t n{};
        auto hide=[&](HWND h) { if (GetWindowLongW(h,GWL_STYLE)&WS_VISIBLE) plan[n++]={h}; };
        auto position=[&](HWND h,int x,int y,int w,int ht) {
            plan[n++]={h,px(x),px(y),px(std::max(1,w)),px(std::max(1,ht)),true};
        };
        std::array<bool,count> used{};
        auto put=[&](Action a,int x,int y,int w) {
            used[static_cast<size_t>(a)]=true;
            position(button(a),x,y,w,34);
        };
        for (auto h : {desk,quick,list}) if (h!=field()) hide(h);
        overflowHeight=0;
        headerOverflow=0;
        if (current==Page::Desk) {
            const int support=width<440?34:english?61:82,limit=width-support-93;
            put(Action::Thanks,limit,13,support);
            put(Action::Menu,width-88,13,34);
            put(Action::Hide,width-52,13,34);
            auto visible=order.items;
            int top=0,total=0;
            for (size_t i=0;i<order.items.size();++i) if (onHome(order.items[i])) {
                visible[total++]=order.items[i];
                if (i<order.split) ++top;
            }
            auto bar=[&](int first,int end,int x,int y,int right) {
                int available=right-x-37*(end-first);
                int reserved=0;
                for (int i=first;i<end;++i) if (visible[i]==Action::Apps && *key(Action::Apps)) {
                    auto span=static_cast<int>(wcslen(key(Action::Apps)))*6+6;
                    if (span<=available) { reserved=span; available-=span; }
                }
                for (int i=first;i<end;++i) {
                    const auto a=visible[i];
                    const int hint=static_cast<int>(wcslen(key(a)))*6+6;
                    const int extra=a==Action::Apps?reserved:hint<=available && hint>6?hint:0;
                    put(a,x,y,34+extra);
                    x+=37+extra;
                    if (a!=Action::Apps) available-=extra;
                }
            };
            int topEnd=std::min(top,std::max(0,(limit-115)/37));
            bar(0,topEnd,116,13,limit-2);
            const int capacity=std::max(1,(width-33)/37);
            for (int i=topEnd;i<top;i+=capacity) {
                headerOverflow+=36;
                bar(i,std::min(i+capacity,top),17,13+headerOverflow,width-17);
            }
            int rows=std::max(1,(total-top+capacity-1)/capacity);
            overflowHeight=(rows-1)*36;
            for (int i=top, row=0;i<total;i+=capacity,++row)
                bar(i,std::min(i+capacity,total),17,height-50-overflowHeight+36*row,width-17);
            position(desk,24,68+headerOverflow,width-48,
                height-(message.empty()?135:165)-previewHeight()-overflowHeight-headerOverflow);
        } else if (current==Page::Quick) {
            const bool mic=enabled(Action::Voice);
            const bool save=enabled(Action::Save) && !*key(Action::Save);
            int left=mic?87:50;
            position(quick,left,21,width-left-(save?95:21),quickHeight);
            if (mic) put(Action::Voice,47,15,32);
            if (save) put(Action::Save,width-90,15,74);
        } else {
            auto entries=SendMessageW(list,LB_GETCOUNT,0,0);
            if (entries>0) position(list,12,52,width-24,height-64);
            else hide(list);
            if (entries>0 && enabled(Action::ClearRecent)) {
                put(Action::ClearRecent,width-216,9,200);
                const wchar_t* caption=confirmClear?local(L"确认清空",L"Clear all notes?"):title(Action::ClearRecent);
                SetWindowTextW(button(Action::ClearRecent),caption);
            }
        }
        if (previewHeight()) {
            int start=current==Page::Quick?quickHeight+28:height-(message.empty()?157:187)-overflowHeight;
            put(Action::ReverseTranslation,15,start,110);
            put(Action::CopyTranslation,width-155,start,100);
            position(closeTranslation,width-52,start,34,34);
            position(translated,22,start+36,width-44,56);
            EnableWindow(button(Action::CopyTranslation),!translating && GetWindowTextLengthW(translated)>0);
        } else {
            hide(closeTranslation);
            hide(translated);
        }
        for (const auto& cap:captions) if (!used[static_cast<size_t>(cap.key)]) hide(button(cap.key));

        // A resize can move several buttons onto each other's old rectangles.
        // Do not let USER32 copy those pixels or repaint a partially moved row.
        auto batch=BeginDeferWindowPos(static_cast<int>(n));
        auto flags=[](const Placement& p)->UINT {
            return SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOCOPYBITS|SWP_NOREDRAW|
                (p.visible?SWP_SHOWWINDOW:SWP_HIDEWINDOW|SWP_NOSIZE|SWP_NOMOVE);
        };
        for (size_t i=0;i<n && batch;++i) {
            auto& p=plan[i];
            batch=DeferWindowPos(batch,p.h,nullptr,p.x,p.y,p.width,p.height,flags(p));
        }
        if (!batch || !EndDeferWindowPos(batch)) for (size_t i=0;i<n;++i) {
            auto& p=plan[i];
            SetWindowPos(p.h,nullptr,p.x,p.y,p.width,p.height,flags(p));
        }
        // The new edit width determines word wrapping, including after DPI changes.
        if (current==Page::Quick) updateQuick();
        RedrawWindow(hwnd,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_FRAME|RDW_ALLCHILDREN);
    }
    unsigned layoutPass{};
    void prepare(Page page) {
        if (bindingsDirty) {
            bindingsDirty=false;
            updateGuidance();
        }
        if (page!=current) interruptLaunch();
        if (current != page) jump.stop();
        const bool changed=page!=current;
        if (changed) {message.clear();confirmClear=false;releaseDrag();}
        current = page;
        if (changed) bindSearch(GetForegroundWindow()==hwnd && IsWindowVisible(hwnd));
        if (changed) updateTitle();
        if (page != Page::History) active = page == Page::Quick ? quick : desk;
        SIZE sz = page == Page::Quick ? SIZE{590, quickHeight + (message.empty() ? 34L : 84L)} :
            page == Page::History ? SIZE{590,64+40*std::clamp<LONG>(static_cast<LONG>(SendMessageW(list,LB_GETCOUNT,0,0)),1,5)} : deskSize;
        sz.cy+=previewHeight();
        if (page==Page::Desk) sz.cy=std::max<LONG>(sz.cy,minimumHeight(sz.cx));
        RECT old{};
        GetWindowRect(hwnd, &old);
        POINT pt{(old.left+old.right)/2, (old.top+old.bottom)/2};
        bool visible = IsWindowVisible(hwnd) != FALSE;
        if (!visible) GetCursorPos(&pt);
        MONITORINFO mon{sizeof(mon)};
        GetMonitorInfoW(MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST), &mon);
        const auto& work = mon.rcWork;
        int w = std::min<int>(px(sz.cx), work.right-work.left);
        int h = std::min<int>(px(sz.cy), work.bottom-work.top);
        int x = visible ? pt.x-w/2 : (work.left+work.right-w)/2;
        int y = visible ? pt.y-h/2 : work.top+(work.bottom-work.top-h)/(page==Page::Desk?2:3);
        if (visible && !changed && page==Page::Quick) y=old.top;
        const auto before=layoutPass;
        SetWindowPos(hwnd, pin || page != Page::Desk ? HWND_TOPMOST : HWND_NOTOPMOST,
            std::clamp<int>(x, work.left, work.right-w), std::clamp<int>(y, work.top, work.bottom-h),
            w, h, SWP_NOACTIVATE|SWP_NOCOPYBITS);
        // WM_SIZE normally laid out the children synchronously. Same-size
        // page switches still need a pass when no size message was sent.
        if (layoutPass==before) layout();
        if (changed && current==Page::Desk) updateQuick();
    }

    void paint(HDC dc) {
        RECT r{};
        GetClientRect(hwnd, &r);
        const int w = r.right, h = r.bottom;
        if (w <= 0 || h <= 0) return;
        // The editor and its caret are native controls. Initialize the text
        // formatter only when there's a separate status or history caption.
        const bool emptyHistory=current==Page::History && SendMessageW(list,LB_GETCOUNT,0,0)==0;
        const bool caption=emptyHistory || (current!=Page::History && !message.empty());
        // Keep cold-start drawing on the native DC until the first caption.
        bool d2d = (caption || canvas.target) && canvas.bind(dc,r,px(13),caption);
        auto draw = [&] {
            auto box = [&](int x, int y, int right, int bottom, COLORREF color) {
                if (d2d) {
                    canvas.brush->SetColor(rgb(color));
                    canvas.target->FillRectangle(D2D1::RectF(static_cast<float>(x), static_cast<float>(y),
                        static_cast<float>(right), static_cast<float>(bottom)), canvas.brush.Get());
                } else fill(dc, {x,y,right,bottom}, color);
            };
            if (d2d) {
                canvas.target->BeginDraw();
                canvas.target->SetAntialiasMode(D2D1_ANTIALIAS_MODE_ALIASED);
            }
            box(0,0,w,h,colors.paper);
            if (current == Page::Desk) {
                for (int y = 0; y < 12; ++y) for (int x = 0; x < 28; ++x)
                    if (mark[y][x] == '#')
                        box(px(49+x*2), px(19+y*2), px(51+x*2), px(21+y*2), colors.ink);
                for (int i=0;i<4;++i) {
                    int x=w-px(20-i*3), y=h-px(9+i*3);
                    box(x,y,x+px(2),y+px(2),colors.secondary);
                }
            }
            RECT line{px(20), h-px(85+overflowHeight), w-px(20), h-px(51+overflowHeight)};
            auto value = message.c_str();
            if (current == Page::Quick) line = {px(22), px(quickHeight+26+previewHeight()), w-px(22), h-px(8)};
            else if (current == Page::History) {
                line = {px(22),px(52),w-px(22),h-px(12)};
                value=emptyHistory?local(L"暂无记录",L"No notes yet"):L"";
            }
            if (d2d) {
                canvas.brush->SetColor(rgb(colors.secondary));
                if (*value && canvas.body) canvas.target->DrawTextW(value, static_cast<UINT32>(wcslen(value)), canvas.body.Get(),
                    D2D1::RectF(static_cast<float>(line.left), static_cast<float>(line.top),
                        static_cast<float>(line.right), static_cast<float>(line.bottom)), canvas.brush.Get(), D2D1_DRAW_TEXT_OPTIONS_CLIP);
                if (FAILED(canvas.target->EndDraw())) {
                    canvas.release();
                    return false;
                }
            } else label(dc, line, value, colors.secondary, smallFont);
            return true;
        };
        if (!draw()) { d2d = false; draw(); }
        rim(dc,r,px(16),colors,highContrast);
        auto fieldBox=[&](RECT bounds,int radius) {
            surface::roundBox(dc,bounds,radius,colors.layer);
            surface::outline(dc,bounds,radius,colors.edge);
        };
        if (current==Page::Desk) {
            const int floor=h-px((message.empty()?56:86)+previewHeight()+overflowHeight);
            fieldBox({px(15),px(56+headerOverflow),w-px(15),floor},px(12));
        } else if (current==Page::Quick) {
            bool save=enabled(Action::Save) && !*key(Action::Save);
            fieldBox({px(enabled(Action::Voice)?80:44),px(11),w-px(save?91:11),px(quickHeight+24)},px(12));
        }
        if (previewHeight()) {
            int top=current==Page::Quick?px(quickHeight+64):h-px((message.empty()?121:151)+overflowHeight);
            fieldBox({px(15),top-px(1),w-px(15),top+px(60)},px(8));
        }
        if (icon && current!=Page::History) DrawIconEx(dc, px(19), px(19), icon, px(24), px(24), 0, nullptr, DI_NORMAL);
        if (current == Page::History) {
            auto heading=confirmClear?local(L"清空后无法恢复。按 Esc 取消。",L"Clearing cannot be undone. Esc cancels."):
                message.empty()?title(Action::History):message.c_str();
            label(dc,{px(22),px(11),w-px(220),px(44)},heading,colors.ink,
                confirmClear || !message.empty()?smallFont:largeFont);
        }
    }

    void drawItem(DRAWITEMSTRUCT& item) {
        RECT r = item.rcItem;
        HDC dc = item.hDC;
        bool row = item.hwndItem == list;
        auto action = row ? Action::History : item.hwndItem==closeTranslation?Action::Hide:static_cast<Action>(item.CtlID-buttonBase);
        bool selected = row ? (item.itemState & ODS_SELECTED) != 0 :
            action == Action::Restore || (action == Action::Pin && pin) ||
            (action == Action::Translate && translateOpen) || item.hwndItem==dragTarget;
        bool disabled = (item.itemState & ODS_DISABLED) != 0;
        bool pressed = !row && (item.itemState & ODS_SELECTED);
        if (pressed) selected = !selected;
        bool raised=action==Action::Thanks || hovered==item.hwndItem;
        auto bg = selected ? colors.selected : (raised ? colors.layer : colors.paper);
        auto fg = selected ? colors.onSelected : colors.ink;
        if (disabled) { bg = colors.paper; fg = colors.secondary; }
        fill(dc,r,colors.paper);
        RECT surfaceRect=r;
        if (row) InflateRect(&surfaceRect,0,-px(2));
        if (bg!=colors.paper) surface::roundBox(dc,surfaceRect,px(9),bg);
        if (raised && !selected) surface::outline(dc,surfaceRect,px(9),colors.edge);
        if (item.itemState&ODS_FOCUS) {
            auto focus=surfaceRect;
            InflateRect(&focus,-px(2),-px(2));
            surface::outline(dc,focus,px(7),fg);
        }
        if (item.hwndItem==closeTranslation) {
            for (int i=-3;i<=3;++i) for (int direction:{-1,1}) {
                int x=(r.right+r.left)/2+px(i*2)-px(1), y=(r.top+r.bottom)/2+px(direction*i*2)-px(1);
                fill(dc,{x,y,x+px(2),y+px(2)},fg);
            }
            return;
        }
        if (current==Page::History && action==Action::ClearRecent) {
            const auto* name=confirmClear?local(L"确认清空",L"Clear all notes?"):title(action);
            wchar_t text[128]{};
            swprintf_s(text,L"%.64s  %.32s",name,key(action));
            r.right-=px(8);
            label(dc,r,text,confirmClear?colors.ink:colors.secondary,smallFont,DT_RIGHT);
            return;
        }
        if (action==Action::ReverseTranslation || action==Action::CopyTranslation) {
            bool reverse=action==Action::ReverseTranslation;
            auto text=reverse?(toChinese?L"EN → 中":L"中 → EN"):
                translating?local(L"翻译中…",L"Working…"):local(L"复制译文",L"Copy");
            icons::glyph(dc,action,px(6),px(9),px(16),fg);
            r.left+=px(29);
            label(dc,r,text,fg,smallFont);
            return;
        }
        wchar_t value[192]{};
        if (row) {
            if (item.itemID == UINT(-1)) return;
            if (SendMessageW(list, LB_GETTEXTLEN, item.itemID, 0) < static_cast<LRESULT>(std::size(value)))
                SendMessageW(list, LB_GETTEXT, item.itemID, reinterpret_cast<LPARAM>(value));
            InflateRect(&r, -px(12), 0);
        } else {
            const int size=px(action==Action::Thanks?16:22);
            const bool expanded=r.right>px(44);
            const int left=expanded?px(8):(r.right-size)/2;
            auto tint=action==Action::Thanks && !highContrast ? RGB(242,56,79):fg;
            icons::glyph(dc,action,left,(r.bottom-size)/2,size,tint);
            if (expanded) {
                GetWindowTextW(item.hwndItem,value,static_cast<int>(std::size(value)));
                const bool full=action==Action::Thanks || current==Page::History || action==Action::Save;
                r.left=left+size+px(5);
                r.right-=px(2);
                label(dc,r,full?value:key(action),full||selected?fg:colors.secondary,full?smallFont:keyFont);
            }
            return;
        }
        label(dc, r, value, fg, row ? largeFont : smallFont, row ? DT_LEFT : DT_CENTER);
    }

    LRESULT handle(UINT m, WPARAM w, LPARAM l) {
        switch (m) {
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            HDC dc = BeginPaint(hwnd, &ps);
            paint(dc);
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_PRINTCLIENT: paint(reinterpret_cast<HDC>(w)); return 0;
        case WM_ERASEBKGND: return TRUE;
        case WM_DRAWITEM: drawItem(*reinterpret_cast<DRAWITEMSTRUCT*>(l)); return TRUE;
        case WM_CTLCOLORLISTBOX:
        case WM_CTLCOLORSTATIC:
        case WM_CTLCOLOREDIT: {
            auto dc = reinterpret_cast<HDC>(w);
            SetTextColor(dc, colors.ink);
            const auto fieldWindow=reinterpret_cast<HWND>(l);
            const bool draft=fieldWindow==desk || fieldWindow==quick || fieldWindow==translated;
            SetBkColor(dc, draft?colors.layer:colors.paper);
            if (draft) {
                SetDCBrushColor(dc,colors.layer);
                return reinterpret_cast<LRESULT>(GetStockBrush(DC_BRUSH));
            }
            return reinterpret_cast<LRESULT>(paper);
        }
        case WM_MOUSEWHEEL:
            if (current==Page::History && list) return SendMessageW(list,m,w,l);
            break;
        case resizeQuick: sizingPosted = false; growQuick(); return 0;
        case refreshBindings:
            if (bindingsDirty) {
                bindingsDirty=false;
                updateGuidance();
                updateTitle();
                reflow();
            }
            return 0;
        case WM_ACTIVATE:
            bindSearch(LOWORD(w)!=WA_INACTIVE);
            if (LOWORD(w)==WA_INACTIVE) interruptLaunch();
            break;
        case WM_HOTKEY:
            if (w==searchId && searchRegistered && HIWORD(l)==searchKey &&
                LOWORD(l)==(searchMods&~MOD_NOREPEAT) && !composing && current!=Page::History &&
                IsWindowVisible(hwnd) && GetForegroundWindow()==hwnd) callback(Action::Search);
            return 0;
        case WM_TIMER:
            if (w==splashTimer) {
                if (!splash.frame(hwnd,dpi,static_cast<double>(GetTickCount64()-launchStart)/1000.)) interruptLaunch();
                return 0;
            }
            if (w == jumpTimer) {
                KillTimer(hwnd, jumpTimer);
                jump.stop();
                if (!launched && current == Page::Desk && IsWindowVisible(hwnd)) {
                    launched = true;
                    BOOL animate{};
                    if (!highContrast && SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION, 0, &animate, 0) && animate) {
                        launchStart=GetTickCount64();
                        if (!SetTimer(hwnd,splashTimer,33,nullptr)) interruptLaunch();
                        if (jump.start(hwnd, icon, colors.paper, dpi) && !SetTimer(hwnd,jumpTimer,550,nullptr)) jump.stop();
                    }
                }
            }
            return 0;
        case WM_WINDOWPOSCHANGING: {
            auto pos=reinterpret_cast<WINDOWPOS*>(l);
            // A title-bar move may supply the unchanged dimensions. Let USER32
            // retain the client pixels unless the layout actually changes.
            if (!(pos->flags&SWP_NOSIZE)) {
                RECT r{};
                if (!GetWindowRect(hwnd,&r) || pos->cx!=r.right-r.left || pos->cy!=r.bottom-r.top)
                    pos->flags|=SWP_NOCOPYBITS;
            }
            break;
        }
        case WM_SIZE: {
            int width = LOWORD(l), height = HIWORD(l);
            if (!IsRectEmpty(&sizingOrigin)) {
                if (width==dragClient.cx && height==dragClient.cy) return 0;
                dragClient={width,height};
                dragResized=true;
            }
            surface::corners(hwnd,width,height,px(16));
            layout();
            return 0;
        }
        case WM_GETMINMAXINFO: {
            auto info = reinterpret_cast<MINMAXINFO*>(l);
            info->ptMinTrackSize = {px(328), px(183+previewHeight())};
            return 0;
        }
        case WM_ENTERSIZEMOVE: {
            GetWindowRect(hwnd,&sizingOrigin);
            RECT client{};
            GetClientRect(hwnd,&client);
            dragClient={client.right,client.bottom};
            dragResized=false;
            break;
        }
        case WM_SIZING: {
            manualSize=true;
            auto bounds=reinterpret_cast<RECT*>(l);
            if (current==Page::Desk && (w==WMSZ_TOPLEFT || w==WMSZ_TOPRIGHT ||
                w==WMSZ_BOTTOMLEFT || w==WMSZ_BOTTOMRIGHT)) {
                if (IsRectEmpty(&sizingOrigin)) GetWindowRect(hwnd,&sizingOrigin);
                const int width=sizingOrigin.right-sizingOrigin.left,height=sizingOrigin.bottom-sizingOrigin.top;
                // Project onto the corner diagonal, keeping the opposite corner fixed.
                int d=((bounds->right-bounds->left-width)+(bounds->bottom-bounds->top-height))/2;
                d=std::max({d,px(328)-width,px(183+previewHeight())-height});
                // A narrower toolbar may wrap. Respect both minima on the same diagonal.
                while (height+d<px(minimumHeight(MulDiv(width+d,96,dpi)))) ++d;
                *bounds=sizingOrigin;
                if (w==WMSZ_TOPLEFT || w==WMSZ_BOTTOMLEFT) bounds->left-=d;
                else bounds->right+=d;
                if (w==WMSZ_TOPLEFT || w==WMSZ_TOPRIGHT) bounds->top-=d;
                else bounds->bottom+=d;
                return TRUE;
            }
            int minHeight=px(minimumHeight(MulDiv(bounds->right-bounds->left,96,dpi)));
            if (bounds->bottom-bounds->top<minHeight) {
                if (w==WMSZ_TOP || w==WMSZ_TOPLEFT || w==WMSZ_TOPRIGHT) bounds->top=bounds->bottom-minHeight;
                else bounds->bottom=bounds->top+minHeight;
            }
            return TRUE;
        }
        case WM_EXITSIZEMOVE:
            sizingOrigin={};
            if (!dragResized) return 0;
            if (current == Page::Desk && manualSize) {
                RECT r{};
                GetClientRect(hwnd, &r);
                deskSize = {MulDiv(r.right, 96, dpi), MulDiv(r.bottom, 96, dpi)-previewHeight()};
            }
            repaintFrame();
            return 0;
        case WM_DPICHANGED: {
            updateDpi(HIWORD(w));
            // Rebuild the pixel corners even if the new monitor keeps the
            // physical size. A synchronous WM_SIZE already does that work.
            dragClient={};
            const auto before=layoutPass;
            auto rect = reinterpret_cast<RECT*>(l);
            SetWindowPos(hwnd, nullptr, rect->left, rect->top, rect->right-rect->left, rect->bottom-rect->top,
                SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOCOPYBITS);
            if (layoutPass==before) {
                RECT client{};
                GetClientRect(hwnd,&client);
                SendMessageW(hwnd,WM_SIZE,SIZE_RESTORED,MAKELPARAM(client.right,client.bottom));
            }
            return 0;
        }
        case WM_SETTINGCHANGE:
        case WM_THEMECHANGED: if (list) updateTheme(); break;
        case WM_NCHITTEST: {
            POINT pt{GET_X_LPARAM(l), GET_Y_LPARAM(l)};
            ScreenToClient(hwnd, &pt);
            if (current == Page::Desk) {
                RECT r{};
                GetClientRect(hwnd, &r);
                const int corner=px(18);
                if (pt.x<corner || pt.x>=r.right-corner) {
                    if (pt.y<corner) return pt.x<corner?HTTOPLEFT:HTTOPRIGHT;
                    if (pt.y>=r.bottom-corner) return pt.x<corner?HTBOTTOMLEFT:HTBOTTOMRIGHT;
                }
                bool left = pt.x < px(7), right = pt.x >= r.right-px(7);
                bool top = pt.y < px(7), bottom = pt.y >= r.bottom-px(7);
                if (top || bottom) return top?HTTOP:HTBOTTOM;
                if (left || right) return left ? HTLEFT : HTRIGHT;
            }
            if (ChildWindowFromPointEx(hwnd, pt, CWP_SKIPINVISIBLE) != hwnd) return HTCLIENT;
            return pt.y < px(54) ? HTCAPTION : HTCLIENT;
        }
        case WM_NCLBUTTONDBLCLK:
            if (current==Page::Desk && w>=HTLEFT && w<=HTBOTTOMRIGHT) {
                deskSize={580,183};
                manualSize=false;
                prepare(current);
                return 0;
            }
            break;
        case WM_NCRBUTTONUP:
            if (w==HTCAPTION && current==Page::Desk) {
                POINT pt{GET_X_LPARAM(l), GET_Y_LPARAM(l)};
                HMENU popup=CreatePopupMenu();
                if (!popup) return 0;
                if (enabled(Action::Character)) AppendMenuW(popup,MF_STRING,1,title(Action::Character));
                AppendMenuW(popup,MF_STRING,2,local(L"恢复图标布局",L"Reset icon layout"));
                auto command=TrackPopupMenu(popup,TPM_RETURNCMD|TPM_RIGHTBUTTON,pt.x,pt.y,0,hwnd,nullptr);
                DestroyMenu(popup);
                if (command==1) callback(Action::Character);
                if (command==2) {order={};saveOrder();reflow();}
                return 0;
            }
            break;
        case WM_MOUSEMOVE:
            if (fromMenu) {
                POINT pt{GET_X_LPARAM(l),GET_Y_LPARAM(l)};
                auto target=ChildWindowFromPointEx(hwnd,pt,CWP_SKIPINVISIBLE);
                highlight(tile(target)!=order.items.end()?target:nullptr);
                showDragIcon();
                return 0;
            }
            break;
        case WM_LBUTTONUP:
            if (fromMenu) {
                POINT pt{GET_X_LPARAM(l),GET_Y_LPARAM(l)};
                drop(pt);
                releaseDrag();
                if (GetForegroundWindow()==hwnd) SetFocus(field());
                return 0;
            }
            break;
        case WM_CAPTURECHANGED:
        case WM_CANCELMODE:
            if (fromMenu) releaseDrag();
            break;
        case WM_CLOSE: callback(Action::Hide); return 0;
        case WM_SETFOCUS: if (field()) SetFocus(field()); return 0;
        case WM_COMMAND:
            if (reinterpret_cast<HWND>(l)==closeTranslation && HIWORD(w)==BN_CLICKED)
                callback(Action::Translate);
            if (reinterpret_cast<HWND>(l)==list && HIWORD(w)==LBN_SELCHANGE) {
                if (confirmClear) { confirmClear=false; layout(); }
                else InvalidateRect(hwnd,nullptr,FALSE);
            }
            if (reinterpret_cast<HWND>(l) == active && HIWORD(w) == EN_CHANGE && !muted) {
                updateQuick();
                callback(Action::Changed);
            }
            if (HIWORD(w) == BN_CLICKED && LOWORD(w) >= buttonBase && LOWORD(w) < buttonBase+count) {
                auto action=static_cast<Action>(LOWORD(w)-buttonBase);
                if (action==Action::ClearRecent) {
                    if (current!=Page::History) callback(Action::History);
                    if (!confirmClear) { requestClear();return 0; }
                    confirmClear=false;
                }
                callback(action);
                if ((action==Action::Language || action==Action::Theme || action==Action::Pin)
                        && hwnd && GetForegroundWindow()==hwnd) SetFocus(field());
            }
            return 0;
        }
        return DefWindowProcW(hwnd, m, w, l);
    }
};

View::View() : impl_(std::make_unique<Impl>()) {}
#ifdef LEFTY_UI_TESTS
bool View::checkLayout() {
    auto& p=*impl_;
    if (p.persist || IsWindowVisible(window())) return false;
    auto snapshot=[&](bool fragmented=false) {
        RECT r{};
        GetClientRect(window(),&r);
        BITMAPINFO info{};
        info.bmiHeader={sizeof(BITMAPINFOHEADER),r.right,-r.bottom,1,32,BI_RGB};
        auto dc=CreateCompatibleDC(nullptr);
        void* raw{};
        auto bitmap=CreateDIBSection(dc,&info,DIB_RGB_COLORS,&raw,nullptr,0);
        std::vector<DWORD> frame;
        if (dc && bitmap) {
            auto saved=SelectObject(dc,bitmap);
            auto pixels=static_cast<DWORD*>(raw);
            auto length=static_cast<size_t>(r.right)*r.bottom;
            std::fill_n(pixels,length,0x01234567u);
            int strips=fragmented?7:1;
            for (int i=0;i<strips;++i) {
                auto state=SaveDC(dc);
                IntersectClipRect(dc,i*r.right/strips,0,(i+1)*r.right/strips,r.bottom);
                SendMessageW(window(),WM_PRINT,reinterpret_cast<WPARAM>(dc),
                    PRF_CLIENT|PRF_CHILDREN|PRF_ERASEBKGND);
                RestoreDC(dc,state);
            }
            GdiFlush();
            frame.assign(pixels,pixels+length);
            SelectObject(dc,saved);
        }
        if (bitmap) DeleteObject(bitmap);
        if (dc) DeleteDC(dc);
        return frame;
    };
    auto resize=[&](int width,int height) {
        return SetWindowPos(window(),nullptr,0,0,p.px(width),p.px(height),
            SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE)!=FALSE;
    };
    auto drag=[&](Action from,Action destination,POINT position,bool menuDrag=false) {
        p.dragSource=p.button(from);
        p.dragTarget=destination==Action::Changed?nullptr:p.button(destination);
        p.dragging=true;
        p.fromMenu=menuDrag;
        p.drop(position);
        p.releaseDrag();
    };
    const auto first=p.order;
    if (!onHome(Action::Capture) || onHome(Action::Scroll) || onHome(Action::Record)) return false;
    favorite(Action::Capture,false);
    if (!onHome(Action::Scroll) || onHome(Action::Record)) return false;
    favorite(Action::Scroll,false);
    if (!onHome(Action::Record)) return false;
    favorite(Action::Capture,true);
    favorite(Action::Scroll,true);
    for (auto a:{Action::VoiceSettings,Action::Confirm,Action::Character,Action::Tutorial,
            Action::Updates,Action::Reset,Action::ClearRecent}) {
        if (onHome(a)) return false;
        place(a,true);
        if (!onHome(a)) return false;
        place(a,false);
        if (onHome(a)) return false;
    }
    resetLayout();
    if (p.order.items!=first.items) return false;
    p.muted=true;
    SetWindowTextW(p.desk,L"Draft · 草稿");
    p.muted=false;
    auto checkQuick=[&] {
        auto drain=[&] {
            MSG m{};
            unsigned deliveries=0;
            while (deliveries<4 && PeekMessageW(&m,window(),resizeQuick,resizeQuick,PM_REMOVE)) {
                DispatchMessageW(&m);
                ++deliveries;
            }
            return deliveries;
        };
        prepare(Page::Quick);
        if (editor()!=p.quick || editor(Page::Desk)!=p.desk || editor(Page::History) ||
            GetWindowLongPtrW(window(),GWL_EXSTYLE)&WS_EX_LAYERED || drain()>1) return false;
        auto initial=p.layoutPass;
        // A burst on one line must neither enqueue a resize nor relayout the window.
        for (wchar_t c:std::wstring_view(L"快写 abc")) SendMessageW(editor(),WM_CHAR,c,1);
        if (text()!=L"快写 abc" || drain()!=0 || p.layoutPass!=initial) return false;
        for (wchar_t c:std::wstring_view(L"\r新\r行")) SendMessageW(editor(),WM_CHAR,c,1);
        if (text()!=L"快写 abc\r\n新\r\n行" || drain()!=1 || p.layoutPass!=initial+1 ||
            p.quickHeight!=78) return false;
        text(L"");
        if (drain()!=1 || p.quickHeight!=30) return false;
        // A background edit must stay off the current page and grow on return.
        SetWindowTextW(editor(Page::Desk),L"1\r\n2\r\n3");
        if (!text().empty() || drain()!=0) return false;
        prepare(Page::Desk);
        if (drain()!=1 || p.deskSize.cy!=213) return false;
        text(L"Draft · 草稿");
        return drain()==1 && p.deskSize.cy==183;
    };
    for (int scale:{96,120,144,192}) {
        p.updateDpi(scale);
        auto original=std::move(p.callback);
        p.callback=[](Action) {};
        bool quickOK=checkQuick();
        p.callback=std::move(original);
        if (!quickOK) return false;
        for (Page page:{Page::Desk,Page::Quick,Page::History}) {
            prepare(page);
            RECT r{};
            GetWindowRect(window(),&r);
            const int width=r.right-r.left,height=r.bottom-r.top;
            auto region=CreateRectRgn(0,0,0,0);
            bool rounded=region && GetWindowRgn(window(),region)==COMPLEXREGION &&
                !PtInRegion(region,0,0) && !PtInRegion(region,p.px(8),0) &&
                PtInRegion(region,p.px(18),0) && PtInRegion(region,width/2,height/2);
            if (region) DeleteObject(region);
            if (!rounded || (GetWindowLongPtrW(window(),GWL_EXSTYLE)&WS_EX_LAYERED)) return false;
            auto before=p.layoutPass;
            SendMessageW(window(),WM_ENTERSIZEMOVE,0,0);
            for (int i=1;i<=32;++i) {
                // A move can include the current width and height explicitly.
                WINDOWPOS pos{window(),nullptr,r.left+i,r.top-i,width,height,SWP_NOACTIVATE|SWP_NOZORDER};
                SendMessageW(window(),WM_WINDOWPOSCHANGING,0,reinterpret_cast<LPARAM>(&pos));
                if (pos.flags&SWP_NOCOPYBITS) return false;
                SendMessageW(window(),WM_SIZE,SIZE_RESTORED,MAKELPARAM(width,height));
            }
            SendMessageW(window(),WM_EXITSIZEMOVE,0,0);
            if (p.layoutPass!=before) return false;
            WINDOWPOS larger{window(),nullptr,r.left,r.top,width+1,height,SWP_NOACTIVATE|SWP_NOZORDER};
            SendMessageW(window(),WM_WINDOWPOSCHANGING,0,reinterpret_cast<LPARAM>(&larger));
            if (!(larger.flags&SWP_NOCOPYBITS)) return false;
        }
        prepare(Page::Desk);
        RECT suggested{};
        GetWindowRect(window(),&suggested);
        suggested.right+=p.px(20);
        auto before=p.layoutPass;
        SendMessageW(window(),WM_DPICHANGED,MAKELONG(scale,scale),reinterpret_cast<LPARAM>(&suggested));
        if (p.layoutPass!=before+1) return false;
        for (bool translated:{false,true}) {
            prepare(Page::Desk);
            translation(L"译文",translated,true,false);
            if (!resize(530,196+p.previewHeight())) return false;
            auto base=snapshot();
            if (base.empty()) return false;
            RECT buttonRect{},client{},origin{};
            GetWindowRect(p.button(Action::Translate),&buttonRect);
            MapWindowPoints(nullptr,window(),reinterpret_cast<POINT*>(&buttonRect),2);
            GetClientRect(window(),&client);
            auto colorAt=[&](int x,int y) {
                auto pixel=base.at((buttonRect.top+y)*client.right+buttonRect.left+x);
                return RGB(GetBValue(pixel),GetGValue(pixel),GetRValue(pixel));
            };
            // Retain the selected fill above the glyph, inset from the rounded edge.
            if (colorAt(0,0)!=p.colors.paper ||
                colorAt(p.px(17),p.px(3))!=(translated?p.colors.selected:p.colors.paper)) return false;
            GetWindowRect(window(),&origin);
            SendMessageW(window(),WM_ENTERSIZEMOVE,0,0);
            RECT edge=origin;
            edge.right+=37;
            SendMessageW(window(),WM_SIZING,WMSZ_RIGHT,reinterpret_cast<LPARAM>(&edge));
            if (edge.right!=origin.right+37 || edge.bottom!=origin.bottom || edge.top!=origin.top) return false;
            for (int corner:{WMSZ_TOPLEFT,WMSZ_TOPRIGHT,WMSZ_BOTTOMLEFT,WMSZ_BOTTOMRIGHT}) {
                bool left=corner==WMSZ_TOPLEFT || corner==WMSZ_BOTTOMLEFT;
                bool top=corner==WMSZ_TOPLEFT || corner==WMSZ_TOPRIGHT;
                int x=left?origin.left+p.px(13):origin.right-p.px(13);
                int y=top?origin.top+p.px(13):origin.bottom-p.px(13);
                if (SendMessageW(window(),WM_NCHITTEST,0,MAKELPARAM(x,y))!=HTLEFT+corner-1) return false;
                for (int dx:{40,-2000}) {
                    RECT r=origin;
                    (left?r.left:r.right)+=left?-dx:dx;
                    (top?r.top:r.bottom)+=top?-10:10;
                    SendMessageW(window(),WM_SIZING,corner,reinterpret_cast<LPARAM>(&r));
                    int dw=r.right-r.left-client.right,dh=r.bottom-r.top-client.bottom;
                    if (dw!=dh || (dx>0 && dw!=25) || (dx<0 && dw>=0) ||
                        (left?r.right!=origin.right:r.left!=origin.left) ||
                        (top?r.bottom!=origin.bottom:r.top!=origin.top) ||
                        r.bottom-r.top<p.px(p.minimumHeight(MulDiv(r.right-r.left,96,scale)))) return false;
                }
            }
            SendMessageW(window(),WM_EXITSIZEMOVE,0,0);
            p.manualSize=false;
            p.deskSize={580,183};
            drag(Action::Apps,Action::Menu,{-1,-1});
            if (!onHome(Action::Apps) || base!=snapshot()) return false;
            p.dragSource=p.button(Action::Apps);
            p.dragging=true;
            MSG esc{};
            esc.hwnd=p.active;
            esc.message=WM_KEYDOWN;
            esc.wParam=VK_ESCAPE;
            if (!translate(esc) || p.dragSource || p.dragging || base!=snapshot()) return false;
            drag(Action::FileSearch,Action::Pin,{1,1});
            if (base==snapshot()) return false;
            drag(Action::FileSearch,Action::Pin,{1,1});
            if (base!=snapshot()) return false;
            drag(Action::Apps,Action::Menu,{1,1});
            if (onHome(Action::Apps)) return false;
            drag(Action::Apps,Action::Changed,{p.px(88),p.px(175+p.previewHeight())},true);
            if (!onHome(Action::Apps)) return false;
            drag(Action::Confirm,Action::FileSearch,{p.px(122),p.px(21)},true);
            if (!onHome(Action::Confirm)) return false;
            drag(Action::Confirm,Action::Menu,{1,1});
            resetLayout();
            if (base!=snapshot()) return false;
            if (!resize(590,196+p.previewHeight())) return false;
            auto wide=snapshot();
            if (wide.empty() || wide==base) return false;
            if (wide!=snapshot(true)) return false;
            for (int width:{425,342,532,566,590}) if (!resize(width,196+p.previewHeight())) return false;
            if (wide!=snapshot()) return false;
            if (!resize(530,196+p.previewHeight()) || base!=snapshot()) return false;
        }
    }
    translation(L"",false,false,false);
    for (bool top:{false,true}) {
        for (auto a:Order{}.items) place(a,true,top);
        auto height=p.minimumHeight(328);
        if (!resize(328,height)) return false;
        RECT editorRect{};
        GetWindowRect(p.desk,&editorRect);
        if (editorRect.bottom-editorRect.top<p.px(42)) return false;
        for (auto a:p.order.items) {
            auto h=p.button(a);
            if (onHome(a)!=((GetWindowLongW(h,GWL_STYLE)&WS_VISIBLE)!=0)) return false;
            RECT item{},cross{};
            GetWindowRect(h,&item);
            if (onHome(a) && IntersectRect(&cross,&editorRect,&item)) return false;
        }
    }
    resetLayout();
    return !IsWindowVisible(window());
}
bool testDesign(HWND owner,bool(*render)(HWND,int)) {
    Order order;
    struct Earlier { std::array<Action,14> items; DWORD split; };
    Earlier earlier{};
    earlier.split=3;
    std::copy_n(order.items.begin(),earlier.items.size(),earlier.items.begin());
    std::swap(earlier.items[0],earlier.items[7]);
    if (!order.read(reinterpret_cast<const BYTE*>(&earlier),sizeof(earlier)) || order.split!=3 ||
        order.items[0]!=earlier.items[0] || order.items[14]!=Action::Apps) return false;
    earlier.items[1]=earlier.items[0];
    if (order.read(reinterpret_cast<const BYTE*>(&earlier),sizeof(earlier))) return false;
    std::swap(order.items[1],order.items[14]);
    Order restored;
    if (!restored.read(reinterpret_cast<const BYTE*>(&order),sizeof(order)) || restored.items!=order.items ||
        restored.split!=order.split || restored.items[1]!=Action::Apps) return false;
    AppearancePanel::Template type;
    HFONT font=CreateFontW(-13,0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,
        CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Microsoft YaHei UI");
    AppearancePanel panel{};
    auto h=CreateDialogIndirectParamW(GetModuleHandleW(nullptr),&type.dialog,owner,AppearancePanel::proc,
        reinterpret_cast<LPARAM>(&panel));
    bool ok=h && !IsWindowVisible(h);
    if (ok) {
        if (render) ok=render(h,74);
        for (int cmd : {11,21}) SendMessageW(h,WM_COMMAND,cmd,0);
        ok=ok && panel.theme==1 && panel.english && (!render || render(h,75));
        SendMessageW(h,WM_COMMAND,3,0);
        ok=ok && panel.theme==0 && panel.english;
        for (int scale:{96,120,144,192}) {
            RECT extent{};
            GetWindowRect(h,&extent);
            SendMessageW(h,WM_DPICHANGED,MAKELONG(scale,scale),reinterpret_cast<LPARAM>(&extent));
            GetWindowRect(h,&extent);
            ok=ok && panel.dpi==scale && panel.font && panel.heading;
            for (int lang:{10,11}) for (int choice:{20,21,22}) {
                SendMessageW(h,WM_COMMAND,lang,0);
                SendMessageW(h,WM_COMMAND,choice,0);
                ok=ok && panel.english==(lang==11) && panel.theme==choice-20;
                RECT last{};
                for (int id:{20,21,22,10,11,3,IDCANCEL,IDOK}) {
                    RECT box{};
                    auto child=GetDlgItem(h,id);
                    ok=ok && child && GetWindowRect(child,&box) && !IsRectEmpty(&box) &&
                        box.left>extent.left && box.right<extent.right && box.bottom<extent.bottom &&
                        (GetWindowLongW(child,GWL_STYLE)&WS_TABSTOP);
                    if (id==3) ok=ok && box.top>last.bottom;
                    else if (id!=20) ok=ok && box.left>last.right;
                    last=box;
                }
            }
        }
        panel.contrast=true;
        auto high=panel.palette();
        ok=ok && high.paper==GetSysColor(COLOR_WINDOW) && high.selected==GetSysColor(COLOR_HIGHLIGHT)
            && high.onSelected==GetSysColor(COLOR_HIGHLIGHTTEXT) && high.edge==GetSysColor(COLOR_WINDOWTEXT);
    }
    if (h) DestroyWindow(h);
    CommandMenu menu;
    menu.home=true;
    menu.dpi=96;
    menu.colors=palettes[1];
    menu.normal=font;
    menu.smallText=font;
    HMENU data=CreatePopupMenu();
    AppendMenuW(data,MF_STRING,1,L"Workspace\tCtrl+3");
    AppendMenuW(data,MF_STRING,2,L"Record region\tCtrl+Shift+3");
    AppendMenuW(data,MF_SEPARATOR,0,nullptr);
    AppendMenuW(data,MF_STRING|MF_CHECKED,3,L"Always on top\tCtrl+T");
    AppendMenuW(data,MF_STRING,4,L"Support Lefty");
    ok=ok && menu.build(data,{{1,Action::Desk},{2,Action::Record},{4,Action::Thanks}},{}) &&
        menu.rows.size()==5 && menu.rows[0].keys==L"Ctrl+3" && menu.rows[3].flags&MFS_CHECKED;
    if (ok && SetWindowSubclass(owner,CommandMenu::dispatch,1,reinterpret_cast<DWORD_PTR>(&menu))) {
        ok=SendMessageW(owner,WM_MENUDRAG,1,reinterpret_cast<LPARAM>(menu.menu))==MND_ENDMENU &&
            menu.dragged==Action::Record;
        RemoveWindowSubclass(owner,CommandMenu::dispatch,1);
    } else ok=false;
    DestroyMenu(data);
    for (int dpi:{96,120,144,192}) for (bool english:{false,true}) {
        CommandMenu tray;
        tray.dpi=dpi;
        HMENU sample=CreatePopupMenu();
        for (UINT i=1;i<=14;++i) {
            if (i==7 || i==14) AppendMenuW(sample,MF_SEPARATOR,0,nullptr);
            AppendMenuW(sample,MF_STRING,i,i==14 ? (english?L"Quit and clear drafts":L"退出并清除记录") :
                (english?L"Good Riddance\tCtrl+Shift+G":L"一键搞定\tCtrl+Shift+Q"));
        }
        MEASUREITEMSTRUCT line{ODT_MENU};
        line.itemData=1;
        auto measure=[&](MEASUREITEMSTRUCT& info) {
            return CommandMenu::dispatch(owner,WM_MEASUREITEM,0,reinterpret_cast<LPARAM>(&info),
                1,reinterpret_cast<DWORD_PTR>(&tray))==TRUE;
        };
        bool built=tray.build(sample,{},{0,0,tray.px(1024),tray.px(600)});
        ok=ok && built && GetMenuItemCount(tray.menu)==16 && measure(line) &&
            line.itemWidth<=static_cast<UINT>(tray.px(english?245:200)) &&
            line.itemHeight==static_cast<UINT>(tray.px(26));
        if (built && dpi==96) std::printf("tray en=%d width=%d rows=%d\n",english,tray.width,GetMenuItemCount(tray.menu));
        line.itemData=7;
        ok=ok && measure(line) && line.itemHeight==static_cast<UINT>(tray.px(5));
        CommandMenu shortScreen;
        shortScreen.dpi=dpi;
        AppendMenuW(sample,MF_STRING,15,L"Voice Settings\tCtrl+Alt+Shift+Space");
        ok=ok && shortScreen.build(sample,{},{0,0,tray.px(1024),tray.px(320)}) &&
            GetMenuItemCount(shortScreen.menu)==16 && shortScreen.rows.back().keyWidth>tray.px(82);
        DestroyMenu(sample);
    }
    DeleteObject(font);
    return ok;
}
#endif
View::~View() = default;
bool View::create(std::function<void(Action)> callback) {
    if (impl_->hwnd || !callback) return false;
    impl_->callback = std::move(callback);
    if (!impl_->create()) return false;
    prepare(Page::Desk);
    return true;
}
void View::prepare(Page page) { impl_->prepare(page); }
void View::show(Page page) {
    prepare(page);
    reveal();
}
void View::reveal() {
    ShowWindow(window(), SW_SHOWNORMAL);
    SetForegroundWindow(window());
    SetFocus(impl_->field());
    UpdateWindow(window());
    if (page() == Page::Desk && !impl_->launched) SetTimer(window(), Impl::jumpTimer, 30, nullptr);
}
void View::hide() {
    impl_->bindSearch(false);
    impl_->releaseDrag();
    impl_->interruptLaunch();
    KillTimer(window(), Impl::jumpTimer);
    impl_->jump.stop();
    ShowWindow(window(), SW_HIDE);
    impl_->canvas.release();
}
HWND View::window() const { return impl_->hwnd; }
HWND View::editor() const { return impl_->active; }
bool View::composing() const { return impl_->composing; }
HWND View::editor(Page target) const {
    return target==Page::Desk ? impl_->desk : target==Page::Quick ? impl_->quick : nullptr;
}
Page View::page() const { return impl_->current; }
std::wstring View::text() const {
    int size = GetWindowTextLengthW(editor());
    std::wstring result(size+1, L'\0');
    result.resize(GetWindowTextW(editor(), result.data(), size+1));
    return result;
}
void View::text(const std::wstring& value) {
    if (text() == value) return;
    impl_->muted = true;
    SetWindowTextW(editor(), value.c_str());
    SendMessageW(editor(), EM_SETSEL, value.size(), value.size());
    impl_->updateQuick();
    impl_->muted = false;
}
void View::history(const std::vector<std::wstring>& entries) {
    HWND list = impl_->list;
    impl_->confirmClear=false;
    impl_->historyWheel=0;
    SendMessageW(list, LB_RESETCONTENT, 0, 0);
    for (auto& item : entries) {
        auto value = preview(item);
        if (SendMessageW(list, LB_ADDSTRING, 0, reinterpret_cast<LPARAM>(value.c_str())) < 0) break;
    }
    SendMessageW(list, LB_SETCURSEL, 0, 0);
    if (page() == Page::History) prepare(Page::History);
}
size_t View::selection() const { return static_cast<size_t>(SendMessageW(impl_->list, LB_GETCURSEL, 0, 0)); }
void View::status(const std::wstring& value) {
    if (value==impl_->message) return;
    bool resize = impl_->message.empty() != value.empty();
    impl_->message = value;
    if (resize && page()!=Page::History) prepare(page());
    InvalidateRect(window(), nullptr, FALSE);
}
void View::appearance(bool english, int theme) {
    if (english==impl_->english && theme==impl_->theme) return;
    if (english != impl_->english) impl_->defaultEnglish = english;
    impl_->english = english;
    impl_->theme = std::clamp(theme, 0, 2);
    if (window()) impl_->updateTheme();
}
void View::searchShortcut(UINT modifiers,UINT key) {
    impl_->searchMods=modifiers;
    impl_->searchKey=key;
    impl_->bindSearch(GetForegroundWindow()==window() && IsWindowVisible(window()));
}
void View::pinned(bool value) {
    if (value==impl_->pin) return;
    impl_->pin = value;
    if (window()) {
        impl_->updateTheme();
        SetWindowPos(window(), value || page() != Page::Desk ? HWND_TOPMOST : HWND_NOTOPMOST,
            0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }
}
void View::captureShortcuts(const std::wstring& snap,const std::wstring& record,const std::wstring& scroll) {
    if (snap==impl_->snapKey && record==impl_->recordKey && scroll==impl_->scrollKey) return;
    impl_->snapKey=snap;
    impl_->recordKey=record;
    impl_->scrollKey=scroll;
    impl_->updateGuidance();
    if (window()) impl_->layout();
}
void View::customization(bool persist) {
    impl_->persist=persist;
    BYTE stored[sizeof(Order)]{};
    DWORD size=sizeof(stored);
    if (persist && RegGetValueW(HKEY_CURRENT_USER,optionsPath,L"HomeLayout",RRF_RT_REG_BINARY,nullptr,
        stored,&size)==ERROR_SUCCESS) impl_->order.read(stored,size);
    if (window() && persist) impl_->reflow();
}
void View::resetLayout() {
    impl_->order={};
    impl_->saveOrder();
    if (window()) impl_->reflow();
}
void View::resetAppearance() {
    if (window()) impl_->refreshStyle();
    impl_->deskSize={580,183};
    impl_->manualSize=false;
    if (window()) prepare(page());
}
void View::requestClear() { impl_->requestClear(); }
bool View::onHome(Action a) const { return impl_->onHome(a); }
void View::place(Action a,bool home,bool top) {
    if (impl_->order.move(a,home,top)) {
        impl_->saveOrder();
        if (window()) impl_->reflow();
    }
}
void View::caption(Action action,const std::wstring& value) {
    auto& name=impl_->names.at(static_cast<size_t>(action));
    if (name==value) return;
    name=value;
    impl_->bindingsChanged();
}
void View::translation(const std::wstring& text,bool active,bool toChinese,bool busy) {
    auto& p=*impl_;
    bool resize=active!=p.translateOpen;
    if (!resize && !active) return;
    if (!resize && busy && p.translating && p.toChinese==toChinese && text.size()<64) {
        wchar_t previous[64]{};
        if (GetWindowTextLengthW(p.translated)==static_cast<int>(text.size()) &&
            GetWindowTextW(p.translated,previous,64)==static_cast<int>(text.size()) && text==previous) return;
    }
    p.translateOpen=active;
    p.toChinese=toChinese;
    p.translating=busy;
    if (!p.hwnd) return;
    bool restore=GetFocus()==p.translated || GetFocus()==p.closeTranslation;
    SetWindowTextW(p.translated,active?text.c_str():L"");
    if (resize && page()!=Page::History) p.prepare(page());
    else if (p.previewHeight()) EnableWindow(p.button(Action::CopyTranslation),!busy && !text.empty());
    if (resize) InvalidateRect(p.button(Action::Translate),nullptr,FALSE);
    InvalidateRect(p.button(Action::ReverseTranslation),nullptr,FALSE);
    InvalidateRect(p.button(Action::CopyTranslation),nullptr,FALSE);
    if (!active && restore && GetForegroundWindow()==p.hwnd) SetFocus(p.active);
}
void View::hint(Action a, const std::wstring& value) {
    auto& assigned=impl_->bindings.at(static_cast<size_t>(a));
    if (assigned && *assigned==value) return;
    assigned=value;
    tutorialHint(a,value);
    impl_->bindingsChanged();
}
void View::favorite(Action a,bool visible) {
    auto& assigned=impl_->showButton.at(static_cast<size_t>(a));
    if (assigned && *assigned==visible) return;
    assigned=visible;
    impl_->bindingsChanged();
}
bool View::appearanceDialog(bool& english,int& theme) {
    AppearancePanel panel{english,std::clamp(theme,0,2)};
    AppearancePanel::Template type;
    if (DialogBoxIndirectParamW(GetModuleHandleW(nullptr),&type.dialog,window(),AppearancePanel::proc,
        reinterpret_cast<LPARAM>(&panel))!=IDOK) return false;
    english=panel.english;
    theme=panel.theme;
    impl_->refreshStyle();
    return true;
}
void View::menuIcons(std::initializer_list<std::pair<UINT,Action>> mapping) {
    impl_->menuIcons=mapping;
}
UINT View::menu(HMENU commands, HWND router, POINT anchor,bool homeMenu) {
    CommandMenu popup;
    popup.home=homeMenu;
    popup.colors=impl_->colors;
    popup.dpi=impl_->dpi;
    auto monitor=MonitorFromPoint(anchor,MONITOR_DEFAULTTONEAREST);
    MONITORINFO mon{sizeof(mon)};
    if (homeMenu) {
        popup.normal=impl_->smallFont;
        popup.smallText=impl_->keyFont;
    } else {
        UINT x{},y{};
        if (SUCCEEDED(GetDpiForMonitor(monitor,MDT_EFFECTIVE_DPI,&x,&y))) popup.dpi=static_cast<int>(x);
    }
    if (GetMonitorInfoW(monitor,&mon) && popup.build(commands,impl_->menuIcons,mon.rcWork)
            && SetWindowSubclass(router,CommandMenu::dispatch,1,reinterpret_cast<DWORD_PTR>(&popup))) {
        auto result=TrackPopupMenu(popup.menu,TPM_RETURNCMD|TPM_RIGHTBUTTON,anchor.x,anchor.y,0,router,nullptr);
        RemoveWindowSubclass(router,CommandMenu::dispatch,1);
        if (homeMenu && popup.dragged!=Action::Changed) {
            auto h=impl_->button(popup.dragged);
            if (h && impl_->tile(h)!=impl_->order.items.end() && (GetKeyState(VK_LBUTTON)<0)) {
                SetForegroundWindow(window());
                impl_->dragging=impl_->fromMenu=true;
                impl_->dragSource=h;
                SetCapture(window());
                if (GetCapture()!=window()) impl_->releaseDrag();
            }
            return 0;
        }
        return result;
    }
    return TrackPopupMenu(commands,TPM_RETURNCMD|TPM_RIGHTBUTTON,anchor.x,anchor.y,0,router,nullptr);
}
void View::favorites(unsigned mask) {
    impl_->favorites = mask & 15;
    if (window()) impl_->layout();
}
void View::shortcuts(const std::wstring& quickKey, const std::wstring& recentKey) {
    if (quickKey==impl_->quickKey && recentKey==impl_->recentKey) return;
    impl_->quickKey = quickKey;
    impl_->recentKey = recentKey;
    impl_->updateGuidance();
    if (window()) InvalidateRect(window(), nullptr, FALSE);
}
bool View::translate(MSG& msg) {
    if (msg.message==WM_KEYDOWN || msg.message==WM_LBUTTONDOWN || msg.message==WM_NCLBUTTONDOWN) {
        impl_->launched=true;
        impl_->interruptLaunch();
    }
    if (msg.message != WM_KEYDOWN || (!IsChild(window(), msg.hwnd) && msg.hwnd != window())) return false;
    if (msg.wParam==VK_ESCAPE && impl_->dragSource) {
        SendMessageW(impl_->dragSource,WM_CANCELMODE,0,0);
        impl_->releaseDrag();
        return true;
    }
    if (msg.wParam==VK_ESCAPE && impl_->confirmClear) {
        impl_->confirmClear=false;
        impl_->layout();
        if (GetForegroundWindow()==window()) SetFocus(impl_->field());
        return true;
    }
    if (impl_->composing) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
        return true;
    }
    bool ctrl = GetKeyState(VK_CONTROL) < 0;
    if (!ctrl && msg.wParam == VK_TAB) {
        auto h = impl_->next(msg.hwnd, GetKeyState(VK_SHIFT) < 0);
        if (h) SetFocus(h);
        return true;
    }
    if ((msg.hwnd == editor() || msg.hwnd==impl_->translated) && ctrl && msg.wParam == 'A' && GetKeyState(VK_SHIFT) >= 0) {
        SendMessageW(msg.hwnd, EM_SETSEL, 0, -1);
        return true;
    }
    if (!ctrl && msg.wParam == VK_RETURN && msg.hwnd != editor()) {
        if (!(msg.lParam & (1LL<<30))) {
            if (msg.hwnd == impl_->list) {
                if (impl_->enabled(Action::Restore) && selection() != size_t(-1)) impl_->callback(Action::Restore);
            } else SendMessageW(msg.hwnd, BM_CLICK, 0, 0);
        }
        return true;
    }
    return false;
}
}
