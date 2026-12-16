#include "scrolling.h"
#include <windowsx.h>
#include <cstdio>

namespace lefty {
namespace {
constexpr int width=416, height=260, stride=113, steps=6;
struct Document {
    media::Frame page;
    int offset{};
    Scrolling stream;
    media::Frame result;
    Document() {
        page.width=width; page.height=height+stride*steps;
        page.bgra.resize(4*size_t(page.width)*page.height,255);
        // A document with sparse line art and a different pattern on each line.
        unsigned seed=1337;
        for (int y=0;y<page.height;++y) for (int x=0;x<width;++x) {
            seed=seed*1664525+1013904223;
            if (x<12 || x>width-20 || y%21>=13 || (x/7)%11==0 || !(seed&0x10000)) continue;
            auto i=4*(size_t(y)*width+x);
            page.bgra[i]=92;page.bgra[i+1]=64;page.bgra[i+2]=28;
        }
    }
    static LRESULT CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        if (msg==WM_NCCREATE) SetWindowLongPtrW(w,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams));
        auto p=reinterpret_cast<Document*>(GetWindowLongPtrW(w,GWLP_USERDATA));
        if (p && msg==WM_MOUSEWHEEL && GET_WHEEL_DELTA_WPARAM(wp)<0) {
            p->offset=std::min(stride*steps,p->offset+stride);
            InvalidateRect(w,nullptr,FALSE);UpdateWindow(w);
            return 0;
        }
        if (p && msg==WM_PAINT) {
            PAINTSTRUCT ps{};
            auto dc=BeginPaint(w,&ps);
            auto bi=pixels::info(p->page);
            bi.bmiHeader.biHeight=-height;
            SetDIBitsToDevice(dc,0,0,width,height,0,0,0,height,p->page.bgra.data()+size_t(p->offset)*width*4,&bi,DIB_RGB_COLORS);
            EndPaint(w,&ps);return 0;
        }
        return DefWindowProcW(w,msg,wp,lp);
    }
    bool wait(HWND w,int target) {
        auto deadline=GetTickCount64()+3800;
        while (GetTickCount64()<deadline) {
            MSG msg{};
            while (PeekMessageW(&msg,w,0,0,PM_REMOVE)) DispatchMessageW(&msg);
            if (!IsWindow(w)) return false;
            stream.consume(result);
            if (result.height>=target) return result.height==target;
            MsgWaitForMultipleObjects(0,nullptr,FALSE,20,QS_ALLINPUT);
        }
        return false;
    }
};
}
int scrollDocument() {
    Document doc;
    auto inst=GetModuleHandleW(nullptr);
    WNDCLASSW cls{};
    cls.hInstance=inst;cls.lpfnWndProc=Document::proc;cls.lpszClassName=L"Lefty.Test.Nested";
    if (!RegisterClassW(&cls)) return 1;
    cls.lpszClassName=L"Lefty.Test.Document";
    cls.hbrBackground=GetStockBrush(WHITE_BRUSH);
    cls.lpfnWndProc=DefWindowProcW;
    if (!RegisterClassW(&cls)) return 2;
    auto frame=CreateWindowExW(WS_EX_TOOLWINDOW,cls.lpszClassName,L"Lefty · Scroll regression",WS_POPUP|WS_CLIPCHILDREN,
        30,40,880,510,nullptr,nullptr,inst,nullptr);
    if (!frame) return 3;
    auto child=CreateWindowExW(0,L"Lefty.Test.Nested",L"",WS_CHILD|WS_VISIBLE,50,120,width,height,frame,nullptr,inst,&doc);
    if (!child) return 4;
    CreateWindowExW(0,L"STATIC",L"Lefty     /     Scrolling document     /     Synthetic data only",WS_CHILD|WS_VISIBLE,50,48,650,28,frame,nullptr,inst,nullptr);
    SetWindowPos(frame,HWND_TOP,0,0,0,0,SWP_SHOWWINDOW|SWP_NOSIZE|SWP_NOMOVE);
    SetForegroundWindow(frame);SetFocus(child);
    UpdateWindow(frame);UpdateWindow(child);
    auto deadline=GetTickCount64()+12000;
    while (IsWindow(frame) && GetTickCount64()<deadline) {
        MSG msg{};
        while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
        MsgWaitForMultipleObjects(0,nullptr,FALSE,15,QS_ALLINPUT);
    }
    return 0;
}
bool exerciseSelection(HWND frame,HWND child,const media::Frame& expected);
bool scrollEndToEnd() {
    wchar_t exe[32768]{};
    if (!GetModuleFileNameW(nullptr,exe,32768)) return false;
    auto command=std::wstring(L"\"")+exe+L"\" --scroll-document";
    STARTUPINFOW info{};info.cb=sizeof(info);info.dwFlags=STARTF_USESHOWWINDOW;info.wShowWindow=SW_HIDE;
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(exe,command.data(),nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,nullptr,&info,&pi)) return false;
    CloseHandle(pi.hThread);
    HWND frame{},child{};
    for (int i=0;i<100 && !child;++i) {
        Sleep(20);
        for (HWND h=nullptr;(h=FindWindowExW(nullptr,h,L"Lefty.Test.Document",nullptr));) {
            DWORD pid{}; GetWindowThreadProcessId(h,&pid);
            if (pid==pi.dwProcessId && IsWindowVisible(h)) {
                frame=h;child=FindWindowExW(h,nullptr,L"Lefty.Test.Nested",nullptr);break;
            }
        }
    }
    Document doc;
    bool ok=frame && child && exerciseSelection(frame,child,doc.page);
    DWORD pid{};
    if (frame && GetWindowThreadProcessId(frame,&pid) && pid==pi.dwProcessId) PostMessageW(frame,WM_CLOSE,0,0);
    WaitForSingleObject(pi.hProcess,1500);
    CloseHandle(pi.hProcess);
    return ok;
}
bool scrollFixture() {
    Document doc;
    WNDCLASSW cls{};
    cls.hInstance=GetModuleHandleW(nullptr);
    cls.lpfnWndProc=Document::proc;
    cls.lpszClassName=L"Lefty.Native.ScrollFixture";
    if (!RegisterClassW(&cls)) return false;
    auto w=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,cls.lpszClassName,L"Lefty · Synthetic scroll",
        WS_POPUP,40,48,width,height,nullptr,nullptr,cls.hInstance,&doc);
    if (!w) return false;
    SetWindowPos(w,HWND_TOP,0,0,0,0,SWP_SHOWWINDOW|SWP_NOACTIVATE|SWP_NOSIZE|SWP_NOMOVE);
    UpdateWindow(w);
    doc.stream.start(w,{nullptr,w,{}},false);
    bool ok=doc.wait(w,height);
    for (int i=1;i<=steps && ok;++i) {
        // Direct window message to the owned test window only. No system input injection.
        SendMessageW(w,WM_MOUSEWHEEL,MAKEWPARAM(0,-WHEEL_DELTA),0);
        ok=doc.wait(w,height+stride*i);
    }
    doc.stream.stop();
    DestroyWindow(w);
    int mismatches=0;
    if (doc.result.width==width && doc.result.height==doc.page.height) {
        for (size_t i=0;i<doc.result.bgra.size();i+=4)
            if (memcmp(&doc.result.bgra[i],&doc.page.bgra[i],3)) ++mismatches;
    } else ok=false;
    std::printf("WGC fixture %dx%d expected=%dx%d accepted=%zu mismatch=%d partial=%d interrupted=%d\n",
        doc.result.width,doc.result.height,width,doc.page.height,doc.stream.stitched,mismatches,
        doc.stream.partial,doc.stream.unavailable());
    return ok && !mismatches && doc.stream.stitched==steps;
}
}
