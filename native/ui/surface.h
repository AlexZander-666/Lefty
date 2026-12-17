#pragma once
#include <windows.h>
#include <dwmapi.h>

#pragma comment(lib, "dwmapi.lib")

namespace lefty::surface {
// Radii and bounds are in device pixels, just like DRAWITEMSTRUCT::rcItem.
inline COLORREF mix(COLORREF base,COLORREF tint,int percent) {
    auto channel=[percent](int a,int b) { return (a*(100-percent)+b*percent+50)/100; };
    return RGB(channel(GetRValue(base),GetRValue(tint)),channel(GetGValue(base),GetGValue(tint)),
               channel(GetBValue(base),GetBValue(tint)));
}

inline void panel(HWND hwnd,bool dark,bool contrast) {
    BOOL useDark=dark && !contrast;
    auto corner=DWMWCP_ROUND;
    auto material=contrast ? DWMSBT_NONE : DWMSBT_TRANSIENTWINDOW;
    DwmSetWindowAttribute(hwnd,DWMWA_USE_IMMERSIVE_DARK_MODE,&useDark,sizeof(useDark));
    DwmSetWindowAttribute(hwnd,DWMWA_WINDOW_CORNER_PREFERENCE,&corner,sizeof(corner));
    DwmSetWindowAttribute(hwnd,DWMWA_SYSTEMBACKDROP_TYPE,&material,sizeof(material));
}

// Borderless popups can lack a DWM frame. Keep their hit region rounded
// even when the compositor cannot supply the requested corner treatment.
inline void corners(HWND hwnd,int width,int height,int radius) {
    if (width<=0 || height<=0 || radius<=0) return;
    auto shape=CreateRoundRectRgn(0,0,width+1,height+1,2*radius,2*radius);
    if (shape && !SetWindowRgn(hwnd,shape,FALSE)) DeleteObject(shape);
}

inline void roundBox(HDC dc,RECT bounds,int radius,COLORREF color) {
    auto pen=SelectObject(dc,GetStockObject(NULL_PEN));
    auto brush=SelectObject(dc,GetStockObject(DC_BRUSH));
    auto previous=SetDCBrushColor(dc,color);
    RoundRect(dc,bounds.left,bounds.top,bounds.right,bounds.bottom,2*radius,2*radius);
    SetDCBrushColor(dc,previous);
    SelectObject(dc,brush);
    SelectObject(dc,pen);
}

inline void outline(HDC dc,RECT bounds,int radius,COLORREF color,int thickness=1) {
    auto pen=SelectObject(dc,GetStockObject(DC_PEN));
    auto brush=SelectObject(dc,GetStockObject(NULL_BRUSH));
    auto previous=SetDCPenColor(dc,color);
    for (int i=0;i<thickness && !IsRectEmpty(&bounds);++i) {
        RoundRect(dc,bounds.left,bounds.top,bounds.right,bounds.bottom,2*radius,2*radius);
        InflateRect(&bounds,-1,-1);
        if (radius>1) --radius;
    }
    SetDCPenColor(dc,previous);
    SelectObject(dc,brush);
    SelectObject(dc,pen);
}
}
