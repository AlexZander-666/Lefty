#pragma once
#include <windows.h>
#include <windowsx.h>
#include "../ui/surface.h"

namespace lefty {
// Opaque GDI fields stay legible even when Windows turns off backdrop
// effects. Tint only the two surfaces, never the glyphs or the edit text.
constexpr COLORREF panelPaper(DWORD theme) {
    return theme==1?RGB(35,39,48):theme==2?RGB(247,243,232):RGB(244,248,253);
}
constexpr COLORREF panelLayer(DWORD theme) {
    return theme==1?RGB(48,54,65):theme==2?RGB(255,253,247):RGB(255,255,255);
}
constexpr COLORREF panelEdge(DWORD theme) {
    return theme==1?RGB(83,94,112):theme==2?RGB(209,196,171):RGB(190,204,220);
}

// Shared typography and owner-drawn controls for the small modal panels.
struct Panel {
    bool en{},contrast{};
    int dpi=96;
    DWORD theme{};
    HWND win{};
    HBRUSH brush{};
    HFONT title{},body{},minor{};
    COLORREF paper{},layer{},ink{},muted{},edge{},accent{},onAccent{};
    Panel()=default;
    Panel(const Panel&)=delete;
    Panel& operator=(const Panel&)=delete;
    ~Panel(){DeleteObject(brush);DeleteObject(title);DeleteObject(body);DeleteObject(minor);}
    int px(int n) const {return MulDiv(n,dpi,96);}
    const wchar_t* tr(const wchar_t* zh,const wchar_t* english) const {return en?english:zh;}
    void style(int titleId=1500,int noteId=1506,int subtitleId=1507) {
        HIGHCONTRASTW high{sizeof(high)};
        contrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(high),&high,0) && (high.dwFlags&HCF_HIGHCONTRASTON);
        const bool dark=theme==1,warm=theme==2;
        paper=panelPaper(theme);
        layer=panelLayer(theme);
        ink=dark?RGB(244,244,244):warm?RGB(48,45,38):RGB(32,32,32);
        muted=dark?RGB(189,189,189):warm?RGB(102,95,82):RGB(99,99,99);
        edge=panelEdge(theme);
        accent=ink;onAccent=paper;
        if (contrast) {
            paper=layer=GetSysColor(COLOR_WINDOW);
            ink=muted=edge=GetSysColor(COLOR_WINDOWTEXT);
            accent=GetSysColor(COLOR_HIGHLIGHT);onAccent=GetSysColor(COLOR_HIGHLIGHTTEXT);
        }
        surface::panel(win,dark,contrast);
        DeleteObject(brush);
        brush=CreateSolidBrush(paper);
        auto font=[&](int size,int weight) {
            return CreateFontW(-px(size),0,0,0,weight,0,0,0,DEFAULT_CHARSET,0,0,CLEARTYPE_QUALITY,0,
                en?L"Segoe UI":L"Microsoft YaHei UI");
        };
        auto heading=font(19,FW_SEMIBOLD),normal=font(14,FW_NORMAL),detailFace=font(13,FW_NORMAL);
        for (auto h=GetWindow(win,GW_CHILD);h;h=GetWindow(h,GW_HWNDNEXT)) {
            int id=GetDlgCtrlID(h);
            HFONT face=id==titleId?heading:id==noteId || id==subtitleId?detailFace:normal;
            SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(face),FALSE);
        }
        DeleteObject(title);DeleteObject(body);DeleteObject(minor);
        title=heading;body=normal;minor=detailFace;
    }
    static void block(HDC dc,RECT area,COLORREF color) {
        SetDCBrushColor(dc,color);
        FillRect(dc,&area,GetStockBrush(DC_BRUSH));
    }
    void paintPanel(HDC dc) const {
        RECT area{};
        GetClientRect(win,&area);
        block(dc,area,paper);
        surface::outline(dc,area,px(14),contrast?ink:surface::mix(edge,paper,22));
        if (!contrast) {
            RECT badge{px(16),px(18),px(57),px(59)};
            surface::roundBox(dc,badge,px(12),layer);
            surface::outline(dc,badge,px(12),surface::mix(layer,edge,28));
        }
    }
    void text(HDC dc,RECT bounds,const wchar_t* value,COLORREF color,UINT alignment=DT_LEFT) const {
        auto old=SelectObject(dc,body);
        SetTextColor(dc,color);SetBkMode(dc,TRANSPARENT);
        DrawTextW(dc,value,-1,&bounds,alignment|DT_NOPREFIX|DT_SINGLELINE|DT_END_ELLIPSIS|DT_VCENTER);
        SelectObject(dc,old);
    }
    void button(const DRAWITEMSTRUCT& d) const {
        bool primary=d.CtlID==IDOK,down=(d.itemState&ODS_SELECTED)!=0;
        auto fg=primary?onAccent:ink;
        block(d.hDC,d.rcItem,paper);
        const auto fill=primary?accent:layer;
        surface::roundBox(d.hDC,d.rcItem,px(9),down && !contrast?surface::mix(fill,fg,12):fill);
        if (!primary) surface::outline(d.hDC,d.rcItem,px(9),contrast?ink:surface::mix(layer,edge,40));
        wchar_t caption[64]{};
        GetWindowTextW(d.hwndItem,caption,64);
        RECT r=d.rcItem;
        if (down) OffsetRect(&r,0,px(1));
        text(d.hDC,r,caption,fg,DT_CENTER);
        if (d.itemState&ODS_FOCUS) {
            r=d.rcItem;InflateRect(&r,-px(3),-px(3));
            surface::outline(d.hDC,r,px(6),fg);
        }
    }
};
}
