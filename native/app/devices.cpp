#include "devices.h"
#include "settings.h"
#include "services.h"
#include <windowsx.h>
#include <algorithm>

namespace lefty {
namespace {
struct DevicePanel {
    bool en{},voice{};
    int lastFormat=-1;
    DWORD theme{};
    RecordingOptions recording;
    VoiceOptions speech;
    HWND win{};
    RECT region{};
    HBRUSH brush{};
    COLORREF paper{},ink{};
    std::vector<media::Device> playback,input;
    ~DevicePanel(){if (brush) DeleteObject(brush);}
    const wchar_t* tr(const wchar_t* zh,const wchar_t* english) const {return en?english:zh;}
    void label(int id,const wchar_t* zh,const wchar_t* english) {SetDlgItemTextW(win,id,tr(zh,english));}
    HWND field(int i) const {return GetDlgItem(win,1510+i);}
    int choice(int i) const {return ComboBox_GetCurSel(field(i));}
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
        if (FAILED(media::devices(system,list))) list.clear();
        for (auto& device:list) {
            auto k=ComboBox_AddString(h,device.label.c_str());
            if (device.id==saved) ComboBox_SetCurSel(h,k);
        }
        SendMessageW(h,CB_SETDROPPEDWIDTH,390,0);
    }
    void update() {
        if (voice) {
            int model=choice(1),language=choice(2);
            bool dual=model==2,nano=model==1 || (dual && language==2);
            bool ready=services::voiceReady(nano) && (!dual || services::voiceReady(!nano));
            auto msg=ready?tr(L"组件已就绪。音频仅在本机识别。",L"Ready. Audio stays on this device."):
                tr(L"组件未齐，可下载或导入原始 ZIP 与 GGUF 文件。",L"Missing files. Install or import the original ZIP and GGUF files.");
            SetDlgItemTextW(win,1506,msg);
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
            label(1506,L"应用后仍可调整选区。点击「开始录制」后倒计时 3 秒。",L"Adjust the region after applying. Start recording begins a 3-second countdown.");
        } else {
            fill(5,{L"30 s",L"3 s",L"5 s",L"10 s",L"15 s",L"20 s"});
            label(1506,L"动图无声，12 帧/秒，可随时暂停或结束。",L"Silent animation at 12 fps. Pause or stop anytime.");
        }
    }
    void init() {
        paper=theme==1?RGB(35,36,39):theme==2?RGB(248,244,233):RGB(251,251,252);
        ink=theme==1?RGB(244,246,248):RGB(31,34,37);
        brush=CreateSolidBrush(paper);
        label(IDCANCEL,L"取消",L"Cancel");
        if (voice) {
            SetWindowTextW(win,tr(L"左助 · 语音设置",L"Lefty · Voice Settings"));
            label(1500,L"本机听写",L"Offline dictation");
            label(1501,L"模型",L"Model");label(1502,L"识别语言",L"Language");
            label(1503,L"麦克风",L"Microphone");label(1504,L"最长录音",L"Maximum duration");
            label(1505,L"存储位置",L"Storage");
            fill(1,{L"Qwen3 ASR 0.6B · Q4",L"Cohere Nano · Q8",tr(L"双模型 · 英文使用 Nano",L"Dual · Nano for English")},static_cast<int>(speech.model));
            fill(2,{tr(L"自动",L"Automatic"),L"中文",L"English"},static_cast<int>(speech.language));
            endpoints(3,false,speech.mic);
            fill(4,{L"30 s",L"60 s",L"120 s",L"300 s"},speech.seconds==30?0:speech.seconds==120?2:speech.seconds==300?3:1);
            fill(5,{L"%LocalAppData%\\Luobi\\LeftyNativePreview\\Voice"});
            SendMessageW(field(5),CB_SETDROPPEDWIDTH,480,0);
            label(1520,L"安装或修复",L"Install");
            label(1521,L"导入文件",L"Import");
            label(IDOK,L"应用",L"Apply");
        } else {
            SetWindowTextW(win,tr(L"左助 · 开录",L"Lefty · Roll Camera"));
            auto heading=std::to_wstring(region.right-region.left)+L" × "+std::to_wstring(region.bottom-region.top)+
                tr(L" px     保存至 视频\\Lefty",L" px     Save to Videos\\Lefty");
            SetDlgItemTextW(win,1500,heading.c_str());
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
        if (msg==WM_INITDIALOG) {
            self=reinterpret_cast<DevicePanel*>(lp);
            self->win=w;
            SetWindowLongPtrW(w,DWLP_USER,lp);
            self->init();return TRUE;
        }
        if (!self) return FALSE;
        if (msg==WM_CTLCOLORDLG || msg==WM_CTLCOLORSTATIC || msg==WM_CTLCOLORLISTBOX) {
            SetTextColor(reinterpret_cast<HDC>(wp),self->ink);
            SetBkColor(reinterpret_cast<HDC>(wp),self->paper);
            return reinterpret_cast<INT_PTR>(self->brush);
        }
        if (msg==WM_CLOSE) {EndDialog(w,IDCANCEL);return TRUE;}
        if (msg!=WM_COMMAND) return FALSE;
        int id=LOWORD(wp);
        if ((id==1511 || id==1512) && HIWORD(wp)==CBN_SELCHANGE) {self->update();return TRUE;}
        if (id==IDOK || id==1520 || id==1521) {self->apply();EndDialog(w,id);return TRUE;}
        if (id==IDCANCEL) {EndDialog(w,id);return TRUE;}
        return FALSE;
    } catch (...) { EndDialog(w,IDCANCEL);return TRUE; }
};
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
