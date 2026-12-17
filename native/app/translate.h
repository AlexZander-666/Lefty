#pragma once
#include "services.h"
#include "../core/translation/bridge.h"
#include "../ui/ui.h"
#include <atomic>
#include <thread>
#include <memory>
#include <array>

namespace lefty {
class Translation {
    struct Direction {
        bool toChinese{},manual{};
        bool lastHadBoth{};
        void update(const std::wstring& s) {
            bool en=false,cn=false;
            for (auto c:s) {
                en|=(c>=L'A' && c<=L'Z') || (c>=L'a' && c<=L'z');
                cn|=(c>=0x3400 && c<=0x9fff) || (c>=0xf900 && c<=0xfaff);
                if (en && cn) break;
            }
            if ((!en && !cn) || (lastHadBoth && !(en && cn))) manual=false;
            if (!manual) toChinese=en && !cn;
            lastHadBoth=en && cn;
        }
    };
    std::array<Direction,2> choices{};
    std::unique_ptr<services::Task> job;
    std::atomic_bool ready{};
    std::jthread worker;
    HWND owner{};
    ui::View* ui{};
    bool enabled{},pending{},english{},testing{},allowed{true};
    unsigned version{},submitted{};
    std::wstring output;
    Direction& direction() {return choices[ui->page()==ui::Page::Quick?1:0];}
    bool showing() const {return active() && ui && ui->page()!=ui::Page::History && (testing || IsWindowVisible(ui->window()));}
public:
    static constexpr UINT message=WM_APP+41;
    static constexpr UINT_PTR timer=84;
    static constexpr UINT_PTR idle=85;
    void unload() {
        KillTimer(owner,idle);
        if (!core::idleRelease()) SetTimer(owner,idle,2000,nullptr);
    }
    bool active() const {return allowed && enabled;}
    void allow(bool available,bool en) {
        if (available==allowed) return;
        allowed=available;
        if (owner) change(en);
    }
    const std::wstring& value() const {return output;}
    void init(HWND router,ui::View& view,bool en,bool test) {
        owner=router;ui=&view;english=en;testing=test;
        wchar_t path[32768]{};
        DWORD length=GetModuleFileNameW(nullptr,path,32768);
        if (length && length<32768 && !test) {
            std::wstring dir(path);
            dir.resize(dir.find_last_of(L'\\')+1);
            enabled=GetFileAttributesW((dir+L"Translation\\LeftyTranslation.dll").c_str())!=INVALID_FILE_ATTRIBUTES;
            DWORD saved{},n=sizeof(saved);
            if (RegGetValueW(HKEY_CURRENT_USER,L"Software\\Luobi\\LeftyNativePreview",L"Translation",
                RRF_RT_REG_DWORD,nullptr,&saved,&n)==ERROR_SUCCESS && !saved) enabled=false;
        }
    }
    void close() {
        if (owner) KillTimer(owner,timer);
        if (worker.joinable()) {worker.request_stop();worker.join();}
        if (owner) KillTimer(owner,idle);
        job.reset();owner=nullptr;
        core::idleRelease(true);
    }
    ~Translation(){close();}
    void pause() {
        ++version;pending=false;
        if (owner) KillTimer(owner,timer);
        if (worker.joinable()) worker.request_stop();
        output.clear();
    }
    void change(bool en,unsigned delay=450,const std::wstring* edited=nullptr,bool opening=false) {
        if (!owner) return;
        pause();english=en;
        if (!showing() && !(opening && active() && ui->page()!=ui::Page::History)) {
            ui->translation(L"",false,false,false);return;
        }
        auto& d=direction();
        // Borrow the just-synchronized draft only during this notification.
        // The worker always takes its own snapshot after the debounce interval.
        std::wstring snapshot;
        if (!edited) snapshot=ui->text();
        const auto& s=edited?*edited:snapshot;
        d.update(s);
        if (s.find_first_not_of(L" \r\n\t　")==s.npos) {
            ui->translation(L"",true,d.toChinese,false);return;
        }
        pending=true;
        ui->translation(english?L"Translating locally…":L"正在本机翻译…",true,d.toChinese,true);
        SetTimer(owner,timer,delay,nullptr);
    }
    void toggle(bool en) {
        enabled=!enabled;
        if (!testing) {
            DWORD setting=enabled;
            RegSetKeyValueW(HKEY_CURRENT_USER,L"Software\\Luobi\\LeftyNativePreview",L"Translation",REG_DWORD,&setting,sizeof(setting));
        }
        change(en,15);
    }
    void reverse() {
        auto& d=direction();d.manual=true;d.toChinese=!d.toChinese;
        change(english,15);
    }
    void fire() {
        if (!owner) return;
        KillTimer(owner,timer);
        if (!pending || !showing()) return;
        if (worker.joinable()) {SetTimer(owner,timer,80,nullptr);return;}
        pending=false;
        submitted=version;ready=false;
        job=std::make_unique<services::Task>();
        job->job=services::Job::Translate;
        job->input=ui->text();job->toChinese=direction().toChinese;
        worker=std::jthread([this](std::stop_token token){
            job->execute(token);
            ready=true;
            PostMessageW(owner,message,0,0);
        });
    }
    void receive() {
        if (!ready || !worker.joinable()) return;
        worker.join();ready=false;
        SetTimer(owner,idle,31000,nullptr);
        auto result=std::move(job);
        if (submitted!=version || !showing() || result->input!=ui->text()) return;
        if (result->status==S_OK) output=std::move(result->output);
        if (!output.empty()) ui->translation(output,true,result->toChinese,false);
        else {
            ui->translation(L"",true,result->toChinese,false);
            ui->status(english?L"Translation unavailable. Check the matching Translation folder.":L"翻译不可用，请检查同目录下的配套 Translation 组件。");
        }
    }
};
}
