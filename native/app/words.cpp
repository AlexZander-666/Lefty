#include "words.h"
#include "../media/pins.h"
#include "../media/imageload.h"
#include <windowsx.h>
#include <dwmapi.h>
#include <cwctype>
#include <string_view>

namespace lefty {
namespace {
using View=std::wstring_view;
bool han(wchar_t c) {return (c>=0x3400 && c<=0x9fff) || (c>=0xf900 && c<=0xfaff);}
bool word(wchar_t c) {
    WORD kind{};
    return !han(c) && GetStringTypeW(CT_CTYPE1,&c,1,&kind) && (kind&(C1_DIGIT|C1_ALPHA));
}
wchar_t initial(wchar_t c) {
    if (!han(c)) return wchar_t(towlower(c));
    // The first level of GB2312 is ordered by pronunciation. Do not make
    // guesses for extension characters or characters outside that table.
    char bytes[2]{};
    if (WideCharToMultiByte(936,WC_NO_BEST_FIT_CHARS,&c,1,bytes,2,nullptr,nullptr)!=2) return c;
    int code=BYTE(bytes[0])*256+BYTE(bytes[1]);
    constexpr int first[]{0xb0a1,0xb0c5,0xb2c1,0xb4ee,0xb6ea,0xb7a2,0xb8c1,0xb9fe,
        0xbbf7,0xbfa6,0xc0ac,0xc2e8,0xc4c3,0xc5b6,0xc5be,0xc6da,0xc8bb,0xc8f6,0xcbfa,0xcdda,0xcef4,0xd1b9,0xd4d1};
    if (code<first[0] || code>0xd7f9) return c;
    return L"abcdefghjklmnopqrstwxyz"[std::upper_bound(std::begin(first),std::end(first),code)-first-1];
}
struct Block {
    size_t begin,end;
    bool selected{},prior{};
    RECT bounds{};
};
struct Tokens {
    View source;
    std::vector<Block> blocks;
    std::vector<int> shown;
    int anchor{-1},focus{};
    explicit Tokens(View input):source(input) {
        for (size_t pos=0;pos<input.size();) {
            size_t first=pos++;
            auto c=input[first];
            if (iswspace(c) || c==0x3000) continue;
            if (IS_HIGH_SURROGATE(c) && pos<input.size() && IS_LOW_SURROGATE(input[pos])) ++pos;
            if (word(c)) while (pos<input.size() && pos-first<16) {
                wchar_t ch=input[pos];
                if (word(ch)) {++pos;continue;}
                if (pos+1>=input.size() || pos-first>=15) break;
                if ((wcschr(L":：-/.",ch) && iswdigit(input[pos-1]) && iswdigit(input[pos+1])) ||
                    ((ch=='\'' || ch==L'’') && word(input[pos+1]))) {pos+=2;continue;}
                break;
            }
            while (pos<input.size() && ((input[pos]>=0x300 && input[pos]<=0x36f) || input[pos]==0xfe0f)) ++pos;
            blocks.push_back({first,pos});
        }
        filter({});
    }
    View label(const Block& b) const {return source.substr(b.begin,b.end-b.begin);}
    void filter(std::wstring query) {
        shown.clear();anchor=-1;focus=0;
        if (query.empty()) {
            for (int i=0;i<int(blocks.size());++i) shown.push_back(i);
            return;
        }
        std::erase_if(query,[](wchar_t c){return iswspace(c)!=0;});
        if (query.empty()) {filter({});return;}
        CharLowerBuffW(query.data(),DWORD(query.size()));
        std::wstring joined,letters;
        std::vector<int> origin;
        for (int i=0;i<int(blocks.size());++i) for (wchar_t c:label(blocks[i])) {
            joined+=c;letters+=initial(c);origin.push_back(i);
        }
        CharLowerBuffW(joined.data(),DWORD(joined.size()));
        for (size_t i=0;i+1<joined.size();++i) {
            if (joined[i]==L'重' && joined[i+1]==L'庆') letters[i]=L'c';
            if (joined[i]==L'银' && joined[i+1]==L'行') letters[i+1]=L'h';
        }
        std::vector<bool> hits(blocks.size());
        for (const auto* text:{&joined,&letters}) {
            for (size_t at=0;(at=text->find(query,at))!=text->npos;++at)
                for (size_t j=at;j<at+query.size();++j) hits[origin[j]]=true;
        }
        for (int i=0;i<int(hits.size());++i) if (hits[i]) shown.push_back(i);
    }
    void begin(int i) {
        if (i<0 || i>=int(shown.size())) return;
        for (auto& b:blocks) b.prior=b.selected;
        anchor=focus=i;
        extend(i);
    }
    void extend(int i) {
        if (anchor<0 || i<0 || i>=int(shown.size())) return;
        for (int j=std::min(focus,i);j<=std::max(focus,i);++j) {
            auto& b=blocks[shown[j]];
            b.selected=j>=std::min(anchor,i) && j<=std::max(anchor,i)?!blocks[shown[anchor]].prior:b.prior;
        }
        focus=i;
    }
    std::wstring selected() const {
        std::wstring text;
        int previous=-1,count=0;
        for (int i=0;i<int(blocks.size());++i) if (blocks[i].selected) {
            const auto& b=blocks[i];
            if (previous>=0) {
                auto end=blocks[previous].end;
                auto gap=source.substr(end,b.begin-end);
                if (previous+1==i) text+=gap;
                else text+=gap.find_first_of(L"\r\n")==gap.npos?L" ":L"\r\n";
            }
            text+=label(b);previous=i;++count;
        }
        return count==int(blocks.size())?std::wstring(source):text;
    }
};

enum : int {Filter=101,Grid,All,CopyText,Status,Picture,Stick,Full};
struct Picker {
    Tokens tokens;
    bool en{};
    const Settings& settings;
    const media::Frame& image;
    std::wstring& result;
    HWND win{},grid{};
    HFONT font{};
    HBRUSH background{};
    COLORREF paper{},layer{},ink{},muted{};
    int dpi{96},offset{},height{},page{};
    bool drag{};
    Picker(const std::wstring& source,bool english,const Settings& config,const media::Frame& frame,std::wstring& out)
        :tokens(source),en(english),settings(config),image(frame),result(out) {}
    ~Picker(){DeleteObject(font);DeleteObject(background);}
    int px(int n) const {return MulDiv(n,dpi,96);}
    const wchar_t* tr(const wchar_t* zh,const wchar_t* english) const {return en?english:zh;}
    void scroll(int value) {
        offset=std::clamp(value,0,std::max(0,height-page));
        SCROLLINFO si{sizeof(si),SIF_RANGE|SIF_PAGE|SIF_POS,0,std::max(0,height-1),UINT(page),offset,0};
        SetScrollInfo(grid,SB_VERT,&si,TRUE);
        InvalidateRect(grid,nullptr,FALSE);
    }
    void arrange() {
        RECT r{};GetClientRect(grid,&r);page=r.bottom;
        auto dc=GetDC(grid);
        auto old=SelectObject(dc,font);
        int x=0,y=0;
        size_t previous=0;
        for (auto i:tokens.shown) {
            auto& b=tokens.blocks[i];auto text=tokens.label(b);
            SIZE size{};GetTextExtentPoint32W(dc,text.data(),int(text.size()),&size);
            int w=std::min<int>(r.right,size.cx+px(18));
            if (x && (x+w>r.right || tokens.source.substr(previous,b.begin-previous).find_first_of(L"\r\n")!=View::npos)) {
                x=0;y+=px(37);
            }
            b.bounds={x,y,x+w,y+px(31)};
            x+=w+px(5);previous=b.end;
        }
        SelectObject(dc,old);ReleaseDC(grid,dc);
        height=y+px(37);
        scroll(0);
    }
    void update(const wchar_t* message=nullptr) {
        int count=int(std::count_if(tokens.blocks.begin(),tokens.blocks.end(),[](auto& b){return b.selected;}));
        bool allSelected=!tokens.shown.empty() && std::all_of(tokens.shown.begin(),tokens.shown.end(),[&](int i){return tokens.blocks[i].selected;});
        SetDlgItemTextW(win,All,allSelected?tr(L"取消全选",L"Clear"):tr(L"全选",L"Select all"));
        EnableWindow(GetDlgItem(win,IDOK),count>0);
        EnableWindow(GetDlgItem(win,CopyText),count>0);
        SetDlgItemTextW(win,Status,message?message:L"");
        InvalidateRect(grid,nullptr,FALSE);
    }
    int hit(POINT pt) const {
        pt.y+=offset;
        for (int i=0;i<int(tokens.shown.size());++i) {
            auto& b=tokens.blocks[tokens.shown[i]];
            if (b.bounds.top>pt.y) break;
            if (PtInRect(&b.bounds,pt)) return i;
        }
        return -1;
    }
    void paint(HDC dc,RECT r,bool focus) const {
        FillRect(dc,&r,background);
        auto old=SelectObject(dc,font);
        SetBkMode(dc,TRANSPARENT);
        for (int i=0;i<int(tokens.shown.size());++i) {
            const auto& b=tokens.blocks[tokens.shown[i]];
            RECT rect=b.bounds;
            OffsetRect(&rect,0,-offset);
            if (rect.bottom<0) continue;
            if (rect.top>=page) break;
            SetDCBrushColor(dc,b.selected?ink:layer);
            FillRect(dc,&rect,GetStockBrush(DC_BRUSH));
            SetTextColor(dc,b.selected?paper:ink);
            auto text=tokens.label(b);
            DrawTextW(dc,text.data(),int(text.size()),&rect,DT_SINGLELINE|DT_VCENTER|DT_CENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
            if (focus && tokens.focus==i) {
                SetDCBrushColor(dc,muted);FrameRect(dc,&rect,GetStockBrush(DC_BRUSH));
            }
        }
        if (tokens.shown.empty()) {
            SetTextColor(dc,muted);
            DrawTextW(dc,tr(L"没有匹配文字",L"No matching text"),-1,&r,DT_SINGLELINE|DT_VCENTER|DT_CENTER);
        }
        SelectObject(dc,old);
    }
    void command(int id) {
        if (id==IDCANCEL) {EndDialog(win,IDCANCEL);return;}
        if (id==All) {
            tokens.anchor=-1;
            bool select=std::any_of(tokens.shown.begin(),tokens.shown.end(),[&](int n){return !tokens.blocks[n].selected;});
            for (auto n:tokens.shown) tokens.blocks[n].selected=select;
            update();SetFocus(grid);return;
        }
        if (id==IDOK) {
            result=tokens.selected();
            if (!result.empty()) EndDialog(win,IDOK);
            return;
        }
        bool ok=false;
        if (id==Picture && settings.enabled(CopyCapture)) ok=SUCCEEDED(media::copyDib(win,image));
        else if (id==Stick && settings.enabled(PinCapture)) {
            RECT r{};GetWindowRect(win,&r);
            ok=media::pin(image,r,en,settings.theme);
            update(ok?nullptr:tr(L"请检查贴图数量（最多 5 张）",L"Check the five-pin limit"));
            return;
        } else if (id==CopyText || (id==Full && settings.enabled(CopyFull))) {
            auto text=id==Full?std::wstring(tokens.source):tokens.selected();
            if (text.empty()) return;
            ok=clipboard(win,CF_UNICODETEXT,text.c_str(),(text.size()+1)*sizeof(wchar_t));
        } else return;
        update(ok?nullptr:tr(L"剪贴板忙，请重试",L"Clipboard busy"));
    }
    void key(int keyCode) {
        auto bound=settings.find(chord(keyCode),Scope::Image);
        if (bound) {command(bound==PinCapture?Stick:bound==CopyCapture?Picture:Full);return;}
        if (keyCode==VK_ESCAPE) {command(IDCANCEL);return;}
        if (GetKeyState(VK_CONTROL)<0) {
            if (keyCode=='F') SetFocus(GetDlgItem(win,Filter));
            else if (keyCode=='A') {
                tokens.anchor=-1;
                for (int i:tokens.shown) tokens.blocks[i].selected=true;
                update();
            }
            else if (keyCode=='C') command(CopyText);
            return;
        }
        if (keyCode==VK_RETURN) {command(IDOK);return;}
        if (tokens.shown.empty()) return;
        int n=tokens.focus;
        if (keyCode==VK_SPACE) {tokens.begin(n);tokens.anchor=-1;update();return;}
        if (keyCode==VK_LEFT || keyCode==VK_RIGHT) n+=keyCode==VK_LEFT?-1:1;
        else if (keyCode==VK_UP || keyCode==VK_DOWN) {
            RECT old=tokens.blocks[tokens.shown[n]].bounds;
            int row=old.top+(keyCode==VK_UP?-px(37):px(37)),distance=INT_MAX;
            for (int i=0;i<int(tokens.shown.size());++i) {
                RECT target=tokens.blocks[tokens.shown[i]].bounds;
                if (target.top==row && abs(target.left-old.left)<distance) {distance=abs(target.left-old.left);n=i;}
            }
        } else return;
        n=std::clamp(n,0,int(tokens.shown.size())-1);
        if (GetKeyState(VK_SHIFT)<0) {
            if (tokens.anchor<0) tokens.begin(tokens.focus);
            tokens.extend(n);
        } else {tokens.anchor=-1;tokens.focus=n;}
        RECT r=tokens.blocks[tokens.shown[n]].bounds;
        if (r.top<offset) scroll(r.top);
        if (r.bottom>offset+page) scroll(r.bottom-page);
        update();
    }
    static LRESULT CALLBACK gridProc(HWND w,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR,DWORD_PTR ref) noexcept try {
        auto& p=*reinterpret_cast<Picker*>(ref);
        POINT pt{GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
        switch(msg) {
        case WM_ERASEBKGND:return 1;
        case WM_GETDLGCODE:return DLGC_WANTARROWS|DLGC_WANTCHARS|DLGC_WANTMESSAGE;
        case WM_SETFOCUS:case WM_KILLFOCUS:InvalidateRect(w,nullptr,FALSE);break;
        case WM_PAINT:{
            RECT r{}; GetClientRect(w,&r);
            PAINTSTRUCT ps{};auto dc=BeginPaint(w,&ps);
            p.paint(dc,r,GetFocus()==w);EndPaint(w,&ps);return 0;
        }
        case WM_VSCROLL:{
            SCROLLINFO s{sizeof(s),SIF_TRACKPOS};GetScrollInfo(w,SB_VERT,&s);
            switch(LOWORD(wp)) {
            case SB_LINEDOWN:p.scroll(p.offset+p.px(37));break;
            case SB_LINEUP:p.scroll(p.offset-p.px(37));break;
            case SB_PAGEDOWN:p.scroll(p.offset+p.page);break;
            case SB_PAGEUP:p.scroll(p.offset-p.page);break;
            case SB_THUMBTRACK:p.scroll(s.nTrackPos);break;
            }return 0;
        }
        case WM_MOUSEWHEEL:p.scroll(p.offset-GET_WHEEL_DELTA_WPARAM(wp)*p.px(74)/120);return 0;
        case WM_LBUTTONDOWN:{
            SetFocus(w);int i=p.hit(pt);
            if (i>=0) {SetCapture(w);p.drag=true;p.tokens.begin(i);p.update();}
            return 0;
        }
        case WM_MOUSEMOVE:case WM_LBUTTONUP:
            if (p.drag) {
                int i=p.hit(pt);
                if (i>=0 && i!=p.tokens.focus) {p.tokens.extend(i);p.update();}
                if (msg==WM_LBUTTONUP) ReleaseCapture();
            }
            return 0;
        case WM_CAPTURECHANGED:p.drag=false;p.tokens.anchor=-1;return 0;
        case WM_KEYDOWN:
            if (wp==VK_TAB) SetFocus(GetNextDlgTabItem(p.win,w,GetKeyState(VK_SHIFT)<0));
            else p.key(int(wp));
            return 0;
        case WM_SETCURSOR:SetCursor(LoadCursorW(nullptr,IDC_HAND));return TRUE;
        }
        return DefSubclassProc(w,msg,wp,lp);
    } catch (...) {return 0;}
    void init(HWND dialog) {
        win=dialog;
        dpi=GetDpiForWindow(win);
        bool dark=settings.theme==1,ivory=settings.theme==2;
        paper=dark?RGB(35,35,35):ivory?RGB(247,243,232):RGB(255,255,255);
        ink=dark?RGB(244,244,244):RGB(32,32,32);
        muted=dark?RGB(196,196,196):RGB(95,95,95);
        layer=dark?RGB(57,57,57):ivory?RGB(230,224,210):RGB(237,237,237);
        background=CreateSolidBrush(paper);
        font=CreateFontW(-px(15),0,0,0,FW_MEDIUM,0,0,0,DEFAULT_CHARSET,0,0,CLEARTYPE_QUALITY,0,en?L"Segoe UI":L"Microsoft YaHei UI");
        BOOL darkCaption=dark;
        DwmSetWindowAttribute(win,DWMWA_USE_IMMERSIVE_DARK_MODE,&darkCaption,sizeof(darkCaption));
        SetWindowTextW(win,tr(L"涂抹选择文字 · 左助",L"Select text · Lefty"));
        RECT bounds{}; GetWindowRect(GetWindow(win,GW_OWNER),&bounds);
        int w=std::min<int>(px(590),bounds.right-bounds.left),h=std::min<int>(px(440),bounds.bottom-bounds.top);
        SetWindowPos(win,nullptr,(bounds.left+bounds.right-w)/2,(bounds.top+bounds.bottom-h)/2,w,h,SWP_NOZORDER|SWP_NOACTIVATE);
        RECT area{};GetClientRect(win,&area);
        w=area.right;h=area.bottom;
        auto control=[&](int id,const wchar_t* cls,const wchar_t* title,int x,int y,int dx,int dy,DWORD flags) {
            auto child=CreateWindowExW(0,cls,title,WS_CHILD|WS_VISIBLE|flags,x,y,dx,dy,win,HMENU(INT_PTR(id)),GetModuleHandleW(nullptr),nullptr);
            if (!child) throw std::bad_alloc{};
            SendMessageW(child,WM_SETFONT,WPARAM(font),FALSE);
            return child;
        };
        auto filter=control(Filter,L"EDIT",L"",px(14),px(12),w-px(112),px(29),WS_BORDER|WS_TABSTOP|ES_AUTOHSCROLL);
        SendMessageW(filter,EM_SETLIMITTEXT,128,0);
        SendMessageW(filter,EM_SETCUEBANNER,TRUE,LPARAM(tr(L"筛选原文、英文片段或拼音首字母",L"Filter by text or initials")));
        control(All,L"BUTTON",tr(L"全选",L"Select all"),w-px(89),px(12),px(75),px(29),WS_TABSTOP|BS_OWNERDRAW);
        grid=control(Grid,L"STATIC",tr(L"涂抹选择文字",L"Select text"),px(14),px(52),w-px(28),std::max(px(40),h-px(147)),WS_VSCROLL|WS_TABSTOP|SS_NOTIFY);
        SetWindowSubclass(grid,gridProc,1,DWORD_PTR(this));
        int y=h-px(87),x=px(14);
        for (auto id:{Picture,Stick,Full}) {
            if (!settings.enabled(id==Picture?CopyCapture:id==Stick?PinCapture:CopyFull)) continue;
            control(id,L"BUTTON",id==Picture?tr(L"抄张图",L"Copy Pic"):id==Stick?tr(L"贴这儿",L"Stick It Here"):tr(L"全抄走",L"Grab All Text"),
                x,y,px(104),px(29),WS_TABSTOP|BS_OWNERDRAW);x+=px(110);
        }
        y=h-px(45);
        control(Status,L"STATIC",L"",px(14),y,w-px(194),px(30),SS_CENTERIMAGE|SS_NOPREFIX);
        control(CopyText,L"BUTTON",tr(L"复制",L"Copy"),w-px(176),y,px(76),px(32),WS_TABSTOP|BS_OWNERDRAW);
        control(IDOK,L"BUTTON",tr(L"插入",L"Insert"),w-px(90),y,px(76),px(32),WS_TABSTOP|BS_OWNERDRAW);
        arrange();update();SetFocus(grid);
    }
    static INT_PTR CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept try {
        auto p=reinterpret_cast<Picker*>(GetWindowLongPtrW(w,DWLP_USER));
        if (msg==WM_INITDIALOG) {
            p=reinterpret_cast<Picker*>(lp);SetWindowLongPtrW(w,DWLP_USER,lp);
            p->init(w);return FALSE;
        }
        if (!p) return FALSE;
        if (msg==WM_DRAWITEM) {
            auto& item=*reinterpret_cast<const DRAWITEMSTRUCT*>(lp);
            RECT rect=item.rcItem;
            bool disabled=(item.itemState&ODS_DISABLED)!=0;
            bool solid=!disabled && (item.CtlID==IDOK || (item.itemState&ODS_SELECTED));
            SetDCBrushColor(item.hDC,solid?p->ink:p->layer);
            FillRect(item.hDC,&rect,GetStockBrush(DC_BRUSH));
            auto old=SelectObject(item.hDC,p->font);
            SetBkMode(item.hDC,TRANSPARENT);
            SetTextColor(item.hDC,disabled?p->muted:solid?p->paper:p->ink);
            wchar_t label[64]{};
            GetWindowTextW(item.hwndItem,label,64);
            DrawTextW(item.hDC,label,-1,&rect,DT_CENTER|DT_VCENTER|DT_SINGLELINE|DT_NOPREFIX);
            if (item.itemState&ODS_FOCUS) DrawFocusRect(item.hDC,&rect);
            SelectObject(item.hDC,old);
            return TRUE;
        }
        if (msg==WM_CTLCOLORDLG || msg==WM_CTLCOLORSTATIC || msg==WM_CTLCOLOREDIT) {
            SetTextColor(HDC(wp),p->ink);SetBkColor(HDC(wp),p->paper);return INT_PTR(p->background);
        }
        if (msg==WM_CLOSE) {EndDialog(w,IDCANCEL);return TRUE;}
        if (msg!=WM_COMMAND) return FALSE;
        if (LOWORD(wp)==Filter && HIWORD(wp)==EN_CHANGE && p->grid) {
            wchar_t value[129]{};GetDlgItemTextW(w,Filter,value,129);
            p->tokens.filter(value);p->arrange();p->update();
        } else if (HIWORD(wp)==BN_CLICKED) p->command(LOWORD(wp));
        return TRUE;
    } catch (...) {EndDialog(w,-1);return TRUE;}
};
}

int pickWords(HWND owner,bool english,const Settings& config,const media::Frame& frame,
              const std::wstring& text,std::wstring& selection) {
    Picker picker(text,english,config,frame,selection);
    alignas(DWORD) struct Template { DLGTEMPLATE dialog; WORD menu,windowClass,title; } data{};
    data.dialog.style=WS_POPUP|WS_CAPTION|WS_SYSMENU|DS_MODALFRAME;
    data.dialog.cx=260;data.dialog.cy=200;
    return int(DialogBoxIndirectParamW(GetModuleHandleW(nullptr),&data.dialog,owner,Picker::proc,LPARAM(&picker)));
}

bool testWords() {
    Tokens words(L"重庆 Windows 2026\r\n银行");
    if (words.blocks.size()!=6) return false;
    words.begin(0);words.extend(3);
    if (words.selected()!=L"重庆 Windows 2026") return false;
    words.extend(1);words.begin(4);words.extend(5);
    if (words.selected()!=L"重庆\r\n银行") return false;
    words.begin(0);words.extend(1);
    if (words.selected()!=L"银行") return false;
    words.filter(L"cq");if (words.shown.size()!=2) return false;
    words.filter(L"yh");if (words.shown.size()!=2) return false;
    words.filter(L"indo");return words.shown.size()==1;
}
}
