#include "devices.h"
#include "settings.h"
#include "services.h"
#include "panel.h"
#include "../ui/icons.h"
#include <windowsx.h>
#include <algorithm>
#include <cstdio>

namespace lefty {
namespace {
struct DevicePanel : Panel {
    bool voice{},testing{},ready{};
    int lastFormat=-1;
    RecordingOptions recording;
    VoiceOptions speech;
    RECT region{};
    std::vector<media::Device> playback,input;
    void label(int id,const wchar_t* zh,const wchar_t* english) {SetDlgItemTextW(win,id,tr(zh,english));}
    HWND field(int i) const {return GetDlgItem(win,1510+i);}
    int choice(int i) const {return ComboBox_GetCurSel(field(i));}
    void sizeDeviceList(int i,const std::vector<media::Device>& list) const {
        auto h=field(i);
        auto dc=GetDC(h);
        if (!dc) return;
        auto old=SelectObject(dc,body);
        int width=px(320);
        for (auto& device:list) {
            SIZE size{};
            if (GetTextExtentPoint32W(dc,device.label.c_str(),static_cast<int>(device.label.size()),&size))
                width=std::max<int>(width,size.cx+px(44));
        }
        SelectObject(dc,old);
        ReleaseDC(h,dc);
        MONITORINFO monitor{sizeof(monitor)};
        if (GetMonitorInfoW(MonitorFromWindow(win,MONITOR_DEFAULTTONEAREST),&monitor))
            width=std::min<int>(width,monitor.rcWork.right-monitor.rcWork.left-px(16));
        SendMessageW(h,CB_SETDROPPEDWIDTH,width,0);
    }
    void fonts() {
        style();
        SendDlgItemMessageW(win,1508,WM_SETFONT,reinterpret_cast<WPARAM>(minor),FALSE);
    }
    void arrange(int scale,const RECT* suggested=nullptr) {
        MONITORINFO monitor{sizeof(monitor)};
        GetMonitorInfoW(suggested?MonitorFromRect(suggested,MONITOR_DEFAULTTONEAREST):
            MonitorFromWindow(win,MONITOR_DEFAULTTONEAREST),&monitor);
        const RECT area=monitor.rcWork;
        // Fit short laptop work areas without dropping the action row.
        dpi=std::max(1,std::min({scale,static_cast<int>((area.right-area.left)*96/496),
            static_cast<int>((area.bottom-area.top)*96/418)}));
        fonts();
        const int width=px(496),height=px(418);
        int x=suggested?suggested->left:(area.left+area.right-width)/2;
        int y=suggested?suggested->top:(area.top+area.bottom-height)/2;
        SetWindowPos(win,nullptr,std::clamp<int>(x,area.left,area.right-width),
            std::clamp<int>(y,area.top,area.bottom-height),width,height,
            SWP_NOACTIVATE|SWP_NOZORDER|SWP_FRAMECHANGED|SWP_NOCOPYBITS);
        surface::corners(win,width,height,px(14));
        auto place=[&](int id,int left,int top,int w,int h) {
            SetWindowPos(GetDlgItem(win,id),nullptr,px(left),px(top),px(w),px(h),
                SWP_NOACTIVATE|SWP_NOZORDER|SWP_NOREDRAW);
        };
        place(1500,62,14,412,28);
        place(1507,62,42,412,21);
        for (int i=1;i<=5;++i) {
            int top=90+(i-1)*42;
            if (voice && i==5) {
                place(1505,22,top,96,32);
                place(1508,122,top,352,32);
                continue;
            }
            place(1500+i,22,top,130,32);
            auto h=field(i);
            SendMessageW(h,CB_SETITEMHEIGHT,0,px(30));
            SendMessageW(h,CB_SETITEMHEIGHT,static_cast<WPARAM>(-1),px(26));
            place(1510+i,154,top,320,225);
        }
        if (!voice) sizeDeviceList(3,playback);
        sizeDeviceList(voice?3:4,input);
        place(1506,40,304,434,40);
        place(1520,22,366,106,34);place(1521,136,366,90,34);
        place(IDCANCEL,294,366,82,34);place(IDOK,384,366,90,34);
        RedrawWindow(win,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    void paint(HDC dc) const {
        paintPanel(dc);
        ui::icons::glyph(dc,voice?ui::Action::VoiceSettings:ui::Action::Record,px(22),px(24),px(29),ink);
        for (int y:{74,350}) block(dc,{px(22),px(y),px(474),px(y)+1},contrast?edge:surface::mix(edge,paper,42));
        auto marker=contrast?ink:!voice?muted:ready?(theme==1?RGB(116,215,173):RGB(23,119,83)):
            (theme==1?RGB(255,194,122):RGB(151,82,15));
        surface::roundBox(dc,{px(23),px(309),px(31),px(317)},px(4),marker);
    }
    void comboRow(HWND h,HDC dc,RECT bounds,int index,bool highlighted) const {
        block(dc,bounds,paper);
        if (highlighted) {
            auto row=bounds;
            InflateRect(&row,-px(2),-px(1));
            surface::roundBox(dc,row,px(7),accent);
        }
        if (index<0) return;
        int count=ComboBox_GetLBTextLen(h,index);
        if (count<=0) return;
        std::wstring value(static_cast<size_t>(count)+1,L'\0');
        ComboBox_GetLBText(h,index,value.data());
        bounds.left+=px(10);bounds.right-=px(10);
        text(dc,bounds,value.c_str(),highlighted?onAccent:ink);
    }
    // Keep the native popup, keyboard navigation, type-ahead and accessible
    // names. Only replace the closed face and the popup's item rendering.
    void comboFace(HWND h,HDC dc) const {
        RECT r{};GetClientRect(h,&r);
        bool enabled=IsWindowEnabled(h)!=FALSE;
        bool focused=GetFocus()==h || ComboBox_GetDroppedState(h);
        block(dc,r,paper);
        if (enabled) surface::roundBox(dc,r,px(8),layer);
        surface::outline(dc,r,px(8),focused?ink:contrast || !enabled?edge:surface::mix(layer,edge,50),
            focused?px(2):1);
        auto fg=enabled?ink:contrast?GetSysColor(COLOR_GRAYTEXT):muted;
        wchar_t value[512]{};
        GetWindowTextW(h,value,static_cast<int>(std::size(value)));
        text(dc,{px(10),0,r.right-px(30),r.bottom},value,fg);
        const int center=r.right-px(16),top=r.bottom/2-px(2);
        for (int i=0;i<4;++i) {
            const int half=px(5-i);
            block(dc,{center-half,top+px(i),center+half,top+px(i+1)},fg);
        }
    }
    static LRESULT CALLBACK comboProc(HWND h,UINT m,WPARAM w,LPARAM l,UINT_PTR id,DWORD_PTR data) noexcept {
        auto& panel=*reinterpret_cast<DevicePanel*>(data);
        if (m==WM_NCDESTROY) RemoveWindowSubclass(h,comboProc,id);
        if (m==WM_ERASEBKGND) return TRUE;
        if (m==WM_PAINT || m==WM_PRINTCLIENT) {
            PAINTSTRUCT ps{};
            HDC dc=m==WM_PAINT?BeginPaint(h,&ps):reinterpret_cast<HDC>(w);
            if (dc) panel.comboFace(h,dc);
            if (m==WM_PAINT) EndPaint(h,&ps);
            return 0;
        }
        auto result=DefSubclassProc(h,m,w,l);
        if (m==WM_SETFOCUS || m==WM_KILLFOCUS || m==WM_ENABLE || m==CB_SETCURSEL)
            InvalidateRect(h,nullptr,FALSE);
        return result;
    }
    void fill(int i,std::initializer_list<const wchar_t*> items,int sel=0) {
        auto h=field(i);
        ComboBox_ResetContent(h);
        for (auto s:items) ComboBox_AddString(h,s);
        ComboBox_SetCurSel(h,sel);
    }
    void endpoints(int i,bool system,const std::wstring& saved={}) {
        auto& list=system?playback:input;
        auto h=field(i);
        fill(i,{tr(L"跟随系统默认设备",L"System default")});
        if (testing) list={{L"fixture",tr(L"合成设备 · 高清音频接口（测试用 USB 声道 1 和 2，立体声）",
            L"Test device · High Definition USB Audio Interface (Channels 1 and 2, Stereo)")}};
        else if (FAILED(media::devices(system,list))) list.clear();
        for (auto& device:list) {
            auto k=ComboBox_AddString(h,device.label.c_str());
            if (device.id==saved) ComboBox_SetCurSel(h,k);
        }
        sizeDeviceList(i,list);
    }
    void update() {
        if (voice) {
            int model=choice(1),language=choice(2);
            bool dual=model==2,nano=model==1 || (dual && language==2);
            ready=testing?model==0:services::voiceReady(nano) && (!dual || services::voiceReady(!nano));
            auto msg=ready?tr(L"组件已就绪。应用设置后即可开始听写。",L"Ready to dictate. Apply your settings to get started."):
                tr(L"缺少语音组件。请选择「安装或修复」，或导入原始 ZIP 和 GGUF 文件。",
                   L"Missing voice files. Install them or import the original ZIP and GGUF files.");
            SetDlgItemTextW(win,1506,msg);
            InvalidateRect(win,nullptr,FALSE);
            return;
        }
        bool movie=choice(1)==0;
        if (!movie) ComboBox_SetCurSel(field(2),0);
        int audio=choice(2);
        EnableWindow(field(2),movie);
        EnableWindow(field(3),movie && (audio==1 || audio==3));
        EnableWindow(field(4),movie && (audio==2 || audio==3));
        if (lastFormat==choice(1)) return;
        lastFormat=choice(1);
        if (movie) {
            fill(5,{tr(L"手动停止（最多 10 分钟）",L"Manual stop (max 10 min)"),L"10 s",L"30 s",L"60 s",L"180 s",L"300 s"});
            label(1506,L"应用后仍可调整选区。点击「开始录制」后倒计时 3 秒。",L"You can adjust the region after applying. Recording starts after a 3-second countdown.");
        } else {
            fill(5,{L"30 s",L"3 s",L"5 s",L"10 s",L"15 s",L"20 s"});
            label(1506,L"动图无声，12 帧/秒，可随时暂停或结束。",L"Silent animation at 12 fps. Pause or stop anytime.");
        }
    }
    void init() {
        SetWindowLongPtrW(win,GWL_STYLE,GetWindowLongPtrW(win,GWL_STYLE)&~WS_CAPTION);
        ShowWindow(voice?field(5):GetDlgItem(win,1508),SW_HIDE);
        arrange(static_cast<int>(GetDpiForWindow(win)));
        for (int i=1;i<=(voice?4:5);++i)
            SetWindowSubclass(field(i),comboProc,1,reinterpret_cast<DWORD_PTR>(this));
        label(IDCANCEL,L"取消",L"Cancel");
        SendMessageW(win,DM_SETDEFID,IDOK,0);
        if (voice) {
            SetWindowTextW(win,tr(L"左助 · 语音设置",L"Lefty · Voice Settings"));
            label(1500,L"语音设置",L"Voice settings");
            label(1507,L"在本机识别语音，录音不会上传。",L"Audio is transcribed on this device.");
            label(1501,L"模型",L"Model");label(1502,L"识别语言",L"Language");
            label(1503,L"麦克风",L"Microphone");label(1504,L"最长录音",L"Time limit");
            label(1505,L"安装目录",L"Install folder");
            fill(1,{L"Qwen3 ASR 0.6B · Q4",L"Cohere Nano · Q8",tr(L"双模型 · 英文使用 Nano",L"Dual · Nano for English")},static_cast<int>(speech.model));
            fill(2,{tr(L"自动",L"Automatic"),L"中文",L"English"},static_cast<int>(speech.language));
            endpoints(3,false,speech.mic);
            fill(4,{L"30 s",L"60 s",L"120 s",L"300 s"},speech.seconds==30?0:speech.seconds==120?2:speech.seconds==300?3:1);
            // services::folder() is the install destination. Existing models
            // may also be read from older Lefty Voice / Zephyr Voice folders.
            SetDlgItemTextW(win,1508,L"%LocalAppData%\\Luobi\\LeftyNativePreview\\Voice");
            label(1520,L"安装或修复",L"Install or repair");
            label(1521,L"导入文件",L"Import files");
            label(IDOK,L"应用",L"Apply");
        } else {
            SetWindowTextW(win,tr(L"左助 · 开录",L"Lefty · Roll Camera"));
            label(1500,L"录屏设置",L"Recording settings");
            auto heading=std::to_wstring(region.right-region.left)+L" × "+std::to_wstring(region.bottom-region.top)+
                tr(L" px     保存至 视频\\Lefty",L" px     Save to Videos\\Lefty");
            SetDlgItemTextW(win,1507,heading.c_str());
            label(1501,L"格式",L"Format");label(1502,L"声音",L"Audio");
            label(1503,L"系统声音",L"Playback");label(1504,L"麦克风",L"Microphone");
            label(1505,L"录制时长",L"Duration");
            int format=recording.ext==L"gif"?1:recording.ext==L"apng"?2:recording.ext==L"webp"?3:0;
            fill(1,{L"MP4   H.264  ·  24 fps",L"GIF",L"APNG",L"WebP"},format);
            fill(2,{tr(L"无声",L"Silent"),tr(L"系统声音",L"System audio"),tr(L"麦克风",L"Microphone"),tr(L"系统声音和麦克风",L"System and microphone")},static_cast<int>(recording.audio));
            endpoints(3,true,recording.devices.systemId);endpoints(4,false,recording.devices.microphoneId);
            ShowWindow(GetDlgItem(win,1520),SW_HIDE);
            ShowWindow(GetDlgItem(win,1521),SW_HIDE);
            label(IDOK,L"应用设置",L"Apply");
        }
        update();
        if (!voice) {
            constexpr unsigned limits[][6]{{0,10,30,60,180,300},{30,3,5,10,15,20}};
            for (int i=0;i<6;++i) if (limits[choice(1)!=0][i]==recording.devices.maxSeconds)
                ComboBox_SetCurSel(field(5),i);
        }
    }
    std::wstring selected(int i,const std::vector<media::Device>& list) const {
        auto index=choice(i);
        return index>0 && static_cast<size_t>(index)<=list.size()?list[index-1].id:std::wstring{};
    }
    void apply() {
        if (voice) {
            speech.model=choice(1);speech.language=choice(2);
            speech.mic=selected(3,input);
            constexpr DWORD limits[]{30,60,120,300};
            speech.seconds=limits[std::clamp(choice(4),0,3)];
        } else {
            constexpr auto formats=std::array{L"mp4",L"gif",L"apng",L"webp"};
            recording.ext=formats[std::clamp(choice(1),0,3)];
            recording.audio=static_cast<media::Audio>(std::clamp(choice(2),0,3));
            auto& devices=recording.devices;
            devices.systemId=selected(3,playback);
            devices.microphoneId=selected(4,input);
            constexpr unsigned limits[][6]{{0,10,30,60,180,300},{30,3,5,10,15,20}};
            devices.maxSeconds=limits[choice(1)!=0][std::clamp(choice(5),0,5)];
        }
    }
    static INT_PTR CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept try {
        auto* self=reinterpret_cast<DevicePanel*>(GetWindowLongPtrW(w,DWLP_USER));
        if (msg==WM_MEASUREITEM) {
            auto item=reinterpret_cast<MEASUREITEMSTRUCT*>(lp);
            if (item->CtlType!=ODT_COMBOBOX) return FALSE;
            item->itemHeight=MulDiv(30,static_cast<int>(GetDpiForWindow(w)),96);
            return TRUE;
        }
        if (msg==WM_INITDIALOG) {
            self=reinterpret_cast<DevicePanel*>(lp);
            self->win=w;
            SetWindowLongPtrW(w,DWLP_USER,lp);
            self->init();return TRUE;
        }
        if (!self) return FALSE;
        switch (msg) {
        case WM_ERASEBKGND:return TRUE;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            auto dc=BeginPaint(w,&ps);
            self->paint(dc);EndPaint(w,&ps);
            return TRUE;
        }
        case WM_PRINTCLIENT:self->paint(reinterpret_cast<HDC>(wp));return TRUE;
        case WM_DRAWITEM: {
            auto& item=*reinterpret_cast<DRAWITEMSTRUCT*>(lp);
            if (item.CtlType==ODT_BUTTON) self->button(item);
            else if (item.CtlType==ODT_COMBOBOX) {
                if (item.itemState&ODS_COMBOBOXEDIT) self->comboFace(item.hwndItem,item.hDC);
                else self->comboRow(item.hwndItem,item.hDC,item.rcItem,static_cast<int>(item.itemID),
                    (item.itemState&ODS_SELECTED)!=0);
            } else return FALSE;
            return TRUE;
        }
        case WM_DPICHANGED:self->arrange(static_cast<int>(HIWORD(wp)),reinterpret_cast<RECT*>(lp));return TRUE;
        case WM_SYSCOLORCHANGE:case WM_SETTINGCHANGE:
            self->fonts();
            RedrawWindow(w,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
            return FALSE;
        case WM_LBUTTONDOWN:
            if (GET_Y_LPARAM(lp)<self->px(74)) SendMessageW(w,WM_NCLBUTTONDOWN,HTCAPTION,GetMessagePos());
            return TRUE;
        }
        if (msg==WM_CTLCOLORDLG || msg==WM_CTLCOLORSTATIC || msg==WM_CTLCOLORLISTBOX) {
            int id=msg==WM_CTLCOLORSTATIC?GetDlgCtrlID(reinterpret_cast<HWND>(lp)):0;
            SetTextColor(reinterpret_cast<HDC>(wp),id>=1506 && id<=1508?self->muted:self->ink);
            SetBkColor(reinterpret_cast<HDC>(wp),self->paper);
            return reinterpret_cast<INT_PTR>(self->brush);
        }
        if (msg==WM_CLOSE) {EndDialog(w,IDCANCEL);return TRUE;}
        if (msg!=WM_COMMAND) return FALSE;
        int id=LOWORD(wp);
        if (id>=1511 && id<=1515) {
            if (HIWORD(wp)==CBN_SELCHANGE && id<=1512) self->update();
            InvalidateRect(self->field(id-1510),nullptr,FALSE);
            return TRUE;
        }
        if (id==IDOK || id==1520 || id==1521) {self->apply();EndDialog(w,id);return TRUE;}
        if (id==IDCANCEL) {EndDialog(w,id);return TRUE;}
        return FALSE;
    } catch (...) { EndDialog(w,IDCANCEL);return TRUE; }
};
}
bool checkDevicePanels(HWND owner,bool(*render)(HWND,int)) {
    for (bool voice:{true,false}) for (bool english:{false,true}) for (DWORD theme:{0u,1u,2u}) {
        DevicePanel panel;
        panel.testing=true;panel.voice=voice;panel.en=english;panel.theme=theme;
        if (theme==1) panel.speech.mic=panel.recording.devices.microphoneId=L"fixture";
        panel.region={100,100,2020,1180};
        panel.recording.audio=media::Audio::Both;
        auto h=CreateDialogParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(204),owner,
            DevicePanel::proc,reinterpret_cast<LPARAM>(&panel));
        if (!h) return false;
        struct Close {HWND h;~Close(){DestroyWindow(h);}} close{h};
        if (IsWindowVisible(h) || !panel.body || !panel.title || !panel.brush) return false;
        auto path=GetDlgItem(h,1508);
        if (((GetWindowLongW(path,GWL_STYLE)&WS_VISIBLE)!=0)!=voice ||
            ((GetWindowLongW(panel.field(5),GWL_STYLE)&WS_VISIBLE)!=0)==voice) return false;
        if (render && !render(h,(voice?2040:2050)+(english?3:0)+static_cast<int>(theme))) return false;
        for (int scale:{96,144,192}) {
            panel.arrange(scale);
            RECT area{};GetWindowRect(h,&area);
            int bottom=area.top;
            for (int i=1;i<=(voice?4:5);++i) {
                RECT field{};
                if (!GetWindowRect(panel.field(i),&field) || field.top<bottom ||
                    field.right>area.right || field.bottom>area.bottom || panel.choice(i)<0) return false;
                bottom=field.bottom;
            }
            if (voice) {
                RECT bounds{};GetWindowRect(path,&bounds);
                wchar_t value[80]{};
                int n=GetWindowTextW(path,value,80);
                SIZE size{};
                auto dc=GetDC(path);
                if (!dc) return false;
                auto old=SelectObject(dc,panel.minor);
                auto fits=n>0 && GetTextExtentPoint32W(dc,value,n,&size) && size.cx<=bounds.right-bounds.left;
                SelectObject(dc,old);ReleaseDC(path,dc);
                if (!fits || bounds.top<bottom || bounds.right>area.right) return false;
                bottom=bounds.bottom;
            }
            RECT status{},apply{};
            GetWindowRect(GetDlgItem(h,1506),&status);GetWindowRect(GetDlgItem(h,IDOK),&apply);
            if (status.top<bottom || status.bottom>apply.top || apply.bottom>area.bottom) return false;
        }
        auto choose=[&](int index,int value) {
            auto control=panel.field(index);
            ComboBox_SetCurSel(control,value);
            SendMessageW(h,WM_COMMAND,MAKEWPARAM(1510+index,CBN_SELCHANGE),reinterpret_cast<LPARAM>(control));
        };
        if (voice) {
            if (!panel.ready) return false;
            choose(1,2);choose(2,2);choose(3,1);choose(4,2);
            panel.apply();
            if (panel.ready || !panel.speech.nano() || panel.speech.mic!=L"fixture" || panel.speech.seconds!=120)
                return false;
        } else {
            choose(3,1);choose(4,1);choose(5,1);panel.apply();
            if (panel.recording.audio!=media::Audio::Both || panel.recording.devices.systemId!=L"fixture" ||
                panel.recording.devices.microphoneId!=L"fixture" || panel.recording.devices.maxSeconds!=10) return false;
            choose(1,1);panel.apply();
            if (panel.recording.ext!=L"gif" || panel.recording.audio!=media::Audio::Silent ||
                IsWindowEnabled(panel.field(2)) || IsWindowEnabled(panel.field(3)) ||
                IsWindowEnabled(panel.field(4)) || panel.recording.devices.maxSeconds!=30) return false;
        }
    }
    std::puts("PASS voice and recording panels: 2 languages, 3 themes, 3 DPI scales, synthetic devices");
    return true;
}
void VoiceOptions::save() const {
    DWORD data[]{model,language,seconds};
    RegSetKeyValueW(HKEY_CURRENT_USER,Settings::path,L"Voice",REG_BINARY,data,sizeof(data));
    RegSetKeyValueW(HKEY_CURRENT_USER,Settings::path,L"Microphone",REG_SZ,mic.c_str(),static_cast<DWORD>((mic.size()+1)*sizeof(wchar_t)));
}
void VoiceOptions::load() {
    DWORD data[3]{},n=sizeof(data);
    if (RegGetValueW(HKEY_CURRENT_USER,Settings::path,L"Voice",RRF_RT_REG_BINARY,nullptr,data,&n)==ERROR_SUCCESS &&
        n==sizeof(data) && data[0]<3 && data[1]<3 && data[2]>=1 && data[2]<=300) {
        model=data[0];language=data[1];seconds=data[2];
    }
    wchar_t s[1024]{};n=sizeof(s);
    if (RegGetValueW(HKEY_CURRENT_USER,Settings::path,L"Microphone",RRF_RT_REG_SZ,nullptr,s,&n)==ERROR_SUCCESS) mic=s;
}
bool recordingOptions(HWND owner,bool english,DWORD theme,RECT r,RecordingOptions& result) {
    DevicePanel panel;
    panel.en=english;panel.theme=theme;panel.region=r;panel.recording=result;
    if (DialogBoxParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(204),owner,DevicePanel::proc,reinterpret_cast<LPARAM>(&panel))!=IDOK) return false;
    result=std::move(panel.recording);return true;
}
int voiceOptions(HWND owner,bool english,DWORD theme,VoiceOptions& result) {
    DevicePanel panel;
    panel.voice=true;panel.en=english;panel.theme=theme;panel.speech=result;
    int code=static_cast<int>(DialogBoxParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(204),owner,DevicePanel::proc,reinterpret_cast<LPARAM>(&panel)));
    if (code==IDOK || code==1520 || code==1521) result=std::move(panel.speech);
    return code;
}
}
