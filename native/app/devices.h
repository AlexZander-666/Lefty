#pragma once
#include "../media/media.h"
#include <string>
namespace lefty {
struct RecordingOptions {
    media::Recording devices;
    media::Audio audio=media::Audio::Silent;
    std::wstring ext=L"mp4";
};
struct VoiceOptions {
    DWORD model{},language{},seconds{60};
    std::wstring mic;
    bool nano() const {return model==1 || (model==2 && language==2);}
    const wchar_t* lang() const {return language==1?L"zh":language==2?L"en":L"auto";}
    void load();
    void save() const;
};
bool recordingOptions(HWND owner,bool english,DWORD theme,RECT region,RecordingOptions& result);
int voiceOptions(HWND owner,bool english,DWORD theme,VoiceOptions& result);
bool checkDevicePanels(HWND owner,bool(*render)(HWND,int)=nullptr);
}
