#pragma once
#include "pixels.h"
#include <objbase.h>
#include "../core/scroll.h"
#include <deque>
#include <chrono>
#include <mutex>
#include <thread>

namespace lefty {
class Scrolling {
    std::mutex mutex;
    std::deque<media::Frame> frames;
    std::jthread worker;
    std::atomic_bool interrupted{};
    std::atomic_bool failed{};
    std::atomic_uint targetInterval{33};
    unsigned averageCost{};
    bool enter{},escape{};
    HWND owner{};
    core::StitchState alignment{};
    HWND target{},scrollChild{};
    DWORD targetPid{},childTid{};
    RECT area{},originalWindow{};
    POINT location{};
    ULONGLONG next{},lastProgress{};
    bool validTarget() const {
        if (!target || !scrollChild || !IsWindowVisible(target) || IsIconic(target) ||
            GetForegroundWindow()!=target || !IsWindowEnabled(scrollChild)) return false;
        RECT now{};
        DWORD pid{};
        if (GetWindowThreadProcessId(scrollChild,&pid)!=childTid || pid!=targetPid ||
            !GetWindowRect(target,&now) || !EqualRect(&now,&originalWindow)) return false;
        return WindowFromPoint(location)==scrollChild && GetAncestor(scrollChild,GA_ROOT)==target;
    }
public:
    static constexpr UINT update=WM_APP+23;
    static constexpr int accept=305, cancel=306;
    bool seen{},partial{},limit{},blank{};
    size_t stitched{};
    static bool emptyPixels(const media::Frame& frame) {
        if (!pixels::valid(frame)) return true;
        unsigned lo=255,hi=0;
        for (size_t i=0;i<frame.bgra.size();i+=4) {
            unsigned luma=(29u*frame.bgra[i]+150u*frame.bgra[i+1]+77u*frame.bgra[i+2])>>8;
            lo=std::min(lo,luma);hi=std::max(hi,luma);
            if (hi-lo>3 && hi>=10) return false;
        }
        return true;
    }
    bool automatic() const {return target!=nullptr;}
    bool setAutomatic(bool on,HWND root=nullptr,RECT physicalArea={}) {
        target=nullptr;scrollChild=nullptr;
        if (!on) return true;
        if (!seen || blank || partial || limit || unavailable() || terminal() || !root || IsRectEmpty(&physicalArea))
            return false;
        area=physicalArea;
        location={area.left+(area.right-area.left)/2,area.top+(area.bottom-area.top)/2};
        if (location.x<SHRT_MIN || location.y<SHRT_MIN || location.x>SHRT_MAX || location.y>SHRT_MAX) return false;
        scrollChild=WindowFromPoint(location);
        childTid=GetWindowThreadProcessId(scrollChild,&targetPid);
        if (!childTid || !targetPid || targetPid==GetCurrentProcessId() || !GetWindowRect(root,&originalWindow)) return false;
        target=root;
        if (!validTarget()) {target=nullptr;return false;}
        next=GetTickCount64()+250;lastProgress=next;
        return true;
    }
    void tick() {
        if (!automatic()) return;
        const auto now=GetTickCount64();
        if (limit || blank || unavailable() || terminal() || !validTarget() || now>lastProgress+2100) {
            setAutomatic(false);return;
        }
        if (now<next || partial) return;
        for (int key:{VK_CONTROL,VK_MENU,VK_SHIFT,VK_LBUTTON,VK_RBUTTON,VK_LWIN,VK_RWIN})
            if (GetAsyncKeyState(key)&0x8000) {setAutomatic(false);return;}
        if (!PostMessageW(scrollChild,WM_MOUSEWHEEL,MAKEWPARAM(0,-WHEEL_DELTA),MAKELPARAM(location.x,location.y))) {
            setAutomatic(false);return;
        }
        next=now+std::clamp<LONG>(650-(area.bottom-area.top)/3,320,620);
    }
    bool hasEnter() const {return enter;}
    bool hasEscape() const {return escape;}
    bool unavailable() const {return interrupted.load();}
    bool terminal() const {return failed.load();}
    static RECT locate(RECT screen,RECT region) {
        int width=screen.right-screen.left,height=screen.bottom-screen.top;
        int w=std::min(248,width),h=std::min(430,height);
        int x=region.right+10;
        int y=region.top;
        if (x+w>width) {
            if (region.left>=w+10) x=region.left-w-10;
            else {
                x=width-w-6;
                if (region.top>=h+6) y=region.top-h-6;
                else if (height-region.bottom>=h+6) y=region.bottom+6;
                else if (region.left>width-region.right) x=6;
            }
        }
        x=std::clamp(x,0,width-w); y=std::clamp(y,0,height-h);
        return {screen.left+x,screen.top+y,screen.left+x+w,screen.top+y+h};
    }
    void shortcuts(HWND win) {
        owner=win;
        enter=RegisterHotKey(win,accept,MOD_NOREPEAT,VK_RETURN)!=FALSE;
        escape=RegisterHotKey(win,cancel,MOD_NOREPEAT,VK_ESCAPE)!=FALSE;
    }
    void start(HWND win,media::Source source,bool keys) {
        if (keys && !owner) shortcuts(win);
        worker=std::jthread([this,source,win](std::stop_token stop) {
            auto hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
            if (FAILED(hr)) {interrupted=true;PostMessageW(win,update,0,0);return;}
            try {
                auto push=[this,win,stop](media::Frame&& f) {
                    if (stop.stop_requested() || !pixels::valid(f)) return;
                    interrupted=false;
                    bool notify=false;
                    {
                        std::lock_guard guard(mutex);
                        notify=frames.empty();
                        // Keep intermediate overlap when possible and reserve room for the last image.
                        size_t capacity=std::clamp<size_t>(64000000/f.bgra.size(),1,5);
                        if (frames.size()>=capacity) frames.pop_back();
                        if (frames.size()>=2) targetInterval.store(std::min(100u,targetInterval.load()+12));
                        frames.push_back(std::move(f));
                    }
                    if (notify) PostMessageW(win,update,0,0);
                };
                while (!stop.stop_requested()) {
                    auto status=media::scroll(source,push,stop,&targetInterval);
                    if (stop.stop_requested()) break;
                    interrupted=true;
                    PostMessageW(win,update,0,0);
                    if (status==E_ACCESSDENIED || status==E_INVALIDARG || status==RO_E_CLOSED ||
                        status==HRESULT_FROM_WIN32(ERROR_INVALID_STATE) ||
                        status==HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED)) { failed=true;PostMessageW(win,update,0,0);break; }
                    for (int i=0;i<20 && !stop.stop_requested();++i) Sleep(25);
                }
            } catch (...) { interrupted=true;PostMessageW(win,update,0,0); }
            CoUninitialize();
        });
    }
    void consume(media::Frame& image) {
        std::deque<media::Frame> batch;
        { std::lock_guard guard(mutex); batch.swap(frames); }
        for (auto& frame:batch) {
            if (limit) break;
            blank=emptyPixels(frame);
            if (blank) {partial=true;setAutomatic(false);continue;}
            if (!seen || !pixels::valid(image)) { image=std::move(frame);seen=true;partial=false;continue; }
            if (frame.width!=image.width || frame.height>image.height) {partial=true;continue;}
            seen=true;
            auto startTime=std::chrono::steady_clock::now();
            auto result=core::stitch(image,frame,alignment);
            const auto elapsed=std::chrono::duration_cast<std::chrono::milliseconds>(
                std::chrono::steady_clock::now()-startTime).count();
            averageCost=(averageCost*3+static_cast<unsigned>(std::min<long long>(elapsed,200))+3)/4;
            const unsigned previous=targetInterval.load();
            const unsigned targetMs=std::clamp(averageCost+averageCost/3+5,28u,100u);
            if (batch.size()==1) targetInterval.store(std::max(targetMs,previous-std::min(previous,4u)));
            if (result==core::Stitch::Added) {++stitched;lastProgress=GetTickCount64();}
            partial=result==core::Stitch::Retry;
            limit=result==core::Stitch::Limit;
            if (limit) worker.request_stop();
        }
    }
    void stop() {
        setAutomatic(false);
        if (owner) {
            if (enter) UnregisterHotKey(owner,accept);
            if (escape) UnregisterHotKey(owner,cancel);
            owner=nullptr;
        }
        if (worker.joinable()) { worker.request_stop();worker.join(); }
    }
    ~Scrolling() {stop();}
};
}
