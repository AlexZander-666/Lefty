#include "words.h"
#include "capture_bar.h"
#include "panel.h"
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
    HBRUSH background{},field{};
    COLORREF paper{},layer{},ink{},muted{},edge{},selected{},onSelected{};
    int dpi{96},offset{},height{},page{};
    bool drag{},fixture{};
    Picker(const std::wstring& source,bool english,const Settings& config,const media::Frame& frame,std::wstring& out)
        :tokens(source),en(english),settings(config),image(frame),result(out) {}
    ~Picker(){DeleteObject(font);DeleteObject(background);DeleteObject(field);}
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
        RECT fitted{};GetClientRect(grid,&fitted);
        if (fitted.right<r.right) arrange(); // The newly visible scrollbar takes up a column.
    }
    void update(const wchar_t* message=nullptr) {
        int count=int(std::count_if(tokens.blocks.begin(),tokens.blocks.end(),[](auto& b){return b.selected;}));
        bool allSelected=!tokens.shown.empty() && std::all_of(tokens.shown.begin(),tokens.shown.end(),[&](int i){return tokens.blocks[i].selected;});
        SetDlgItemTextW(win,All,allSelected?tr(L"取消全选",L"Clear"):tr(L"全选",L"Select all"));
        EnableWindow(GetDlgItem(win,All),!tokens.shown.empty());
        EnableWindow(GetDlgItem(win,IDOK),count>0);
        EnableWindow(GetDlgItem(win,CopyText),count>0);
        auto hint=count ? (en ? std::to_wstring(count)+L" selected" : L"已选 "+std::to_wstring(count)+L" 个文字块") :
            std::wstring(tr(L"拖选文字，或用方向键和空格选择",L"Drag to select or use arrows and Space"));
        SetDlgItemTextW(win,Status,message?message:hint.c_str());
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
            surface::roundBox(dc,rect,px(8),b.selected?selected:layer);
            if (!b.selected) surface::outline(dc,rect,px(8),layer==paper?ink:surface::mix(layer,edge,55));
            SetTextColor(dc,b.selected?onSelected:ink);
            auto text=tokens.label(b);
            DrawTextW(dc,text.data(),int(text.size()),&rect,DT_SINGLELINE|DT_VCENTER|DT_CENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
            if (focus && tokens.focus==i) {
                InflateRect(&rect,-1,-1);
                surface::outline(dc,rect,px(7),b.selected?onSelected:ink);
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
            update(ok?tr(L"已贴在桌面",L"Pinned to desktop"):tr(L"请检查贴图数量（最多 5 张）",L"Check the five-pin limit"));
            return;
        } else if (id==CopyText || (id==Full && settings.enabled(CopyFull))) {
            auto text=id==Full?std::wstring(tokens.source):tokens.selected();
            if (text.empty()) return;
            ok=clipboard(win,CF_UNICODETEXT,text.c_str(),(text.size()+1)*sizeof(wchar_t));
        } else return;
        update(ok?tr(L"已复制",L"Copied"):tr(L"剪贴板忙，请重试",L"Clipboard busy"));
    }
    void key(WORD pressed) {
        const int keyCode=LOBYTE(pressed);
        auto bound=settings.find(pressed,Scope::Image);
        if (bound) {command(bound==PinCapture?Stick:bound==CopyCapture?Picture:Full);return;}
        if (keyCode==VK_ESCAPE) {command(IDCANCEL);return;}
        if (HIBYTE(pressed)&HOTKEYF_CONTROL) {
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
        if (HIBYTE(pressed)&HOTKEYF_SHIFT) {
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
        case WM_PRINTCLIENT: {
            RECT r{};GetClientRect(w,&r);
            p.paint(reinterpret_cast<HDC>(wp),r,GetFocus()==w);
            return 0;
        }
        case WM_GETDLGCODE:return DLGC_WANTARROWS|DLGC_WANTCHARS|DLGC_WANTMESSAGE;
        case WM_SETFOCUS:case WM_KILLFOCUS:InvalidateRect(w,nullptr,FALSE);break;
        case WM_PAINT:{
            RECT r{}; GetClientRect(w,&r);
            PAINTSTRUCT ps{};auto dc=BeginPaint(w,&ps);
            auto buffer=CreateCompatibleDC(dc);
            auto bitmap=CreateCompatibleBitmap(dc,r.right,r.bottom);
            if (buffer && bitmap) {
                auto old=SelectObject(buffer,bitmap);
                p.paint(buffer,r,GetFocus()==w);
                BitBlt(dc,0,0,r.right,r.bottom,buffer,0,0,SRCCOPY);
                SelectObject(buffer,old);
            } else p.paint(dc,r,GetFocus()==w);
            DeleteObject(bitmap);DeleteDC(buffer);
            EndPaint(w,&ps);return 0;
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
            else p.key(chord(wp));
            return 0;
        case WM_SETCURSOR:SetCursor(LoadCursorW(nullptr,IDC_HAND));return TRUE;
        }
        return DefSubclassProc(w,msg,wp,lp);
    } catch (...) {return 0;}
    void style(bool contrast) {
        bool dark=!contrast && settings.theme==1,ivory=settings.theme==2;
        paper=panelPaper(settings.theme);
        ink=dark?RGB(244,244,244):ivory?RGB(48,45,38):RGB(32,32,32);
        muted=dark?RGB(196,196,196):RGB(95,95,95);
        layer=panelLayer(settings.theme);
        edge=panelEdge(settings.theme);
        selected=ink;onSelected=paper;
        if (contrast) {
            paper=layer=GetSysColor(COLOR_WINDOW);
            ink=muted=edge=GetSysColor(COLOR_WINDOWTEXT);
            selected=GetSysColor(COLOR_HIGHLIGHT);onSelected=GetSysColor(COLOR_HIGHLIGHTTEXT);
        }
        DeleteObject(background);DeleteObject(field);
        background=CreateSolidBrush(paper);
        field=CreateSolidBrush(layer);
        auto prior=font;
        font=CreateFontW(-px(14),0,0,0,FW_MEDIUM,0,0,0,DEFAULT_CHARSET,0,0,CLEARTYPE_QUALITY,0,en?L"Segoe UI":L"Microsoft YaHei UI");
        for (auto child=GetWindow(win,GW_CHILD);child;child=GetWindow(child,GW_HWNDNEXT))
            SendMessageW(child,WM_SETFONT,WPARAM(font),FALSE);
        DeleteObject(prior);
        surface::panel(win,dark,contrast);
        DwmSetWindowAttribute(win,DWMWA_CAPTION_COLOR,&paper,sizeof(paper));
        DwmSetWindowAttribute(win,DWMWA_TEXT_COLOR,&ink,sizeof(ink));
    }
    void refreshStyle() {
        HIGHCONTRASTW high{sizeof(high)};
        style(SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(high),&high,0) && (high.dwFlags&HCF_HIGHCONTRASTON));
    }
    void layout() {
        RECT area{};GetClientRect(win,&area);
        int w=area.right,h=area.bottom,margin=px(16),gap=px(8);
        auto place=[&](int id,int x,int y,int dx,int dy) {
            SetWindowPos(GetDlgItem(win,id),nullptr,x,y,std::max(1,dx),dy,SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOREDRAW);
        };
        place(Filter,px(48),px(22),w-px(174),px(21));
        place(All,w-margin-px(88),margin,px(88),px(34));
        const int bottom=h-px(48),actions=bottom-px(41);
        int x=margin;
        int n=0;
        for (auto id:{Picture,Stick,Full}) if (GetDlgItem(win,id)) ++n;
        for (auto id:{Picture,Stick,Full}) if (GetDlgItem(win,id)) {
            int span=std::min(px(132),(w-2*margin-(n-1)*gap)/n);
            place(id,x,actions,span,px(31));
            x+=span+gap;
        }
        place(Grid,margin,px(62),w-2*margin,std::max(px(36),(n?actions:bottom)-px(74)));
        place(Status,margin,bottom,w-px(212),px(32));
        place(CopyText,w-margin-px(172),bottom,px(82),px(32));
        place(IDOK,w-margin-px(82),bottom,px(82),px(32));
        arrange();
        RedrawWindow(win,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    void paintFrame(HDC dc) const {
        RECT r{};GetClientRect(win,&r);
        FillRect(dc,&r,background);
        RECT box{px(16),px(16),r.right-px(112),px(50)};
        surface::roundBox(dc,box,px(10),layer);
        surface::outline(dc,box,px(10),GetFocus()==GetDlgItem(win,Filter)?ink:edge);
        bar::symbol(dc,bar::Fit,{px(32),px(33)},px(16),muted);
        bar::fill(dc,{px(16),r.bottom-px(54),r.right-px(16),r.bottom-px(54)+1},
            layer==paper?edge:surface::mix(edge,paper,42));
    }
    static LRESULT CALLBACK filterProc(HWND h,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR id,DWORD_PTR ref) noexcept {
        if (msg==WM_NCDESTROY) RemoveWindowSubclass(h,filterProc,id);
        auto result=DefSubclassProc(h,msg,wp,lp);
        if (msg==WM_SETFOCUS || msg==WM_KILLFOCUS) InvalidateRect(h,nullptr,TRUE);
        if ((msg==WM_PAINT || msg==WM_PRINTCLIENT) && GetFocus()!=h && !GetWindowTextLengthW(h)) {
            auto& panel=*reinterpret_cast<Picker*>(ref);
            HDC dc=wp?reinterpret_cast<HDC>(wp):GetDC(h);
            RECT r{};GetClientRect(h,&r);
            auto saved=SaveDC(dc);
            SelectObject(dc,panel.font);SetBkMode(dc,TRANSPARENT);SetTextColor(dc,panel.muted);
            DrawTextW(dc,panel.tr(L"筛选原文、英文片段或拼音首字母",L"Filter by text or initials"),-1,&r,
                DT_VCENTER|DT_SINGLELINE|DT_END_ELLIPSIS|DT_NOPREFIX);
            RestoreDC(dc,saved);
            if (!wp) ReleaseDC(h,dc);
        }
        return result;
    }
    void init(HWND dialog) {
        win=dialog;
        dpi=GetDpiForWindow(win);
        SetDialogDpiChangeBehavior(win,DDC_DISABLE_ALL,DDC_DISABLE_ALL);
        SetWindowTextW(win,tr(L"涂抹选择文字 · 左助",L"Select text · Lefty"));
        RECT bounds{0,0,px(590),px(440)};
        if (auto owner=GetWindow(win,GW_OWNER)) GetWindowRect(owner,&bounds);
        int w=std::min<int>(px(590),bounds.right-bounds.left),h=std::min<int>(px(440),bounds.bottom-bounds.top);
        SetWindowPos(win,nullptr,(bounds.left+bounds.right-w)/2,(bounds.top+bounds.bottom-h)/2,w,h,SWP_NOZORDER|SWP_NOACTIVATE);
        auto control=[&](int id,const wchar_t* cls,const wchar_t* title,DWORD flags) {
            auto child=CreateWindowExW(0,cls,title,WS_CHILD|WS_VISIBLE|flags,0,0,1,1,win,HMENU(INT_PTR(id)),GetModuleHandleW(nullptr),nullptr);
            if (!child) throw std::bad_alloc{};
            return child;
        };
        auto filter=control(Filter,L"EDIT",L"",WS_TABSTOP|ES_AUTOHSCROLL);
        SendMessageW(filter,EM_SETLIMITTEXT,128,0);
        SetWindowSubclass(filter,filterProc,1,DWORD_PTR(this));
        control(All,L"BUTTON",tr(L"全选",L"Select all"),WS_TABSTOP|BS_OWNERDRAW);
        grid=control(Grid,L"STATIC",tr(L"涂抹选择文字",L"Select text"),WS_VSCROLL|WS_TABSTOP|SS_NOTIFY);
        SetWindowSubclass(grid,gridProc,1,DWORD_PTR(this));
        for (auto id:{Picture,Stick,Full}) {
            if (!settings.enabled(id==Picture?CopyCapture:id==Stick?PinCapture:CopyFull)) continue;
            control(id,L"BUTTON",id==Picture?tr(L"抄张图",L"Copy Pic"):id==Stick?tr(L"贴这儿",L"Stick It Here"):tr(L"全抄走",L"Grab All Text"),
                WS_TABSTOP|BS_OWNERDRAW);
        }
        control(Status,L"STATIC",L"",SS_CENTERIMAGE|SS_NOPREFIX|SS_ENDELLIPSIS);
        control(CopyText,L"BUTTON",tr(L"复制",L"Copy"),WS_TABSTOP|BS_OWNERDRAW);
        control(IDOK,L"BUTTON",tr(L"插入",L"Insert"),WS_TABSTOP|BS_OWNERDRAW);
        refreshStyle();layout();update();
        if (!fixture) SetFocus(grid);
    }
    static INT_PTR CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept try {
        auto p=reinterpret_cast<Picker*>(GetWindowLongPtrW(w,DWLP_USER));
        if (msg==WM_INITDIALOG) {
            p=reinterpret_cast<Picker*>(lp);SetWindowLongPtrW(w,DWLP_USER,lp);
            p->init(w);return FALSE;
        }
        if (!p) return FALSE;
        if (msg==WM_DPICHANGED) {
            p->dpi=HIWORD(wp);
            auto& area=*reinterpret_cast<const RECT*>(lp);
            SetWindowPos(w,nullptr,area.left,area.top,area.right-area.left,area.bottom-area.top,SWP_NOZORDER|SWP_NOACTIVATE);
            if (p->grid) {p->refreshStyle();p->layout();}
            return TRUE;
        }
        if (msg==WM_SETTINGCHANGE && p->grid) {
            p->refreshStyle();p->layout();return TRUE;
        }
        if (msg==WM_ERASEBKGND) return TRUE;
        if (msg==WM_PRINTCLIENT && p->background) {
            p->paintFrame(reinterpret_cast<HDC>(wp));return TRUE;
        }
        if (msg==WM_PAINT) {
            PAINTSTRUCT paint{};
            auto dc=BeginPaint(w,&paint);
            if (p->background) p->paintFrame(dc);
            EndPaint(w,&paint);
            return TRUE;
        }
        if (msg==WM_DRAWITEM) {
            auto& item=*reinterpret_cast<const DRAWITEMSTRUCT*>(lp);
            RECT rect=item.rcItem;
            bool disabled=(item.itemState&ODS_DISABLED)!=0;
            bool solid=!disabled && (item.CtlID==IDOK || (item.itemState&ODS_SELECTED));
            const auto color=disabled?p->muted:solid?p->onSelected:p->ink;
            bar::fill(item.hDC,rect,p->paper);
            surface::roundBox(item.hDC,rect,p->px(9),solid?p->selected:disabled?p->paper:p->layer);
            if (disabled || p->layer==p->paper) surface::outline(item.hDC,rect,p->px(9),p->edge);
            else if (!solid) surface::outline(item.hDC,rect,p->px(9),surface::mix(p->layer,p->edge,50));
            auto old=SelectObject(item.hDC,p->font);
            SetBkMode(item.hDC,TRANSPARENT);
            SetTextColor(item.hDC,color);
            wchar_t label[64]{};
            GetWindowTextW(item.hwndItem,label,64);
            if (item.CtlID>=Picture && item.CtlID<=Full && rect.right>=p->px(122)) {
                int icon=item.CtlID==Picture?bar::Copy:item.CtlID==Stick?bar::Pin:bar::Text;
                SIZE size{};GetTextExtentPoint32W(item.hDC,label,int(wcslen(label)),&size);
                int start=(rect.right-size.cx-p->px(22))/2;
                if (start>=p->px(4)) {
                    bar::symbol(item.hDC,icon,{start+p->px(8),rect.bottom/2},p->px(15),color);
                    rect.left+=p->px(22);
                }
            }
            DrawTextW(item.hDC,label,-1,&rect,DT_CENTER|DT_VCENTER|DT_SINGLELINE|DT_NOPREFIX|DT_END_ELLIPSIS);
            if (item.itemState&ODS_FOCUS) {
                rect=item.rcItem;
                InflateRect(&rect,-2,-2);
                surface::outline(item.hDC,rect,p->px(7),color);
            }
            SelectObject(item.hDC,old);
            return TRUE;
        }
        if (msg==WM_CTLCOLORDLG || msg==WM_CTLCOLORSTATIC || msg==WM_CTLCOLOREDIT) {
            bool filter=msg==WM_CTLCOLOREDIT;
            SetTextColor(HDC(wp),msg==WM_CTLCOLORSTATIC?p->muted:p->ink);
            SetBkColor(HDC(wp),filter?p->layer:p->paper);
            return INT_PTR(filter?p->field:p->background);
        }
        if (msg==WM_CLOSE) {EndDialog(w,IDCANCEL);return TRUE;}
        if (msg!=WM_COMMAND) return FALSE;
        if (LOWORD(wp)==Filter && HIWORD(wp)==EN_CHANGE && p->grid) {
            wchar_t value[129]{};GetDlgItemTextW(w,Filter,value,129);
            p->tokens.filter(value);p->arrange();p->update();
        } else if (LOWORD(wp)==Filter && (HIWORD(wp)==EN_SETFOCUS || HIWORD(wp)==EN_KILLFOCUS))
            InvalidateRect(w,nullptr,FALSE);
        else if (HIWORD(wp)==BN_CLICKED) p->command(LOWORD(wp));
        return TRUE;
    } catch (...) {EndDialog(w,-1);return TRUE;}
};
}

int pickWords(HWND owner,bool english,const Settings& config,const media::Frame& frame,
              const std::wstring& text,std::wstring& selection) {
    Picker picker(text,english,config,frame,selection);
    alignas(DWORD) struct Template { DLGTEMPLATE dialog; WORD menu,windowClass,title; } data{};
    data.dialog.style=WS_POPUP|WS_CAPTION|WS_SYSMENU|DS_MODALFRAME|WS_CLIPCHILDREN;
    data.dialog.cx=260;data.dialog.cy=200;
    return int(DialogBoxIndirectParamW(GetModuleHandleW(nullptr),&data.dialog,owner,Picker::proc,LPARAM(&picker)));
}

bool testWords(bool(*render)(HWND,int)) {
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
    words.filter(L"indo");if (words.shown.size()!=1) return false;
    // Hidden modeless fixtures use the actual controls and no foreground focus.
    const std::wstring sample=L"左助 Windows 2026";
    std::wstring result;
    media::Frame frame;
    Settings config;
    for (bool english:{false,true}) {
        Picker panel(sample,english,config,frame,result);
        panel.fixture=true;
        alignas(DWORD) struct Template { DLGTEMPLATE dialog; WORD menu,windowClass,title; } data{};
        data.dialog.style=WS_POPUP|WS_CAPTION|WS_SYSMENU|DS_MODALFRAME|WS_CLIPCHILDREN;
        data.dialog.cx=260;data.dialog.cy=200;
        HWND w=CreateDialogIndirectParamW(GetModuleHandleW(nullptr),&data.dialog,nullptr,Picker::proc,LPARAM(&panel));
        if (!w) return false;
        struct Dispose { HWND w; ~Dispose(){DestroyWindow(w);} } dispose{w};
        if (IsWindowVisible(w) || IsWindowEnabled(GetDlgItem(w,IDOK))) return false;
        panel.key(VK_RIGHT);panel.key(VK_SPACE);
        if (panel.tokens.selected()!=L"助" || !IsWindowEnabled(GetDlgItem(w,IDOK))) return false;
        for (DWORD theme:{0u,1u,2u}) for (int dpi:{96,120,144,192}) {
            config.theme=theme;
            RECT r{0,0,MulDiv(590,dpi,96),MulDiv(440,dpi,96)};
            SendMessageW(w,WM_DPICHANGED,MAKELONG(dpi,dpi),LPARAM(&r));
            if (panel.dpi!=dpi || !panel.font || panel.paper==panel.ink || panel.tokens.selected()!=L"助") return false;
            RECT bounds{};GetClientRect(w,&bounds);
            std::vector<RECT> controls;
            for (auto child=GetWindow(w,GW_CHILD);child;child=GetWindow(child,GW_HWNDNEXT)) {
                RECT box{};GetWindowRect(child,&box);
                MapWindowPoints(nullptr,w,reinterpret_cast<POINT*>(&box),2);
                if (IsRectEmpty(&box) || box.left<0 || box.top<0 || box.right>bounds.right || box.bottom>bounds.bottom) return false;
                RECT overlap{};
                for (auto other:controls) if (IntersectRect(&overlap,&box,&other)) return false;
                controls.push_back(box);
            }
            if (controls.size()!=9) return false;
            if (render && dpi==144 && !render(w,2060+(english?3:0)+static_cast<int>(theme))) return false;
        }
        panel.style(true);
        if (panel.selected!=GetSysColor(COLOR_HIGHLIGHT) || panel.onSelected!=GetSysColor(COLOR_HIGHLIGHTTEXT)) return false;
        SetDlgItemTextW(w,Filter,L"not found");
        if (!panel.tokens.shown.empty() || IsWindowEnabled(GetDlgItem(w,All)) || panel.tokens.selected()!=L"助") return false;
    }
    return true;
}
}
