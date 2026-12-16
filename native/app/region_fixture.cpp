#include "../media/media.h"
#include <objbase.h>
#include <windowsx.h>
#include <thread>
#include <cstdio>
#include <dwmapi.h>

namespace lefty {
namespace {
constexpr RECT area{53,64,372,245};
LRESULT CALLBACK testSurface(HWND w,UINT m,WPARAM wp,LPARAM lp) noexcept {
    if (m==WM_ERASEBKGND) return 1;
    if (m==WM_TIMER) { InvalidateRect(w,nullptr,FALSE);return 0; }
    if (m==WM_PAINT) {
        PAINTSTRUCT paint{};
        auto dc=BeginPaint(w,&paint);
        RECT r{};GetClientRect(w,&r);
        HDC buf=CreateCompatibleDC(dc);
        auto bitmap=CreateCompatibleBitmap(dc,r.right,r.bottom);
        auto previous=SelectObject(buf,bitmap);
        auto band=[&](RECT rect,COLORREF color){
            SetDCBrushColor(buf,color);FillRect(buf,&rect,GetStockBrush(DC_BRUSH));
        };
        unsigned pulse=static_cast<unsigned>(GetTickCount64()/4%174)+25;
        band(r,RGB(0,12,255));
        band(area,RGB(32,pulse,12));
        band({area.left,area.top,area.right,area.top+90},RGB(210,pulse,12));
        BitBlt(dc,0,0,r.right,r.bottom,buf,0,0,SRCCOPY);
        SelectObject(buf,previous);DeleteObject(bitmap);DeleteDC(buf);
        EndPaint(w,&paint);return 0;
    }
    return DefWindowProcW(w,m,wp,lp);
}
}
// Window capture only, no monitor, microphone, file chooser or desktop input.
int regionFixture() {
    wchar_t dir[32768]{};
    auto n=GetFullPathNameW(L"artifacts\\native",32768,dir,nullptr);
    if (!n || n>=32768) return 25;
    auto path=std::wstring(dir)+L"\\region-"+std::to_wstring(GetCurrentProcessId())+L".mp4";
    WNDCLASSW cls{};
    cls.hInstance=GetModuleHandleW(nullptr);cls.lpszClassName=L"Lefty.Native.RegionTest";cls.lpfnWndProc=testSurface;
    if (!RegisterClassW(&cls)) return 26;
    POINT mouse{};GetCursorPos(&mouse);
    int x=mouse.x<500?GetSystemMetrics(SM_CXSCREEN)-470:15;
    HWND w=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,cls.lpszClassName,L"Lefty region check",
        WS_POPUP,x,40,440,312,nullptr,nullptr,cls.hInstance,nullptr);
    if (!w) return 27;
    SetWindowPos(w,HWND_TOP,0,0,0,0,SWP_SHOWWINDOW|SWP_NOACTIVATE|SWP_NOSIZE|SWP_NOMOVE);
    SetTimer(w,1,32,nullptr);
    UpdateWindow(w);DwmFlush();
    std::atomic_bool done{},finish{};
    HRESULT result=E_FAIL;
    std::jthread capture([&](std::stop_token stop) {
        auto hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
        if (SUCCEEDED(hr)) {
            media::Recording settings{};
            settings.maxSeconds=1;
            result=media::record({nullptr,w,area},path,24,finish,stop,media::Audio::Silent,nullptr,&settings);
            CoUninitialize();
        }
        done=true;
    });
    const auto deadline=GetTickCount64()+15000;
    while (!done.load()) {
        MSG m{};
        while (PeekMessageW(&m,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&m);
        if (!IsWindow(w) || GetTickCount64()>deadline) capture.request_stop();
        MsgWaitForMultipleObjects(0,nullptr,FALSE,12,QS_ALLINPUT);
    }
    capture.join();
    DestroyWindow(w);
    std::printf("region fixture hr=%08lX source=440x312 selection=53,64 319x181\n",result);
    return result==S_OK?0:28;
}
}
