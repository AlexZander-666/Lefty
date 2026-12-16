#pragma once
#include "scrolling.h"
#include <dwmapi.h>
#include <functional>
#include <windowsx.h>

namespace lefty {
// Capture exclusion does not change hit testing. The full-screen selector
// stays hidden until review. A separate tool window owns only the preview.
class ScrollDock {
    HWND panel{}, client{}, document{}, border{};
    RECT area{},desktop{},rect{};
    bool glass{},hover{},dragging{};
    POINT press{};
    static constexpr int edge=3;
    static constexpr DWORD styles=WS_EX_TOPMOST|WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE;
    static HWND rootAt(POINT pt) {return GetAncestor(WindowFromPoint(pt),GA_ROOT);}
    static bool external(HWND h) {
        DWORD pid{};
        return h && GetWindowThreadProcessId(h,&pid) && pid!=GetCurrentProcessId() &&
            IsWindowVisible(h) && IsWindowEnabled(h) && !IsIconic(h) && h!=GetDesktopWindow() && h!=GetShellWindow();
    }
    // A single click-through tool may overlap the selection, but an
    // unrelated foreground window must never receive automated scrolling.
    static HWND documentAt(RECT selected) {
        LONG x=(selected.left+selected.right)/2,dy=(selected.bottom-selected.top)/4;
        HWND root=rootAt({x,(selected.top+selected.bottom)/2});
        if (!root || root!=rootAt({x,selected.top+dy}) || root!=rootAt({x,selected.bottom-1-dy})) return nullptr;
        return root;
    }
    void move(POINT pt) {
        int width=rect.right-rect.left,height=rect.bottom-rect.top;
        int x=std::clamp(pt.x-press.x,desktop.left,desktop.right-width);
        int y=std::clamp(pt.y-press.y,desktop.top,desktop.bottom-height);
        RECT next{x,y,x+width,y+height},cross{};
        if (IntersectRect(&cross,&area,&next)) return;
        rect=next;
        SetWindowPos(panel,HWND_TOPMOST,x,y,0,0,SWP_NOACTIVATE|SWP_NOSIZE);
    }
    void action(WPARAM operation) {
        if (client) PostMessageW(client,command,operation,0);
    }
    static LRESULT CALLBACK dockProc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        if (msg==WM_NCCREATE) SetWindowLongPtrW(w,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams));
        auto self=reinterpret_cast<ScrollDock*>(GetWindowLongPtrW(w,GWLP_USERDATA));
        if (!self) return DefWindowProcW(w,msg,wp,lp);
        switch (msg) {
        case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
        case WM_NCHITTEST: return self->glass?HTTRANSPARENT:HTCLIENT;
        case WM_ERASEBKGND:return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            HDC dc=BeginPaint(w,&ps);
            RECT r{};GetClientRect(w,&r);
            auto temp=CreateCompatibleDC(dc);
            auto bitmap=CreateCompatibleBitmap(dc,r.right,r.bottom);
            if (temp && bitmap) {
                auto old=SelectObject(temp,bitmap);
                try { if (self->client && self->render) self->render(temp,r); } catch (...) {}
                BitBlt(dc,0,0,r.right,r.bottom,temp,0,0,SRCCOPY);
                SelectObject(temp,old);
            }
            DeleteObject(bitmap);DeleteDC(temp);
            EndPaint(w,&ps);
            return 0;
        }
        case WM_LBUTTONDOWN:
            if (!self->glass && GET_Y_LPARAM(lp)<32) {
                self->dragging=true;
                self->press={GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
                SetCapture(w);
            }
            return 0;
        case WM_MOUSEMOVE:
            if (self->dragging) {
                POINT pt{};GetCursorPos(&pt);self->move(pt);
            } else {
                TRACKMOUSEEVENT t{sizeof(t),TME_LEAVE,w,0};TrackMouseEvent(&t);
                if (!self->hover) {self->hover=true;InvalidateRect(w,nullptr,FALSE);}
            }
            return 0;
        case WM_MOUSELEAVE: self->hover=false;InvalidateRect(w,nullptr,FALSE);return 0;
        case WM_CAPTURECHANGED: self->dragging=false;return 0;
        case WM_LBUTTONDBLCLK:
            if (!self->glass) {
                RECT r{};GetClientRect(w,&r);
                if (GET_Y_LPARAM(lp)>=32 && GET_Y_LPARAM(lp)<r.bottom-80) self->action(done);
            }
            return 0;
        case WM_LBUTTONUP:
            if (self->dragging) {self->dragging=false;ReleaseCapture();}
            else if (!self->glass) {
                RECT r{}; GetClientRect(w,&r);
                auto id=hit(r,{GET_X_LPARAM(lp),GET_Y_LPARAM(lp)});
                if (id>=0) self->action(WPARAM(id));
            }
            return 0;
        case WM_RBUTTONUP: case WM_CLOSE:self->action(cancel);return 0;
        case WM_SETCURSOR:SetCursor(LoadCursorW(nullptr,IDC_HAND));return TRUE;
        }
        return DefWindowProcW(w,msg,wp,lp);
    }
    static LRESULT CALLBACK frameProc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        if (msg==WM_MOUSEACTIVATE) return MA_NOACTIVATE;
        if (msg==WM_NCHITTEST) return HTTRANSPARENT;
        if (msg==WM_PAINT) {
            PAINTSTRUCT ps{};
            HDC dc=BeginPaint(w,&ps);
            SetDCBrushColor(dc,RGB(44,214,232));
            FillRect(dc,&ps.rcPaint,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
            EndPaint(w,&ps);return 0;
        }
        return DefWindowProcW(w,msg,wp,lp);
    }
    void outline(HINSTANCE inst) {
        WNDCLASSW cls{};
        cls.hInstance=inst;cls.lpfnWndProc=frameProc;cls.lpszClassName=L"Lefty.Native.ScrollFrame";
        RegisterClassW(&cls);
        int width=area.right-area.left+edge*2,height=area.bottom-area.top+edge*2;
        border=CreateWindowExW(styles|WS_EX_LAYERED|WS_EX_TRANSPARENT,cls.lpszClassName,nullptr,WS_POPUP,
            area.left-edge,area.top-edge,width,height,nullptr,nullptr,inst,nullptr);
        if (!border) return;
        HRGN outer=CreateRectRgn(0,0,width,height),hole=CreateRectRgn(edge,edge,width-edge,height-edge);
        bool ok=outer && hole && CombineRgn(outer,outer,hole,RGN_DIFF)!=ERROR && SetWindowRgn(border,outer,FALSE);
        DeleteObject(hole);
        if (!ok) { DeleteObject(outer);DestroyWindow(border);border=nullptr;return; }
        SetLayeredWindowAttributes(border,0,222,LWA_ALPHA);
        SetWindowDisplayAffinity(border,WDA_EXCLUDEFROMCAPTURE);
        ShowWindow(border,SW_SHOWNOACTIVATE);
    }
public:
    static constexpr UINT command=WM_APP+30;
    enum Action {cancel=0,done,reselect,autoScroll};
    static RECT button(RECT r,int id) {
        const auto third=r.right/3;
        if (id==autoScroll) return {6,r.bottom-76,r.right-6,r.bottom-43};
        const int slot=id==cancel?0:id==reselect?1:2;
        return {slot*third+4,r.bottom-38,(slot+1)*third-4,r.bottom-5};
    }
    static int hit(RECT r,POINT pt) {
        for (int i=cancel;i<=autoScroll;++i) {
            RECT zone=button(r,i);
            if (PtInRect(&zone,pt)) return i;
        }
        return -1;
    }
    std::function<void(HDC,RECT)> render;
    ScrollDock()=default;
    ScrollDock(const ScrollDock&)=delete;
    ScrollDock& operator=(const ScrollDock&)=delete;
    ~ScrollDock(){close();}
    void close() {
        client=nullptr;
        if (panel) {DestroyWindow(panel);panel=nullptr;}
        if (border) {DestroyWindow(border);border=nullptr;}
        document=nullptr;
        glass=hover=dragging=false;
    }
    void update() const {if (panel) InvalidateRect(panel,nullptr,FALSE);}
    bool passive() const {return glass;}
    bool highlighted() const {return hover;}
    HWND target() const {return document;}
    void markRecording(RECT physical) {
        close();
        area=physical;
        outline(GetModuleHandleW(nullptr));
    }
    bool focused() const {return document && document==GetForegroundWindow();}
    RECT selection() const {return area;}
    HWND window() const {return panel;}
    static RECT place(RECT screen,RECT selection) {
        auto width=screen.right-screen.left, height=screen.bottom-screen.top;
        int side=std::max(selection.left,width-selection.right);
        int available=std::max(selection.top,height-selection.bottom);
        RECT r=Scrolling::locate(screen,selection);
        if (side>=248) {
            int x=width-selection.right>=248?std::min(width-248L,selection.right+10):std::max(0L,selection.left-258);
            OffsetRect(&r,screen.left+x-r.left,0);
        } else if (side>=170) {
            int size=side-6;
            int x=width-selection.right>=side?width-size:0;
            r.left=screen.left+x; r.right=r.left+size;
        } else if (available>=202) {
            int size=std::min(430,available-6);
            int y=height-selection.bottom>=available?height-size:0;
            r.top=screen.top+y;r.bottom=r.top+size;
        } else {
            r.top=screen.top+6;r.bottom=std::min(screen.bottom,r.top+210);
        }
        return r;
    }
    bool start(HWND selector,RECT screen,RECT selection,bool en,bool hasEnter,bool hasEscape,HWND fixture=nullptr) {
        client=selector;desktop=screen;area=selection;
        OffsetRect(&area,desktop.left,desktop.top);
        if (GetCapture()==selector) ReleaseCapture();
        ShowWindow(selector,SW_HIDE);
        if (IsWindowVisible(selector) || GetCapture()==selector) return false;
        DwmFlush();
        document=documentAt(area);
        if (fixture && document!=fixture) return false;
        // Do not redirect wheel messages or install global mouse hooks.
        if (!fixture && !external(document)) document=nullptr;
        if (document && document!=GetForegroundWindow()) SetForegroundWindow(document);
        rect=place(screen,selection);
        auto inst=GetModuleHandleW(nullptr);
        WNDCLASSW cls{};
        cls.hInstance=inst;cls.lpfnWndProc=dockProc;cls.lpszClassName=L"Lefty.Native.ScrollDock";
        cls.style=CS_DBLCLKS;
        RegisterClassW(&cls);
        RECT overlap{};
        bool overlaps=IntersectRect(&overlap,&rect,&area)!=FALSE;
        if (overlaps && (!hasEnter || !hasEscape)) return false;
        glass=overlaps && hasEnter && hasEscape;
        panel=CreateWindowExW(styles|(glass?WS_EX_TRANSPARENT|WS_EX_LAYERED:0),cls.lpszClassName,en?L"The Long Shot":L"一截到底",WS_POPUP,
            rect.left,rect.top,rect.right-rect.left,rect.bottom-rect.top,nullptr,nullptr,inst,this);
        if (!panel) return false;
        if (glass) SetLayeredWindowAttributes(panel,0,226,LWA_ALPHA);
        if (!SetWindowDisplayAffinity(panel,WDA_EXCLUDEFROMCAPTURE) && overlaps) {
            DestroyWindow(panel);panel=nullptr;
            return false;
        }
        outline(inst);
        if (panel) { ShowWindow(panel,SW_SHOWNOACTIVATE);UpdateWindow(panel); }
        return true;
    }
};
}
