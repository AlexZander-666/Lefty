#include "settings.h"
#include "capture.h"
#include "services.h"
#include "translate.h"
#include "devices.h"
#include "../media/imageload.h"
#include "../media/pins.h"
#include "../core/uninstall.h"
#include <shobjidl.h>
#include <wrl/client.h>
#include "../media/media.h"
#include <thread>
#include "../ui/ui.h"
#include "../ui/avatar.h"
#include "../ui/tour.h"
#include "../core/core.h"
#include "../core/typing.h"
#include "draft_target.h"
#include "recognition.h"
#include <shellapi.h>
#include <ole2.h>
#include <cstdio>
#include <memory>
#include <vector>
#include <string_view>
#include <psapi.h>

namespace lefty {
using ui::Action;
using ui::Page;
using services::Job;
constexpr UINT trayEvent=WM_APP+10;
constexpr UINT_PTR trayRetry=87;
constexpr UINT_PTR typingAnimation=88;
constexpr UINT_PTR voicePoll=89;
constexpr UINT voiceReadyMessage=WM_APP+22;
constexpr UINT reopen=WM_APP+11;
constexpr auto appClass=L"Luobi.Lefty.NativePreview.Session.v3";
constexpr auto previousClass=L"Luobi.Lefty.NativePreview.Session.v2";
constexpr auto single=L"Local\\Luobi.Lefty.NativePreview.v3";
bool clipboard(HWND owner,UINT type,const void* bytes,size_t length,const void* tail,size_t tailLength) {
    if (!owner || !bytes || !length || (tailLength && !tail) || tailLength>SIZE_MAX-length) return false;
    HGLOBAL data=GlobalAlloc(GMEM_MOVEABLE,length+tailLength);
    if (!data) return false;
    if (auto target=GlobalLock(data)) {
        memcpy(target,bytes,length);
        if (tailLength) memcpy(static_cast<BYTE*>(target)+length,tail,tailLength);
        GlobalUnlock(data);
        if (OpenClipboard(owner)) {
            bool ok=EmptyClipboard() && SetClipboardData(type,data);
            CloseClipboard();
            if (ok) return true;
        }
    }
    GlobalFree(data);
    return false;
}
std::wstring urlEncode(const std::wstring& value) {
    int n=WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,value.c_str(),-1,nullptr,0,nullptr,nullptr);
    if (!n) return {};
    std::string utf8(n,0);
    if (!WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,value.c_str(),-1,utf8.data(),n,nullptr,nullptr)) return {};
    std::wstring result;
    constexpr auto hex=L"0123456789ABCDEF";
    utf8.pop_back();
    for (unsigned char c:utf8) {
        if ((c>='a'&&c<='z') || (c>='A'&&c<='Z') || (c>='0'&&c<='9')) result+=c;
        else { result+=L'%'; result+=hex[c>>4]; result+=hex[c&15]; }
    }
    return result;
}
struct JobSlot {
    std::unique_ptr<services::Task> task;
    std::atomic_bool done{};
    std::jthread worker;
    void launch(HWND router,UINT message,std::unique_ptr<services::Task> next) {
        done=false;
        task=std::move(next);
        worker=std::jthread([this,router,message](std::stop_token token) {
            task->execute(token);
            done=true;
            PostMessageW(router,message,0,0);
        });
    }
    void stop() {
        if (worker.joinable()) { worker.request_stop();worker.join(); }
    }
};
struct Host {
    core::Model model;
    core::Typing typing;
    bool waiting{};
    Settings config;
    ui::View view;
    ui::Avatar avatar;
    Translation translation;
    Capture capture;
    Capture snapshotCapture;
    bool finishingSnapshot{};
    unsigned testSnapshots{};
    HWND router{};
    NOTIFYICONDATAW icon{};
    decltype(&Shell_NotifyIconW) notify=Shell_NotifyIconW;
    UINT retryDelay{};
    bool trayActive{};
    bool pulsePending{};
    UINT taskbar{};
    bool testing{},syncing{},modal{},quitting{};
    std::array<bool,commands.size()> registered{};
    Page previous{Page::Desk};
    core::Copy copy;
    JobSlot background,voice;
    DraftTarget voiceTarget;
    VoiceOptions speech;
    unsigned relayCount{};
    unsigned testTricks{};
    std::wstring testSearchUrl;
    bool dictating() const { return voice.task!=nullptr; }
    bool selecting() const {
        return snapshotCapture.active() || finishingSnapshot || (capture.active() && !capture.recording());
    }
    const wchar_t* tr(const wchar_t* zh,const wchar_t* en) const { return config.english?en:zh; }
    void warn(const std::wstring& s) { view.status(s); }
    bool setup(bool isolated,bool measure=false) {
        testing=isolated;
        if (!testing) config.load();
        WNDCLASSW cls{};
        cls.hInstance=GetModuleHandleW(nullptr);
        cls.lpfnWndProc=proc;
        cls.lpszClassName=testing && !measure?L"Luobi.Lefty.NativePreview.Test":appClass;
        if (!RegisterClassW(&cls)) return false;
        router=CreateWindowExW(0,cls.lpszClassName,L"",WS_POPUP,0,0,0,0,nullptr,nullptr,cls.hInstance,this);
        if (!router || !view.create([this](Action a){ action(a); })) return false;
        view.customization(!testing);
        view.appearance(config.english!=0,static_cast<int>(config.theme));
        view.pinned(config.pinned!=0);
        updateBindings();
        translation.init(router,view,config.english!=0,testing);
        translation.allow(config.enabled(Translate),config.english!=0);
        if (!testing || measure) {
            if (!testing) copy=[this](auto& s) { return clipboard(view.window(),CF_UNICODETEXT,s.c_str(),(s.size()+1)*sizeof(wchar_t)); };
            taskbar=RegisterWindowMessageW(L"TaskbarCreated");
            icon.cbSize=sizeof(icon);
            icon.hWnd=router;
            icon.uID=1;
            icon.uFlags=NIF_ICON|NIF_MESSAGE|NIF_TIP;
            icon.uCallbackMessage=trayEvent;
            icon.hIcon=LoadIconW(cls.hInstance,MAKEINTRESOURCEW(101));
            wcscpy_s(icon.szTip,tr(L"左助 · 原生版 0.3",L"Lefty · Native 0.3"));
        }
        return true;
    }
    void refreshTray() {
        if (!trayActive || !icon.hWnd) return;
        // Keep uID=1 and the existing portable identity. Explorer can broadcast
        // TaskbarCreated before it accepts icons, or with the old icon still live.
        if (retryDelay) KillTimer(router,trayRetry);
        if (notify(NIM_MODIFY,&icon) || notify(NIM_ADD,&icon)) {
            retryDelay=0;
            return;
        }
        retryDelay=retryDelay ? std::min(8000u,retryDelay*2) : 250u;
        if (!SetTimer(router,trayRetry,retryDelay,nullptr)) {
            retryDelay=0;
            warn(tr(L"托盘未就绪，重新运行可唤回工作台",L"Tray not ready. Relaunch to reopen."));
        }
    }
    void detachTray() {
        trayActive=false;
        if (retryDelay) KillTimer(router,trayRetry);
        retryDelay=0;
        if (icon.hWnd) notify(NIM_DELETE,&icon);
        icon.hWnd=nullptr;
    }
    void attachDesktop() {
        trayActive=true;
        refreshTray();
        if (!testing) speech.load();
        avatar.preferences(!testing);
        avatar.host(router);
    }
    ~Host() {
        quitting=true;
        translation.close();
        voice.stop();
        background.stop();
        stopTyping();
        snapshotCapture.cancel();
        capture.cancel();
        if (!testing) media::pins(2);
        unbind();
        detachTray();
        if (router) DestroyWindow(router);
        model.clear();
    }
    void unbind(bool keepSnap=false) {
        for (int i=0;i<static_cast<int>(commands.size());++i) if (registered[i]) {
            if (keepSnap && commands[i].id==Snap) continue;
            UnregisterHotKey(router,i+1);
            registered[i]=false;
        }
    }
    void bind() {
        KillTimer(router,86);
        unbind();
        updateBindings();
        if (testing) return;
        std::wstring conflict;
        for (int i=0;i<static_cast<int>(commands.size());++i) {
            if (commands[i].scope!=Scope::Global) continue;
            WORD key=config.key(commands[i].id);
            if (!key) continue;
            registered[i]=RegisterHotKey(router,i+1,registration(key),LOBYTE(key))!=0;
            if (!registered[i]) conflict+=L" "+keyName(key);
        }
        if (!conflict.empty() && FindWindowW(previousClass,nullptr)) {
            warn(tr(L"旧版占用快捷键。请保存旧稿并退出旧版，左助会自动重试。",L"Save your drafts and quit 0.2. Lefty will retry the hotkeys."));
            SetTimer(router,86,1500,nullptr);
        } else if (!conflict.empty()) warn(tr(L"快捷键被占用，可在「一键搞定」中修改",L"Unavailable. Rebind in Hotkeys")+conflict);
    }
    void show(Page page) {
        if (quitting || selecting()) return;
        syncing=true;
        if (page==Page::History) {
            if (view.page()!=Page::History) previous=view.page();
            view.history(model.history());
        }
        view.prepare(page);
        if (page!=Page::History) view.text(model.draft(page==Page::Quick));
        view.status(dictating()?voiceStatus():L"");
        translation.change(config.english!=0,450,nullptr,true);
        if (!testing) view.reveal();
        syncing=false;
    }
    void save(bool note) {
        bool quick=view.page()==Page::Quick;
        if (dictating() && !note && view.page()==voiceTarget.page) {
            warn(tr(L"请先完成听写或按 Esc 取消",L"Finish dictation or press Esc first"));return;
        }
        if (!note && view.page()==Page::History) return;
        auto result=note?model.copyNote(view.selection(),copy):model.save(quick,copy);
        switch (result) {
        case core::Result::Empty: warn(tr(L"没有可复制的文字",L"Nothing to copy")); break;
        case core::Result::CopyFailed: warn(tr(L"剪贴板不可用，内容已保留",L"Clipboard busy. Text retained.")); break;
        case core::Result::Saved:
            if (quick && !note) view.text(L"");
            if (dictating()) show(voiceTarget.page);
            else if (note || quick) {translation.pause();view.hide();}
            else warn(L"");
            break;
        default: warn(tr(L"文本无效或超过 32767 个字符",L"Invalid text or over 32,767 characters"));
        }
    }
    void apply() {
        avatar.language(config.english!=0);
        if (icon.hWnd) {
            wcscpy_s(icon.szTip,tr(L"左助 · 原生版 0.3",L"Lefty · Native 0.3"));
            refreshTray();
        }
        updateBindings();
        view.appearance(config.english!=0,static_cast<int>(config.theme));
        view.pinned(config.pinned!=0);
        if (!testing && !config.save()) warn(tr(L"设置未能保存",L"Could not save settings"));
    }
    void action(Action a) {
        if (quitting || syncing) return;
        if (a!=Action::Changed) stopTyping();
        switch (a) {
        case Action::Changed:
            // Coalesce layered pet frames outside the edit notification.
            if (!testing && !pulsePending && avatar.visible())
                pulsePending=SetTimer(router,typingAnimation,50,nullptr)!=0;
            if (waiting) stopTyping();
            if (view.page()!=Page::History) {
                const bool quick=view.page()==Page::Quick;
                model.edit(quick,view.text());
                if (translation.active()) translation.change(config.english!=0,450,&model.draft(quick));
            }
            break;
        case Action::Save: save(false); break;
        case Action::Restore: if (config.enabled(Note)) save(true); break;
        case Action::Back: show(view.page()==Page::History?previous:Page::Desk); break;
        case Action::Hide:
            stopTyping();
            translation.pause();
            // Never leave the microphone running invisibly. Hiding finishes the
            // recording; explicit cancellation is reserved for Escape.
            if (dictating()) voice.task->finish=true;
            view.hide();
            break;
        case Action::Quick: run(Quick); break;
        case Action::Desk: show(Page::Desk); break;
        case Action::History: run(Recent); break;
        case Action::Language: run(Lang); break;
        case Action::Theme: run(Theme); break;
        case Action::Menu: menu(); break;
        case Action::Exit: run(Exit); break;
        case Action::FileSearch: run(Find); break;
        case Action::Pin: run(Pin); break;
        case Action::Capture: run(Snap); break;
        case Action::Translate: run(Translate); break;
        case Action::ReverseTranslation: translation.reverse();break;
        case Action::CopyTranslation:
            if (!translation.value().empty()) warn(copy && copy(translation.value())?
                L"":tr(L"无法复制译文",L"Could not copy translation"));
            break;
        case Action::StartTyping: run(StartTyping); break;
        case Action::Voice: run(Voice); break;
        case Action::Thanks: run(Thanks); break;
        case Action::Scroll: run(Scroll); break;
        case Action::Record: run(Record); break;
        case Action::Favorites: run(Favorites); break;
        case Action::Hotkeys: run(Hotkeys); break;
        case Action::Tutorial: run(Tutorial); break;
        case Action::Character: run(Character); break;
        case Action::Search: run(Search); break;
        case Action::Apps: run(Apps); break;
        case Action::ClearRecent:
            if (view.page()==Page::History && config.enabled(Clear)) {
                model.clearHistory();
                view.history({});
            }
            break;
        case Action::VoiceSettings: run(VoiceSettings); break;
        case Action::Confirm: run(Confirm); break;
        case Action::Updates: run(Updates); break;
        case Action::Reset: run(Reset); break;
        }
    }
    // Workspace overflow and the tray are different surfaces. Pinned commands
    // stay out of More, but the tray is reachable with every editor hidden.
    static constexpr std::pair<Command,Action> tiles[]{
        {VoiceSettings,Action::VoiceSettings},{Confirm,Action::Confirm},{Character,Action::Character},
        {Tutorial,Action::Tutorial},{Updates,Action::Updates},{Reset,Action::Reset},{Clear,Action::ClearRecent},
        {Find,Action::FileSearch},{Theme,Action::Theme},{Pin,Action::Pin},{Translate,Action::Translate},
        {StartTyping,Action::StartTyping},{Voice,Action::Voice},{Snap,Action::Capture},
        {Scroll,Action::Scroll},{Record,Action::Record},{Quick,Action::Quick},{Recent,Action::History},
        {Search,Action::Search},{Favorites,Action::Favorites},{Hotkeys,Action::Hotkeys},{Apps,Action::Apps}
    };
    std::vector<Command> overflow() const {
        std::vector<Command> entries;
        for (const auto& [id,a]:tiles) {
            if (!config.enabled(id) || view.onHome(a)) continue;
            if ((bit(id)&modes) && id!=config.captureEntry()) continue;
            if ((bit(id)&typingCommands) && (!config.enabled(Confirm) || !config.enabled(StartTyping))) continue;
            if (id==Clear && !config.enabled(Recent)) continue;
            entries.push_back(id);
        }
        return entries;
    }
    HMENU buildMenu(bool tray) const {
        HMENU m=CreatePopupMenu();
        if (!m) return nullptr;
        auto item=[&](Command id, const wchar_t* explicitName=nullptr) {
            if (!config.enabled(id)) return;
            auto label=std::wstring(explicitName?explicitName:title(id,config.english!=0));
            auto key=keyName(config.key(id));
            if (!key.empty()) label+=L"\t"+key;
            bool checked=(id==Pin && config.pinned) || (id==Translate && translation.active());
            AppendMenuW(m,MF_STRING|(checked?MF_CHECKED:0),id,label.c_str());
        };
        auto sep=[&]{AppendMenuW(m,MF_SEPARATOR,0,nullptr);};
        if (tray) {
            for (auto id:{Quick,Recent,Desk,Character,Snap,Apps}) item(id);
            sep();
            for (auto id:{Favorites,Hotkeys,Theme,VoiceSettings,Reset,Tutorial,Updates}) item(id);
            if (media::pinsNeedRestore()) item(RestorePins);
            const auto& task=background.task;
            if (task && task->job==Job::Download) {
                item(PauseDownload,task->paused?tr(L"继续下载",L"Resume download"):tr(L"暂停下载",L"Pause download"));
                item(CancelJob,tr(L"取消下载",L"Cancel download"));
            }
            sep();item(Exit);
        } else {
            for (auto id:overflow()) item(id);
            if (!GetMenuItemCount(m)) AppendMenuW(m,MF_STRING|MF_GRAYED,0,
                tr(L"拖动图标到「…」即可收纳",L"Drag icons onto … to add them here"));
        }
        return m;
    }
    void menu(bool tray=false) {
        if (modal || testing || quitting || selecting()) return;
        HMENU m=buildMenu(tray);
        if (!m) return;
        view.menuIcons({{Desk,Action::Desk},{Quick,Action::Quick},{Recent,Action::History},
            {Find,Action::FileSearch},{Snap,Action::Capture},{Record,Action::Record},{Scroll,Action::Scroll},
            {StartTyping,Action::StartTyping},{Translate,Action::Translate},{Search,Action::Search},
            {Voice,Action::Voice},{Pin,Action::Pin},{Theme,Action::Theme},{Hotkeys,Action::Hotkeys},
            {Favorites,Action::Favorites},{Character,Action::Character},{Tutorial,Action::Tutorial},
            {Apps,Action::Apps},{VoiceSettings,Action::VoiceSettings},{Confirm,Action::Confirm},
            {Updates,Action::Updates},{Reset,Action::Reset},{Clear,Action::ClearRecent}});
        POINT pt{};GetCursorPos(&pt);
        if (tray) SetForegroundWindow(router);
        else if (view.page()==Page::Desk) {
            RECT area{};GetWindowRect(view.window(),&area);
            auto dpi=static_cast<int>(GetDpiForWindow(view.window()));
            pt={area.right-MulDiv(85,dpi,96),area.top+MulDiv(50,dpi,96)};
        }
        modal=true;
        auto choice=view.menu(m,tray?router:view.window(),pt,!tray);
        modal=false;
        DestroyMenu(m);
        if (tray) PostMessageW(router,WM_NULL,0,0);
        if (IsWindowVisible(view.window())) SetForegroundWindow(view.window());
        if (choice) {
            if (tray && (choice==Apps || choice==Theme || choice==Updates || choice==Reset)) show(Page::Desk);
            run(static_cast<int>(choice));
        }
    }
    void stopTyping() {
        if (waiting) UnregisterHotKey(router,80);
        waiting=false;
        KillTimer(router,80);
        typing.cancel();
    }
    void progress(core::TypeResult result) {
        using R=core::TypeResult;
        if (result==R::Waiting || result==R::Typing) return;
        stopTyping();
        if (result==R::Done) warn(L"");
        else if (result==R::Timeout) warn(tr(L"等待超时",L"Timed out"));
        else if (result==R::Uncertain) warn(tr(L"已停止，请核对已写内容",L"Stopped. Check the destination."));
        else warn(tr(L"无法核实目标或草稿，已停止",L"Draft or field not verified. Stopped."));
    }
    void startTyping() {
        if (testing || view.page()==Page::History) return;
        auto state=typing.begin(view.text());
        if (state!=core::TypeResult::Waiting) { progress(state);return; }
        auto k=config.key(Confirm);
        waiting=k && RegisterHotKey(router,80,registration(k),LOBYTE(k))!=0;
        if (!waiting || !SetTimer(router,80,16,nullptr)) {
            stopTyping();
            warn(tr(L"确认键不可用，请先改键",L"Change the confirmation shortcut first."));
            return;
        }
        warn(tr(L"30 秒内单击标准文本框，核对后按 ",L"Click an Edit field in 30s. Confirm with ")+keyName(k)
            +tr(L"。停止 ",L". Stop ")+keyName(config.key(Desk)));
    }
    void updateBindings() {
        avatar.trickShortcut(keyName(config.key(Trick)));
        auto applyOne=[&](Command id,Action a) {
            view.caption(a,title(id,config.english!=0));
            view.hint(a,keyName(config.key(id)));
            view.favorite(a,config.enabled(id));
        };
        for (auto [id,a]:tiles) applyOne(id,a);
        applyOne(More,Action::Menu);applyOne(Save,Action::Save);
        applyOne(Note,Action::Restore);applyOne(Desk,Action::Desk);
        view.shortcuts(keyName(config.key(Quick)),keyName(config.key(Recent)));
        WORD search=config.key(Search);
        if (!testing) view.searchShortcut(registration(search),LOBYTE(search));
        view.captureShortcuts(keyName(config.key(Snap)),keyName(config.key(Record)),keyName(config.key(Scroll)));
    }
    void preferences(bool pins) {
        bool hadAvatar=config.enabled(Character);
        unbind(true);
        try {
            if (!config.edit(view.window(),pins)) {bind();return;}
        } catch (...) {bind();throw;}
        if (!config.enabled(Pin)) config.pinned=0;
        if (hadAvatar && !config.enabled(Character) && avatar.visible()) avatar.hide();
        if (config.enabled(Character) && !hadAvatar && !testing) avatar.show(config.english!=0);
        if (!config.enabled(Recent) && view.page()==Page::History) show(Page::Desk);
        if (!config.enabled(Quick) && view.page()==Page::Quick) show(Page::Desk);
        translation.allow(config.enabled(Translate),config.english!=0);
        apply();bind();
    }
    // A dialog has its own message loop. Its screenshot must not run the
    // normal hide/reopen sequence or take over the recorder's window/worker.
    void independentSnap() {
        if (testing) { ++testSnapshots; return; }
        HWND owner=GetActiveWindow(),focus=GetFocus();
        snapshotCapture.settings=config;
        snapshotCapture.snapshotOnly=true;
        snapshotCapture.excludeFromRecording=capture.recording();
        bool ok=snapshotCapture.start(Mode::Snap,config.english!=0,[this,owner,focus](auto& message,auto& text) {
            if (quitting) return;
            finishingSnapshot=true;
            struct ResetFlag { bool& flag; ~ResetFlag(){flag=false;} } reset{finishingSnapshot};
            bool valid=owner && GetWindowThreadProcessId(owner,nullptr)==GetCurrentThreadId() &&
                IsWindowEnabled(owner) && IsWindowVisible(owner);
            if (valid && GetWindowThreadProcessId(GetForegroundWindow(),nullptr)==GetCurrentThreadId()) {
                SetActiveWindow(owner);
                if (IsChild(owner,focus) && IsWindowVisible(focus) && IsWindowEnabled(focus)) SetFocus(focus);
            }
            // There may be a password box, a settings field or a live dictation
            // behind this selection. No implicit text delivery to any of them.
            if (!text.empty()) {
                showRecognition(valid?owner:nullptr,config.english!=0,config.theme,false,text);
            }
            if (!message.empty()) warn(message);
        });
        if (!ok) warn(tr(L"无法启动独立截图",L"Could not start a separate screenshot"));
    }
    void begin(Mode mode) {
        if (capture.active() || snapshotCapture.active()) return;
        auto page=view.page();
        if (page==Page::History) page=previous;
        if (view.page()!=page) view.prepare(page);
        auto target=DraftTarget::read(view);
        capture.settings=config;
        capture.original=view.window();
        capture.originalVisible=IsWindowVisible(view.window())!=FALSE;
        translation.pause();
        view.hide();
        bool ok=capture.start(mode,config.english!=0,[this,page,target=std::move(target)](auto& message,auto& text) {
            if (quitting) return;
            if (text.empty() && (modal || selecting() || view.page()!=page || dictating())) {
                if (!message.empty()) warn(message);
                return;
            }
            show(page);
            if (!text.empty() && !target.insert(view,model,text)) {
                modal=true;
                showRecognition(view.window(),config.english!=0,config.theme,false,text);
                modal=false;
                return;
            }
            warn(message);
        });
        if (!ok) { show(page); warn(tr(L"无法启动捕获",L"Capture unavailable")); }
    }
    void cancelJob() {
        if (!background.task) return;
        background.worker.request_stop();
        warn(tr(L"正在取消…",L"Cancelling…"));
    }
    void cancelVoice() {
        voice.worker.request_stop();
        warn(tr(L"正在取消听写…",L"Cancelling dictation…"));
    }
    std::wstring voiceStatus() const {
        if (voice.task->progress) return tr(L"正在本机转写…",L"Transcribing locally…");
        if (voice.task->finish) return tr(L"正在结束录音…",L"Finishing audio…");
        return tr(L"● 录音中 · ",L"● Recording · ")+keyName(config.key(Voice))+tr(L" 转写 · Esc 取消",L" finish · Esc cancel");
    }
    void poll() {
        const auto& task=background.task;
        if (!task || background.worker.get_stop_token().stop_requested() || dictating() || selecting()) return;
        if (task->job==Job::Update)
            warn(std::wstring(tr(L"下载并核验更新包  ",L"Verifying update  "))+std::to_wstring(task->progress.load())+L"%  ·  Esc");
        if (task->job==Job::Download)
            warn(std::wstring(task->paused?tr(L"下载已暂停  ",L"Paused  "):tr(L"下载并校验组件  ",L"Downloading and verifying  "))+std::to_wstring(task->progress.load())+L"%  ·  Esc");
    }
    std::vector<std::wstring> chooseFiles(bool models) {
        std::vector<std::wstring> paths;
        if (testing) return paths;
        Microsoft::WRL::ComPtr<IFileOpenDialog> dlg;
        if (FAILED(CoCreateInstance(CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg)))) return paths;
        COMDLG_FILTERSPEC files{models?tr(L"本地语音组件",L"Voice components"):tr(L"图片",L"Images"),
            models?L"*.zip;*.gguf":L"*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff"};
        if (FAILED(dlg->SetOptions(FOS_FILEMUSTEXIST|FOS_FORCEFILESYSTEM|FOS_DONTADDTORECENT|FOS_NOCHANGEDIR|
            (models?FOS_ALLOWMULTISELECT:0))) || FAILED(dlg->SetFileTypes(1,&files)) || FAILED(dlg->Show(view.window()))) return paths;
        Microsoft::WRL::ComPtr<IShellItemArray> items;
        DWORD count{};
        if (FAILED(dlg->GetResults(&items)) || FAILED(items->GetCount(&count)) || count>3) return paths;
        for (DWORD i=0;i<count;++i) {
            Microsoft::WRL::ComPtr<IShellItem> item;
            PWSTR path{};
            if (FAILED(items->GetItemAt(i,&item)) || FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&path))) return {};
            paths.emplace_back(path);CoTaskMemFree(path);
        }
        return paths;
    }
    void captureTools() {
        auto id=config.captureEntry();
        if (id==ImageTools) {warn(tr(L"请在「好喜欢」中恢复截图功能",L"Restore capture in My Faves."));return;}
        begin(id==Snap?Mode::Snap:id==Scroll?Mode::Scroll:Mode::Record);
    }
    void voiceMenu() {
        if (testing) return;
        int id=voiceOptions(view.window(),config.english!=0,config.theme,speech);
        if (id!=IDOK && id!=1520 && id!=1521) return;
        speech.save();
        if (id!=IDOK && (dictating() || background.task)) {
            warn(tr(L"设置已保存。当前任务完成后可安装或导入语音组件。",
                L"Settings saved. Install or import voice files after the current task finishes."));
            return;
        }
        if (id==1520) request(Job::Download);
        else if (id==1521) {
            auto files=chooseFiles(true);
            if (files.empty()) return;
            auto next=std::make_unique<services::Task>();
            next->job=Job::Import;next->files=std::move(files);
            beginTask(std::move(next));
        }
    }
    void request(Job job) {
        if (testing) return;
        if (job==Job::Dictate && dictating()) {
            voice.task->finish=true;
            warn(voiceStatus());
            return;
        }
        if (job==Job::Dictate && capture.usingMicrophone()) {
            warn(tr(L"录屏正在使用麦克风，结束录屏后可听写。",L"The recorder is using the microphone."));
            return;
        }
        bool nano=speech.nano();
        if (job==Job::Dictate && !services::voiceReady(nano)) job=Job::Download;
        if (background.task && (job!=Job::Dictate || background.task->job==Job::Download ||
            background.task->job==Job::Import)) {
            warn(tr(L"已有任务，按 Esc 取消",L"Busy. Press Esc to cancel."));
            return;
        }
        if (job==Job::Download) {
            std::wstring msg=speech.model==2?tr(L"下载双模型与引擎（约 1.18 GB）？",L"Download both models and the engine (~1.18 GB)?"):
                nano?tr(L"下载 Nano 模型与引擎（约 515 MB）？",L"Download Nano and the engine (~515 MB)?"):
                tr(L"下载 Qwen3 模型与引擎（约 680 MB）？",L"Download Qwen3 and the engine (~680 MB)?");
            msg+=tr(L"\n\n模型优先从 HF Mirror 下载，失败后尝试 Hugging Face。引擎来自 GitHub。安装前核对 SHA-256。",
                    L"\n\nModels use HF Mirror first, then Hugging Face. The engine comes from GitHub. SHA-256 is verified before installation.");
            if (MessageBoxW(view.window(),msg.c_str(),tr(L"左助",L"Lefty"),MB_YESNO|MB_DEFBUTTON2)!=IDYES) return;
        }
        auto next=std::make_unique<services::Task>();
        next->job=job;
        next->english=config.english!=0;
        next->nano=nano;
        next->language=speech.lang();next->mic=speech.mic;next->seconds=speech.seconds;next->dual=speech.model==2;
        if (job==Job::Dictate) {
            voiceTarget=DraftTarget::read(view);
            if (voiceTarget.page==Page::History) return;
        }
        beginTask(std::move(next));
    }
    void beginTask(std::unique_ptr<services::Task> next) {
        auto job=next->job;
        auto& slot=job==Job::Dictate?voice:background;
        if (slot.task) return;
        try {
            slot.launch(router,job==Job::Dictate?voiceReadyMessage:WM_APP+21,std::move(next));
        } catch (...) {
            slot.task.reset();
            if (job==Job::Dictate) voiceTarget={};
            warn(tr(L"无法创建任务",L"Cannot start task"));
            return;
        }
        if (job==Job::Dictate) {
            SetTimer(router,voicePoll,300,nullptr);
            warn(voiceStatus());
        } else {
            if (job==Job::Download || job==Job::Update) SetTimer(router,81,500,nullptr);
            if (!dictating()) warn(tr(L"处理中 · Esc 取消",L"Working · Esc to cancel"));
        }
    }
    void finishVoice() {
        if (!dictating() || !voice.worker.joinable()) return;
        if (modal || selecting() || view.composing()) return;
        bool cancelled=voice.worker.get_stop_token().stop_requested();
        if (!voice.done) {
            if (!cancelled) warn(voiceStatus());
            return;
        }
        KillTimer(router,voicePoll);
        voice.worker.join();
        auto t=std::move(voice.task);
        auto target=std::exchange(voiceTarget,{});
        warn(L"");
        if (cancelled) return;
        if (FAILED(t->status) || t->output.empty()) {
            warn(tr(L"录音或转写失败，检查麦克风与组件",L"Check the microphone and voice files"));
            return;
        }
        if (target.insert(view,model,t->output)) return;
        modal=true;
        showRecognition(view.window(),config.english!=0,config.theme,true,t->output);
        modal=false;
    }
    void finished() {
        if (!background.task || !background.worker.joinable() || !background.done) return;
        if (modal || selecting() || dictating() || (capture.recording() && background.task->job==Job::Release)) {
            KillTimer(router,81);
            SetTimer(router,82,300,nullptr);
            return;
        }
        KillTimer(router,81);
        KillTimer(router,82);
        bool cancelled=background.worker.get_stop_token().stop_requested();
        background.worker.join();
        auto t=std::move(background.task);
        if (cancelled) { warn(L"");return; }
        if (FAILED(t->status)) {
            warn(tr(L"请求或校验失败，已保留旧版本",L"Request or verification failed"));
            return;
        }
        if (t->job==Job::Import || t->job==Job::Download) {
            warn(services::voiceReady(speech.nano())?L"":
                tr(L"文件已导入，请继续导入配套引擎或模型",L"Imported. Add the matching engine or model."));
            return;
        }
        if (t->job==Job::Looks) {
            if (!t->output.empty()) avatar.reloadLooks();
            warn(L"");
            return;
        }
        if (t->job==Job::Release) {
            if (!t->asset.id) {
                warn(tr(L"正式版 ",L"Stable ")+t->output+tr(L" · 没有匹配的原生更新",L" · No compatible native update"));return;
            }
            auto prompt=t->asset.name+L"\n"+std::to_wstring(t->asset.bytes)+L" bytes\n"+
                tr(L"下载到“下载”目录并核对 SHA-256？不会自动安装。\n\n为保留托盘设置，请先保存草稿并退出，将旧目录改名备份，再把解压好的新目录放回原位置并沿用原目录名。",
                   L"Save to Downloads and verify SHA-256? Installation is manual.\n\nTo keep tray settings, save drafts and quit. Rename the old folder as a backup, then put the extracted folder at the original path with the original name.");
            modal=true;
            int reply=MessageBoxW(view.window(),prompt.c_str(),tr(L"左助 · 检查更新",L"Lefty · Update"),MB_YESNO|MB_DEFBUTTON2);
            modal=false;
            if (reply==IDYES) { t->job=Job::Update;beginTask(std::move(t)); }
            else warn(L"");
            return;
        }
        if (t->job==Job::Update) {
            warn(tr(L"已核验。备份旧目录后沿用原路径。",L"Verified. Back up and reuse the old path."));
            return;
        }
    }
    void run(int id) {
        if (quitting) return;
        if (!config.enabled(static_cast<Command>(id))) return;
        const bool snap=id==Snap || (id==ImageTools && config.captureEntry()==Snap);
        if (snap && !selecting() && (modal || dictating() || background.task || capture.recording())) {
            stopTyping();
            independentSnap();
            return;
        }
        if (modal || (selecting() && id!=Exit)) return;
        stopTyping();
        if ((capture.recording() || dictating()) && (id==Record || id==Scroll || id==ImageTools)) {
            warn(tr(L"请先结束当前录制，再开始新的录制或长截图。",L"Finish recording before starting another recording or scrolling capture."));
            return;
        }
        struct Guard { bool& flag; ~Guard(){ flag=false; } } guard{modal};
        modal=true;
        HWND w=view.window();
        switch (id) {
        case Desk: show(Page::Desk); break;
        case Quick: show(Page::Quick); break;
        case Recent: show(Page::History); break;
        case Save: save(false); break;
        case Confirm: case StartTyping:
            if (config.enabled(Confirm) && config.enabled(StartTyping)) startTyping();
            break;
        case Character:
            if (!testing) avatar.showOptions(config.english!=0);
            break;
        case Trick:
            if (!testing) avatar.randomTrick(config.english!=0);
            break;
        case Voice: request(Job::Dictate); break;
        case VoiceSettings: voiceMenu(); break;
        case PauseDownload:
            if (background.task && background.task->job==Job::Download)
                background.task->paused=!background.task->paused.load();
            break;
        case Updates: request(Job::Release); break;
        case Translate: translation.toggle(config.english!=0);break;
        case CancelJob: cancelJob(); break;
        case Favorites: preferences(true); break;
        case More: modal=false;menu();break;
        case ImageTools: captureTools();break;
        case RestorePins: media::pins(1);break;
        case Note: save(true); break;
        case Snap: begin(Mode::Snap); break;
        case Record: begin(Mode::Record); break;
        case Scroll: begin(Mode::Scroll); break;
        case Clear:
            if (!config.enabled(Recent)) break;
            if (view.page()!=Page::History) show(Page::History);
            view.requestClear();
            break;
        case Find: fileSearch(w,config.english!=0,config.theme); break;
        case Search: {
            auto text=view.text();
            DWORD a=0,b=0;
            SendMessageW(view.editor(),EM_GETSEL,reinterpret_cast<WPARAM>(&a),reinterpret_cast<LPARAM>(&b));
            if (b>a && b<=text.size()) text=text.substr(a,b-a);
            auto query=text.size()<=1000 && text.find_first_not_of(L" \r\n\t")!=std::wstring::npos?urlEncode(text):L"";
            if (query.empty()) { warn(tr(L"请选择 1–1000 字",L"Select 1–1000 characters")); break; }
            auto url=L"https://www.bing.com/search?q="+query;
            warn(L"");
            if (testing) testSearchUrl=url;
            else if (reinterpret_cast<INT_PTR>(ShellExecuteW(w,L"open",url.c_str(),nullptr,nullptr,SW_SHOW))<=32)
                warn(tr(L"无法打开默认浏览器",L"Could not open the default browser"));
            break;
        }
        case Apps: if (!testing && !core::showUninstaller(w,config.english!=0,static_cast<int>(config.theme)))
            warn(tr(L"无法打开应用列表",L"Cannot open applications"));break;
        case Pin: config.pinned^=1; apply(); break;
        case Lang: config.english^=1; apply(); break;
        case Theme: {
            bool english=config.english!=0;
            int theme=static_cast<int>(config.theme);
            if (testing) { config.theme=(config.theme+1)%3;apply(); }
            else if (view.appearanceDialog(english,theme)) { config.theme=theme; config.english=english;apply(); }
            break;
        }
        case Reset: config.theme=0;view.resetAppearance();apply(); break;
        case Hotkeys: preferences(false);break;
        case Tutorial: ui::tour(w,config.english!=0,static_cast<int>(config.theme));break;
        case Thanks: ui::thanks(w,config.english!=0,static_cast<int>(config.theme));break;
        case Exit: {
            bool busy=dictating() || capture.active() || background.task;
            if (!testing && (busy || !model.draft(false).empty() || !model.draft(true).empty() || !model.history().empty()) &&
                MessageBoxW(IsWindowVisible(w)?w:nullptr,busy?
                    tr(L"退出会中断当前任务并清除草稿和快写记录。确定退出吗？",
                       L"Quit, stop active tasks and clear drafts and recent entries?"):
                    tr(L"退出将清除草稿和全部快写记录，确定退出吗？",
                       L"Quit and clear all drafts and recent entries?"),tr(L"左助",L"Lefty"),
                    MB_YESNO|MB_ICONWARNING|MB_DEFBUTTON2)!=IDYES) break;
            quitting=true;PostQuitMessage(0);break;
        }
        }
    }
    bool key(MSG& msg) {
        if (msg.message!=WM_KEYDOWN && msg.message!=WM_SYSKEYDOWN) return false;
        return dispatchChord(msg,chord(msg.wParam));
    }
    bool dispatchChord(const MSG& msg,WORD k) {
        if (msg.wParam==VK_ESCAPE && !HIBYTE(k)) {
            if (dictating()) {cancelVoice();return true;}
            if (background.task) {cancelJob();return true;}
            stopTyping();
            action(Action::Hide);return true;
        }
        int cmd=config.find(k,view.page()==Page::History?Scope::History:Scope::Editor);
        if (!cmd && dictating() && k && k==config.key(Voice)) cmd=Voice;
        if (!cmd && view.page()==Page::Desk) cmd=config.find(k,Scope::Workspace);
        if (!cmd && k && k==config.key(Trick) && !registered.back()) cmd=Trick;
        if (!cmd) {
            if (!testing && msg.hwnd==view.editor() && !(msg.lParam&(1L<<30)) &&
                !(HIBYTE(k)&(HOTKEYF_CONTROL|HOTKEYF_ALT)) && msg.wParam>=VK_SPACE && msg.wParam<=VK_OEM_102) avatar.keyPress();
            return false;
        }
        if (!(msg.lParam&(1L<<30))) run(cmd);
        return true;
    }
    static LRESULT CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept try {
        if (msg==WM_NCCREATE) SetWindowLongPtrW(w,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams));
        auto p=reinterpret_cast<Host*>(GetWindowLongPtrW(w,GWLP_USERDATA));
        if (p && !p->quitting) {
            if (msg==WM_TIMER && wp==typingAnimation) {
                KillTimer(w,typingAnimation);
                if (p->pulsePending) {
                    p->pulsePending=false;
                    if (IsWindowVisible(p->view.window())) p->avatar.pulse();
                }
                return 0;
            }
            if (msg==WM_TIMER && wp==86) {
                if (!p->modal && !p->selecting() && !FindWindowW(previousClass,nullptr)) {
                    p->warn(L"");p->bind();
                }
                return 0;
            }
            if (msg==WM_APP+44) {
                if (!p->testing && !p->modal && !p->selecting()) {p->show(Page::Desk);p->request(Job::Looks);}
                return 0;
            }
            if (msg==Translation::message) {p->translation.receive();return 0;}
            if (msg==WM_TIMER && wp==Translation::timer) {p->translation.fire();return 0;}
            if (msg==WM_TIMER && wp==Translation::idle) {p->translation.unload();return 0;}
            if (msg==WM_APP+21) { p->finished();return 0; }
            if (msg==voiceReadyMessage || (msg==WM_TIMER && wp==voicePoll)) {p->finishVoice();return 0;}
            if (msg==WM_TIMER && wp==81) { p->poll();return 0; }
            if (msg==WM_TIMER && wp==82) { p->finished();return 0; }
            if (msg==WM_TIMER && wp==80) { p->progress(p->typing.tick());return 0; }
            if (msg==WM_HOTKEY && wp==80 && p->waiting) {
                WORD key=p->config.key(Confirm);
                if (!key || HIWORD(lp)!=LOBYTE(key) || LOWORD(lp)!=(registration(key)&~MOD_NOREPEAT) ||
                    GetAsyncKeyState(LOBYTE(key))>=0 || chord(LOBYTE(key))!=key) { p->stopTyping();return 0; }
                UnregisterHotKey(w,80);
                p->waiting=false;
                p->progress(p->typing.confirm());
                return 0;
            }
            if (msg==reopen) { ++p->relayCount;p->run(Desk);p->refreshTray(); return 0; }
            if (msg==trayEvent) {
                if (lp==WM_RBUTTONUP && !p->modal) p->menu(true);
                if (lp==WM_LBUTTONUP) p->run(Desk);
                return 0;
            }
            if (msg==WM_HOTKEY && wp>=1 && wp<=commands.size()) {
                if (!p->registered[wp-1] || HIWORD(lp)!=LOBYTE(p->config.keys[wp-1]) ||
                    LOWORD(lp)!=(registration(p->config.keys[wp-1])&~MOD_NOREPEAT)) return 0;
                if (commands[wp-1].id==Snap && p->modal && captureShortcutForSettings(p->config.keys[wp-1])) return 0;
                p->stopTyping();
                if (commands[wp-1].id==Trick) {
                    if (!p->selecting() && !p->modal) {
                        if (p->testing) ++p->testTricks;
                        else p->avatar.randomTrick(p->config.english!=0);
                    }
                    return 0;
                }
                if (p->selecting() || (p->modal && commands[wp-1].id!=Snap)) return 0;
                if (wp==3 && p->view.page()==Page::Desk && IsWindowVisible(p->view.window()) &&
                    GetForegroundWindow()==p->view.window()) p->action(Action::Hide);
                else p->run(commands[wp-1].id);
                return 0;
            }
            if (msg==WM_TIMER && wp==trayRetry) {
                if (p->retryDelay) p->refreshTray();
                return 0;
            }
            if (p->taskbar && msg==p->taskbar) { p->refreshTray(); return 0; }
        }
        return DefWindowProcW(w,msg,wp,lp);
    } catch (...) { return 0; }
    int loop() {
        MSG msg{};
        int status;
        while ((status=GetMessageW(&msg,nullptr,0,0))>0) {
            if ((msg.hwnd==view.window() || IsChild(view.window(),msg.hwnd)) && (view.translate(msg) || key(msg))) continue;
            TranslateMessage(&msg); DispatchMessageW(&msg);
        }
        return status<0?1:static_cast<int>(msg.wParam);
    }
};
bool menuChecks(Host& h) {
    auto exact=[&](bool tray,const std::vector<Command>& ids) {
        auto m=h.buildMenu(tray);
        if (!m) return false;
        struct Release {HMENU m;~Release(){DestroyMenu(m);}} release{m};
        size_t n=0;
        for (int i=0;i<GetMenuItemCount(m);++i) {
            if (GetMenuState(m,i,MF_BYPOSITION)&MF_SEPARATOR) continue;
            if (n>=ids.size()) return false;
            auto id=ids[n++];
            if (GetMenuItemID(m,i)!=static_cast<UINT>(id)) return false;
            wchar_t s[256]{};
            if (!GetMenuStringW(m,i,s,256,MF_BYPOSITION)) return false;
            std::wstring text=title(id,h.config.english!=0);
            auto k=keyName(h.config.key(id));
            if (!k.empty()) text+=L"\t"+k;
            if (s!=text) return false;
        }
        return n==ids.size();
    };
    const std::vector<Command> more{VoiceSettings,Confirm,Character,Tutorial,Updates,Reset,Clear};
    const std::vector<Command> tray{Quick,Recent,Desk,Character,Snap,Apps,Favorites,Hotkeys,Theme,VoiceSettings,Reset,Tutorial,Updates,Exit};
    for (bool english:{false,true}) {
        h.config.english=english;h.apply();
        if (!exact(false,more) || !exact(true,tray)) return false;
        int n=0;
        for (auto [id,a]:Host::tiles) {
            if (!h.view.onHome(a)) continue;
            ++n;
            if (std::find(more.begin(),more.end(),id)!=more.end()) return false;
        }
        if (n!=13) return false;
        h.view.place(Action::FileSearch,false);
        h.view.place(Action::Tutorial,true);
        if (!exact(false,{VoiceSettings,Confirm,Character,Updates,Reset,Clear,Find})) return false;
        h.view.resetLayout();
        if (!exact(false,more)) return false;
    }
    h.config=Settings{};h.config.removed=1;h.config.favorites=0;
    h.config.star(Scroll,true);
    h.apply();
    if (!h.view.onHome(Action::Scroll) || h.view.onHome(Action::Capture) || h.view.onHome(Action::Record) ||
        h.config.key(Snap)!=0 || !h.config.key(Scroll) || !h.config.key(Desk) || !h.config.key(Save) ||
        h.config.key(Trick)!=0 || h.config.captureEntry()!=Scroll) return false;
    h.config.star(Scroll,false);h.config.star(Record,true);
    h.apply();
    if (!h.view.onHome(Action::Record) || h.config.captureEntry()!=Record) return false;
    h.config.star(Confirm,true);h.config.star(Note,true);
    if (!h.config.enabled(StartTyping) || !h.config.enabled(Recent)) return false;
    h.config.star(Recent,false);
    if (h.config.enabled(Note)) return false;
    h.config=Settings{};h.apply();
    Settings migrated;
    Settings::Previous previous{2,1,2,1,1,0,defaults};
    previous.keys[0]=ctrl|'8';
    if (!migrated.migrate(previous) || migrated.key(Quick)!=(ctrl|'8') ||
        !migrated.english || !migrated.pinned || migrated.theme!=2 || migrated.removed) return false;
    std::puts("PASS v1.3 bilingual home=13 more=7 tray=14, drag exclusivity, scoped keys, capture fallback and migration");
    return true;
}
int test(Host& h) {
#define REQUIRE(x) do { if (!(x)) { std::printf("FAIL line %d\n",__LINE__); return __LINE__; } } while(false)
    // Simulate Explorer broadcasting before it accepts icons. Never contact the real tray.
    static bool ready, present;
    static unsigned adds, calls;
    h.notify=[](DWORD op,PNOTIFYICONDATAW data)->BOOL {
        ++calls;
        if (!ready || data->uID!=1) return FALSE;
        if (op==NIM_MODIFY) return present;
        if (op!=NIM_ADD || present) return FALSE;
        present=true;
        ++adds;
        return TRUE;
    };
    h.icon.hWnd=h.router;
    h.icon.uID=1;
    h.trayActive=true;
    h.taskbar=WM_APP+120;
    SendMessageW(h.router,h.taskbar,0,0);
    REQUIRE(!present && h.retryDelay==250);
    SendMessageW(h.router,WM_TIMER,trayRetry,0);
    REQUIRE(!present && h.retryDelay==500);
    ready=true;
    SendMessageW(h.router,WM_TIMER,trayRetry,0);
    REQUIRE(present && adds==1 && !h.retryDelay);
    SendMessageW(h.router,h.taskbar,0,0);
    REQUIRE(present && adds==1);
    auto completed=calls;
    SendMessageW(h.router,WM_TIMER,trayRetry,0);
    REQUIRE(calls==completed);
    present=false;
    SendMessageW(h.router,h.taskbar,0,0);
    REQUIRE(present && adds==2);
    ready=false;
    SendMessageW(h.router,h.taskbar,0,0);
    h.detachTray();
    completed=calls;
    SendMessageW(h.router,WM_TIMER,trayRetry,0);
    REQUIRE(!h.retryDelay && calls==completed);
    h.icon={};
    h.taskbar=0;
    h.notify=Shell_NotifyIconW;
    std::puts("PASS tray retry, duplicate broadcast and Explorer restart");
    REQUIRE(testSearch());
    REQUIRE(services::test());
    REQUIRE(testCapture());
    REQUIRE(FindResourceW(nullptr,MAKEINTRESOURCEW(401),RT_RCDATA)!=nullptr);
    REQUIRE(FindResourceW(nullptr,MAKEINTRESOURCEW(402),RT_RCDATA)!=nullptr);
    REQUIRE(h.typing.begin(L"test")==core::TypeResult::Waiting);
    REQUIRE(h.typing.confirm()==core::TypeResult::Refused);
    HWND fixture=CreateWindowW(L"Edit",L"",WS_CHILD|ES_READONLY,0,0,100,30,h.router,nullptr,GetModuleHandleW(nullptr),nullptr);
    REQUIRE(fixture && !core::testEdit(fixture));
    SendMessageW(fixture,EM_SETREADONLY,FALSE,0);
    SendMessageW(fixture,EM_SETPASSWORDCHAR,'*',0);
    REQUIRE(!core::testEdit(fixture) && !GetWindowTextLengthW(fixture));
    SendMessageW(fixture,EM_SETPASSWORDCHAR,0,0);
    REQUIRE(core::testEdit(fixture));
    DestroyWindow(fixture);
    REQUIRE(Settings::valid(defaults));
    REQUIRE(menuChecks(h));
    REQUIRE(h.config.key(Trick)==(ctrl|VK_SPACE) && keyName(h.config.key(Trick))==L"Ctrl+Space");
    h.registered.back()=true;
    SendMessageW(h.router,WM_HOTKEY,commands.size(),MAKELPARAM(MOD_CONTROL,VK_SPACE));
    SendMessageW(h.router,WM_HOTKEY,commands.size(),MAKELPARAM(MOD_SHIFT,VK_SPACE));
    h.modal=true;
    SendMessageW(h.router,WM_HOTKEY,commands.size(),MAKELPARAM(MOD_CONTROL,VK_SPACE));
    h.modal=false;
    h.registered.back()=false;
    REQUIRE(h.testTricks==1);
    REQUIRE(checkSettings(h.router));
    REQUIRE(checkDevicePanels(h.router));
    REQUIRE(checkRecognition(h.router));
    for (auto& binding:commands) REQUIRE(h.config.find(binding.key,binding.scope)==binding.id);
    Keys invalid=defaults;
    invalid[3]=invalid[0];
    REQUIRE(!Settings::valid(invalid));
    REQUIRE(urlEncode(L"雪 +")==L"%E9%9B%AA%20%2B");
    std::wstring copied;
    h.copy=[&](auto& s){copied=s;return true;};
    h.show(Page::Desk);
    REQUIRE(testDraftTarget(h.view,h.model));
    h.registered[slot(Snap)]=true;
    auto snapHotkey=[&]{SendMessageW(h.router,WM_HOTKEY,slot(Snap)+1,MAKELPARAM(MOD_CONTROL,'4'));};
    h.modal=true;
    snapHotkey();
    REQUIRE(h.modal && h.testSnapshots==1);
    h.modal=false;
    h.background.task=std::make_unique<services::Task>();
    h.background.task->job=Job::Update;
    snapHotkey();
    REQUIRE(h.testSnapshots==2 && h.background.task->job==Job::Update);
    h.voiceTarget=DraftTarget::read(h.view);
    h.voice.task=std::make_unique<services::Task>();
    h.voice.task->job=Job::Dictate;
    h.voice.task->output=L"听写成功";
    h.voice.worker=std::jthread([]{});
    h.voice.done=true;
    h.background.task.reset();
    snapHotkey();
    REQUIRE(h.testSnapshots==3 && h.dictating() && !h.voice.worker.get_stop_token().stop_requested());
    h.registered[slot(Snap)]=false;
    h.run(Quick);
    h.action(Action::Hide);
    REQUIRE(h.voice.task->finish && !h.voice.worker.get_stop_token().stop_requested());
    h.modal=true;
    h.finishVoice();
    REQUIRE(h.dictating() && h.model.draft(false).empty());
    h.modal=false;
    SendMessageW(h.view.editor(),WM_IME_STARTCOMPOSITION,0,0);
    h.finishVoice();
    REQUIRE(h.dictating());
    SendMessageW(h.view.editor(),WM_IME_ENDCOMPOSITION,0,0);
    h.finishVoice();
    REQUIRE(!h.dictating() && h.model.draft(false)==L"听写成功" && h.view.page()==Page::Quick && h.view.text().empty());
    h.show(Page::Desk);
    REQUIRE(h.view.text()==L"听写成功");
    SetWindowTextW(h.view.editor(),L"");
    std::puts("PASS isolated screenshot routing and dictation to the original draft");
    // Drive the real hotkey route on the isolated router, without registering
    // a global key or taking focus. Exercise both drafts and an active preview.
    h.registered[0]=true;
    SendMessageW(h.router,WM_HOTKEY,1,MAKELPARAM(MOD_CONTROL,'1'));
    h.registered[0]=false;
    REQUIRE(h.view.page()==Page::Quick);
    h.translation.toggle(false);
    auto input=h.view.editor();
    std::wstring expected;
    LARGE_INTEGER freq{},start{},end{};
    QueryPerformanceFrequency(&freq);
    QueryPerformanceCounter(&start);
    for (int i=0;i<512;++i) {
        wchar_t ch=i%5==0?L'写':L'a';
        SendMessageW(input,WM_CHAR,ch,1);
        expected+=ch;
        MSG queued{};
        while (PeekMessageW(&queued,h.view.window(),WM_APP,0xBFFF,PM_REMOVE)) DispatchMessageW(&queued);
    }
    QueryPerformanceCounter(&end);
    std::printf("quick 512 synthetic edits incl. queued layout %.2f ms\n",
        1000.*static_cast<double>(end.QuadPart-start.QuadPart)/static_cast<double>(freq.QuadPart));
    REQUIRE(h.view.text()==expected && h.model.draft(true)==expected && h.model.draft(false).empty());
    REQUIRE(!(GetWindowLongPtrW(h.view.window(),GWL_EXSTYLE)&WS_EX_LAYERED));
    h.translation.toggle(false);
    SetWindowTextW(input,L"");
    h.show(Page::Desk);
    MSG searchMsg{h.view.editor(),WM_KEYDOWN,'F'};
    SetWindowTextW(h.view.editor(),L"A 雪 +");
    SendMessageW(h.view.editor(),EM_SETSEL,2,5);
    REQUIRE(!h.view.translate(searchMsg) && h.dispatchChord(searchMsg,shifted|'F'));
    REQUIRE(h.testSearchUrl==L"https://www.bing.com/search?q=%E9%9B%AA%20%2B");
    h.testSearchUrl.clear();
    searchMsg.lParam=1L<<30;
    REQUIRE(h.dispatchChord(searchMsg,shifted|'F') && h.testSearchUrl.empty());
    SendMessageW(h.view.editor(),EM_SETSEL,0,0);
    h.action(Action::Search);
    REQUIRE(h.testSearchUrl==L"https://www.bing.com/search?q=A%20%E9%9B%AA%20%2B");
    h.testSearchUrl.clear();
    h.show(Page::History);
    searchMsg.lParam=0;
    REQUIRE(!h.dispatchChord(searchMsg,shifted|'F') && h.testSearchUrl.empty());
    h.show(Page::Quick);
    searchMsg.hwnd=h.view.editor();
    h.config.keys[slot(Search)]=ctrl|'J';
    SetWindowTextW(h.view.editor(),L"quick");
    REQUIRE(!h.dispatchChord(searchMsg,shifted|'F') && h.testSearchUrl.empty());
    searchMsg.wParam='J';
    REQUIRE(h.dispatchChord(searchMsg,ctrl|'J') && h.testSearchUrl==L"https://www.bing.com/search?q=quick");
    h.config.keys[slot(Search)]=shifted|'F';
    SetWindowTextW(h.view.editor(),L"");
    h.show(Page::Desk);
    SetWindowTextW(h.view.editor(),L"稿件 A");
    REQUIRE(h.model.draft(false)==L"稿件 A");
    h.run(Save);
    REQUIRE(copied==L"稿件 A" && h.model.history().size()==1);
    h.run(Quick);
    SetWindowTextW(h.view.editor(),L"测试 B");
    h.action(Action::Hide);
    h.run(Desk);
    REQUIRE(h.view.text()==L"稿件 A");
    h.run(Quick);
    REQUIRE(h.view.text()==L"测试 B");
    h.run(Save);
    REQUIRE(h.view.text().empty() && copied==L"测试 B");
    h.run(Recent);
    REQUIRE(h.view.selection()==0);
    h.run(Clear);
    REQUIRE(h.model.history().size()==2);
    h.run(Desk);
    h.run(Recent);
    copied.clear();
    MSG copyMsg{h.view.window(),WM_KEYDOWN,'D'};
    REQUIRE(h.dispatchChord(copyMsg,ctrl|'D'));
    REQUIRE(copied==L"测试 B");
    h.run(Recent);
    copied.clear();
    h.action(Action::Restore);
    REQUIRE(copied==L"测试 B");
    h.run(Desk);
    for (int lang=0;lang<2;++lang) {
        h.run(Lang);
        for (int i=0;i<3;++i) {
            h.run(Theme);
            h.config.removed^=1;
            h.updateBindings();
            REQUIRE(h.view.text()==L"稿件 A" && h.model.history().size()==2);
        }
    }
    h.copy=[](auto&){return false;};
    h.run(Save);
    REQUIRE(h.model.history().size()==2 && h.view.text()==L"稿件 A");
    h.run(Clear);
    REQUIRE(h.view.page()==Page::History && h.model.history().size()==2);
    h.action(Action::ClearRecent);
    REQUIRE(h.model.history().empty() && h.model.draft(false)==L"稿件 A");
    REQUIRE(!IsWindowVisible(h.view.window()));
    h.copy={};
    std::puts("PASS native host, drafts, clipboard isolation, settings, search, capture");
    return 0;
#undef REQUIRE
}
bool scrollFixture();
bool scrollEndToEnd();
bool captureLayout();
int scrollDocument();
int regionFixture();
int launch(std::wstring_view args) {
    if (args==L"--record-fixture") return regionFixture();
    if (args==L"--voice-fixture") return services::voiceFixture()?0:24;
    if (args==L"--hotkey-test") {
        WORD hot=Settings{}.key(Trick);
        if (!RegisterHotKey(nullptr,300,registration(hot),LOBYTE(hot))) {
            std::printf("Ctrl+Space unavailable error=%lu\n",GetLastError());return 22;
        }
        bool duplicate=RegisterHotKey(nullptr,301,registration(hot),LOBYTE(hot))!=0;
        if (duplicate) UnregisterHotKey(nullptr,301);
        bool released=UnregisterHotKey(nullptr,300)!=0;
        std::printf("Ctrl+Space registered=1 collision=%d released=%d\n",!duplicate,released);
        return duplicate || !released?23:0;
    }
    if (args==L"--scroll-document") return scrollDocument();
    if (args==L"--scroll-e2e") return scrollEndToEnd()?0:14;
    if (args==L"--capture-layout") return captureLayout()?0:15;
    if (args==L"--scroll-fixture") return scrollFixture()?0:13;
    if (args==L"--translation-test") {
        Host translated;
        if (!translated.setup(true)) return 16;
        translated.show(Page::Desk);
        auto& t=translated.translation;
        SetWindowTextW(translated.view.editor(),L"第一句。");
        t.toggle(false);t.fire();
        SetWindowTextW(translated.view.editor(),L"Thank you.");
        auto until=GetTickCount64()+12000;
        while (t.value().empty() && GetTickCount64()<until) {
            MSG msg{};
            while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&msg);
            MsgWaitForMultipleObjects(0,nullptr,FALSE,30,QS_ALLINPUT);
        }
        if (t.value().find(L"谢")==std::wstring::npos || translated.view.text()!=L"Thank you.") return 18;
        std::wstring saved;
        translated.copy=[&](auto& value){saved=value;return true;};
        translated.action(Action::CopyTranslation);
        if (saved!=t.value()) return 19;
        t.toggle(false);
        translated.copy={};
        std::puts("translation preview latest-only, original unchanged, copy passed");
        for (bool toChinese:{false,true}) {
            services::Task task;
            task.job=Job::Translate;
            task.toChinese=toChinese;
            task.input=toChinese?L"Thank you.":L"我喜欢读书。";
            auto start=GetTickCount64();
            std::jthread run([&]{task.execute({});});
            run.join();
            bool ok=task.status==S_OK && task.output.find(toChinese?L"谢":L"read")!=std::wstring::npos;
            std::printf("translation toChinese=%d ms=%llu passed=%d\n",toChinese,GetTickCount64()-start,ok);
            if (!ok) return 17;
        }
        return 0;
    }
    bool self=args==L"--self-test", idle=args==L"--idle-test", bench=args==L"--startup-test";
    bool measure=args==L"--measure-session";
    bool fixture=args==L"--capture-fixture";
    bool isolated=self||idle||bench||measure||fixture;
    std::unique_ptr<void,decltype(&CloseHandle)> owner(nullptr,CloseHandle);
    if (!isolated || measure) {
        HANDLE h=CreateMutexW(nullptr,FALSE,single);
        DWORD error=GetLastError();
        if (!h) return 2;
        owner.reset(h);
        if (error==ERROR_ALREADY_EXISTS) {
            if (measure) return 11;
            for (int i=0;i<80;++i) {
                if (auto w=FindWindowW(appClass,nullptr)) {
                    DWORD pid{};
                    GetWindowThreadProcessId(w,&pid);
                    AllowSetForegroundWindow(pid);
                    return PostMessageW(w,reopen,0,0)?0:3;
                }
                Sleep(25);
            }
            return 4;
        }
    }
    Host app;
    if (!app.setup(isolated,measure)) return 5;
    if (self) return test(app);
    if (fixture) {
        // Capture only this process's synthetic HWND, never a monitor or a selected external window.
        HWND own=app.view.window();
        app.view.text(L"Lefty 2026");
        ShowWindow(app.router,SW_HIDE);
        SetWindowPos(own,HWND_TOP,0,0,0,0,SWP_NOACTIVATE|SWP_NOMOVE|SWP_NOSIZE|SWP_SHOWWINDOW);
        UpdateWindow(own);
        media::Frame frame;
        HRESULT status=E_FAIL;
        std::atomic_bool done{};
        std::jthread check([&]{
            auto hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
            if (SUCCEEDED(hr)) {
                status=media::capture({nullptr,own,{}},frame,{});
                CoUninitialize();
            }
            done=true;
        });
        while (!done) {
            MSG m{};
            while (PeekMessageW(&m,nullptr,0,0,PM_REMOVE)) DispatchMessageW(&m);
            Sleep(5);
        }
        app.view.hide();
        check.join();
        unsigned low=255,high=0;
        for (size_t i=0;i<frame.bgra.size();i+=4) {
            low=std::min(low,static_cast<unsigned>(frame.bgra[i]));
            high=std::max(high,static_cast<unsigned>(frame.bgra[i]));
        }
        std::printf("WGC own HWND hr=%08lX size=%dx%d range=%u..%u\n",status,frame.width,frame.height,low,high);
        return status==S_OK && high>low+50?0:12;
    }
    if (idle) {
        app.show(Page::Desk);
        app.view.hide();
        SetTimer(app.router,99,70000,[](HWND,UINT,UINT_PTR,DWORD){PostQuitMessage(0);});
        return app.loop();
    }
    if (bench || measure) {
        // A hidden launcher can suppress the first ShowWindow call.
        ShowWindow(app.router,SW_HIDE);
        app.view.show(Page::Desk);
        UpdateWindow(app.view.window());
        bool focus=GetForegroundWindow()==app.view.window() && GetFocus()==app.view.editor();
        if (focus) SendMessageW(app.view.editor(),WM_CHAR,'X',1);
        bool input=focus && app.view.text()==L"X";
        FILETIME created{},e{},k{},u{},now{};
        GetProcessTimes(GetCurrentProcess(),&created,&e,&k,&u);
        GetSystemTimePreciseAsFileTime(&now);
        auto ticks=[](FILETIME t){return (static_cast<ULONGLONG>(t.dwHighDateTime)<<32)|t.dwLowDateTime;};
        std::printf("ready_ms=%.3f dpi=%u focus=%d input=%d\n",static_cast<double>(ticks(now)-ticks(created))/10000,GetDpiForWindow(app.view.window()),focus,input);
        if (measure) {
            app.attachDesktop();
            LARGE_INTEGER freq{},t0{},t1{};
            QueryPerformanceFrequency(&freq);
            app.view.hide();
            QueryPerformanceCounter(&t0);
            app.view.show(Page::Quick);
            QueryPerformanceCounter(&t1);
            bool quick=GetForegroundWindow()==app.view.window() && GetFocus()==app.view.editor() && app.view.text().empty();
            wchar_t exe[32768]{};
            GetModuleFileNameW(nullptr,exe,32768);
            STARTUPINFOW si{};
            si.cb=sizeof(si);
            PROCESS_INFORMATION pi{};
            bool resumed=false;
            if (CreateProcessW(exe,nullptr,nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,nullptr,&si,&pi)) {
                DWORD code=1;
                resumed=WaitForSingleObject(pi.hProcess,3000)==WAIT_OBJECT_0 && GetExitCodeProcess(pi.hProcess,&code) && code==0;
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
                MSG m{};
                while (PeekMessageW(&m,app.router,reopen,reopen,PM_REMOVE)) DispatchMessageW(&m);
            }
            // In this isolated session show() prepares the restored editor offscreen.
            bool restored=resumed && app.relayCount==1 && app.view.text()==L"X";
            std::printf("quick_ms=%.3f quick_focus=%d restored=%d\n",
                1000.*static_cast<double>(t1.QuadPart-t0.QuadPart)/static_cast<double>(freq.QuadPart),quick,restored);
            input=input && quick && restored;
        }
        app.view.hide();
        if (!measure) return input?0:6;
        // Release the normal instance namespace before the timed sleep.
        app.detachTray();
        DestroyWindow(app.router);
        app.router=nullptr;
        owner.reset();
        app.router=CreateWindowExW(0,L"STATIC",nullptr,WS_POPUP,0,0,0,0,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
        if (!SetTimer(app.router,99,70000,[](HWND,UINT,UINT_PTR,DWORD){PostQuitMessage(0);})) return 7;
        int code=app.loop();
        return input?code:6;
    }
    app.show(Page::Desk);
    app.attachDesktop();
    app.bind();
    if (app.config.enabled(Character) && app.avatar.preferredVisible()) app.avatar.show(app.config.english!=0);
    return app.loop();
}
}
int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR args,int) {
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    auto hr=OleInitialize(nullptr);
    INITCOMMONCONTROLSEX controls{sizeof(controls),ICC_STANDARD_CLASSES|ICC_HOTKEY_CLASS};
    InitCommonControlsEx(&controls);
    int result=9;
    try { result=lefty::launch(args); } catch (...) { std::puts("Lefty startup failed"); }
    if (SUCCEEDED(hr)) OleUninitialize();
    return result;
}
