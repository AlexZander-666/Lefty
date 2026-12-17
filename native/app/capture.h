#pragma once
#include <windows.h>
#include <functional>
#include <memory>
#include <string>
#include "settings.h"
#include "../media/media.h"

namespace lefty {
enum class Mode { Snap, Record, Scroll };
struct Capture {
    struct Impl;
    std::unique_ptr<Impl> state;
    Settings settings;
    HWND original{};
    bool originalVisible{};
    bool snapshotOnly{},excludeFromRecording{};
    media::Frame imported;
    Capture();
    ~Capture();
    bool start(Mode,bool english,std::function<void(const std::wstring&,const std::wstring&)> done);
    bool active() const;
    bool recording() const;
    bool usingMicrophone() const;
    void cancel();
};
bool testCapture();
bool clipboard(HWND owner,UINT type,const void* bytes,size_t length,
               const void* tail=nullptr,size_t tailLength=0);
}
