#pragma once
#include "../media/media.h"
#include <algorithm>
#include <cmath>
#include <cstring>
#include <limits>
namespace lefty::pixels {
using media::Frame;
inline bool valid(const Frame& f) {
    return f.width>0 && f.height>0 && f.width<=16384 && f.height<=32768 &&
        size_t(f.width)*f.height<=48000000 && f.bgra.size()==size_t(f.width)*f.height*4;
}
inline Frame crop(const Frame& src,RECT r) {
    if (!valid(src) || r.left<0 || r.top<0 || r.right>src.width || r.bottom>src.height ||
        r.left>=r.right || r.top>=r.bottom) return {};
    Frame out{{},r.right-r.left,r.bottom-r.top};
    size_t stride=size_t(out.width)*4;
    out.bgra.resize(stride*out.height);
    for (int y=0;y<out.height;++y)
        memcpy(out.bgra.data()+stride*y,src.bgra.data()+(size_t(y+r.top)*src.width+r.left)*4,stride);
    return out;
}
inline BITMAPINFO info(const Frame& f) {
    BITMAPINFO b{};
    auto& h=b.bmiHeader;
    h.biSize=sizeof(h);
    h.biWidth=f.width;
    h.biHeight=-f.height;
    h.biPlanes=1;
    h.biBitCount=32;
    h.biCompression=BI_RGB;
    return b;
}
inline void draw(HDC dc,const Frame& f,RECT dest) {
    if (!valid(f)) return;
    auto b=info(f);
    SetStretchBltMode(dc,HALFTONE);
    SetBrushOrgEx(dc,0,0,nullptr);
    StretchDIBits(dc,dest.left,dest.top,dest.right-dest.left,dest.bottom-dest.top,0,0,
        f.width,f.height,f.bgra.data(),&b,DIB_RGB_COLORS,SRCCOPY);
}
inline RECT rect(POINT a,POINT b) {
    return {std::min(a.x,b.x),std::min(a.y,b.y),std::max(a.x,b.x),std::max(a.y,b.y)};
}
struct Mark {
    int tool{};
    std::vector<POINT> points;
    std::wstring text;
    DWORD color{0xffff4938};
    int width{3};
    int number{1};
};
inline void mark(Frame& f,const Mark& m) {
    if (!valid(f) || m.points.empty()) return;
    auto set=[&](int x,int y,DWORD color) {
        if (x>=0 && y>=0 && x<f.width && y<f.height)
            memcpy(f.bgra.data()+4*(size_t(y)*f.width+x),&color,4);
    };
    int radius=std::clamp(m.width,1,18)/2;
    auto dot=[&](int x,int y) {
        for (int j=-radius;j<=radius;++j) for (int k=-radius;k<=radius;++k)
            if (j*j+k*k<=radius*radius+1) set(x+j,y+k,m.color);
    };
    auto line=[&](POINT a,POINT b) {
        int n=std::max(1L,std::max(abs(b.x-a.x),abs(b.y-a.y)));
        for (int i=0;i<=n;++i) {
            int x=a.x+(b.x-a.x)*i/n, y=a.y+(b.y-a.y)*i/n;
            dot(x,y);
        }
    };
    POINT a=m.points.front(),b=m.points.back();
    RECT r=rect(a,b);
    if (m.tool=='B') {
        line(a,{a.x,b.y}); line({a.x,b.y},b); line(b,{b.x,a.y}); line({b.x,a.y},a);
    } else if (m.tool=='E') {
        double rx=(r.right-r.left)*.5,ry=(r.bottom-r.top)*.5;
        int steps=std::max(8,static_cast<int>(std::ceil(7*std::max(rx,ry))));
        for (int i=0;i<steps;++i) {
            double t=6.283185307179586*i/steps;
            dot(r.left+static_cast<int>(std::round(rx+rx*cos(t))),r.top+static_cast<int>(std::round(ry+ry*sin(t))));
        }
    } else if (m.tool=='H') {
        for (int y=r.top;y<=r.bottom;++y) for(int x=r.left;x<=r.right;++x) {
            auto p=f.bgra.data()+4*(size_t(y)*f.width+x);
            for (int i=0;i<3;++i) p[i]=static_cast<BYTE>((3*p[i]+((m.color>>(8*i))&255)*2)/5);
        }
    } else if (m.tool=='A') {
        line(a,b);
        double angle=atan2(double(b.y-a.y),double(b.x-a.x));
        for (double t:{angle+.48,angle-.48})
            line(b,{b.x-static_cast<LONG>(18*cos(t)),b.y-static_cast<LONG>(18*sin(t))});
    } else if (m.tool=='P') {
        dot(a.x,a.y);
        for (size_t i=1;i<m.points.size();++i) line(m.points[i-1],m.points[i]);
    } else if (m.tool=='M' || m.tool=='X') {
        r.left=std::clamp(r.left,0L,static_cast<LONG>(f.width));
        r.top=std::clamp(r.top,0L,static_cast<LONG>(f.height));
        r.right=std::clamp(r.right,-1L,f.width-1L)+1;
        r.bottom=std::clamp(r.bottom,-1L,f.height-1L)+1;
        for (int y=r.top;y<r.bottom;y+=12) for (int x=r.left;x<r.right;x+=12) {
            DWORD color=0xff151515;
            if (m.tool=='M') memcpy(&color,f.bgra.data()+4*(size_t(y)*f.width+x),4);
            for (int j=y;j<std::min(r.bottom,y+12L);++j)
                for (int i=x;i<std::min(r.right,x+12L);++i) set(i,j,color);
        }
    } else if (m.tool=='N' || (m.tool=='T' && !m.text.empty())) {
        auto bi=info(f);
        // Both the ellipse and the clipped DrawText call fit in a 31px box.
        // Keep the full surface for arbitrary text (fallback fonts and overhang).
        RECT area{0,0,f.width,f.height};
        if (m.tool=='N') {
            if (a.x<0 || a.y<0 || a.x>=f.width || a.y>=f.height) return;
            RECT box{a.x-15,a.y-15,a.x+16,a.y+16};
            if (!IntersectRect(&area,&area,&box)) return;
            bi.bmiHeader.biWidth=area.right-area.left;
            bi.bmiHeader.biHeight=area.top-area.bottom;
        }
        void* bits{};
        auto dc=CreateCompatibleDC(nullptr);
        auto bitmap=CreateDIBSection(dc,&bi,DIB_RGB_COLORS,&bits,nullptr,0);
        if (dc && bitmap && bits) {
            auto old=SelectObject(dc,bitmap);
            auto transfer=[&](bool readback) {
                const size_t width=size_t(area.right-area.left)*4;
                for (int y=area.top;y<area.bottom;++y) {
                    auto row=f.bgra.data()+4*(size_t(y)*f.width+area.left);
                    auto tile=static_cast<BYTE*>(bits)+width*(y-area.top);
                    if (readback) memcpy(row,tile,width);
                    else memcpy(tile,row,width);
                }
            };
            transfer(false);
            auto font=CreateFontW(m.tool=='N'?-18:-(20+m.width*2),0,0,0,FW_BOLD,0,0,0,DEFAULT_CHARSET,0,0,ANTIALIASED_QUALITY,0,L"Segoe UI");
            auto before=SelectObject(dc,font);
            SetBkMode(dc,TRANSPARENT);
            auto color=RGB((m.color>>16)&255,(m.color>>8)&255,m.color&255);
            SetTextColor(dc,color);
            if (m.tool=='N') {
                RECT box{a.x-15-area.left,a.y-15-area.top,a.x+16-area.left,a.y+16-area.top};
                auto pen=SelectObject(dc,GetStockObject(NULL_PEN));
                auto brush=SelectObject(dc,GetStockObject(DC_BRUSH));
                SetDCBrushColor(dc,color);
                Ellipse(dc,box.left,box.top,box.right,box.bottom);
                SetTextColor(dc,RGB(255,255,255));
                wchar_t value[12]{};
                swprintf_s(value,L"%d",m.number);
                DrawTextW(dc,value,-1,&box,DT_SINGLELINE|DT_CENTER|DT_VCENTER);
                SelectObject(dc,brush);SelectObject(dc,pen);
            } else TextOutW(dc,a.x,a.y,m.text.c_str(),static_cast<int>(m.text.size()));
            GdiFlush();
            transfer(true);
            SelectObject(dc,before);
            DeleteObject(font);
            SelectObject(dc,old);
        }
        DeleteObject(bitmap);
        DeleteDC(dc);
    }
}

// The immutable base also serves as the preview until the first annotation.
// All readers, including OCR and export, must see the same composed pixels.
class Overlay {
    Frame rendered;
public:
    const Frame& image(const Frame& base) const noexcept {
        return rendered.bgra.empty()?base:rendered;
    }
    Frame& edit(const Frame& base) {
        if (rendered.bgra.empty()) rendered=base;
        return rendered;
    }
    void replay(const Frame& base,const std::vector<Mark>& marks) {
        if (marks.empty()) {rendered={};return;}
        rendered=base;
        for (const auto& m:marks) mark(rendered,m);
    }
};
}
