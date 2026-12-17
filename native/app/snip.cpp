#include "capture.h"
#include "capture_bar.h"
#include "panel.h"
#include "devices.h"
#include "words.h"
#include "../media/imageload.h"
#include "../media/pins.h"
#include "pixels.h"
#include "scrolling.h"
#include "scroll_dock.h"
#include <commctrl.h>
#include <cstdio>
#include <shlobj.h>
#include <wincodec.h>
#include <wrl/client.h>
#include <windowsx.h>
#include <thread>
#include <stdexcept>
#include <dwmapi.h>
#pragma comment(lib,"windowscodecs.lib")
#pragma comment(lib,"dwmapi.lib")

namespace lefty {
using namespace pixels;
namespace {
using Microsoft::WRL::ComPtr;
HRESULT saveSelection(HWND owner,const Frame& image,bool english) {
    ComPtr<IFileSaveDialog> dialog;
    HRESULT hr=CoCreateInstance(CLSID_FileSaveDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dialog));
    if (FAILED(hr)) return hr;
    COMDLG_FILTERSPEC pngType{L"PNG",L"*.png"};
    SYSTEMTIME t{};
    GetLocalTime(&t);
    wchar_t name[80]{};
    swprintf_s(name,L"Lefty-%04u%02u%02u-%02u%02u%02u.png",t.wYear,t.wMonth,t.wDay,t.wHour,t.wMinute,t.wSecond);
    if (FAILED(dialog->SetOptions(FOS_PATHMUSTEXIST|FOS_FORCEFILESYSTEM|FOS_DONTADDTORECENT|FOS_NOCHANGEDIR|FOS_OVERWRITEPROMPT|FOS_STRICTFILETYPES)) ||
        FAILED(dialog->SetDefaultExtension(L"png")) || FAILED(dialog->SetFileTypes(1,&pngType)) ||
        FAILED(dialog->SetFileName(name))) return E_FAIL;
    dialog->SetTitle(english?L"Save PNG · Lefty":L"保存 PNG · 左助");
    hr=dialog->Show(owner);
    if (FAILED(hr)) return hr;
    ComPtr<IShellItem> item;
    PWSTR raw{};
    if (FAILED(dialog->GetResult(&item)) || FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&raw))) return E_FAIL;
    std::unique_ptr<wchar_t,decltype(&CoTaskMemFree)> hold(raw,CoTaskMemFree);
    std::wstring target=raw;
    if (target.size()<7 || _wcsicmp(target.c_str()+target.size()-4,L".png") || target[1]!=L':' ||
        target.find(L':',2)!=std::wstring::npos) return E_INVALIDARG;
    const auto existing=GetFileAttributesW(target.c_str());
    if (existing!=INVALID_FILE_ATTRIBUTES && (existing&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT))) return E_ACCESSDENIED;
    GUID nonce{};
    wchar_t temporary[42]{};
    if (FAILED(CoCreateGuid(&nonce)) || !StringFromGUID2(nonce,temporary,42)) return E_FAIL;
    std::wstring stage=target.substr(0,target.find_last_of(L'\\')+1)+temporary+L".tmp";
    hr=media::savePng(image,stage);
    if (FAILED(hr)) return hr;
    if (existing==INVALID_FILE_ATTRIBUTES?MoveFileW(stage.c_str(),target.c_str()):
        ReplaceFileW(target.c_str(),stage.c_str(),nullptr,0,nullptr,nullptr)) return S_OK;
    hr=HRESULT_FROM_WIN32(GetLastError());
    DeleteFileW(stage.c_str());
    return hr;
}
std::wstring output(bool movie,const std::wstring& extension=L"mp4") {
    PWSTR p{};
    if (FAILED(SHGetKnownFolderPath(movie?FOLDERID_Videos:FOLDERID_Pictures,KF_FLAG_CREATE,nullptr,&p))) return {};
    std::wstring dir=p;
    CoTaskMemFree(p);
    dir+=L"\\Lefty";
    if (!CreateDirectoryW(dir.c_str(),nullptr) && GetLastError()!=ERROR_ALREADY_EXISTS) return {};
    SYSTEMTIME t{};
    GetLocalTime(&t);
    wchar_t name[100]{};
    swprintf_s(name,L"\\Lefty-%04u%02u%02u-%02u%02u%02u-%03u.%s",t.wYear,t.wMonth,t.wDay,t.wHour,t.wMinute,
        t.wSecond,t.wMilliseconds,movie?extension.c_str():L"png");
    return dir+name;
}
bool png(const Frame& f,bool verifyOnly=false,const wchar_t* fixturePath=nullptr) {
    if (!valid(f)) return false;
    ComPtr<IWICImagingFactory> factory;
    ComPtr<IWICBitmapEncoder> encoder;
    ComPtr<IWICBitmapFrameEncode> page;
    ComPtr<IStream> stream;
    WICPixelFormatGUID format=GUID_WICPixelFormat32bppBGR;
    if (FAILED(CreateStreamOnHGlobal(nullptr,TRUE,&stream)) ||
        FAILED(CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory))) ||
        FAILED(factory->CreateEncoder(GUID_ContainerFormatPng,nullptr,&encoder)) ||
        FAILED(encoder->Initialize(stream.Get(),WICBitmapEncoderNoCache)) ||
        FAILED(encoder->CreateNewFrame(&page,nullptr)) || FAILED(page->Initialize(nullptr)) ||
        FAILED(page->SetSize(f.width,f.height)) || FAILED(page->SetPixelFormat(&format))) return false;
    ComPtr<IWICBitmap> input;
    if (FAILED(factory->CreateBitmapFromMemory(f.width,f.height,GUID_WICPixelFormat32bppBGR,f.width*4,
        static_cast<UINT>(f.bgra.size()),const_cast<BYTE*>(f.bgra.data()),&input)) ||
        FAILED(page->WriteSource(input.Get(),nullptr)) || FAILED(page->Commit()) || FAILED(encoder->Commit())) return false;
    if (verifyOnly) {
        ComPtr<IWICBitmapDecoder> decoder;
        ComPtr<IWICBitmapFrameDecode> decoded;
        ComPtr<IWICFormatConverter> converter;
        UINT width{},height{};
        std::vector<BYTE> bytes(f.bgra.size());
        if (FAILED(stream->Seek({},STREAM_SEEK_SET,nullptr)) ||
            FAILED(factory->CreateDecoderFromStream(stream.Get(),nullptr,WICDecodeMetadataCacheOnLoad,&decoder)) ||
            FAILED(decoder->GetFrame(0,&decoded)) || FAILED(decoded->GetSize(&width,&height)) ||
            width!=static_cast<UINT>(f.width) || height!=static_cast<UINT>(f.height) ||
            FAILED(factory->CreateFormatConverter(&converter)) ||
            FAILED(converter->Initialize(decoded.Get(),GUID_WICPixelFormat32bppBGR,WICBitmapDitherTypeNone,nullptr,0,WICBitmapPaletteTypeCustom)) ||
            FAILED(converter->CopyPixels(nullptr,width*4,static_cast<UINT>(bytes.size()),bytes.data()))) return false;
        for (size_t i=0;i<bytes.size();i+=4) if (memcmp(&bytes[i],&f.bgra[i],3)) return false;
        return true;
    }
    auto path=fixturePath?std::wstring(fixturePath):output(false);
    if (path.empty()) return false;
    HGLOBAL handle{};
    STATSTG stat{};
    if (FAILED(GetHGlobalFromStream(stream.Get(),&handle)) || FAILED(stream->Stat(&stat,STATFLAG_NONAME)) ||
        stat.cbSize.HighPart || !stat.cbSize.LowPart) return false;
    auto data=GlobalLock(handle);
    if (!data) return false;
    HANDLE file=CreateFileW(path.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
    bool ok=false;
    if (file!=INVALID_HANDLE_VALUE) {
        DWORD written=0;
        ok=WriteFile(file,data,stat.cbSize.LowPart,&written,nullptr) && written==stat.cbSize.LowPart;
        CloseHandle(file);
        if (!ok) DeleteFileW(path.c_str());
    }
    GlobalUnlock(handle);
    return ok;
}
bool copyImage(HWND win,const Frame& f) {
    if (!valid(f)) return false;
    auto header=info(f).bmiHeader;
    return clipboard(win,CF_DIB,&header,sizeof(header),f.bgra.data(),f.bgra.size());
}
}
struct Capture::Impl {
    enum class Phase { Idle, Loading, Select, Review, Countdown, Recording, Scrolling, Recognizing };
    Phase stage{};
    Mode mode{};
    std::unique_ptr<Scrolling> scrolling;
    ScrollDock dock;
    bool pendingEnd{},warned{},lastFocus{};
    bool reading{};
    Settings settings;
    RecordingOptions recording;
    ULONGLONG began{},pausedAt{},pauseMs{};
    bool injected{};
    bool en{},drag{},busy{},copyText{};
    HWND win{},edit{};
    HFONT labelFont{};
    RECT labelBox{};
    bool composing{},contrast{};
    int hoveredRecordButton{-1};
    HWND testDocument{};
    HMONITOR monitor{};
    RECT bounds{},region{},preview{},lockedRegion{};
    POINT anchor{},cursor{};
    Frame desktop,shade,base,incoming;
    Overlay canvas;
    const Frame& image() const noexcept {return canvas.image(base);}
    bar::Bar tools;
    bool palette{},showOriginal{},liveSelection{};
    bool snapshotOnly{},excludeFromRecording{};
    HWND originalWindow{};
    std::vector<RECT> windows;
    int pending{},grip{},thickness=4;
    DWORD ink=0xffee4240;
    RECT original{};
    POINT pointer{};
    static constexpr DWORD colors[]{0xffee4240,0xffffd700,0xff00ff7f,0xff00bfff,0xffffffff,0xff000000};
    std::vector<Mark> marks,redo;
    Mark current;
    int tool=bar::Resize,count{};
    std::atomic_bool finish{};
    std::atomic_bool paused{};
    std::jthread worker;
    unsigned sequence{};
    std::atomic<unsigned> completed{};
    HRESULT result{};
    std::wstring recognized,notice,path;
    std::function<void(const std::wstring&,const std::wstring&)> done;
    const wchar_t* tr(const wchar_t* zh,const wchar_t* english) const {return en?english:zh;}
    ~Impl() { stop(); }
    void stop() {
        dock.close();
        scrolling.reset();
        stage=Phase::Idle;
        if (worker.joinable()) { worker.request_stop(); worker.join(); }
        if (win) DestroyWindow(win);
        win=edit=nullptr;
        if (labelFont) {DeleteObject(labelFont);labelFont=nullptr;}
        desktop={};
        shade={};
        base={};
        canvas={};
        incoming={};
        std::wstring{}.swap(recognized);
        marks.clear();redo.clear();current={};
        done={};
        busy=drag=false;
    }
    void end(std::wstring msg={},std::wstring text={}) {
        auto callback=std::move(done);
        stop();
        if (callback) callback(msg,text);
    }
    void collectWindows() {
        windows.clear();
        if (testDocument || mode!=Mode::Snap) return;
        auto next=win;
        for (int n=0;n<512 && (next=GetWindow(next,GW_HWNDNEXT))!=nullptr;++n) {
            if (!IsWindowVisible(next) || IsIconic(next)) continue;
            constexpr LONG_PTR transparent=WS_EX_LAYERED|WS_EX_TRANSPARENT;
            if ((GetWindowLongPtrW(next,GWL_EXSTYLE)&transparent)==transparent) continue;
            DWORD cloaked{};
            if (SUCCEEDED(DwmGetWindowAttribute(next,DWMWA_CLOAKED,&cloaked,sizeof(cloaked))) && cloaked) continue;
            RECT r{},clip{};
            if (FAILED(DwmGetWindowAttribute(next,DWMWA_EXTENDED_FRAME_BOUNDS,&r,sizeof(r))) && !GetWindowRect(next,&r)) continue;
            if (!IntersectRect(&clip,&r,&bounds) || clip.right-clip.left<6 || clip.bottom-clip.top<6) continue;
            OffsetRect(&clip,-bounds.left,-bounds.top);
            windows.push_back(clip);
            if (clip.right-clip.left==desktop.width && clip.bottom-clip.top==desktop.height) break;
        }
    }
    RECT windowAt(POINT pt) const {
        if (mode==Mode::Snap) for (auto& r:windows) if (PtInRect(&r,pt)) return r;
        return {};
    }
    RECT resolve(POINT first,POINT last) const {
        RECT area=rect(first,last);
        int w=area.right-area.left,h=area.bottom-area.top;
        if (w>=6 && h>=6) return area;
        if (w<=3 && h<=3) return windowAt(first);
        return {};
    }
    bool refreshDesktop(bool selectedLive=false) {
        if (!originalWindow || !IsWindow(originalWindow) || testDocument || injected) return false;
        bool visible=mode==Mode::Snap && showOriginal;
        if ((IsWindowVisible(originalWindow)!=FALSE)==visible) return false;
        ShowWindow(win,SW_HIDE);
        ShowWindow(originalWindow,visible?SW_SHOWNOACTIVATE:SW_HIDE);
        liveSelection=selectedLive;
        stage=Phase::Loading;
        windows.clear();desktop={};shade={};
        DwmFlush();
        launch();
        return true;
    }
    bool createSelector() {
        refreshContrast();
        WNDCLASSW cls{};
        cls.hInstance=GetModuleHandleW(nullptr);
        cls.lpszClassName=L"Lefty.Native.Snip";
        cls.lpfnWndProc=proc;
        cls.style=CS_DBLCLKS;
        cls.hCursor=LoadCursorW(nullptr,IDC_CROSS);
        RegisterClassW(&cls);
        win=CreateWindowExW(WS_EX_TOPMOST|WS_EX_TOOLWINDOW,cls.lpszClassName,tr(L"左助 · 截图",L"Lefty · Capture"),WS_POPUP|WS_CLIPCHILDREN,
            bounds.left,bounds.top,bounds.right-bounds.left,bounds.bottom-bounds.top,nullptr,nullptr,cls.hInstance,this);
        if (!win) return false;
        // Exclude the entire selector (including its editor) before showing
        // any pixels over an independent recording. Never cancel the recorder.
        return !excludeFromRecording || SetWindowDisplayAffinity(win,WDA_EXCLUDEFROMCAPTURE);
    }
    bool start() {
        POINT pt{};
        GetCursorPos(&pt);
        monitor=MonitorFromPoint(pt,MONITOR_DEFAULTTOPRIMARY);
        MONITORINFO mi{}; mi.cbSize=sizeof(mi);
        if (!GetMonitorInfoW(monitor,&mi)) return false;
        bounds=mi.rcMonitor;
        if (testDocument && !GetWindowRect(testDocument,&bounds)) return false;
        if (!createSelector()) return false;
        if (valid(base)) {
            injected=true;mode=Mode::Snap;
            tools.dpi=static_cast<int>(GetDpiForWindow(win));tools.en=en;
            review();
            return true;
        }
        if (refreshDesktop()) return true;
        stage=Phase::Loading;
        DwmFlush();
        launch();
        return true;
    }
    void launch() {
        if (busy) return;
        busy=true;
        auto phase=stage;
        media::Source src{testDocument?nullptr:monitor,testDocument,phase==Phase::Loading?RECT{}:phase==Phase::Recording?lockedRegion:region};
        worker=std::jthread([this,phase,src,id=++sequence](std::stop_token token){
            HRESULT hr=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
            result=hr;
            if (SUCCEEDED(hr)) {
                if (phase==Phase::Recognizing) {
                    const auto& frame=image();
                    result=media::ocr(frame.bgra,frame.width,frame.height,recognized,token,en);
                }
                else if (phase==Phase::Recording) result=media::record(src,path,recording.ext==L"mp4"?24:12,
                    finish,token,recording.audio,&paused,&recording.devices);
                else result=media::capture(src,incoming,token);
                CoUninitialize();
            }
            if (!token.stop_requested()) {
                completed.store(id);
                PostMessageW(win,WM_APP,id,0);
            }
        });
    }
    void complete() {
        if (!busy) return;
        worker.join();
        busy=false;
        if (stage==Phase::Recording) {
            end(SUCCEEDED(result) && result!=S_FALSE?L"":tr(L"录制失败",L"Recording failed"));
            return;
        }
        if (stage==Phase::Recognizing) {
            stage=Phase::Review;
            if (FAILED(result) || recognized.empty()) notice=tr(L"未识别到文字，请检查系统 OCR 语言包",L"No text. Check the Windows OCR language pack.");
            else if (!copyText) {
                std::wstring selectedText;
                int action=pickWords(win,en,settings,image(),recognized,selectedText);
                if (action==IDOK) {end({},std::move(selectedText));return;}
                if (action==IDCANCEL) {end();return;}
                notice=tr(L"无法打开取词面板",L"Could not open the text picker");
            }
            else if (clipboard(win,CF_UNICODETEXT,recognized.c_str(),(recognized.size()+1)*2)) { end(); return; }
            else notice=tr(L"剪贴板不可用",L"Clipboard busy");
        } else if (stage==Phase::Loading) {
            if (FAILED(result) || !valid(incoming) || incoming.width!=bounds.right-bounds.left || incoming.height!=bounds.bottom-bounds.top) {
                end(tr(L"无法捕获此屏幕",L"Screen capture failed")); return;
            }
            desktop=std::move(incoming);
            shade=desktop;
            for (size_t i=0;i<shade.bgra.size();i+=4) {
                for (size_t c=0;c<3;++c) shade.bgra[i+c]=static_cast<BYTE>(shade.bgra[i+c]*49/100+6);
            }
            stage=Phase::Select;
            tools.dpi=static_cast<int>(GetDpiForWindow(win));tools.en=en;
            if (liveSelection) {liveSelection=false;selected();return;}
            GetCursorPos(&pointer);ScreenToClient(win,&pointer);
            layout();
            ShowWindow(win,SW_SHOW);
            SetForegroundWindow(win);
            SetFocus(win);
            collectWindows();
        }
        InvalidateRect(win,nullptr,FALSE);
    }
    void resizePreview() {
        int width=bounds.right-bounds.left,height=bounds.bottom-bounds.top;
        int top=tools.px(44),bottom=mode==Mode::Scroll?tools.plate.top-tools.px(10):height-tools.px(62);
        int usable=std::max(1,bottom-top);
        double ratio=std::min({1.,double(width-tools.px(40))/base.width,double(usable)/base.height});
        int dx=std::max(1,static_cast<int>(base.width*ratio)),dy=std::max(1,static_cast<int>(base.height*ratio));
        int y=top+(usable-dy)/2;
        preview={(width-dx)/2,y,(width-dx)/2+dx,y+dy};
    }
    void review() {
        reading=false;
        if (scrolling) {
            dock.close();
            scrolling->stop();
            scrolling->consume(base);
            scrolling.reset();
        }
        KillTimer(win,1);
        KillTimer(win,2);
        if (busy) { worker.request_stop();worker.join();busy=false; }
        if (!valid(base)) { end(tr(L"没有可用画面，请重新框选。",L"No usable view. Reselect the area."));return; }
        stage=Phase::Review;
        tools.visible=true;
        notice.clear();
        canvas={};
        if (mode!=Mode::Scroll && !injected) preview=region;
        else resizePreview();
        layout();
        SetWindowPos(win,HWND_TOPMOST,bounds.left,bounds.top,bounds.right-bounds.left,bounds.bottom-bounds.top,SWP_SHOWWINDOW);
        SetForegroundWindow(win);
        SetFocus(win);
        InvalidateRect(win,nullptr,FALSE);
    }
    void beginScroll() {
        if (region.right-region.left<6 || region.bottom-region.top<24) {
            stage=Phase::Select;
            region=preview={};base={};canvas={};grip=0;
            notice=tr(L"选区太小，请重新框选正文",L"Choose a larger area of the document");
            layout();InvalidateRect(win,nullptr,FALSE);return;
        }
        stage=Phase::Scrolling;
        // The frozen selector may include the previous application, a hover
        // state or a different scroll position. Start only from a live frame.
        desktop={};shade={};base={};canvas={};windows.clear();
        pendingEnd=warned=false;
        notice.clear();
        scrolling=std::make_unique<Scrolling>();
        if (!testDocument) scrolling->shortcuts(win);
        dock.render=[this](HDC dc,RECT r){paintScroll(dc,r);};
        if (!dock.start(win,bounds,region,en,scrolling->hasEnter(),scrolling->hasEscape(),testDocument)) {
            reselectScroll(tr(L"请缩小范围，在选区旁留出预览空间",L"Leave space beside the region for the preview"));
            return;
        }
        if (auto pane=dock.window()) {
            RECT client{};GetClientRect(pane,&client);
            surface::corners(pane,client.right,client.bottom,10);
        }
        DwmFlush();
        scrolling->start(win,{testDocument?nullptr:monitor,testDocument,region},false);
        lastFocus=dock.focused();
        SetTimer(win,2,100,nullptr);
        dock.update();
    }
    void reselectScroll(const wchar_t* hint=L"") {
        KillTimer(win,1);KillTimer(win,2);
        if (scrolling) scrolling->setAutomatic(false);
        scrolling.reset();
        dock.close();
        pendingEnd=warned=false;
        region=preview={};base={};canvas={};current={};grip=pending=0;
        tools.visible=true;tools.hover=0;tool=bar::Resize;
        notice=hint;
        mode=Mode::Scroll;
        stage=Phase::Loading;
        ShowWindow(win,SW_HIDE);
        DwmFlush();
        launch();
    }
    bool canAuto() const {
        return !testDocument && scrolling && scrolling->seen && valid(base) && !scrolling->partial &&
            !scrolling->blank && !scrolling->limit && !scrolling->unavailable() &&
            !pendingEnd && !warned && dock.focused() && dock.target();
    }
    void toggleAuto() {
        if (!scrolling || testDocument) return;
        notice.clear();
        if (scrolling->automatic()) scrolling->setAutomatic(false);
        else if (!canAuto() || !scrolling->setAutomatic(true,dock.target(),dock.selection()))
            notice=tr(L"请先单击选区内的正文，或手动滚动。",L"Click in the document first, or scroll manually.");
        dock.update();
    }
    void updateScroll() {
        if (!scrolling) return;
        auto& stream=*scrolling;
        bool automatic=stream.automatic(),focus=dock.focused();
        if (automatic) {
            if (!canAuto()) stream.setAutomatic(false);
            else stream.tick();
            if (!stream.automatic())
                notice=tr(L"自动滚动已停止，可手动继续。",L"Auto-scroll stopped. Continue manually.");
        }
        if (focus!=lastFocus || automatic!=stream.automatic()) {
            lastFocus=focus;
            dock.update();
        }
    }
    void consumeScroll() {
        if (!scrolling) return;
        auto& stream=*scrolling;
        auto before=stream.stitched;
        bool seen=stream.seen,partial=stream.partial,blank=stream.blank;
        stream.consume(base);
        if (before!=stream.stitched || (!seen && stream.seen)) {warned=false;notice.clear();}
        if (stream.automatic() && !canAuto()) stream.setAutomatic(false);
        if (seen!=stream.seen || blank!=stream.blank || partial!=stream.partial ||
            before!=stream.stitched || stream.unavailable() || stream.limit) dock.update();
    }
    void finishScroll() {
        if (pendingEnd || !scrolling) return;
        scrolling->setAutomatic(false);
        consumeScroll();
        if (warned || scrolling->limit) {
            if (valid(base)) review(); else reselectScroll();
            return;
        }
        if ((scrolling->blank || scrolling->terminal()) && !valid(base)) {reselectScroll();return;}
        pendingEnd=true;
        if (!SetTimer(win,1,330,nullptr)) {
            pendingEnd=false;
            if (valid(base)) review(); else reselectScroll();
            return;
        }
        dock.update();
    }
    void paintScroll(HDC dc,RECT r) {
        if (!scrolling) return;
        auto& stream=*scrolling;
        bool passive=dock.passive(),ready=stream.seen && valid(base);
        int bottom=passive?42:82;
        int w=r.right-18,h=r.bottom-bottom-83;
        bar::fill(dc,r,RGB(24,27,33));
        surface::outline(dc,r,10,RGB(92,101,116));
        if (w<=0 || h<=0) return;
        bar::Font font(dc,r.right<206?12:14);
        auto title=ready?std::to_wstring(base.width)+L" × "+std::to_wstring(base.height)+
            L" px   ·   +"+std::to_wstring(stream.stitched):tr(L"一截到底",L"The Long Shot");
        bar::text(dc,{3,1,r.right-3,32},title.c_str(),RGB(153,202,255));
        if (ready) {
            double scale=std::min(double(w)/base.width,double(h)/base.height);
            int x=std::max(1,int(base.width*scale)),y=std::max(1,int(base.height*scale));
            RECT img{(r.right-x)/2,36,(r.right-x)/2+x,36+y};
            draw(dc,base,img);
            auto outline=img;
            InflateRect(&outline,2,2);
            bar::stroke(dc,outline,RGB(64,163,254));
            img.top=std::max(img.top,img.bottom-std::max<LONG>(1,LONG((region.bottom-region.top)*scale)));
            bar::stroke(dc,img,RGB(85,255,173));
        }
        bool warning=stream.partial || stream.blank || warned || stream.unavailable();
        auto hint=pendingEnd?tr(L"正在检查最后一屏…",L"Checking final frame…"):
            stream.limit?tr(L"已达长图上限，请保留预览部分。",L"Size limit reached. Keep the preview."):
            warned?tr(L"末屏未接入。再次完成仅保留预览。",L"Last view not added. Finish again to keep the preview."):
            stream.terminal()?tr(L"取图中断，请重新框选正文。",L"Capture interrupted. Reselect the document."):
            stream.blank?tr(L"画面空白，请显示正文或重选区域。",L"Blank frame. Show the document or reselect."):
            stream.unavailable()?tr(L"暂时无法取图，正在重试…",L"Capture interrupted. Retrying…"):
            stream.partial?tr(L"重叠不足，滚回预览末尾，再慢慢下滚。",L"Scroll back to the preview, then down slowly."):
            !ready?tr(L"正在取得第一屏…",L"Waiting for the first view…"):
            !notice.empty()?notice.c_str():
            stream.automatic()?tr(L"正在自动向下滚动。",L"Scrolling down automatically."):
            !dock.focused()?tr(L"单击选区内的正文，再向下滚动。",L"Click the document, then scroll down."):
            tr(L"在正文内向下滚动，保留约三分之一重叠。",L"Scroll down with one-third overlap.");
        RECT guide{7,r.bottom-bottom-44,r.right-7,r.bottom-bottom};
        SetTextColor(dc,warning?RGB(255,191,100):RGB(224,234,245));
        DrawTextW(dc,hint,-1,&guide,DT_WORDBREAK|DT_CENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
        if (passive) {
            bar::text(dc,{3,r.bottom-39,r.right-3,r.bottom-4},
                ready?tr(L"Enter 完成    Esc 取消",L"Enter finish    Esc cancel"):tr(L"Enter 重选    Esc 取消",L"Enter reselect    Esc cancel"));
            return;
        }
        for (int i=ScrollDock::cancel;i<=ScrollDock::autoScroll;++i) {
            auto b=ScrollDock::button(r,i);
            bool primary=i==ScrollDock::done,autoButton=i==ScrollDock::autoScroll;
            const wchar_t* caption=i==ScrollDock::cancel?tr(L"取消",L"Cancel"):
                i==ScrollDock::reselect?tr(L"重选",L"Reselect"):
                primary?(warned?tr(L"保留",L"Keep"):tr(L"完成",L"Finish")):
                stream.automatic()?tr(L"停止自动滚动",L"Stop auto-scroll"):
                tr(L"自动滚动 · 仅当前窗口",L"Auto · This window only");
            surface::roundBox(dc,b,7,primary?bar::accent:autoButton&&stream.automatic()?RGB(31,90,92):RGB(48,56,70));
            bar::text(dc,b,caption,primary?bar::surface:autoButton&&!canAuto()&&!stream.automatic()?RGB(165,178,190):bar::ink);
        }
    }
    void selected() {
        notice.clear();
        if (mode==Mode::Scroll) {beginScroll();return;}
        base=crop(desktop,region);
        if (mode==Mode::Snap) {
            review();
            if (pending) { int id=pending;pending=0;invoke(id); }
            return;
        }
        // Recording is never armed by releasing the mouse. Review keeps the
        // frozen source available for adjusting all four edges and corners.
        tool=bar::Resize;
        tools.visible=true;
        review();
    }
    bool validRecording() const {
        if (region.left<0 || region.top<0 || region.right>desktop.width || region.bottom>desktop.height) return false;
        int w=region.right-region.left,h=region.bottom-region.top;
        if (w<6 || h<6 || w>8192 || h>8192) return false;
        if (recording.ext==L"mp4") {w+=(w&1);h+=(h&1);}
        return int64_t(w)*h<=9000000;
    }
    void refreshContrast() {
        HIGHCONTRASTW high{sizeof(high)};
        contrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(high),&high,0) && (high.dwFlags&HCF_HIGHCONTRASTON);
        tools.contrast=contrast;
    }
    COLORREF paper() const {return contrast?GetSysColor(COLOR_WINDOW):panelPaper(settings.theme);}
    COLORREF foreground() const {return contrast?GetSysColor(COLOR_WINDOWTEXT):settings.theme==1?RGB(244,244,244):settings.theme==2?RGB(48,45,38):RGB(32,32,32);}
    COLORREF layer() const {return contrast?paper():panelLayer(settings.theme);}
    COLORREF actionFill() const {return contrast?GetSysColor(COLOR_HIGHLIGHT):foreground();}
    COLORREF onPrimary() const {return contrast?GetSysColor(COLOR_HIGHLIGHTTEXT):paper();}
    COLORREF edge() const {return contrast?foreground():panelEdge(settings.theme);}
    void paintRecorder(HDC dc) const {
        if (!tools.visible) return;
        auto r=tools.plate;
        auto px=[&](int dip){return tools.px(dip);};
        surface::roundBox(dc,r,px(14),paper());
        surface::outline(dc,r,px(14),edge());
        RECT caption{r.left+px(4),r.top+px(4),r.right-px(4),r.top+px(31)};
        surface::roundBox(dc,caption,px(10),layer());
        {
            bar::Font font(dc,px(14),FW_SEMIBOLD);
            caption.left+=px(9);
            SetTextColor(dc,foreground());
            DrawTextW(dc,tr(L"左助 · 开录",L"Lefty · Roll Camera"),-1,&caption,DT_SINGLELINE|DT_LEFT|DT_VCENTER);
            auto dimensions=std::to_wstring(region.right-region.left)+L" × "+std::to_wstring(region.bottom-region.top)+
                L" px   ·   X "+std::to_wstring(bounds.left+region.left)+L"   Y "+std::to_wstring(bounds.top+region.top);
            RECT size{caption.left,r.top+px(33),r.right-px(13),r.top+px(60)};
            DrawTextW(dc,dimensions.c_str(),-1,&size,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS);
        }
        bool allowed=validRecording();
        {
            bar::Font font(dc,px(13));
            RECT tip{r.left+px(14),r.top+px(97),r.right-px(14),r.bottom-px(52)};
            auto description=recordingLabel()+(recording.ext==L"mp4"?L"  ·  24 fps":L"  ·  12 fps");
            unsigned seconds=recording.devices.maxSeconds;
            if (!seconds) seconds=recording.ext==L"mp4"?600u:30u;
            description+=L"  ·  "+std::to_wstring(seconds)+L" s\n";
            description+=tr(L"3 秒后录制选区内的一切，包括通知。\n自动保存至「视频\\Lefty」。",
                            L"After 3 seconds everything in this area is recorded,\nincluding alerts. Saved to Videos\\Lefty.");
            if (!allowed) description=tr(L"选区过大，请拖动边角调整，或重新框选。",L"Region too large. Resize or reselect.");
            SetTextColor(dc,foreground());
            DrawTextW(dc,description.c_str(),-1,&tip,DT_WORDBREAK|DT_END_ELLIPSIS|DT_NOPREFIX);
        }
        for (auto& b:tools.buttons) {
            bool mainAction=b.id==bar::Done && allowed;
            auto button=b.bounds;
            if (b.id==bar::Cancel) {button.top+=px(4);button.right-=px(4);}
            surface::roundBox(dc,button,px(8),mainAction?actionFill():layer());
            if (tools.hover==b.id || contrast) surface::outline(dc,button,px(8),foreground());
            else if (!mainAction && b.id!=bar::Cancel) surface::outline(dc,button,px(8),surface::mix(layer(),edge(),60));
            if (mainAction && tools.hover==b.id) {
                RECT focus=button;
                InflateRect(&focus,-px(2),-px(2));
                surface::outline(dc,focus,px(6),onPrimary());
            }
            bar::Font font(dc,px(b.id==bar::Cancel?20:14),mainAction?FW_SEMIBOLD:FW_NORMAL);
            bar::text(dc,button,b.caption,mainAction?onPrimary():foreground());
        }
    }
    std::wstring recordingLabel() const {
        std::wstring format=recording.ext;
        CharUpperBuffW(format.data(),DWORD(format.size()));
        auto source=recording.audio==media::Audio::Both?tr(L"系统声音 + 麦克风",L"System + mic"):
            recording.audio==media::Audio::System?tr(L"系统声音",L"System audio"):
            recording.audio==media::Audio::Microphone?tr(L"麦克风",L"Microphone"):tr(L"无声",L"Silent");
        return format+L"  ·  "+source;
    }
    void startRecording() {
        if (stage!=Phase::Review || mode!=Mode::Record || !tools.record || drag || busy) return;
        if (!validRecording()) {
            notice=tr(L"选区过大或过小，请调整后再开始。",L"Resize the region before starting.");
            InvalidateRect(win,nullptr,FALSE);return;
        }
        lockedRegion=region;
        RECT screen=lockedRegion;OffsetRect(&screen,bounds.left,bounds.top);
        int gap=tools.px(10),w=std::min<LONG>(tools.px(462),bounds.right-bounds.left);
        int h=tools.px(70);
        int x=std::clamp<LONG>(screen.right-w,bounds.left,bounds.right-w);
        int y=screen.bottom+h+gap<=bounds.bottom?screen.bottom+gap:
            screen.top-h-gap>=bounds.top?screen.top-h-gap:bounds.top+gap;
        if (GetCapture()==win) ReleaseCapture();
        ShowWindow(win,SW_HIDE);
        SetWindowLongPtrW(win,GWL_EXSTYLE,GetWindowLongPtrW(win,GWL_EXSTYLE)|WS_EX_NOACTIVATE);
        SetWindowPos(win,HWND_TOPMOST,x,y,w,h,SWP_FRAMECHANGED|SWP_NOACTIVATE);
        // Only the compact controls may clip corners. The full-screen picker
        // and the exact pixel rectangle passed to the encoder stay rectangular.
        surface::panel(win,settings.theme==1,contrast);
        surface::corners(win,w,h,tools.px(13));
        desktop={};shade={};base={};canvas={};windows.clear();
        count=3;
        stage=Phase::Countdown;
        notice.clear();
        dock.markRecording(screen);
        ShowWindow(win,SW_SHOWNOACTIVATE);
        if (!SetWindowDisplayAffinity(win,WDA_EXCLUDEFROMCAPTURE)) {
            end(tr(L"无法排除控制栏，未开始录制。",L"Cannot exclude the controls. Recording cancelled."));return;
        }
        if (!SetTimer(win,1,1000,nullptr)) {end();return;}
        InvalidateRect(win,nullptr,FALSE);
    }
    void togglePause() {
        if (finish.load()) return;
        auto now=GetTickCount64();
        if (paused.load()) {pauseMs+=now-pausedAt;paused=false;}
        else {pausedAt=now;paused=true;}
    }
    void timer() {
        if (stage==Phase::Countdown && --count<=0) {
            KillTimer(win,1);
            MONITORINFO monitorInfo{};
            monitorInfo.cbSize=sizeof(monitorInfo);
            if (IsRectEmpty(&lockedRegion) || !GetMonitorInfoW(monitor,&monitorInfo) || !EqualRect(&bounds,&monitorInfo.rcMonitor)) {
                end(tr(L"显示器发生变化，未开始录制",L"Display changed. Recording cancelled."));return;
            }
            path=output(true,recording.ext);
            if (path.empty()) { end(tr(L"视频目录不可用",L"Videos unavailable"));return; }
            stage=Phase::Recording;
            finish=false;
            began=GetTickCount64();
            SetTimer(win,1,400,nullptr);
            launch();
        } else if (stage==Phase::Scrolling && pendingEnd) {
            KillTimer(win,1);
            pendingEnd=false;
            consumeScroll();
            if (!valid(base) || !scrolling->seen) {
                reselectScroll(tr(L"未取得可用画面，请避开空白区域重新框选。",L"No usable frame. Select the visible document again."));
                return;
            }
            if (!warned && (scrolling->partial || !scrolling->seen || scrolling->unavailable() || !scrolling->stitched)) {
                warned=true;
            } else { review();return; }
            dock.update();
        }
        InvalidateRect(win,nullptr,FALSE);
    }
    bool adjustable() const {
        return mode!=Mode::Scroll && marks.empty() && valid(desktop);
    }
    static COLORREF rgb(DWORD c) {return RGB((c>>16)&255,(c>>8)&255,c&255);}
    void layout() {
        RECT r{0,0,bounds.right-bounds.left,bounds.bottom-bounds.top};
        tools.snap=settings.enabled(Snap);
        tools.scroll=!snapshotOnly && settings.enabled(Scroll);
        tools.record=!snapshotOnly && settings.enabled(Record);
        tools.pin=settings.enabled(PinCapture);
        tools.copy=settings.enabled(CopyCapture);
        tools.full=settings.enabled(CopyFull);
        tools.canToggle=originalWindow && !testDocument;
        tools.showOriginal=showOriginal;
        tools.active=tool;
        tools.layout(r,preview,stage==Phase::Select,mode,adjustable(),!marks.empty(),!redo.empty());
        if (mode==Mode::Scroll && stage!=Phase::Select) {
            int dx=(r.right-tools.plate.right-tools.plate.left)/2;
            int dy=r.bottom-tools.px(12)-tools.plate.bottom;
            OffsetRect(&tools.plate,dx,dy);
            for (auto& button:tools.buttons) OffsetRect(&button.bounds,dx,dy);
            if (!reading && valid(base)) resizePreview();
        }
        if (stage==Phase::Select && pending) tools.active=pending;
    }
    RECT paletteRect() const {
        auto b=tools.button(bar::Ink);
        if (!b) return {};
        int w=tools.px(254),h=tools.px(75);
        int x=std::clamp(int(b->bounds.left)-w/2,6,std::max(6,int(tools.screen.right)-w-6));
        int y=tools.plate.top>h+10?tools.plate.top-h-5:tools.plate.bottom+5;
        return {x,y,x+w,y+h};
    }
    void paletteView(HDC dc) {
        auto r=paletteRect();
        bar::box(dc,r,bar::surface,tools.px(10));
        int cell=tools.px(30);
        for (int i=0;i<6;++i) {
            int x=r.left+tools.px(12)+tools.px(40)*i,y=r.top+tools.px(9);
            RECT swatch{x+2,y,x+cell-3,y+cell-5};
            bar::box(dc,swatch,rgb(colors[i]),cell/2);
            if (ink==colors[i]) {InflateRect(&swatch,2,2);surface::outline(dc,swatch,cell/2,bar::accent);}
        }
        int i=0;
        for (int width:{2,4,8,12}) {
            int x=r.left+tools.px(16)+i*2*cell,y=r.bottom-tools.px(18);
            bar::box(dc,{x,y-width/2,x+tools.px(42),y+(width+1)/2},width==thickness?bar::accent:bar::ink,width/2);
            ++i;
        }
    }
    int edgeAt(POINT p) const {
        if (stage!=Phase::Review || !adjustable()) return 0;
        RECT r=region;
        int d=tools.px(6);
        InflateRect(&r,d,d);
        if (!PtInRect(&r,p)) return 0;
        int bits=0;
        int dx=std::min<LONG>(d,(region.right-region.left)/4);
        int dy=std::min<LONG>(d,(region.bottom-region.top)/4);
        if (p.x<=region.left+dx) bits|=1;
        else if (p.x>=region.right-dx) bits|=2;
        if (p.y<=region.top+dy) bits|=4;
        else if (p.y>=region.bottom-dy) bits|=8;
        return bits?bits:tool==bar::Resize?16:0;
    }
    void cursorShape(POINT p) {
        auto shape=IDC_CROSS;
        if (!drag && (tools.hit(p) || palette)) shape=IDC_HAND;
        else switch (drag?grip:edgeAt(p)) {
        case 1:case 2:shape=IDC_SIZEWE;break;
        case 4:case 8:shape=IDC_SIZENS;break;
        case 5:case 10:shape=IDC_SIZENWSE;break;
        case 6:case 9:shape=IDC_SIZENESW;break;
        case 16:shape=IDC_SIZEALL;break;
        default: if (stage==Phase::Review && tool=='T') shape=IDC_IBEAM;break;
        }
        SetCursor(LoadCursorW(nullptr,shape));
    }
    void chooseAgain() {
        if (!valid(desktop)) return;
        if (!marks.empty() && MessageBoxW(win,tr(L"重新框选会清除标注，继续吗？",L"Reselect and clear annotations?"),tr(L"左助",L"Lefty"),MB_YESNO|MB_DEFBUTTON2)!=IDYES) return;
        stage=Phase::Select;
        marks.clear();redo.clear();base={};canvas={};region=preview={};current={};
        pending=grip=0;tool=bar::Resize;notice.clear();palette=false;
        layout();InvalidateRect(win,nullptr,FALSE);
    }
    void handleGrip(POINT pt) {
        int dx=pt.x-anchor.x,dy=pt.y-anchor.y;
        RECT r=original;
        if (grip==16) {
            OffsetRect(&r,std::clamp<LONG>(dx,-r.left,desktop.width-r.right),std::clamp<LONG>(dy,-r.top,desktop.height-r.bottom));
        } else {
            if (grip&1) r.left=std::clamp(r.left+dx,0L,r.right-6);
            if (grip&2) r.right=std::clamp(r.right+dx,r.left+6,static_cast<LONG>(desktop.width));
            if (grip&4) r.top=std::clamp(r.top+dy,0L,r.bottom-6);
            if (grip&8) r.bottom=std::clamp(r.bottom+dy,r.top+6,static_cast<LONG>(desktop.height));
        }
        region=preview=r;
    }
    void drawSelection(HDC dc,const RECT& r) {
        RECT outside=r;
        InflateRect(&outside,1,1);
        bar::stroke(dc,outside,bar::accent);
        InflateRect(&outside,1,1);
        bar::stroke(dc,outside,bar::accent);
        if (!drag && adjustable()) {
            int half=tools.px(4);
            for (int i=0;i<3;++i) for (int j=0;j<3;++j) {
                if (i==1 && j==1) continue;
                int x=r.left+(r.right-r.left)*i/2,y=r.top+(r.bottom-r.top)*j/2;
                RECT gripBox{x-half,y-half,x+half+1,y+half+1};
                surface::roundBox(dc,gripBox,half,bar::ink);
                surface::outline(dc,gripBox,half,RGB(3,149,184));
            }
        }
        auto size=std::to_wstring(bounds.left+r.left)+L","+std::to_wstring(bounds.top+r.top)+L"   "+
            std::to_wstring(r.right-r.left)+L" × "+std::to_wstring(r.bottom-r.top)+L" px";
        tools.label(dc,size,{r.left,r.top>=tools.px(38)?r.top-tools.px(36):r.bottom+tools.px(7)});
    }
    void paintEditor(HDC dc,RECT r) {
        if (valid(shade)) draw(dc,shade,r);
        else bar::fill(dc,r,RGB(19,23,30));
        if (stage==Phase::Select || grip) {
            auto selectedArea=drag?(grip?region:rect(anchor,cursor)):windowAt(pointer);
            if (drag || (!tools.hover && !IsRectEmpty(&selectedArea))) {
                auto saved=SaveDC(dc);
                IntersectClipRect(dc,selectedArea.left,selectedArea.top,selectedArea.right,selectedArea.bottom);
                draw(dc,desktop,r);RestoreDC(dc,saved);
                if (drag) drawSelection(dc,selectedArea);
                else bar::stroke(dc,selectedArea,bar::accent);
            }
        } else {
            auto saved=SaveDC(dc);
            if (mode==Mode::Scroll) IntersectClipRect(dc,0,tools.px(38),r.right,tools.plate.top-tools.px(4));
            draw(dc,image(),preview);
            RestoreDC(dc,saved);
            if (mode!=Mode::Scroll && !injected) drawSelection(dc,preview);
            if (drag && current.tool!='P') {
                auto tmp=rect(anchor,cursor);
                if (current.tool=='X') bar::fill(dc,tmp,RGB(21,21,21));
                else if (current.tool=='M') bar::stroke(dc,tmp,bar::accent);
                else if (current.tool=='H') bar::stroke(dc,tmp,rgb(ink));
                else {
                    auto pen=CreatePen(PS_SOLID,thickness,rgb(ink));
                    auto old=SelectObject(dc,pen);auto brush=SelectObject(dc,GetStockBrush(NULL_BRUSH));
                    if (current.tool=='A') { MoveToEx(dc,anchor.x,anchor.y,nullptr);LineTo(dc,cursor.x,cursor.y); }
                    else if (current.tool=='E') Ellipse(dc,tmp.left,tmp.top,tmp.right,tmp.bottom);
                    else Rectangle(dc,tmp.left,tmp.top,tmp.right,tmp.bottom);
                    SelectObject(dc,old);SelectObject(dc,brush);DeleteObject(pen);
                }
            }
        }
        if (drag) return;
        bool selecting=stage==Phase::Select;
        if (stage==Phase::Recognizing) {
            tools.label(dc,tr(L"正在本机识别…",L"Recognizing locally…"),{r.right/2,tools.px(10)},true);
            return;
        }
        if (tools.visible && !tools.hover && !palette) {
            if (selecting) {
                const auto* prompt=mode==Mode::Record?tr(L"拖动框选录制范围，松开后可调整",L"Drag a recording region. Adjust it before starting."):
                    mode==Mode::Scroll?tr(L"只框选可滚动正文，松开后向下滚动",L"Select the scrollable content, then scroll down."):L"";
                tools.label(dc,notice.empty()?prompt:notice,{r.right/2,tools.px(8)},true);
            } else if (mode==Mode::Record) {
                auto tip=recordingLabel()+tr(L"    拖动框内移动，拖动边角调整",L"    Move inside the frame or drag its edges");
                tools.label(dc,notice.empty()?tip:notice,{r.right/2,tools.px(8)},true);
            } else if (!notice.empty() || mode==Mode::Scroll) {
                auto help=tr(L"滚轮查看细节    空格适应窗口    保存和复制包含整图",L"Wheel for detail    Space to fit    Save or copy the entire image");
                tools.label(dc,notice.empty()?help:notice,{r.right/2,tools.px(5)},true);
            }
        }
        if (stage==Phase::Review && mode==Mode::Record) paintRecorder(dc);
        else tools.paintBar(dc,rgb(ink));
        if (palette) paletteView(dc);
        if (edit) {
            surface::roundBox(dc,labelBox,tools.px(9),paper());
            surface::outline(dc,labelBox,tools.px(9),foreground());
            bar::symbol(dc,'T',{labelBox.left+tools.px(17),(labelBox.top+labelBox.bottom)/2},tools.px(16),foreground());
        }
    }
    void paint(HDC dc) {
        RECT r{}; GetClientRect(win,&r);
        SetDCBrushColor(dc,paper());
        FillRect(dc,&r,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        if (stage==Phase::Select || stage==Phase::Review || stage==Phase::Recognizing) {paintEditor(dc,r);return;}
        if (stage==Phase::Scrolling) {paintScroll(dc,r);return;}
        if (stage!=Phase::Countdown && stage!=Phase::Recording) return;
        bar::Font font(dc,tools.px(14));
        std::wstring statusText;
        if (stage==Phase::Countdown) statusText=tr(L"即将开始  ",L"Starting in  ")+std::to_wstring(count);
        else {
            auto elapsed=((paused.load()?pausedAt:GetTickCount64())-began-pauseMs)/1000;
            wchar_t time[32]{};
            swprintf_s(time,L"  %02llu:%02llu",elapsed/60,elapsed%60);
            statusText=finish.load()?tr(L"正在保存…",L"Saving…"):
                std::wstring(paused.load()?tr(L"已暂停",L"Paused"):tr(L"录制中",L"Recording"))+time;
        }
        auto summary=std::to_wstring(lockedRegion.right-lockedRegion.left)+L" × "+
            std::to_wstring(lockedRegion.bottom-lockedRegion.top)+L"   "+recordingLabel();
        surface::roundBox(dc,{tools.px(4),tools.px(3),r.right-tools.px(4),tools.px(26)},tools.px(9),layer());
        surface::outline(dc,r,tools.px(13),edge());
        bar::text(dc,{0,0,r.right,tools.px(26)},summary.c_str(),foreground());
        int split=r.right*32/100;
        surface::roundBox(dc,{tools.px(7),tools.px(44),tools.px(16),tools.px(53)},tools.px(5),
            contrast?foreground():paused || finish?edge():RGB(220,67,64));
        bar::text(dc,{tools.px(17),tools.px(30),split,r.bottom-tools.px(4)},statusText.c_str(),foreground());
        if (finish) return;
        for (int i=0;i<3;++i) {
            if (i<2 && stage==Phase::Countdown) continue;
            auto button=recordButton(i,r);
            surface::roundBox(dc,button,tools.px(9),i==1?actionFill():layer());
            if (!contrast && i!=1) surface::outline(dc,button,tools.px(9),surface::mix(layer(),edge(),60));
            if (contrast || hoveredRecordButton==i) {
                RECT outline=button;
                if (i==1) InflateRect(&outline,-tools.px(2),-tools.px(2));
                surface::outline(dc,outline,tools.px(i==1?7:9),i==1?onPrimary():foreground());
            }
            const wchar_t* caption=i==0?(paused?tr(L"继续",L"Resume"):tr(L"暂停",L"Pause")):
                i==1?tr(L"停止并保存",L"Stop and save"):tr(L"取消",L"Cancel");
            bar::text(dc,button,caption,i==1?onPrimary():foreground());
        }
    }
    RECT recordButton(int id,RECT r) const {
        int split[]{32,51,81,100};
        return {r.right*split[id]/100+tools.px(2),tools.px(31),
                r.right*split[id+1]/100-tools.px(3),r.bottom-tools.px(5)};
    }
    int recordHit(POINT pt,RECT client) const {
        if (finish) return -1;
        for (int i=stage==Phase::Countdown?2:0;i<3;++i) {
            auto b=recordButton(i,client);
            if (PtInRect(&b,pt)) return i;
        }
        return -1;
    }
    POINT point(POINT p) const {
        return {std::clamp((p.x-preview.left)*base.width/(preview.right-preview.left),0L,base.width-1L),
                std::clamp((p.y-preview.top)*base.height/(preview.bottom-preview.top),0L,base.height-1L)};
    }
    void commit() {
        if (marks.size()>=256) { notice=tr(L"标注已达上限",L"Too many annotations");return; }
        marks.push_back(std::move(current));
        redo.clear();
        mark(canvas.edit(base),marks.back());
        layout();
        InvalidateRect(win,nullptr,FALSE);
    }
    static LRESULT CALLBACK labelProc(HWND w,UINT msg,WPARAM k,LPARAM l,UINT_PTR,DWORD_PTR owner) noexcept {
        auto& self=*reinterpret_cast<Impl*>(owner);
        if (msg==WM_IME_STARTCOMPOSITION) self.composing=true;
        if (msg==WM_IME_ENDCOMPOSITION || msg==WM_KILLFOCUS) self.composing=false;
        if (!self.composing && msg==WM_KEYDOWN && (k==VK_ESCAPE || k==VK_RETURN)) {
            PostMessageW(GetParent(w),WM_APP+2,k,0);
            return 0;
        }
        return DefSubclassProc(w,msg,k,l);
    }
    RECT labelBounds(POINT pt) const {
        const int width=std::min<int>(tools.px(264),tools.screen.right);
        const int height=std::min<int>(tools.px(36),tools.screen.bottom);
        const LONG x=std::clamp(pt.x,0L,tools.screen.right-width);
        const LONG y=std::clamp(pt.y,0L,tools.screen.bottom-height);
        return {x,y,x+width,y+height};
    }
    void click(POINT pt) {
        if (stage==Phase::Scrolling) { finishScroll(); return; }
        if (stage==Phase::Recording || stage==Phase::Countdown) {
            RECT client{};GetClientRect(win,&client);
            const auto i=recordHit(pt,client);
            if (i<0) return;
            if (i==2) {end();return;}
            if (i==1) finish=true;else togglePause();
            InvalidateRect(win,nullptr,FALSE);return;
        }
        if (edit || (stage!=Phase::Select && stage!=Phase::Review)) return;
        if (palette) {
            RECT paletteBox=paletteRect();
            if (PtInRect(&paletteBox,pt)) {
                int n=std::clamp<int>((pt.x-paletteBox.left-tools.px(8))/tools.px(30),0,7);
                if (pt.y-paletteBox.top<tools.px(42)) ink=colors[std::clamp<int>((pt.x-paletteBox.left-tools.px(8))/tools.px(40),0,5)];
                else {constexpr int sizes[]{2,4,8,12};thickness=sizes[n/2];}
            }
            palette=false;InvalidateRect(win,nullptr,FALSE);return;
        }
        int cmd=tools.hit(pt);
        if (cmd) {if (cmd>0) invoke(cmd);return;}
        notice.clear();grip=0;
        if (stage==Phase::Review) {
            grip=edgeAt(pt);
            if (grip) original=region;
            else {
                if (!PtInRect(&preview,pt)) {
                    if (adjustable()) {chooseAgain();anchor=cursor=pt;drag=true;SetCapture(win);}
                    return;
                }
                if (tool==bar::Resize) return;
                current=Mark{tool,{point(pt)},{},ink,thickness};
                if (tool=='N') {
                    current.number=1+static_cast<int>(std::count_if(marks.begin(),marks.end(),[](const Mark& m){return m.tool=='N';}));
                    commit();return;
                }
                if (tool=='T') {
                    labelBox=labelBounds(pt);
                    if (!labelFont) labelFont=CreateFontW(-tools.px(15),0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,
                        0,0,CLEARTYPE_QUALITY,0,L"Microsoft YaHei UI");
                    edit=CreateWindowExW(0,L"EDIT",L"",WS_CHILD|WS_VISIBLE|ES_AUTOHSCROLL,
                        labelBox.left+tools.px(33),labelBox.top+tools.px(7),
                        labelBox.right-labelBox.left-tools.px(41),tools.px(22),win,nullptr,GetModuleHandleW(nullptr),nullptr);
                    if (!edit || !SetWindowSubclass(edit,labelProc,1,DWORD_PTR(this))) {
                        if (edit) DestroyWindow(edit);
                        edit=nullptr;
                        notice=tr(L"无法打开标注输入框",L"Could not open text annotation");
                        InvalidateRect(win,nullptr,FALSE);return;
                    }
                    composing=false;
                    SendMessageW(edit,WM_SETFONT,WPARAM(labelFont),FALSE);
                    SendMessageW(edit,EM_SETCUEBANNER,TRUE,LPARAM(tr(L"输入文字，回车确认",L"Type text and press Enter")));
                    SendMessageW(edit,EM_SETLIMITTEXT,128,0);
                    InvalidateRect(win,&labelBox,FALSE);
                    SetFocus(edit);return;
                }
                if (marks.size()>=256) {notice=tr(L"请先撤销部分标注",L"Undo some annotations first");return;}
            }
        }
        drag=true;anchor=cursor=pt;SetCapture(win);
        InvalidateRect(win,nullptr,FALSE);
    }
    void move(POINT pt,bool up) {
        pointer=pt;
        if (stage==Phase::Countdown || stage==Phase::Recording) {
            RECT client{};GetClientRect(win,&client);
            int hit=recordHit(pt,client);
            if (hit!=hoveredRecordButton) {
                TRACKMOUSEEVENT track{sizeof(track),TME_LEAVE,win,0};
                TrackMouseEvent(&track);
                hoveredRecordButton=hit;
                InvalidateRect(win,nullptr,FALSE);
            }
            SetCursor(LoadCursorW(nullptr,hit>=0?IDC_HAND:IDC_ARROW));
            return;
        }
        if (!drag) {
            if (stage==Phase::Review || stage==Phase::Select) {
                int previous=tools.hover;
                tools.hover=tools.hit(pt);
                cursorShape(pt);
                if (stage==Phase::Select || previous!=tools.hover) InvalidateRect(win,nullptr,FALSE);
            }
            return;
        }
        cursor={std::clamp(pt.x,0L,bounds.right-bounds.left),std::clamp(pt.y,0L,bounds.bottom-bounds.top)};
        if (grip) handleGrip(cursor);
        else if (stage==Phase::Review && (tool=='P' || up) && current.points.size()<10000) {
            POINT last=current.points.back(),next=point(cursor);
            current.points.push_back(next);
            if (tool=='P') mark(canvas.edit(base),Mark{tool,{last,next},{},ink,thickness});
        }
        if (up) {
            drag=false;
            if (GetCapture()==win) ReleaseCapture();
            if (stage==Phase::Select) {
                region=resolve(anchor,cursor);
                if (!IsRectEmpty(&region)) { selected();return; }
                notice=tr(L"请拖动框选区域",L"Drag to select a region");
            } else if (grip) {
                grip=0;
                base=crop(desktop,region);canvas={};redo.clear();layout();
            } else if (stage==Phase::Review) commit();
        }
        InvalidateRect(win,nullptr,FALSE);
    }
    void wheel(int amount) {
        if (mode!=Mode::Scroll || stage!=Phase::Review || drag || edit) return;
        int width=bounds.right-bounds.left,top=tools.px(44),bottom=tools.plate.top-tools.px(10);
        if (!amount && reading) { reading=false;resizePreview(); }
        else {
            int w=std::min(base.width,width-tools.px(40));
            int h=MulDiv(w,base.height,base.width);
            if (h<=bottom-top) return;
            int y=reading?preview.top:top;
            if (amount) y+=MulDiv(amount,std::max(tools.px(48),(bottom-top)/7),WHEEL_DELTA);
            y=std::clamp(y,bottom-h,top);
            preview={(width-w)/2,y,(width-w)/2+w,y+h};
            reading=true;
        }
        InvalidateRect(win,nullptr,FALSE);
    }
    void invoke(int id) {
        if (id==bar::Cancel) { end();return; }
        if (drag || edit || busy || !win) return;
        if ((id==bar::Long && !tools.scroll) || (id==bar::Movie && !tools.record) ||
            ((id==bar::Read || id==bar::Area) && !tools.snap) ||
            (id==bar::Copy && !tools.copy) || (id==bar::Pin && !tools.pin) ||
            (id==bar::Text && !tools.full)) return;
        notice.clear();tools.hover=0;
        if (stage==Phase::Select) {
            if (id==bar::Toggle && mode==Mode::Snap && originalWindow) {
                showOriginal=!showOriginal;refreshDesktop();return;
            }
            if (id==bar::Area || id==bar::Long || id==bar::Movie) {
                mode=id==bar::Area?Mode::Snap:id==bar::Long?Mode::Scroll:Mode::Record;
                pending=0;
                if (refreshDesktop()) return;
                collectWindows();
            } else if (mode==Mode::Snap && (id==bar::Copy || id==bar::Read || id==bar::Text || id==bar::Pin)) {
                pending=pending==id?0:id;
                if (pending) notice=tr(L"拖选后直接执行已选操作",L"Drag to apply the selected action");
            }
            layout();InvalidateRect(win,nullptr,FALSE);return;
        }
        if (stage!=Phase::Review) return;
        if (mode==Mode::Record) {
            if (id==bar::Done) startRecording();
            else if (id==bar::Reselect) chooseAgain();
            else if (id==bar::Options) {
                recordingOptions(win,en,settings.theme,region,recording);
                if (win) InvalidateRect(win,nullptr,FALSE);
            }
            return;
        }
        switch (id) {
        case bar::Long:case bar::Movie:
            if (!adjustable()) {notice=tr(L"请先撤销标注，或重新框选",L"Undo annotations or reselect");break;}
            mode=id==bar::Long?Mode::Scroll:Mode::Record;
            canvas={};redo.clear();
            if (refreshDesktop(true)) return;
            if (mode==Mode::Scroll) beginScroll();
            else selected();
            return;
        case bar::Resize:
            if (!adjustable()) {notice=tr(L"有标注时不可移动选区",L"Undo annotations before moving");break;}
            tool=bar::Resize;break;
        case bar::Ink:palette=!palette;break;
        case bar::Fit:wheel(0);break;
        case bar::Undo:
            if (!marks.empty()) {
                redo.push_back(std::move(marks.back()));marks.pop_back();
                canvas.replay(base,marks);
            }
            break;
        case bar::Redo:
            if (!redo.empty()) {marks.push_back(std::move(redo.back()));redo.pop_back();mark(canvas.edit(base),marks.back());}
            break;
        case bar::Copy:
            if (copyImage(win,image())) {end();return;}
            notice=tr(L"剪贴板不可用，请重试",L"Clipboard busy. Try again.");break;
        case bar::Pin: {
            if (mode==Mode::Scroll) {reading=false;resizePreview();}
            RECT at=preview;OffsetRect(&at,bounds.left,bounds.top);
            if (media::pin(image(),at,en,settings.theme)) {end();return;}
            notice=GetLastError()==ERROR_TOO_MANY_OPEN_FILES?tr(L"最多保留 5 张贴图，请先关闭一张。",L"Close one of the five pins first."):
                tr(L"贴图失败",L"Could not pin");break;
        }
        case bar::Save: {
            HRESULT hr=saveSelection(win,image(),en);
            if (SUCCEEDED(hr)) {end();return;}
            if (hr!=HRESULT_FROM_WIN32(ERROR_CANCELLED)) notice=tr(L"未保存，请检查目标文件夹。",L"Could not save. Check the folder.");
            break;
        }
        case bar::Text:case bar::Read:
            copyText=id==bar::Text;
            stage=Phase::Recognizing;launch();break;
        default:
            if (id>0 && id<128 && wcschr(L"BEAPTNHMX",static_cast<wchar_t>(id))) tool=tool==id?bar::Resize:id;
        }
        layout();InvalidateRect(win,nullptr,FALSE);
    }
    void key(WORD pressed) {
        const int k=LOBYTE(pressed);
        if (k==VK_ESCAPE) {
            if (palette) {palette=false;InvalidateRect(win,nullptr,FALSE);}
            else end();
            return;
        }
        if (drag || edit) return;
        if (stage==Phase::Scrolling && k==VK_RETURN) { finishScroll();return; }
        if (stage==Phase::Recording) {
            if (k==VK_RETURN) finish=true;
            else if (k==VK_SPACE) togglePause();
            InvalidateRect(win,nullptr,FALSE);return;
        }
        if (stage!=Phase::Review && stage!=Phase::Select) return;
        if (stage==Phase::Review && mode==Mode::Record) {
            if (k==VK_RETURN) startRecording();
            else if (k==VK_BACK) chooseAgain();
            else if (k=='R') invoke(bar::Options);
            else if (k=='H' || k==VK_F1) {tools.visible=!tools.visible;InvalidateRect(win,nullptr,FALSE);}
            return;
        }
        auto assigned=stage==Phase::Review?settings.find(pressed,Scope::Image):0;
        if (assigned) {
            invoke(assigned==PinCapture?bar::Pin:assigned==CopyCapture?bar::Copy:bar::Text);
            return;
        }
        if (HIBYTE(pressed)&(HOTKEYF_SHIFT|HOTKEYF_ALT)) return;
        if (HIBYTE(pressed)&HOTKEYF_CONTROL) {
            if (k=='S') invoke(bar::Save);
            else if (k=='T') invoke(bar::Pin);
            else if (k=='C') invoke(bar::Copy);
            else if (k=='Z') invoke(bar::Undo);
            else if (k=='Y') invoke(bar::Redo);
            return;
        }
        switch (k) {
        case 'H':case VK_F1: tools.visible=!tools.visible;palette=false;InvalidateRect(win,nullptr,FALSE);break;
        case VK_BACK:chooseAgain();break;
        case 'S':invoke(bar::Long);break;
        case 'R':invoke(bar::Movie);break;
        case 'A':if (stage==Phase::Select) invoke(bar::Area);break;
        case 'B':if (stage==Phase::Select) invoke(bar::Toggle);break;
        case 'T':case 'M':if (stage==Phase::Review) invoke(k);break;
        case 'C':invoke(bar::Copy);break;
        case VK_RETURN:if (stage==Phase::Review) invoke(tools.copy?bar::Copy:bar::Read);break;
        case 'P':invoke(bar::Pin);break;
        case 'O':invoke(bar::Read);break;
        case 'X':invoke(bar::Text);break;
        case VK_SPACE:invoke(bar::Fit);break;
        }
    }
    static LRESULT CALLBACK proc(HWND w,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        if (msg==WM_NCCREATE) SetWindowLongPtrW(w,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams));
        auto p=reinterpret_cast<Impl*>(GetWindowLongPtrW(w,GWLP_USERDATA));
        try {
            if (p && p->stage!=Phase::Idle) {
                POINT pt{GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
                switch (msg) {
                case WM_MOUSEACTIVATE:
                    if (p->stage==Phase::Recording || p->stage==Phase::Countdown) return MA_NOACTIVATE;
                    break;
                case WM_DISPLAYCHANGE:
                    p->end(p->tr(L"显示器发生变化，已取消",L"Display changed. Capture cancelled."));return 0;
                case WM_SETTINGCHANGE:
                    p->refreshContrast();InvalidateRect(w,nullptr,FALSE);return 0;
                case WM_CTLCOLOREDIT: {
                    auto dc=reinterpret_cast<HDC>(wp);
                    SetTextColor(dc,p->foreground());
                    SetBkColor(dc,p->paper());
                    SetDCBrushColor(dc,p->paper());
                    return reinterpret_cast<LRESULT>(GetStockBrush(DC_BRUSH));
                }
                case WM_ERASEBKGND: return 1;
                case WM_PAINT: {
                    PAINTSTRUCT ps{};
                    auto dc=BeginPaint(w,&ps);
                    RECT boundsNow{};GetClientRect(w,&boundsNow);
                    auto temp=CreateCompatibleDC(dc);
                    auto bitmap=CreateCompatibleBitmap(dc,boundsNow.right,boundsNow.bottom);
                    if (temp && bitmap) {
                        auto old=SelectObject(temp,bitmap);
                        p->paint(temp);
                        BitBlt(dc,0,0,boundsNow.right,boundsNow.bottom,temp,0,0,SRCCOPY);
                        SelectObject(temp,old);
                    } else p->paint(dc);
                    DeleteObject(bitmap);DeleteDC(temp);
                    EndPaint(w,&ps);
                    return 0;
                }
                case WM_APP:
                    if (wp==p->sequence && wp==p->completed.load()) p->complete();
                    return 0;
                case WM_APP+2: {
                    if (!p->edit) return 0;
                    wchar_t s[129]{};
                    GetWindowTextW(p->edit,s,129);
                    DestroyWindow(p->edit);p->edit=nullptr;
                    InvalidateRect(w,&p->labelBox,FALSE);
                    SetFocus(w);
                    if (wp==VK_RETURN && s[0]) { p->current.text=s;p->commit(); }
                    return 0;
                }
                case WM_TIMER:
                    if (wp==1) p->timer();
                    else if (wp==2) p->updateScroll();
                    return 0;
                case ScrollDock::command:
                    if (p->scrolling) {
                        if (wp==ScrollDock::done) p->finishScroll();
                        else if (wp==ScrollDock::autoScroll) p->toggleAuto();
                        else if (wp==ScrollDock::reselect) p->reselectScroll();
                        else if (wp==ScrollDock::cancel) p->end();
                    }
                    return 0;
                case Scrolling::update: p->consumeScroll();return 0;
                case WM_HOTKEY:
                    if (p->scrolling && wp==Scrolling::accept) p->finishScroll();
                    else if (p->scrolling && wp==Scrolling::cancel) p->end();
                    return 0;
                case WM_SYSKEYDOWN:
                    if (!p->settings.find(chord(wp),Scope::Image)) break;
                    [[fallthrough]];
                case WM_KEYDOWN: if (!(lp&(1LL<<30))) p->key(chord(wp));return 0;
                case WM_SETCURSOR:
                    if ((p->stage==Phase::Review || p->stage==Phase::Select) && LOWORD(lp)==HTCLIENT) {
                        POINT at{};GetCursorPos(&at);ScreenToClient(w,&at);p->cursorShape(at);return TRUE;
                    }
                    break;
                case WM_LBUTTONDBLCLK:
                    if (p->stage==Phase::Review && p->tool==bar::Resize && PtInRect(&p->preview,pt) && !p->tools.hit(pt)) p->invoke(bar::Copy);
                    return 0;
                case WM_LBUTTONDOWN: p->click(pt);return 0;
                case WM_MOUSEMOVE: p->move(pt,false);return 0;
                case WM_MOUSELEAVE:
                    if (p->hoveredRecordButton>=0) {
                        p->hoveredRecordButton=-1;
                        InvalidateRect(w,nullptr,FALSE);
                    }
                    return 0;
                case WM_MOUSEWHEEL: p->wheel(GET_WHEEL_DELTA_WPARAM(wp));return 0;
                case WM_LBUTTONUP: p->move(pt,true);return 0;
                case WM_CAPTURECHANGED:
                    if (p->drag) {
                        p->drag=false;
                        if (p->grip) {p->region=p->preview=p->original;p->grip=0;}
                        else if (p->stage==Phase::Review) {
                            p->canvas.replay(p->base,p->marks);
                        }
                        InvalidateRect(w,nullptr,FALSE);
                    }
                    break;
                case WM_RBUTTONUP:p->end();return 0;
                case WM_CLOSE: p->end();return 0;
                }
            }
        } catch (...) {
            if (p) { try { p->end(p->tr(L"左助 · 截图失败",L"Lefty · Capture failed")); } catch (...) {} }
            return 0;
        }
        return DefWindowProcW(w,msg,wp,lp);
    }
};
Capture::Capture()=default;
Capture::~Capture()=default;
bool Capture::active() const { return state && state->stage!=Impl::Phase::Idle; }
bool Capture::recording() const {
    return state && (state->stage==Impl::Phase::Countdown || state->stage==Impl::Phase::Recording);
}
bool Capture::usingMicrophone() const {
    return recording() && (state->recording.audio==media::Audio::Microphone || state->recording.audio==media::Audio::Both);
}
void Capture::cancel() { if (state) state->stop(); }
bool Capture::start(Mode mode,bool english,std::function<void(const std::wstring&,const std::wstring&)> done) {
    if (active() || (snapshotOnly && mode!=Mode::Snap)) return false;
    try {
        state=std::make_unique<Impl>();
        state->settings=settings;
        state->snapshotOnly=snapshotOnly;
        state->excludeFromRecording=excludeFromRecording;
        state->originalWindow=snapshotOnly?nullptr:original;
        state->showOriginal=!snapshotOnly && originalVisible;
        state->base=std::move(imported);
        imported={};
        state->mode=mode;
        state->en=english;
        state->done=std::move(done);
        if (state->start()) return true;
    } catch (...) {}
    state.reset();
    return false;
}
bool exerciseSelection(HWND frame,HWND child,const media::Frame& expected) {
    using Phase=Capture::Impl::Phase;
    Capture::Impl app;
    app.testDocument=frame;
    app.mode=Mode::Snap;
    if (!app.start()) return false;
    auto until=[&](auto condition,int ms=3400) {
        auto endTime=GetTickCount64()+ms;
        while (!condition() && GetTickCount64()<endTime && app.win && IsWindow(frame)) {
            MSG msg{};
            while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) {TranslateMessage(&msg);DispatchMessageW(&msg);}
            MsgWaitForMultipleObjects(0,nullptr,FALSE,8,QS_ALLINPUT);
        }
        return condition();
    };
    if (!until([&]{return app.stage==Phase::Select;})) { std::puts("selector unavailable");return false; }
    // Ordinary screenshot -> actual selector messages -> scroll toolbar.
    SendMessageW(app.win,WM_LBUTTONDOWN,MK_LBUTTON,MAKELPARAM(50,120));
    SendMessageW(app.win,WM_MOUSEMOVE,MK_LBUTTON,MAKELPARAM(466,380));
    SendMessageW(app.win,WM_LBUTTONUP,0,MAKELPARAM(466,380));
    if (app.stage!=Phase::Review || app.image().width!=416 || app.image().height!=260) {std::puts("selection mismatch");return false;}
    auto tool=app.tools.button(bar::Long);
    if (!tool) return false;
    auto rect=tool->bounds;
    auto loc=MAKELPARAM((rect.left+rect.right)/2,(rect.top+rect.bottom)/2);
    SendMessageW(app.win,WM_LBUTTONDOWN,MK_LBUTTON,loc);
    SendMessageW(app.win,WM_LBUTTONUP,0,loc);
    if (!until([&]{return app.scrolling && app.scrolling->seen;})) {std::puts("stream unavailable");return false;}
    bool released=GetCapture()==nullptr,hidden=!IsWindowVisible(app.win);
    bool focus=GetForegroundWindow()==frame && app.dock.target()==frame;
    std::printf("selector_hidden=%d capture_released=%d original_foreground=%d\n",hidden,released,focus);
    if (!released || !hidden || !focus) return false;
    auto dx=app.bounds.left+50,dy=app.bounds.top+120;
    int verified=0;
    for (int y:{0,34,130,257,259}) for (int x:{0,108,208,409,415}) {
        if (WindowFromPoint({dx+x,dy+y})!=child) return false;
        ++verified;
    }
    // Use the actual automatic step once on the dedicated nested test
    // surface, then verify manual continuation and last-frame completion.
    if (!app.scrolling->setAutomatic(true,frame,app.dock.selection())) return false;
    Sleep(270);
    if (WindowFromPoint({dx+208,dy+130})!=child) return false;
    app.scrolling->tick();
    app.scrolling->setAutomatic(false);
    if (!until([&]{return app.base.height==373;})) {std::puts("automatic step failed");return false;}
    std::puts("automatic single step +113; manual continuation");
    for (int i=2;i<=6;++i) {
        POINT at{dx+200,dy+130};
        HWND hit=WindowFromPoint(at);
        if (hit!=child || GetForegroundWindow()!=frame || GetCapture()) return false;
        // Never inject system input. Deliver only after OS hit testing resolves
        // to the known synthetic child owned by our private test process.
        if (!PostMessageW(hit,WM_MOUSEWHEEL,MAKEWPARAM(0,-WHEEL_DELTA),MAKELPARAM(at.x,at.y))) return false;
        if (i!=6 && !until([&]{return app.base.height>=260+113*i;})) {
            std::printf("timeout step %d height=%d\n",i,app.base.height);return false;
        }
    }
    auto pane=app.dock.window();
    if (!pane) return false;
    SendMessageW(pane,WM_LBUTTONDBLCLK,MK_LBUTTON,MAKELPARAM(135,110));
    if (!until([&]{return app.stage==Phase::Review;})) {std::puts("finish did not return to review");return false;}
    const auto& composed=app.image();
    bool complete=composed.width==expected.width && composed.height==expected.height;
    unsigned diff=0;
    if (complete) for (size_t i=0;i<expected.bgra.size();i+=4)
        if (memcmp(&composed.bgra[i],&expected.bgra[i],3)) ++diff;
    bool encoded=complete && png(composed,true);
    std::printf("nested_child_hits=%d final=%dx%d diff=%u png=%d dock_closed=%d\n",
        verified,composed.width,composed.height,diff,encoded,!IsWindow(pane));
    if (!complete || diff || !encoded || IsWindow(pane)) return false;
    // Reproduce a selection with no free margin. The entire preview must be
    // passive over the scrollable area. Do not install even temporary keys.
    ScrollDock overlay;
    overlay.render=[](HDC dc,RECT r){bar::fill(dc,r,bar::surface);};
    RECT viewport{dx,dy,dx+416,dy+260};
    if (!overlay.start(app.win,viewport,{0,0,416,260},false,true,true,frame)) return false;
    DwmFlush();
    int untouched=0;
    for (int y:{0,34,130,257,259}) for (int x:{0,108,208,409,415})
        if (WindowFromPoint({dx+x,dy+y})==child) ++untouched;
    std::printf("overlay_child_hits=%d transparent=%d capture_released=%d\n",
        untouched,overlay.passive(),!GetCapture());
    return untouched==25 && overlay.passive() && !GetCapture();
}

bool captureLayout() {
    Capture::Impl app;
    app.mode=Mode::Snap;
    app.bounds={0,0,1200,704};
    app.desktop={{},1200,704};
    app.desktop.bgra.resize(1200*704*4,255);
    for (int y=0;y<704;++y) for (int x=0;x<1200;++x) {
        DWORD value=(y<44 || x<170)?0xffdae0e9:0xfff9fbfd;
        if (x>240 && x<983-(y/39%5)*60 && y>90 && y%39<9) value=0xffc9d3df;
        memcpy(&app.desktop.bgra[4*(y*1200+x)],&value,4);
    }
    app.shade=app.desktop;
    for (auto& v:app.shade.bgra) v=static_cast<BYTE>(v/2);
    app.region=app.preview={227,146,1008,478};
    app.base=crop(app.desktop,app.region);
    app.stage=Capture::Impl::Phase::Review;
    app.layout();
    auto b=info(app.desktop);
    void* bits{};
    HDC dc=CreateCompatibleDC(nullptr);
    auto bm=CreateDIBSection(dc,&b,DIB_RGB_COLORS,&bits,nullptr,0);
    if (!dc || !bm) {DeleteObject(bm);DeleteDC(dc);return false;}
    auto old=SelectObject(dc,bm);
    app.paintEditor(dc,app.bounds);GdiFlush();
    auto shot=app.desktop;memcpy(shot.bgra.data(),bits,shot.bgra.size());
    SelectObject(dc,old);DeleteObject(bm);DeleteDC(dc);
    auto path=L"artifacts\\native\\capture-tools-"+std::to_wstring(GetCurrentProcessId())+L".png";
    bool ok=png(shot,false,path.c_str());
    std::printf("capture layout %ls saved=%d\n",path.c_str(),ok);
    return ok;
}
bool testCapture() {
    if (!testWords()) return false;
    // Keep these fixtures offscreen: neither session starts a capture worker.
    using Phase=Capture::Impl::Phase;
    Capture recorder,shot;
    recorder.state=std::make_unique<Capture::Impl>();
    recorder.state->bounds={0,0,462,70};
    if (!recorder.state->createSelector()) return false;
    const auto controls=recorder.state->win;
    recorder.state->mode=Mode::Record;
    recorder.state->stage=Phase::Review;
    if (recorder.recording()) return false;
    recorder.state->stage=Phase::Countdown;
    if (!recorder.recording()) return false;
    recorder.state->stage=Phase::Recording;
    if (recorder.usingMicrophone()) return false;
    recorder.state->recording.audio=media::Audio::Both;
    if (!recorder.usingMicrophone()) return false;
    if (recorder.start(Mode::Snap,false,{}) || !recorder.recording()) return false;
    shot.snapshotOnly=true;
    if (shot.start(Mode::Record,false,{}) || shot.start(Mode::Scroll,false,{})) return false;
    shot.state=std::make_unique<Capture::Impl>();
    auto& side=*shot.state;
    side.snapshotOnly=true;
    side.excludeFromRecording=true;
    side.bounds={0,0,1200,800};
    if (!side.createSelector() || IsWindowVisible(side.win) || IsWindowVisible(controls)) return false;
    int ends=0;
    side.done=[&](const auto&,const auto&){ ++ends; };
    side.stage=Phase::Select;
    side.layout();
    if (side.tools.scroll || side.tools.record || side.tools.canToggle ||
        !side.tools.button(bar::Copy) || !side.tools.button(bar::Read) || !side.tools.button(bar::Pin)) return false;
    // Supply unmodified chords directly, independent of the user's keyboard.
    side.key('R');side.key('S');
    if (side.mode!=Mode::Snap || side.stage!=Phase::Select) return false;
    side.stage=Phase::Review;
    side.layout();
    if (!side.tools.button('B') || !side.tools.button(bar::Save) || side.tools.button(bar::Movie) ||
        side.tools.button(bar::Long)) return false;
    side.key('R');side.key('S');side.key('M');
    if (side.mode!=Mode::Snap || side.tool!='M' || side.stage!=Phase::Review) return false;
    SendMessageW(side.win,WM_HOTKEY,Scrolling::cancel,0);
    SendMessageW(controls,WM_HOTKEY,Scrolling::cancel,0);
    if (!recorder.recording() || !shot.active() || ends) return false;
    SendMessageW(side.win,WM_KEYDOWN,VK_ESCAPE,1);
    if (ends!=1 || shot.active() || !recorder.recording() || !IsWindow(controls) ||
        recorder.state->finish || recorder.state->paused) return false;
    if (!side.createSelector()) return false;
    side.stage=Phase::Select;
    shot.cancel();
    if (shot.active() || !recorder.recording()) return false;
    if (!side.createSelector()) return false;
    side.stage=Phase::Select;
    recorder.cancel();
    if (recorder.active() || IsWindow(controls) || !shot.active() || !IsWindow(side.win)) return false;
    shot.cancel();
    std::puts("PASS isolated recording and snapshot selectors, keys, exclusion and independent cancellation");
    Capture::Impl controlsTest;
    for (int dpi:{96,120,144,192}) {
        auto& tools=controlsTest.tools;
        tools.dpi=dpi;
        RECT client{0,0,tools.px(462),tools.px(70)};
        for (int i=0;i<3;++i) {
            auto b=controlsTest.recordButton(i,client);
            POINT center{(b.left+b.right)/2,(b.top+b.bottom)/2};
            controlsTest.stage=Phase::Countdown;
            if (controlsTest.recordHit(center,client)!=(i==2?2:-1)) return false;
            controlsTest.stage=Phase::Recording;
            if (controlsTest.recordHit(center,client)!=i || b.right>client.right || b.bottom>client.bottom) return false;
        }
        tools.screen={0,0,640,480};
        auto box=controlsTest.labelBounds({639,479});
        if (box.left<0 || box.top<0 || box.bottom!=480 || box.right!=640 ||
            box.right-box.left!=tools.px(264)) return false;
    }
    controlsTest.contrast=true;
    if (controlsTest.paper()!=GetSysColor(COLOR_WINDOW) || controlsTest.actionFill()!=GetSysColor(COLOR_HIGHLIGHT) ||
        controlsTest.onPrimary()!=GetSysColor(COLOR_HIGHLIGHTTEXT)) return false;
    for (int dpi:{96,120,144,192}) for (int width:{640,1024,1440,1920}) {
        bar::Bar toolbar;toolbar.dpi=dpi;
        for (bool english:{false,true}) {
            toolbar.en=english;
            toolbar.layout({0,0,width,650},{5,50,width-5,550},false,Mode::Snap,true,true,true);
            for (auto& button:toolbar.buttons) {
                auto r=button.bounds;
                if (r.left<0 || r.top<0 || r.right>width || r.bottom>650 ||
                    toolbar.hit({(r.left+r.right)/2,(r.top+r.bottom)/2})!=(button.enabled?button.id:-1)) return false;
            }
        }
    }
    Frame f{{},96,180};
    f.bgra.resize(96*180*4);
    unsigned seed=7;
    for (auto& c:f.bgra) { seed=seed*1664525+1013904223; c=static_cast<BYTE>(seed>>24); }
    auto top=crop(f,{0,0,96,120}),bottom=crop(f,{0,60,96,180});
    if (core::stitch(top,bottom)!=core::Stitch::Added || top.bgra!=f.bgra ||
        core::stitch(top,bottom)!=core::Stitch::Same) return false;
    if (!png(top,true)) return false;
    auto panel=Scrolling::locate({-1920,-100,0,980},{50,10,1200,990});
    if (panel.left<=-720 || panel.right>0 || panel.top< -100 || panel.bottom>980) return false;
    if (valid(crop(f,{-1,0,2,2})) || valid(crop(f,{0,0,97,2}))) return false;
    auto covered=f;
    mark(covered,{'X',{{0,0},{95,179}},{}});
    for (size_t i=0;i<covered.bgra.size();i+=4) {
        DWORD value{};
        memcpy(&value,covered.bgra.data()+i,4);
        if (value!=0xff151515) return false;
    }
    for (int tool:{'B','X','P','M','A','E','H','N'}) {
        auto g=f;
        mark(g,{tool,{{2,2},{50,50}},{}});
        if (g.bgra==f.bgra) return false;
    }
    return true;
}
}
