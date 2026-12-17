#include "recognition.h"
#include "capture.h"
#include "panel.h"
#include "../ui/icons.h"
#include <algorithm>
#include <windowsx.h>

namespace lefty {
namespace {
struct Recognition : Panel {
    const std::wstring& output;
    bool voice;
    Recognition(bool english,DWORD palette,bool speech,const std::wstring& value)
        :output(value),voice(speech) {en=english;theme=palette;}
    void layout(int scale,const RECT* suggested=nullptr) {
        MONITORINFO info{sizeof(info)};
        GetMonitorInfoW(suggested?MonitorFromRect(suggested,MONITOR_DEFAULTTONEAREST):
            MonitorFromWindow(win,MONITOR_DEFAULTTONEAREST),&info);
        auto area=info.rcWork;
        dpi=std::max(1,std::min({scale,static_cast<int>((area.right-area.left)*96/496),
            static_cast<int>((area.bottom-area.top)*96/316)}));
        style(1401,1402);
        int width=px(496),height=px(316);
        int x=suggested?suggested->left:(area.left+area.right-width)/2;
        int y=suggested?suggested->top:(area.top+area.bottom-height)/2;
        SetWindowPos(win,nullptr,std::clamp<int>(x,area.left,area.right-width),
            std::clamp<int>(y,area.top,area.bottom-height),width,height,
            SWP_NOACTIVATE|SWP_NOZORDER|SWP_FRAMECHANGED);
        surface::corners(win,width,height,px(14));
        auto place=[&](int id,int left,int top,int w,int h) {
            SetWindowPos(GetDlgItem(win,id),nullptr,px(left),px(top),px(w),px(h),
                SWP_NOACTIVATE|SWP_NOZORDER|SWP_NOREDRAW);
        };
        place(1401,62,14,412,28);
        place(1402,62,44,412,32);
        place(1400,34,92,428,140);
        auto edit=GetDlgItem(win,1400);
        ShowScrollBar(edit,SB_VERT,FALSE);
        RECT textArea{};
        SendMessageW(edit,EM_GETRECT,0,reinterpret_cast<LPARAM>(&textArea));
        auto dc=GetDC(edit);
        auto old=SelectObject(dc,body);
        TEXTMETRICW metrics{};
        bool measured=GetTextMetricsW(dc,&metrics)!=FALSE;
        SelectObject(dc,old);
        ReleaseDC(edit,dc);
        if (!measured || SendMessageW(edit,EM_GETLINECOUNT,0,0)*metrics.tmHeight>textArea.bottom-textArea.top)
            ShowScrollBar(edit,SB_VERT,TRUE);
        place(IDCANCEL,276,264,84,34);
        place(IDOK,368,264,106,34);
        RedrawWindow(win,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    void paint(HDC dc) const {
        paintPanel(dc);
        ui::icons::glyph(dc,voice?ui::Action::Voice:ui::Action::Capture,px(22),px(24),px(29),ink);
        RECT field{px(22),px(80),px(474),px(244)};
        surface::roundBox(dc,field,px(11),layer);
        surface::outline(dc,field,px(11),contrast?ink:surface::mix(layer,edge,40));
    }
    static INT_PTR CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        auto self=reinterpret_cast<Recognition*>(GetWindowLongPtrW(w,DWLP_USER));
        if (msg==WM_INITDIALOG) {
            self=reinterpret_cast<Recognition*>(lp);
            self->win=w;
            SetWindowLongPtrW(w,DWLP_USER,lp);
            SetWindowLongPtrW(w,GWL_STYLE,GetWindowLongPtrW(w,GWL_STYLE)&~WS_CAPTION);
            auto edit=GetDlgItem(w,1400);
            SetWindowLongPtrW(edit,GWL_EXSTYLE,GetWindowLongPtrW(edit,GWL_EXSTYLE)&~WS_EX_CLIENTEDGE);
            SetWindowLongPtrW(edit,GWL_STYLE,GetWindowLongPtrW(edit,GWL_STYLE)&~WS_BORDER);
            auto heading=self->voice?self->tr(L"听写结果",L"Dictation"):self->tr(L"识别结果",L"Recognized text");
            SetWindowTextW(w,heading);
            SetDlgItemTextW(w,1401,heading);
            SetDlgItemTextW(w,1402,self->voice?
                self->tr(L"原输入位置已变化。请核对后复制，草稿已保留。",L"The insertion point changed. Review and copy your text."):
                self->tr(L"可选中部分文字复制，或复制下方全部内容。",L"Select a passage to copy, or copy the full text below."));
            SetWindowTextW(edit,self->output.c_str());
            SetDlgItemTextW(w,IDOK,self->tr(L"复制全部",L"Copy all"));
            SetDlgItemTextW(w,IDCANCEL,self->tr(L"关闭",L"Close"));
            self->layout(GetDpiForWindow(w));
            return TRUE;
        }
        if (!self) return FALSE;
        switch (msg) {
        case WM_DPICHANGED: self->layout(HIWORD(wp),reinterpret_cast<RECT*>(lp));return TRUE;
        case WM_SETTINGCHANGE: case WM_SYSCOLORCHANGE: {
            RECT current{};GetWindowRect(w,&current);
            self->layout(GetDpiForWindow(w),&current);return TRUE;
        }
        case WM_LBUTTONDOWN:
            if (GET_Y_LPARAM(lp)<self->px(80)) SendMessageW(w,WM_NCLBUTTONDOWN,HTCAPTION,GetMessagePos());
            return TRUE;
        case WM_ERASEBKGND:return TRUE;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            self->paint(BeginPaint(w,&ps));EndPaint(w,&ps);return TRUE;
        }
        case WM_PRINTCLIENT:self->paint(reinterpret_cast<HDC>(wp));return TRUE;
        case WM_DRAWITEM:self->button(*reinterpret_cast<DRAWITEMSTRUCT*>(lp));return TRUE;
        case WM_CTLCOLORSTATIC: case WM_CTLCOLOREDIT: {
            auto dc=reinterpret_cast<HDC>(wp);
            auto id=GetDlgCtrlID(reinterpret_cast<HWND>(lp));
            SetTextColor(dc,id==1402?self->muted:self->ink);
            auto color=id==1400?self->layer:self->paper;
            SetBkColor(dc,color);SetDCBrushColor(dc,color);
            return reinterpret_cast<INT_PTR>(GetStockBrush(DC_BRUSH));
        }
        case WM_COMMAND:
            if (LOWORD(wp)==IDOK) {
                if (!clipboard(w,CF_UNICODETEXT,self->output.c_str(),(self->output.size()+1)*sizeof(wchar_t))) {
                    SetDlgItemTextW(w,1402,self->tr(L"剪贴板忙，请再试一次。",L"Clipboard busy. Please try again."));
                    return TRUE;
                }
            } else if (LOWORD(wp)!=IDCANCEL) return FALSE;
            EndDialog(w,LOWORD(wp));return TRUE;
        }
        return FALSE;
    }
};
}
void showRecognition(HWND owner,bool english,DWORD theme,bool voice,const std::wstring& text) {
    Recognition panel(english,theme,voice,text);
    DialogBoxParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(203),owner,Recognition::proc,reinterpret_cast<LPARAM>(&panel));
}
bool checkRecognition(HWND owner,bool(*render)(HWND,int)) {
    for (int i=0;i<6;++i) {
        std::wstring sample=i<3?L"周五下午三点，和设计组讨论下周的演示。":L"Review the demo with the design team on Friday at 3 pm.";
        Recognition panel(i>=3,i%3,i%2==0,sample);
        auto w=CreateDialogParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(203),owner,Recognition::proc,reinterpret_cast<LPARAM>(&panel));
        if (!w) return false;
        auto edit=GetDlgItem(w,1400);
        bool ok=!IsWindowVisible(w) && GetWindowTextLengthW(edit)==static_cast<int>(sample.size()) &&
            (GetWindowLongPtrW(edit,GWL_STYLE)&ES_READONLY) && (!render || render(w,2030+i));
        DestroyWindow(w);
        if (!ok) return false;
    }
    return true;
}
}
