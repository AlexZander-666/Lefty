#include "settings.h"
#include "../ui/icons.h"
#include "panel.h"
#include <uxtheme.h>
#pragma comment(lib,"uxtheme")
#include <new>
#include <windowsx.h>
#include <bit>
#include <vector>
#include <string_view>
#include <cstdio>

namespace lefty {
namespace {
constexpr int keyTab=1110,pinTab=1111,searchBox=1100,actions=1101,status=1102,eraseSearch=1103;
constexpr int clearAll=1201,reduce=1202,reset=1300;
constexpr int starredDivider=100,othersDivider=101;
constexpr int hold=21,autoScroll=22;
constexpr int rowCount=static_cast<int>(commands.size());
bool real(int index) {return index>=0 && index<rowCount;}
bool has(const std::wstring& s,const std::wstring& part) {
    return part.empty() || FindNLSStringEx(LOCALE_NAME_INVARIANT,FIND_FROMSTART|NORM_IGNORECASE,
        s.c_str(),-1,part.c_str(),-1,nullptr,nullptr,nullptr,0)>=0;
}
void fill(HDC dc,RECT r,COLORREF color) {
    SetDCBrushColor(dc,color);FillRect(dc,&r,GetStockBrush(DC_BRUSH));
}
// Match ShortcutEditor.xaml's two pages and the original PixelIcons grids.
ui::icons::Glyph symbol(Command id) {
    switch (id) {
    case Quick: return ui::icons::icon(ui::Action::Quick);
    case Recent: return ui::icons::icon(ui::Action::History);
    case Desk: return ui::icons::icon(ui::Action::Desk);
    case Snap: return ui::icons::icon(ui::Action::Capture);
    case Record: return ui::icons::icon(ui::Action::Record);
    case Scroll: return ui::icons::icon(ui::Action::Scroll);
    case Save: return ui::icons::icon(ui::Action::Save);
    case Voice: return ui::icons::icon(ui::Action::Voice);
    case VoiceSettings: return ui::icons::icon(ui::Action::VoiceSettings);
    case Translate: return ui::icons::icon(ui::Action::Translate);
    case StartTyping: return ui::icons::icon(ui::Action::StartTyping);
    case Confirm: return ui::icons::icon(ui::Action::Confirm);
    case Theme: return ui::icons::icon(ui::Action::Theme);
    case Pin: return ui::icons::icon(ui::Action::Pin);
    case Search: return ui::icons::icon(ui::Action::Search);
    case More: return ui::icons::icon(ui::Action::Menu);
    case Tutorial: return ui::icons::icon(ui::Action::Tutorial);
    case Updates: return ui::icons::icon(ui::Action::Updates);
    case Reset: return ui::icons::icon(ui::Action::Reset);
    case Note: return ui::icons::icon(ui::Action::Restore);
    case Clear: return ui::icons::icon(ui::Action::ClearRecent);
    case Favorites: return ui::icons::icon(ui::Action::Favorites);
    case Hotkeys: return ui::icons::icon(ui::Action::Hotkeys);
    case Apps: return ui::icons::icon(ui::Action::Apps);
    case Find: return ui::icons::icon(ui::Action::FileSearch);
    case Character: return ui::icons::icon(ui::Action::Character);
    case Trick: return ui::icons::icon(ui::Action::Character);
    case ImageTools: return {0x000,0x0f8,0x104,0x7ff,0x401,0x471,0x489,0x489,0x471,0x401,0x7ff};
    case PinCapture: return {0x1fc,0x1fc,0x088,0x088,0x088,0x38e,0x202,0x3fe,0x020,0x020,0x020};
    case CopyCapture: return {0x7f8,0x408,0x408,0x4ff,0x481,0x481,0x481,0x781,0x081,0x081,0x0ff};
    case CopyFull: return {0x3fe,0x202,0x2fa,0x222,0x222,0x222,0x202,0x2fa,0x202,0x3fe,0x000};
    default: return {};
    }
}

void drawSymbol(HDC dc,Command id,int x,int y,int n,COLORREF color) {
    auto cells=symbol(id);
    auto p=[n](int i){return MulDiv(i,n,11);};
    for (int j=0;j<11;++j) for (int i=0;i<11;++i)
        if (cells[j]&(1u<<(10-i))) fill(dc,{x+p(i),y+p(j),x+p(i+1),y+p(j+1)},color);
}

void text(HDC dc,RECT bounds,const wchar_t* value,COLORREF color,HFONT face,UINT side=DT_LEFT) {
    auto old=SelectObject(dc,face);
    SetTextColor(dc,color);
    SetBkMode(dc,TRANSPARENT);
    DrawTextW(dc,value,-1,&bounds,side|DT_SINGLELINE|DT_VCENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
    SelectObject(dc,old);
}

enum class Hit { Body, Star, Up, Down, Bind, ClearKey };

struct Preferences {
    Settings draft;
    bool pins{},initiallyRemoved{},contrast{};
    DWORD original{},selection{};
    HWND win{},list{};
    int dpi=96,recording=-1,pressed=-1,marker=-1,hover=-1,downX{},downY{};
    bool held{},dragging{},after{},building{},warning{},positioned{},composing{};
    Hit pressedHit{};
    ULONGLONG began{},scrolled{};
    HBRUSH paperBrush{},fieldBrush{};
    HFONT body{},minor{},heavy{};
    COLORREF paper{},layer{},ink{},muted{},line{},danger{};
    std::vector<int> rows;
    std::wstring query;

    Preferences(const Settings& data,bool favorites):draft(data),pins(favorites),
        initiallyRemoved(data.removed!=0),original(data.favorites) {}
    ~Preferences() {
        DeleteObject(paperBrush);DeleteObject(fieldBrush);
        DeleteObject(body);DeleteObject(minor);DeleteObject(heavy);
    }
    int px(int n) const {return MulDiv(n,dpi,96);}
    const wchar_t* tr(const wchar_t* zh,const wchar_t* en) const {return draft.english?en:zh;}
    const wchar_t* caption(int i) const {return title(commands[i].id,draft.english!=0);}
    const wchar_t* context(Scope scope) const {
        switch (scope) {
        case Scope::Global:return tr(L"全局",L"Global");
        case Scope::Editor:return tr(L"快写与工作台",L"Quick note and workspace");
        case Scope::Workspace:return tr(L"工作台",L"Workspace");
        case Scope::History:return tr(L"最近记录中",L"Recent notes");
        case Scope::Image:return tr(L"截图结果中",L"Capture results");
        case Scope::Target:return tr(L"仅在等待确认时",L"Only while awaiting confirmation");
        }
        return L"";
    }
    const wchar_t* detail(int i) const {return tr(commands[i].detail,commands[i].englishDetail);}
    std::wstring hint(int i) const {
        auto str=std::wstring(detail(i))+L" · "+context(commands[i].scope);
        if (initiallyRemoved && !(bit(commands[i].id)&essential)) {
            bool was=(original&(1ul<<i))!=0,now=draft.starred(commands[i].id);
            if (!was) str+=now?tr(L" · 待恢复",L" · Will restore"):tr(L" · 已移除",L" · Removed");
            else if (!now) str+=tr(L" · 待移除",L" · Will remove");
        }
        return str;
    }
    int entry(int row) const {return row>=0 && row<static_cast<int>(rows.size())?rows[row]:-1;}
    int active() const {return entry(ListBox_GetCurSel(list));}
    // The full reference build seeds its favorites in this order.
    Order pinOrder() const {
        if (draft.favoriteOrder!=originalOrder) return draft.favoriteOrder;
        Order order{};
        size_t n{};
        for (auto id:{Voice,Snap,Translate}) order[n++]=static_cast<BYTE>(slot(id));
        for (auto i:originalOrder) if (!(initialPins&(1ul<<i))) order[n++]=i;
        return order;
    }
    void style() {
        bool dark=draft.theme==1;
        paper=panelPaper(draft.theme);
        layer=panelLayer(draft.theme);
        ink=dark?RGB(246,246,246):RGB(32,32,32);
        muted=dark?RGB(195,195,195):RGB(97,97,97);
        line=panelEdge(draft.theme);
        danger=dark?RGB(255,150,132):RGB(178,39,25);
        HIGHCONTRASTW high{sizeof(high)};
        contrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(high),&high,0) && (high.dwFlags&HCF_HIGHCONTRASTON);
        if (contrast) {
            paper=GetSysColor(COLOR_WINDOW);layer=GetSysColor(COLOR_BTNFACE);ink=GetSysColor(COLOR_WINDOWTEXT);
            line=muted=danger=ink;
        }
        surface::panel(win,dark,contrast);
        SetWindowTheme(list,contrast?nullptr:dark?L"DarkMode_Explorer":L"Explorer",nullptr);
        DeleteObject(paperBrush);DeleteObject(fieldBrush);
        paperBrush=CreateSolidBrush(paper);fieldBrush=CreateSolidBrush(layer);
        auto font=[&](int size,int weight){return CreateFontW(-px(size),0,0,0,weight,0,0,0,DEFAULT_CHARSET,0,0,
            CLEARTYPE_QUALITY,0,draft.english?L"Segoe UI":L"Microsoft YaHei UI");};
        auto newBody=font(14,FW_NORMAL),newSmall=font(12,FW_NORMAL),newHeavy=font(15,FW_SEMIBOLD);
        for (auto h=GetWindow(win,GW_CHILD);h;h=GetWindow(h,GW_HWNDNEXT))
            SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(newBody),FALSE);
        DeleteObject(body);DeleteObject(minor);DeleteObject(heavy);
        body=newBody;minor=newSmall;heavy=newHeavy;
    }
    void position(const RECT* suggested=nullptr) {
        MONITORINFO info{sizeof(info)};
        GetMonitorInfoW(suggested?MonitorFromRect(suggested,MONITOR_DEFAULTTONEAREST):
            MonitorFromWindow(win,MONITOR_DEFAULTTONEAREST),&info);
        RECT area=info.rcWork;
        int w=std::min<int>(px(540),area.right-area.left),h=std::min<int>(px(620),area.bottom-area.top);
        RECT prior{};
        GetWindowRect(win,&prior);
        int left=suggested?suggested->left:positioned?prior.left:(area.left+area.right-w)/2;
        int top=suggested?suggested->top:positioned?prior.top:(area.top+area.bottom-h)/2;
        positioned=true;
        SetWindowPos(win,nullptr,std::clamp<int>(left,area.left,area.right-w),std::clamp<int>(top,area.top,area.bottom-h),
            w,h,SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOCOPYBITS|SWP_FRAMECHANGED);
        int u=px(20),tab=px(draft.english?97:88),y=h-px(54);
        auto place=[&](int id,int x,int y0,int width,int height) {
            SetWindowPos(GetDlgItem(win,id),nullptr,x,y0,std::max(width,1),std::max(height,1),
                SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOREDRAW|SWP_NOCOPYBITS|SWP_FRAMECHANGED);
        };
        place(keyTab,u,px(15),tab,px(34));place(pinTab,u+tab+px(4),px(15),tab,px(34));
        place(reset,w-u-px(138),px(15),px(138),px(34));
        place(searchBox,u+px(8),px(65),w-2*u-px(45),px(24));
        place(eraseSearch,w-u-px(33),px(62),px(27),px(26));
        int narrow=pins && w<px(draft.english?465:395)?px(41):0;
        place(actions,px(14),px(100),w-px(28),y-px(129)-narrow);
        place(status,u,y-px(24)-narrow,w-2*u,px(21));
        place(clearAll,u,y-narrow,px(draft.english?118:86),px(34));
        place(reduce,u+px(draft.english?123:91),y-narrow,px(draft.english?158:111),px(34));
        place(IDCANCEL,w-u-px(154),y,px(72),px(34));place(IDOK,w-u-px(77),y,px(77),px(34));
        surface::corners(win,w,h,px(14));
        RedrawWindow(win,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    bool matches(int i) const {
        if (query.empty()) return true;
        const auto& b=commands[i];
        auto otherScope=[&]() {
            switch (b.scope) {
            case Scope::Global:return L"全局 Global";
            case Scope::Editor:return L"工作台与快写 Workspace Quick note";
            case Scope::Workspace:return L"工作台 Workspace";
            case Scope::History:return L"最近记录中 Recent notes";
            case Scope::Target:return L"等待确认时 Confirm typing";
            case Scope::Image:return L"截图结果中 Capture results";
            }
            return L"";
        };
        return has(std::wstring(b.zh)+L" "+b.en+L" "+b.detail+L" "+b.englishDetail+L" "+b.aliases+L" "+
            context(b.scope)+L" "+otherScope()+L" "+keyName(draft.keys[i]),query);
    }
    int conflict(int i) const {
        if (!real(i) || !draft.keys[i] || !draft.enabled(commands[i].id)) return -1;
        for (int j=0;j<rowCount;++j) if (j!=i && draft.keys[j]==draft.keys[i] && draft.enabled(commands[j].id)
            && Settings::overlaps(commands[i].scope,commands[j].scope)) return j;
        return -1;
    }
    void feedback(std::wstring msg={}) {
        if (msg.empty() && recording>=0) msg=tr(L"请按新组合键，Esc 取消",L"Press a shortcut. Esc cancels.");
        if (msg.empty()) for (int i=0;i<rowCount;++i) {
            int j=conflict(i);
            if (j>=0) {msg=keyName(draft.keys[i])+tr(L" 重复  ·  ",L" conflicts  ·  ")+caption(i)+L" / "+caption(j);break;}
        }
        if (msg.empty() && rows.empty()) msg=tr(L"没有找到匹配的功能。",L"No matching actions.");
        warning=!msg.empty() && recording<0 && !rows.empty();
        if (msg.empty() && selection) msg=tr(L"拖动选中项调整顺序，Esc 退出多选",L"Drag to reorder. Esc ends selection.");
        if (msg.empty() && real(hover)) msg=hint(hover);
        SetDlgItemTextW(win,status,msg.c_str());
        auto count=std::popcount(selection);
        auto label=count?std::wstring(tr(L"完成",L"Done"))+L" ("+std::to_wstring(count)+L")":
            std::wstring(tr(L"恢复默认",L"Reset to defaults"));
        SetDlgItemTextW(win,reset,label.c_str());
        EnableWindow(GetDlgItem(win,IDOK),draft.validState() && recording<0);
        EnableWindow(GetDlgItem(win,clearAll),draft.favorites!=0);
        EnableWindow(GetDlgItem(win,reduce),draft.validState() && recording<0);
        ShowWindow(GetDlgItem(win,eraseSearch),query.empty()?SW_HIDE:SW_SHOWNOACTIVATE);
        InvalidateRect(win,nullptr,FALSE);InvalidateRect(list,nullptr,FALSE);
    }
    void refresh(int focus=-1,bool resetScroll=false) {
        int top=std::max(0,ListBox_GetTopIndex(list));
        if (focus<0) focus=active();
        wchar_t input[161]{};
        GetDlgItemTextW(win,searchBox,input,161);
        query=input;
        auto start=query.find_first_not_of(L" \t");
        if (start==query.npos) query.clear();
        else query=query.substr(start,query.find_last_not_of(L" \t")-start+1);
        hover=-1;
        rows.clear();
        auto add=[&](BYTE index){if (matches(index)) rows.push_back(index);};
        if (pins) {
            rows.push_back(starredDivider);
            auto order=pinOrder();
            for (auto i:order) if (draft.favorites&(1ul<<i)) add(i);
            rows.push_back(othersDivider);
            for (auto i:order) if (!(draft.favorites&(1ul<<i))) add(i);
            if (rows.size()==2) rows.clear();
        } else for (auto i:draft.shortcutOrder) add(i);
        SendMessageW(list,WM_SETREDRAW,FALSE,0);
        ListBox_ResetContent(list);
        int target=-1;
        for (int i:rows) {
            const wchar_t* name=real(i)?caption(i):i==starredDivider?tr(L"常用",L"Favorites"):tr(L"不常用",L"Other features");
            int row=ListBox_AddString(list,name);
            if (row<0) throw std::bad_alloc{};
            ListBox_SetItemData(list,row,i);
            SendMessageW(list,LB_SETITEMHEIGHT,row,px(real(i)?(pins?42:46):30));
            if (real(i) && (target<0 || i==focus)) target=row;
        }
        ListBox_SetCurSel(list,target);
        ListBox_SetTopIndex(list,resetScroll?0:std::min<int>(top,std::max(0,int(rows.size())-1)));
        SendMessageW(list,WM_SETREDRAW,TRUE,0);
        feedback();
    }
    void changePage(bool favorites) {
        pins=favorites;selection=0;recording=-1;
        SetWindowTextW(win,title(pins?Favorites:Hotkeys,draft.english!=0));
        SetDlgItemTextW(win,keyTab,title(Hotkeys,draft.english!=0));
        SetDlgItemTextW(win,pinTab,title(Favorites,draft.english!=0));
        SetDlgItemTextW(win,reduce,draft.removed?tr(L"恢复全部功能",L"Restore all features"):tr(L"移除不常用",L"Remove unused"));
        SetDlgItemTextW(win,clearAll,tr(L"清空常用",L"Clear favorites"));
        SetDlgItemTextW(win,IDOK,tr(L"应用",L"Apply"));
        SetDlgItemTextW(win,IDCANCEL,tr(L"取消",L"Cancel"));
        building=true;
        SetDlgItemTextW(win,searchBox,L"");
        building=false;
        for (int id:{clearAll,reduce}) ShowWindow(GetDlgItem(win,id),pins?SW_SHOWNOACTIVATE:SW_HIDE);
        position();refresh(-1,true);
    }
    void paint(HDC dc) const {
        RECT r{};
        GetClientRect(win,&r);
        fill(dc,r,paper);
        surface::outline(dc,r,px(14),contrast?ink:surface::mix(line,paper,22));
        RECT box{px(20),px(58),r.right-px(20),px(92)};
        surface::roundBox(dc,box,px(10),layer);
        surface::outline(dc,box,px(10),GetFocus()==GetDlgItem(win,searchBox)?muted:line);
    }
    void drawButton(const DRAWITEMSTRUCT& d) const {
        const int id=static_cast<int>(d.CtlID);
        const bool tabs=id==pinTab || id==keyTab;
        const bool active=id==IDOK || (tabs && (id==pinTab)==pins);
        const bool down=(d.itemState&ODS_SELECTED)!=0;
        COLORREF bg=active?ink:(id==reduce || id==eraseSearch?layer:paper);
        COLORREF fg=active?paper:(tabs || id==reset || id==eraseSearch?muted:ink);
        if (d.itemState&ODS_DISABLED) {bg=paper;fg=line;}
        else if (down) bg=active?muted:layer;
        fill(d.hDC,d.rcItem,id==eraseSearch?layer:paper);
        surface::roundBox(d.hDC,d.rcItem,px(9),bg);
        if (contrast && !active) surface::outline(d.hDC,d.rcItem,px(9),ink);
        else if (!contrast && id==reduce) surface::outline(d.hDC,d.rcItem,px(9),surface::mix(layer,line,50));
        wchar_t value[90]{};
        GetWindowTextW(d.hwndItem,value,90);
        text(d.hDC,d.rcItem,value,fg,tabs?heavy:body,DT_CENTER);
        if (d.itemState&ODS_FOCUS) {
            RECT focus=d.rcItem;
            InflateRect(&focus,-2,-2);
            surface::outline(d.hDC,focus,px(7),active?paper:muted);
        }
    }
    int rowFor(int index) const {
        auto it=std::find(rows.begin(),rows.end(),index);
        return it==rows.end()?-1:static_cast<int>(it-rows.begin());
    }
    int neighbor(int index,int direction) const {
        auto row=rowFor(index);
        if (row<0) return -1;
        auto other=entry(row+direction);
        return real(other) && (!pins || draft.starred(commands[index].id)==draft.starred(commands[other].id))?other:-1;
    }
    RECT bounds(int row) const {
        RECT r{};
        if (row>=0) SendMessageW(list,LB_GETITEMRECT,row,reinterpret_cast<LPARAM>(&r));
        return r;
    }
    struct Areas {
        RECT star{},up{},down{},bind{},clear{};
    };
    Areas areas(RECT r,int index) const {
        int left=r.left+px(selection?34:8),right=r.right-px(6);
        auto box=[&](int x,int width) {
            int cy=(r.top+r.bottom)/2;
            return RECT{x,cy-px(16),x+width,cy+px(16)};
        };
        int x=right-(draft.keys[index]?px(31):0);
        int field=std::min<int>(px(keyName(draft.keys[index]).size()>12?154:122),(right-left)/2);
        return {box(left,px(32)),box(right-px(60),px(29)),box(right-px(30),px(29)),
            box(x-field,field),box(right-px(30),px(30))};
    }
    Hit hit(int row,POINT point) const {
        auto index=entry(row);
        if (!real(index) || selection) return Hit::Body;
        auto boxes=areas(bounds(row),index);
        if (pins) {
            if (PtInRect(&boxes.star,point)) return Hit::Star;
            if (draft.starred(commands[index].id)) {
                if (PtInRect(&boxes.up,point)) return Hit::Up;
                if (PtInRect(&boxes.down,point)) return Hit::Down;
            }
        } else {
            if (draft.keys[index] && PtInRect(&boxes.clear,point)) return Hit::ClearKey;
            if (PtInRect(&boxes.bind,point)) return Hit::Bind;
        }
        return Hit::Body;
    }
    void drawRow(const DRAWITEMSTRUCT& d) const {
        const int row=static_cast<int>(d.itemID);
        int i=entry(row);
        auto r=d.rcItem;
        auto dc=d.hDC;
        const bool chosen=real(i) && (selection&(1ul<<i));
        const bool over=real(i) && i==hover && !dragging;
        fill(dc,r,paper);
        if (chosen || over) {
            RECT rowBox=r;
            InflateRect(&rowBox,0,-px(1));
            surface::roundBox(dc,rowBox,px(9),layer);
            if (contrast) surface::outline(dc,rowBox,px(9),ink);
        }
        if (i==starredDivider || i==othersDivider) {
            if (i==othersDivider) fill(dc,{r.left+px(6),r.top,r.right-px(6),r.top+1},line);
            int n=0;
            for (int a:rows) if (real(a) && draft.starred(commands[a].id)==(i==starredDivider)) ++n;
            const auto name=i==starredDivider?tr(L"常用",L"Favorites"):tr(L"不常用",L"Other features");
            auto label=std::wstring(name)+L"  ·  "+std::to_wstring(n);
            text(dc,{r.left+px(9),r.top,r.right,r.bottom},label.c_str(),muted,minor);
        } else if (real(i)) {
            auto cmd=commands[i].id;
            auto parts=areas(r,i);
            bool starred=draft.starred(cmd);
            int center=(r.top+r.bottom)/2;
            int x=r.left+px(12);
            if (selection) {
                RECT check{x,center-px(7),x+px(14),center+px(7)};
                if (chosen) {
                    surface::roundBox(dc,check,px(4),ink);
                    text(dc,check,L"✓",paper,minor,DT_CENTER);
                } else surface::outline(dc,check,px(4),muted);
                x+=px(26);
            }
            if (pins) {
                text(dc,parts.star,starred?L"★":L"☆",starred?ink:muted,heavy,DT_CENTER);
                x+=px(32);
            }
            drawSymbol(dc,cmd,x,center-px(10),px(20),ink);
            x+=px(29);
            auto key=keyName(draft.keys[i]);
            if (pins) {
                int end=starred?parts.up.left:r.right-px(8);
                SIZE extent{};
                auto old=SelectObject(dc,heavy);
                GetTextExtentPoint32W(dc,caption(i),static_cast<int>(wcslen(caption(i))),&extent);
                SelectObject(dc,old);
                auto nameEnd=std::min<int>(x+extent.cx+px(3),end);
                text(dc,{x,r.top,nameEnd,r.bottom},caption(i),ink,heavy);
                if (nameEnd+px(16)<end) text(dc,{nameEnd+px(6),r.top,end,r.bottom},key.c_str(),muted,body);
                if (starred && !selection) {
                    text(dc,parts.up,L"↑",neighbor(i,-1)>=0?ink:line,heavy,DT_CENTER);
                    text(dc,parts.down,L"↓",neighbor(i,1)>=0?ink:line,heavy,DT_CENTER);
                }
            } else {
                text(dc,{x,r.top,parts.bind.left-px(6),r.bottom},caption(i),ink,heavy);
                auto duplicate=conflict(i)>=0;
                auto binding=recording==i?std::wstring(tr(L"请按组合键",L"Press keys…")):
                    key.empty()?std::wstring(tr(L"设置快捷键",L"Assign")):duplicate?L"!  "+key:key;
                surface::roundBox(dc,parts.bind,px(8),recording==i?ink:over||chosen?paper:layer);
                if (contrast || duplicate) surface::outline(dc,parts.bind,px(8),duplicate?danger:ink);
                else if (recording!=i) surface::outline(dc,parts.bind,px(8),surface::mix(layer,line,56));
                text(dc,parts.bind,binding.c_str(),recording==i?paper:duplicate?danger:ink,
                    duplicate?heavy:body,DT_CENTER);
                if (!key.empty()) text(dc,parts.clear,L"×",muted,heavy,DT_CENTER);
            }
            if ((d.itemState&ODS_FOCUS) && !dragging) {
                InflateRect(&r,-1,-1);surface::outline(dc,r,px(9),muted);
            }
        }
        if (dragging && marker==row) {
            int y=after?d.rcItem.bottom-px(3):d.rcItem.top;
            fill(dc,{r.left+px(6),y,r.right-px(6),y+px(3)},ink);
        }
    }

    void cancelGesture() {
        KillTimer(list,hold);KillTimer(list,autoScroll);
        pressed=marker=-1;
        held=dragging=after=false;
        if (GetCapture()==list) ReleaseCapture();
        InvalidateRect(list,nullptr,FALSE);
    }
    void finishSelection() {
        cancelGesture();selection=0;recording=-1;
        feedback();
    }
    void reveal(int i) {
        int row=rowFor(i);
        if (row<0) return;
        RECT area{};
        GetClientRect(list,&area);
        auto b=bounds(row);
        if (b.top<0 || b.bottom>area.bottom) ListBox_SetTopIndex(list,std::max(0,row-1));
        ListBox_SetCurSel(list,row);
    }
    void step(int i,int direction) {
        auto next=neighbor(i,direction);
        if (!real(next)) return;
        if (pins) draft.favoriteOrder=pinOrder();
        auto& order=pins?draft.favoriteOrder:draft.shortcutOrder;
        std::iter_swap(std::find(order.begin(),order.end(),i),std::find(order.begin(),order.end(),next));
        refresh(i);
        reveal(i);
    }
    // Reorder only matching slots. A filtered-out shortcut retains its own index.
    // Gather the selected subset in display order before changing star groups.
    void moveRows(DWORD selected,int row,bool below) {
        int destination=entry(row);
        if (destination<0 || !selected) return;
        std::vector<BYTE> moving,rest;
        DWORD visible{};
        size_t insertion=0;
        for (int j=0;j<static_cast<int>(rows.size());++j) {
            int i=rows[j];
            if (!real(i)) continue;
            visible|=1ul<<i;
            if (selected&(1ul<<i)) moving.push_back(static_cast<BYTE>(i));
            else {
                if (j<row || (j==row && below)) ++insertion;
                rest.push_back(static_cast<BYTE>(i));
            }
        }
        if (moving.empty()) return;
        rest.insert(rest.begin()+insertion,moving.begin(),moving.end());
        if (pins) draft.favoriteOrder=pinOrder();
        auto& order=pins?draft.favoriteOrder:draft.shortcutOrder;
        size_t next{};
        for (auto& index:order) if (visible&(1ul<<index)) index=rest[next++];
        if (pins) {
            bool starred=destination==starredDivider || (destination==othersDivider?!below:
                draft.starred(commands[destination].id));
            for (auto i:moving) draft.star(commands[i].id,starred);
        }
        selection=0;
        refresh(moving.front());
        reveal(moving.front());
    }
    void assign(int i,WORD key) {
        if (!real(i)) return;
        Keys one{};
        one[i]=key;
        if (!Settings::valid(one)) {
            feedback(tr(L"请使用 Ctrl 或 Alt 组合键，避开编辑快捷键。",L"Use Ctrl or Alt. Avoid editing shortcuts."));
            return;
        }
        recording=-1;
        draft.keys[i]=key;
        refresh(i);
    }
    void invoke(int i,Hit part) {
        if (!real(i)) return;
        auto id=commands[i].id;
        if (selection) {selection^=1ul<<i;feedback();return;}
        switch (part) {
        case Hit::Bind: recording=i;feedback();break;
        case Hit::ClearKey: assign(i,0);break;
        case Hit::Star:
            if (!draft.starred(id)) {
                auto order=pinOrder();
                auto current=std::find(order.begin(),order.end(),i);
                if (current!=order.end()) std::rotate(current,current+1,order.end());
                draft.favoriteOrder=order;
            }
            draft.star(id,!draft.starred(id));refresh(i);break;
        case Hit::Up:step(i,-1);break;
        case Hit::Down:step(i,1);break;
        case Hit::Body: break;
        }
    }
    int at(POINT pt,bool nearest=false) const {
        RECT area{};GetClientRect(list,&area);
        if (!PtInRect(&area,pt)) return -1;
        auto index=static_cast<int>(LOWORD(SendMessageW(list,LB_ITEMFROMPOINT,0,MAKELPARAM(pt.x,pt.y))));
        if (entry(index)<0) return -1;
        auto r=bounds(index);
        return nearest||PtInRect(&r,pt)?index:-1;
    }
    void mark(POINT pt) {
        marker=at(pt,true);
        auto r=bounds(marker);
        after=pt.y>=(r.bottom+r.top)/2;
        InvalidateRect(list,nullptr,FALSE);
    }
    void holdRow() {
        KillTimer(list,hold);
        if (!real(pressed) || dragging || held || selection) return;
        held=true;
        selection=1ul<<pressed;
        feedback();
    }
    bool longEnough(ULONGLONG now) const {return now>=began && now-began>=450;}
    void begin(POINT pt) {
        cancelGesture();
        recording=-1;
        int row=at(pt);
        auto i=entry(row);
        if (!real(i)) {finishSelection();return;}
        SetFocus(list);
        ListBox_SetCurSel(list,row);
        pressed=i;
        pressedHit=hit(row,pt);
        downX=pt.x;downY=pt.y;
        began=GetTickCount64();
        SetCapture(list);
        if (GetCapture()!=list) {cancelGesture();return;}
        if (!selection) SetTimer(list,hold,450,nullptr);
        feedback();
    }
    void move(POINT pt) {
        if (!real(pressed)) return;
        if (!dragging && std::abs(pt.x-downX)<GetSystemMetricsForDpi(SM_CXDRAG,dpi) &&
            std::abs(pt.y-downY)<GetSystemMetricsForDpi(SM_CYDRAG,dpi)) return;
        KillTimer(list,hold);
        if ((selection && !(selection&(1ul<<pressed))) || (!selection && pressedHit!=Hit::Body)) {
            cancelGesture();return;
        }
        if (!dragging) {dragging=true;SetTimer(list,autoScroll,32,nullptr);}
        mark(pt);
        SetCursor(LoadCursorW(nullptr,IDC_SIZENS));
    }
    void finish(POINT pt) {
        if (!real(pressed)) return;
        const int i=pressed;
        const auto part=pressedHit;
        auto row=at(pt,dragging);
        const bool drop=dragging,clicked=!held && entry(row)==i && hit(row,pt)==part;
        auto r=bounds(row);
        bool below=pt.y>=(r.top+r.bottom)/2;
        cancelGesture();
        if (drop && row>=0) moveRows(selection?selection:1ul<<i,row,below);
        else if (clicked) invoke(i,part);
    }
    void scroll() {
        if (!dragging) return;
        POINT pt{};
        if (!GetCursorPos(&pt) || !ScreenToClient(list,&pt)) return;
        RECT area{};
        GetClientRect(list,&area);
        if (pt.x>=area.left && pt.x<area.right && GetTickCount64()-scrolled>=95) {
            int direction=pt.y<px(28)?-1:pt.y>area.bottom-px(28)?1:0;
            int top=ListBox_GetTopIndex(list);
            if (direction && entry(top+direction)>=0) {
                ListBox_SetTopIndex(list,top+direction);scrolled=GetTickCount64();
            }
        }
        mark(pt);
    }
    void clearQuery() {
        SetDlgItemTextW(win,searchBox,L"");
        if (IsWindowVisible(win)) SetFocus(GetDlgItem(win,searchBox));
    }
    bool escape() {
        if (recording>=0 || selection || real(pressed)) {finishSelection();return true;}
        if (GetWindowTextLengthW(GetDlgItem(win,searchBox))) {clearQuery();return true;}
        return false;
    }
    bool keyDown(WPARAM vk,LPARAM flags) {
        if (vk==VK_ESCAPE) return escape();
        if (recording>=0) {
            if (vk==VK_TAB || (vk==VK_F4 && GetKeyState(VK_MENU)<0)) {
                recording=-1;feedback();return false;
            }
            if (vk==VK_SHIFT || vk==VK_CONTROL || vk==VK_MENU || vk==VK_LWIN || vk==VK_RWIN ||
                    vk==VK_PROCESSKEY || flags&(1L<<30)) return true;
            auto pressedKey=chord(vk);
            if (vk==VK_DELETE && !HIBYTE(pressedKey)) assign(recording,0);
            else if (GetKeyState(VK_LWIN)<0 || GetKeyState(VK_RWIN)<0)
                feedback(tr(L"请使用 Ctrl 或 Alt 组合键",L"Use a Ctrl or Alt shortcut."));
            else assign(recording,pressedKey);
            return true;
        }
        int i=active();
        if (!real(i)) return false;
        if (vk==VK_SPACE && GetKeyState(VK_CONTROL)<0) {
            if (!(flags&(1L<<30))) {selection^=1ul<<i;feedback();}
            return true;
        }
        if (vk==VK_RETURN || vk==VK_SPACE) {
            if (!(flags&(1L<<30))) invoke(i,pins?Hit::Star:Hit::Bind);
            return true;
        }
        if (!pins && vk==VK_DELETE && !selection) {assign(i,0);return true;}
        if (vk==VK_UP || vk==VK_DOWN || vk==VK_HOME || vk==VK_END) {
            int dir=vk==VK_UP || vk==VK_END?-1:1;
            if ((vk==VK_UP || vk==VK_DOWN) && GetKeyState(VK_CONTROL)<0) {
                step(i,dir);return true;
            }
            int target=vk==VK_HOME?0:vk==VK_END?int(rows.size())-1:rowFor(i)+dir;
            while(entry(target)>=0 && !real(entry(target))) target+=dir;
            if (real(entry(target))) {
                ListBox_SetCurSel(list,target);
                hover=entry(target);feedback();
            }
            return true;
        }
        return false;
    }
    // Return the proposed state only after validation and an explicit opt-in.
    // Nothing in the preferences editor installs, unloads or deletes packages.
    template<class Ask>
    bool propose(bool toggle,Ask ask) {
        if (recording>=0) return false;
        auto proposed=draft;
        if (toggle) proposed.removed^=1u;
        if (!proposed.validState()) {
            for (int i=0;i<rowCount;++i) {
                if (!proposed.key(commands[i].id)) continue;
                for (int j=0;j<i;++j) {
                    if (proposed.key(commands[j].id)!=proposed.keys[i] ||
                        !Settings::overlaps(commands[j].scope,commands[i].scope)) continue;
                    feedback(keyName(proposed.keys[i])+tr(L" 重复  ·  ",L" conflicts  ·  ")+caption(j)+L" / "+caption(i));
                    return false;
                }
            }
            feedback(tr(L"请核对按键和排列。",L"Check shortcuts and ordering."));
            return false;
        }
        bool newlyDisabled=proposed.removed && (!initiallyRemoved || (original&~proposed.favorites&~essential));
        if ((newlyDisabled || toggle) && !ask(proposed.removed!=0)) return false;
        draft=proposed;
        return true;
    }
    bool confirm(bool disable) const {
        const wchar_t* message=disable?
            tr(L"停用未标星的可选功能和相应快捷键？\n\n基础操作仍可使用。不会删除文件。之后可重新标星或选择「恢复全部功能」。",
               L"Disable unstarred optional features and their shortcuts?\n\nBasic controls stay available. No files are deleted. Star a feature or restore all features to enable it again."):
            tr(L"恢复全部功能和已设置的快捷键？不会自动下载组件。",
               L"Restore all features and their shortcuts? Components will not download automatically.");
        return MessageBoxW(win,message,disable?tr(L"移除不常用",L"Remove unused"):
            tr(L"恢复全部功能",L"Restore all features"),MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION)==IDYES;
    }
    void command(int id,int event) {
        if (building) return;
        if (id==searchBox) {
            if (event==EN_CHANGE) {finishSelection();refresh(-1,true);}
            if (event==EN_SETFOCUS || event==EN_KILLFOCUS) InvalidateRect(win,nullptr,FALSE);
            return;
        }
        if (id==actions) {
            if (event==LBN_SELCHANGE) {hover=active();feedback();}
            return;
        }
        switch (id) {
        case keyTab: case pinTab:
            finishSelection();changePage(id==pinTab);break;
        case eraseSearch:clearQuery();break;
        case clearAll:
            finishSelection();
            draft.favorites=0;refresh(-1,true);break;
        case reset: {
            bool wasSelecting=selection!=0;
            finishSelection();
            if (wasSelecting) break;
            if (pins) {draft.favorites=initialPins;draft.favoriteOrder=originalOrder;}
            else {draft.keys=defaults;draft.shortcutOrder=originalOrder;}
            SetDlgItemTextW(win,searchBox,L"");
            refresh(-1,true);
            break;
        }
        case reduce: case IDOK:
            if (propose(id==reduce,[this](bool d){return confirm(d);})) EndDialog(win,IDOK);
            break;
        case IDCANCEL:
            if (event==BN_CLICKED || !escape()) EndDialog(win,IDCANCEL);
            break;
        }
    }
    static LRESULT CALLBACK searchProc(HWND h,UINT m,WPARAM w,LPARAM l,UINT_PTR id,DWORD_PTR data) noexcept {
        auto& self=*reinterpret_cast<Preferences*>(data);
        if (m==WM_NCDESTROY) RemoveWindowSubclass(h,searchProc,id);
        if (m==WM_IME_STARTCOMPOSITION) self.composing=true;
        if (m==WM_IME_ENDCOMPOSITION || m==WM_KILLFOCUS) self.composing=false;
        if (w==VK_ESCAPE && m==WM_GETDLGCODE && (self.composing || GetWindowTextLengthW(h)))
            return DefSubclassProc(h,m,w,l)|DLGC_WANTMESSAGE;
        if (w==VK_ESCAPE && m==WM_KEYDOWN && !self.composing && GetWindowTextLengthW(h)) {
            SetWindowTextW(h,L"");
            return 0;
        }
        if (m!=WM_PAINT && m!=WM_PRINTCLIENT) return DefSubclassProc(h,m,w,l);
        auto result=DefSubclassProc(h,m,w,l);
        if (!self.composing && !GetWindowTextLengthW(h)) {
            RECT r{};
            GetClientRect(h,&r);
            r.left+=self.px(3);
            auto dc=w?reinterpret_cast<HDC>(w):GetDC(h);
            if (dc) {
                text(dc,r,self.tr(L"搜新名、原名或快捷键",L"Search names or hotkeys"),self.muted,self.body);
                if (!w) ReleaseDC(h,dc);
            }
        }
        return result;
    }
    static LRESULT CALLBACK listProc(HWND h,UINT m,WPARAM w,LPARAM l,UINT_PTR id,DWORD_PTR data) noexcept try {
        auto& self=*reinterpret_cast<Preferences*>(data);
        POINT pt{GET_X_LPARAM(l),GET_Y_LPARAM(l)};
        switch (m) {
        case WM_NCDESTROY:
            RemoveWindowSubclass(h,listProc,id);break;
        case WM_GETDLGCODE: {
            auto code=DefSubclassProc(h,m,w,l);
            if (self.recording>=0 && w!=VK_TAB) return code|DLGC_WANTALLKEYS;
            if (w==VK_RETURN || w==VK_ESCAPE || w==VK_SPACE || w==VK_DELETE) return code|DLGC_WANTMESSAGE;
            return code;
        }
        case WM_KEYDOWN: case WM_SYSKEYDOWN:
            if (self.keyDown(w,l)) return 0;
            if (w==VK_ESCAPE) {SendMessageW(self.win,WM_CLOSE,0,0);return 0;}
            break;
        case WM_CHAR:case WM_SYSCHAR:
            return 0;
        case WM_LBUTTONDOWN: case WM_LBUTTONDBLCLK:
            self.begin(pt);return 0;
        case WM_LBUTTONUP:
            self.finish(pt);return 0;
        case WM_MOUSEMOVE:
            if (real(self.pressed)) {
                if (w&MK_LBUTTON) self.move(pt);else self.cancelGesture();
            } else {
                TRACKMOUSEEVENT track{sizeof(track),TME_LEAVE,h,0};
                TrackMouseEvent(&track);
                auto next=self.entry(self.at(pt));
                if (next!=self.hover) {self.hover=next;self.feedback();}
            }
            return 0;
        case WM_MOUSELEAVE:
            self.hover=-1;self.feedback();return 0;
        case WM_TIMER:
            if (w==hold) {
                if (GetCapture()!=h || GetKeyState(VK_LBUTTON)>=0) self.cancelGesture();
                else if (self.longEnough(GetTickCount64())) self.holdRow();
                else SetTimer(h,hold,15,nullptr);
                return 0;
            }
            if (w==autoScroll) {self.scroll();return 0;}
            break;
        case WM_CAPTURECHANGED: case WM_CANCELMODE:
            if (real(self.pressed)) self.cancelGesture();
            break;
        case WM_KILLFOCUS:
            if (self.recording>=0) {self.recording=-1;self.feedback();}
            break;
        case WM_SETCURSOR:
            if (LOWORD(l)==HTCLIENT) {
                SetCursor(LoadCursorW(nullptr,self.dragging?IDC_SIZENS:IDC_HAND));return TRUE;
            }
            break;
        }
        return DefSubclassProc(h,m,w,l);
    } catch (...) {return 0;}

    bool initialize(HWND h) {
        win=h;list=GetDlgItem(h,actions);
        if (!list || !SetWindowSubclass(list,listProc,1,reinterpret_cast<DWORD_PTR>(this))) return false;
        dpi=static_cast<int>(GetDpiForWindow(win));
        SetWindowLongPtrW(win,GWL_STYLE,GetWindowLongPtrW(win,GWL_STYLE)&~WS_CAPTION);
        auto filter=GetDlgItem(win,searchBox);
        if (!SetWindowSubclass(filter,searchProc,1,reinterpret_cast<DWORD_PTR>(this))) return false;
        SetWindowLongPtrW(list,GWL_EXSTYLE,GetWindowLongPtrW(list,GWL_EXSTYLE)&~WS_EX_CLIENTEDGE);
        SetWindowLongPtrW(list,GWL_STYLE,GetWindowLongPtrW(list,GWL_STYLE)&~WS_BORDER);
        SetWindowLongPtrW(filter,GWL_EXSTYLE,GetWindowLongPtrW(filter,GWL_EXSTYLE)&~WS_EX_CLIENTEDGE);
        SetWindowLongPtrW(filter,GWL_STYLE,GetWindowLongPtrW(filter,GWL_STYLE)&~WS_BORDER);
        SendMessageW(filter,EM_LIMITTEXT,160,0);
        style();
        changePage(pins);
        return true;
    }
    static INT_PTR CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l) noexcept try {
        auto* self=reinterpret_cast<Preferences*>(GetWindowLongPtrW(h,DWLP_USER));
        if (m==WM_MEASUREITEM) {
            reinterpret_cast<MEASUREITEMSTRUCT*>(l)->itemHeight=MulDiv(46,static_cast<int>(GetDpiForWindow(h)),96);
            return TRUE;
        }
        if (m==WM_INITDIALOG) {
            self=reinterpret_cast<Preferences*>(l);
            SetWindowLongPtrW(h,DWLP_USER,l);
            if (!self->initialize(h)) EndDialog(h,IDCANCEL);
            return TRUE;
        }
        if (!self || !self->list) return FALSE;
        switch (m) {
        case WM_DRAWITEM: {
            auto& d=*reinterpret_cast<DRAWITEMSTRUCT*>(l);
            if (d.CtlType==ODT_LISTBOX) self->drawRow(d);
            else self->drawButton(d);
            return TRUE;
        }
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            auto dc=BeginPaint(h,&ps);
            self->paint(dc);
            EndPaint(h,&ps);return TRUE;
        }
        case WM_PRINTCLIENT:self->paint(reinterpret_cast<HDC>(w));return TRUE;
        case WM_ERASEBKGND:return TRUE;
        case WM_CTLCOLORDLG:case WM_CTLCOLORSTATIC:case WM_CTLCOLOREDIT:case WM_CTLCOLORLISTBOX: {
            auto dc=reinterpret_cast<HDC>(w);
            const bool field=m==WM_CTLCOLOREDIT;
            SetTextColor(dc,m==WM_CTLCOLORSTATIC?(self->warning?self->danger:self->muted):self->ink);
            SetBkColor(dc,field?self->layer:self->paper);
            return reinterpret_cast<INT_PTR>(field?self->fieldBrush:self->paperBrush);
        }
        case WM_DPICHANGED:
            self->dpi=static_cast<int>(HIWORD(w));
            self->style();self->position(reinterpret_cast<RECT*>(l));self->refresh();return TRUE;
        case WM_SETTINGCHANGE:case WM_SYSCOLORCHANGE:
            self->style();RedrawWindow(h,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);return TRUE;
        case WM_LBUTTONDOWN:
            if (GET_Y_LPARAM(l)<self->px(56)) SendMessageW(h,WM_NCLBUTTONDOWN,HTCAPTION,GetMessagePos());
            return TRUE;
        case WM_CLOSE:EndDialog(h,IDCANCEL);return TRUE;
        case WM_COMMAND:
            if (LOWORD(w)==IDCANCEL && (!l || GetKeyState(VK_ESCAPE)<0) && self->escape()) return TRUE;
            self->command(LOWORD(w),HIWORD(w));return TRUE;
        case WM_ACTIVATE:
            if (LOWORD(w)==WA_INACTIVE && !self->building) self->finishSelection();
            return FALSE;
        }
        return FALSE;
    } catch (...) {EndDialog(h,IDCANCEL);return TRUE;}
};

// A registered shortcut reaches the router as WM_HOTKEY instead of the
// focused list's WM_KEYDOWN. Reuse the same validation and conflict feedback.
bool recordShortcut(HWND focus,WORD key) {
    DWORD_PTR data{};
    if (!focus || !key || !GetWindowSubclass(focus,Preferences::listProc,1,&data)) return false;
    auto& pref=*reinterpret_cast<Preferences*>(data);
    if (!real(pref.recording)) return false;
    pref.assign(pref.recording,key);
    return true;
}
}

bool captureShortcutForSettings(WORD key) {
    return recordShortcut(GetFocus(),key);
}

bool Settings::edit(HWND owner,bool pins) {
    Preferences pref(*this,pins);
    auto answer=DialogBoxParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(202),owner,
        Preferences::proc,reinterpret_cast<LPARAM>(&pref));
    if (answer!=IDOK || !pref.draft.validState()) return false;
    *this=pref.draft;
    return true;
}

bool checkSettings(HWND owner) {
    // No RegisterHotKey, input injection, registry writes or package changes.
    for (DWORD english:{0u,1u}) for (DWORD theme:{0u,1u,2u}) {
        Settings initial;
        initial.english=english;
        initial.theme=theme;
        Preferences p(initial,false);
        auto h=CreateDialogParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(202),owner,Preferences::proc,reinterpret_cast<LPARAM>(&p));
        if (!h || IsWindowVisible(h)) {if (h) DestroyWindow(h);return false;}
        struct Close { HWND h; ~Close(){DestroyWindow(h);} } close{h};
        auto filter=[&](const wchar_t* value) {SetDlgItemTextW(h,searchBox,value);};
        auto checks=[&](bool condition,int ln) {
            if (!condition) std::printf("settings check failed at %d\n",ln);
            return condition;
        };
#define PREF_CHECK(condition) do {if (!checks((condition),__LINE__)) return false;} while(false)
        PREF_CHECK(ListBox_GetCount(p.list)==rowCount && p.draft.validState());
        filter(L"长截图");
        PREF_CHECK(p.rows.size()==1 && p.active()==static_cast<int>(slot(Scroll)));
        filter(L"Ctrl+Shift+4");
        PREF_CHECK(p.rows.size()==1 && p.active()==static_cast<int>(slot(Scroll)));
        filter(L"Clock In / Out");
        PREF_CHECK(p.active()==static_cast<int>(slot(Desk)));
        filter(english?L"全局":L"Global");
        PREF_CHECK(p.rows.size()==7 && p.rowFor(static_cast<int>(slot(Trick)))>=0);
        filter(L" __absent__ ");
        PREF_CHECK(p.rows.empty() && p.active()==-1);
        SendDlgItemMessageW(h,searchBox,WM_KEYDOWN,VK_ESCAPE,0);
        PREF_CHECK(p.query.empty() && p.rows.size()==commands.size());
        const WORD snap=initial.key(Snap);
        PREF_CHECK(!recordShortcut(p.list,snap));
        p.invoke(static_cast<int>(slot(Quick)),Hit::Bind);
        PREF_CHECK(!recordShortcut(GetDlgItem(h,searchBox),snap));
        PREF_CHECK(recordShortcut(p.list,snap) && p.draft.key(Quick)==snap);
        PREF_CHECK(p.recording<0 && !p.draft.validState() && !IsWindowEnabled(GetDlgItem(h,IDOK)));
        PREF_CHECK(!recordShortcut(p.list,snap));
        p.command(reset,0);
        PREF_CHECK(p.draft.keys==defaults);
        p.invoke(static_cast<int>(slot(Trick)),Hit::Bind);
        PREF_CHECK(p.recording==static_cast<int>(slot(Trick)) && !IsWindowEnabled(GetDlgItem(h,IDOK)));
        p.assign(p.recording,ctrl|'C');
        PREF_CHECK(p.recording>=0 && p.draft.key(Trick)==(ctrl|VK_SPACE));
        p.assign(p.recording,ctrl|'1');
        PREF_CHECK(!p.draft.validState() && !IsWindowEnabled(GetDlgItem(h,IDOK)));
        p.invoke(static_cast<int>(slot(Trick)),Hit::ClearKey);
        PREF_CHECK(p.draft.validState() && !p.draft.key(Trick));
        p.command(reset,0);
        PREF_CHECK(p.draft.keys==defaults);
        p.command(pinTab,0);
        PREF_CHECK(p.pins && ListBox_GetCount(p.list)==rowCount+2 && p.rows.front()==starredDivider);
        PREF_CHECK(p.rows[1]==int(slot(Voice)) && p.rows[2]==int(slot(Snap)) && p.rows[3]==int(slot(Translate)));
        p.invoke(static_cast<int>(slot(Note)),Hit::Star);
        PREF_CHECK(p.draft.starred(Recent) && p.draft.starred(Note));
        p.invoke(static_cast<int>(slot(Recent)),Hit::Star);
        PREF_CHECK(!(p.draft.favorites&historyCommands));
        p.invoke(static_cast<int>(slot(Confirm)),Hit::Star);
        PREF_CHECK((p.draft.favorites&typingCommands)==typingCommands);
        p.command(clearAll,0);
        PREF_CHECK(!p.draft.favorites);
        p.pressed=static_cast<int>(slot(Quick));
        p.began=100;
        PREF_CHECK(!p.longEnough(549) && p.longEnough(550));
        p.holdRow();
        PREF_CHECK(p.selection==bit(Quick) && p.held);
        p.cancelGesture();
        p.invoke(static_cast<int>(slot(Recent)),Hit::Body);
        PREF_CHECK(p.selection==(bit(Quick)|bit(Recent)));
        p.moveRows(p.selection,p.rowFor(starredDivider),true);
        PREF_CHECK(!p.selection && p.draft.starred(Quick) && p.draft.starred(Recent));
        p.moveRows(bit(Quick),p.rowFor(othersDivider),true);
        PREF_CHECK(!p.draft.starred(Quick));
        p.command(reset,0);
        PREF_CHECK(p.draft.favorites==initialPins && p.draft.validState());
        int confirmations{};
        PREF_CHECK(!p.propose(true,[&](bool disable){++confirmations;return !disable;}) && !p.draft.removed);
        PREF_CHECK(p.propose(true,[&](bool disable){++confirmations;return disable;}) && p.draft.removed);
        PREF_CHECK(p.draft.enabled(Save) && p.draft.enabled(Favorites) && !p.draft.enabled(Quick));
        p.initiallyRemoved=true;
        p.draft.keys[slot(Quick)]=p.draft.keys[slot(Recent)];
        PREF_CHECK(p.draft.validState() && !p.propose(true,[&](bool){++confirmations;return true;}));
        PREF_CHECK(p.draft.removed && confirmations==2);
        p.draft.keys=defaults;
        PREF_CHECK(p.propose(true,[&](bool disable){++confirmations;return !disable;}) && !p.draft.removed);
        PREF_CHECK(confirmations==3 && p.draft.enabled(Quick) && p.draft.keys==defaults);
        p.command(keyTab,0);
        filter(L"Ctrl+Shift");
        PREF_CHECK(p.rows.size()>3);
        auto before=p.draft.shortcutOrder;
        int first=p.rows.front(),last=p.rows.back();
        p.moveRows(1ul<<last,0,false);
        PREF_CHECK(p.draft.validState() && p.rows.front()==last && first!=last);
        for (size_t j=0;j<before.size();++j)
            if (!p.matches(before[j])) PREF_CHECK(before[j]==p.draft.shortcutOrder[j]);
        p.command(reset,0);
        PREF_CHECK(p.draft.shortcutOrder==originalOrder && p.draft.keys==defaults && !IsWindowVisible(h));
#undef PREF_CHECK
    }
    return true;
}
}
