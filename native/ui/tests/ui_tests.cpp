#include "../ui.h"
#include "../jump.h"
#include "../looks.h"
#include "../portrait_store.h"
#include <fstream>
#include <cstdio>
#include <windowsx.h>
#include <objbase.h>
#ifdef LEFTY_UI_TESTS
namespace lefty::ui {
bool testPanels(HWND,bool(*)(HWND,int));
bool testDesign(HWND,bool(*)(HWND,int));
bool testSprite(bool);
}
#endif

using namespace lefty::ui;
#define CHECK(x) do { if (!(x)) { std::printf("ui failed at %d\n", __LINE__); return 1; } } while(false)
// Print only the process-owned hidden HWND into a memory bitmap. No desktop DC or personal data.
static bool render(HWND window, int index) {
    RECT r{};
    RECT outer{};
    GetWindowRect(window, &outer);
    r.right=outer.right-outer.left;
    r.bottom=outer.bottom-outer.top;
    if (r.right < 1 || r.bottom < 1 || IsWindowVisible(window)) return false;
    BITMAPINFO bmi{};
    auto& info = bmi.bmiHeader;
    info.biSize = sizeof(info);
    info.biWidth = r.right;
    info.biHeight = -r.bottom;
    info.biPlanes = 1;
    info.biBitCount = 32;
    info.biSizeImage = r.right*r.bottom*4;
    HDC dc = CreateCompatibleDC(nullptr);
    void* data{};
    auto dib = CreateDIBSection(dc, &bmi, DIB_RGB_COLORS, &data, nullptr, 0);
    if (!dib) { DeleteDC(dc); return false; }
    auto old = SelectObject(dc, dib);
    SendMessageW(window, WM_PRINT, reinterpret_cast<WPARAM>(dc),
                 PRF_NONCLIENT | PRF_CLIENT | PRF_CHILDREN | PRF_ERASEBKGND);
    GdiFlush();
    BITMAPFILEHEADER header{};
    header.bfType = 0x4d42;
    header.bfOffBits = sizeof(header) + sizeof(info);
    header.bfSize = header.bfOffBits + info.biSizeImage;
    char path[96]{};
    sprintf_s(path, "artifacts/ui/fixture-%d.bmp", index);
    FILE* out{};
    auto ok = fopen_s(&out, path, "wb") == 0 && fwrite(&header, sizeof(header), 1, out) &&
        fwrite(&info, sizeof(info), 1, out) && fwrite(data, info.biSizeImage, 1, out);
    if (out) fclose(out);
    SelectObject(dc, old);
    DeleteObject(dib);
    DeleteDC(dc);
    return ok;
}

static std::wstring fixtureRoot(const std::wstring& token) {
    if (token.empty() || token.size()>20 || token.find_first_not_of(L"0123456789")!=std::wstring::npos) return {};
    wchar_t dir[32768]{};
    auto n=GetFullPathNameW(L"artifacts\\ui",32768,dir,nullptr);
    if (!n || n>=32768) return {};
    return std::wstring(dir)+L"\\portrait-fixture-"+token;
}
static bool childChecksPortrait(const std::wstring& token, bool present) {
    wchar_t exe[32768]{}, cwd[32768]{};
    auto n=GetModuleFileNameW(nullptr,exe,32768);
    DWORD length=GetCurrentDirectoryW(32768,cwd);
    if (!n || n>=32768 || !length || length>=32768) return false;
    auto args=L"\""+std::wstring(exe)+L"\" "+(present?L"--portrait-present ":L"--portrait-absent ")+token;
    STARTUPINFOW startup{sizeof(startup)};
    PROCESS_INFORMATION child{};
    if (!CreateProcessW(exe,args.data(),nullptr,nullptr,FALSE,CREATE_NO_WINDOW,nullptr,cwd,&startup,&child)) return false;
    DWORD code{};
    auto wait=WaitForSingleObject(child.hProcess,15000);
    auto ok=wait==WAIT_OBJECT_0 && GetExitCodeProcess(child.hProcess,&code) && code==0;
    CloseHandle(child.hThread);
    CloseHandle(child.hProcess);
    return ok;
}
static int testPersistence() {
    using namespace portraits;
    CHECK(baseFolder().empty());
    auto token=std::to_wstring(GetTickCount64());
    auto base=fixtureRoot(token);
    CHECK(!base.empty());
    CHECK(CreateDirectoryW(base.c_str(),nullptr));
    Store store(base);
    Image a(256*256,0xff123456), b(256*256,0xffefcdab), loaded;
    a[0]=0;a[1]=0x80404040;
    CHECK(!store.load(loaded));
    CHECK(!store.save({}) && !store.save(Image(64,0xffffffff)));
    CHECK(!store.save(Image(256*256,0)));
    CHECK(store.save(a));
    CHECK(store.hasFile());
    std::vector<BYTE> png;
    CHECK(encode(a,png));
    CHECK(png.size()>32 && png[0]==137 && png[1]=='P' && png[2]=='N' && png[3]=='G');
    const std::string_view bytes(reinterpret_cast<const char*>(png.data()),png.size());
    for (auto chunk : {"tEXt","zTXt","iTXt","eXIf","iCCP"})
        CHECK(bytes.find(chunk)==bytes.npos);
    png.resize(16);
    CHECK(!decode(png,loaded) && loaded.empty());
    CHECK(Store(base).load(loaded));
    CHECK(loaded.size()==a.size() && loaded[0]==0 && loaded[1]==a[1] && loaded.back()==a.back());
    auto app=base+L"\\Luobi\\LeftyNativePreview";
    auto location=app+L"\\Appearance";
    auto file=location+L"\\avatar.png";
    auto locked=CreateFileW(file.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
    CHECK(locked!=INVALID_HANDLE_VALUE);
    CHECK(!store.save(b) && !store.remove());
    CloseHandle(locked);
    CHECK(store.load(loaded) && loaded.back()==a.back());
    CHECK(store.save(b) && Store(base).load(loaded) && loaded==b);
    CHECK(childChecksPortrait(token,true));
    CHECK(store.remove() && !store.hasFile() && !store.load(loaded) && loaded==b);
    CHECK(childChecksPortrait(token,false));
    CHECK(store.remove());
    CHECK(RemoveDirectoryW(location.c_str()) && RemoveDirectoryW(app.c_str()) &&
        RemoveDirectoryW((base+L"\\Luobi").c_str()) && RemoveDirectoryW(base.c_str()));
    std::puts("portrait crop, atomic replace, child process reload and removal ok");
    return 0;
}

int wmain(int argc, wchar_t** argv) {
    if (argc==3) {
        const std::wstring mode=argv[1];
        auto root=fixtureRoot(argv[2]);
        if (root.empty() || !portraits::baseFolder().empty()) return 10;
        if (FAILED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED))) return 11;
        portraits::Store store(root);
        portraits::Image portrait;
        bool ok=false;
        if (mode==L"--portrait-present")
            ok=store.load(portrait) && portrait==portraits::Image(256*256,0xffefcdab);
        if (mode==L"--portrait-absent") ok=!store.hasFile() && !store.load(portrait);
        CoUninitialize();
        return ok?0:12;
    }
    looks::Pack pack;
    CHECK(looks::readFile(L"assets\\Lefty-looks-v1.json",pack));
    CHECK(pack.version==1 && pack.outfits.size()==1 && pack.actions.size()==1);
    CHECK(pack.outfits[0].id==L"ribbon" && pack.actions[0].id==L"sway");
    CHECK(pack.actions[0].frames.size()==20 && pack.actions[0].at(4000)==pack.actions[0].frames[0]);
    CHECK(pack.actions[0].at(200)==pack.actions[0].frames[1]);
    std::ifstream input("assets/Lefty-looks-v1.json",std::ios::binary);
    std::string bytes((std::istreambuf_iterator<char>(input)),std::istreambuf_iterator<char>());
    auto reject=[&](std::string_view a,std::string_view b) {
        auto broken=bytes;
        auto position=broken.find(a);
        if (position==broken.npos) return false;
        broken.replace(position,a.size(),b);
        return !looks::Reader::decode(broken,pack) && pack.version==1 && pack.outfits.front().id==L"ribbon";
    };
    CHECK(reject("sway","ribbon"));
    CHECK(reject("ribbon","../escape"));
    CHECK(reject("\"version\"","\"version\":3,\"version\""));
    CHECK(reject("\"version\"","\"other\":2,\"version\""));
    CHECK(reject("\"fps\": 1","\"fps\": 13"));
    CHECK(reject("\"version\": 1","\"version\": 2147483648"));
    CHECK(reject(".....",".....Z"));
    CHECK(reject(".....","....Z"));
    CHECK(!looks::Reader::decode(std::string(looks::limit+1,' '),pack));
    CHECK(!looks::Reader::decode(bytes+"[]",pack));
    CHECK(!looks::Reader::decode(std::string("\xef\xbb\xbf")+bytes,pack));
    CHECK(!looks::Reader::decode(std::string("\xff")+bytes,pack));
    CHECK(!looks::Reader::decode("{\"version\":1,\"actions\":[],\"outfits\":[]}",pack));
    View view;
    int changed{};
    int restored{};
    int cleared{};
    int appReview{};
    CHECK(view.create([&](Action a) {
        if (a == Action::Changed) ++changed;
        if (a == Action::Restore) ++restored;
        if (a == Action::ClearRecent) ++cleared;
        if (a == Action::Apps) ++appReview;
    }));
    CHECK(!IsWindowVisible(view.window()));
    auto desk = view.editor();
    auto preview=GetDlgItem(view.window(),103);
    CHECK(preview);
    view.translation(L"Translating locally…",true,true,true);
    SendMessageW(preview,EM_SETSEL,2,5);
    view.translation(L"Translating locally…",true,true,true);
    CHECK(SendMessageW(preview,EM_GETSEL,0,0)==MAKELONG(2,5));
    view.translation(L"正在本机翻译…",true,false,true);
    CHECK(GetWindowTextLengthW(preview)==7);
    view.translation(L"",false,false,false);
    CHECK(!GetWindowTextLengthW(preview));
    view.text(L"草稿 🚀\r\nsecond");
    CHECK(view.text() == L"草稿 🚀\r\nsecond" && !changed);
    view.prepare(Page::Quick);
    CHECK(view.editor() != desk && view.text().empty());
    SendMessageW(view.editor(), EM_REPLACESEL, TRUE, reinterpret_cast<LPARAM>(L"①"));
    CHECK(view.text() == L"①" && changed == 1);
    view.history({L"最新的一条", L"earlier\r\nsecond line"});
    view.prepare(Page::History);
    CHECK(view.selection() == 0);
    auto list=FindWindowExW(view.window(),nullptr,L"ListBox",nullptr);
    CHECK(list);
    SendMessageW(list,WM_MOUSEWHEEL,MAKEWPARAM(0,-60),0);
    CHECK(view.selection()==0);
    SendMessageW(list,WM_MOUSEWHEEL,MAKEWPARAM(0,-60),0);
    CHECK(view.selection()==1);
    view.requestClear();
    CHECK(cleared==0);
    MSG cancel{};
    cancel.message=WM_KEYDOWN;
    cancel.hwnd=list;
    cancel.wParam=VK_ESCAPE;
    CHECK(view.translate(cancel) && cleared==0);
    auto ask=[&]{
        auto id=200+static_cast<int>(Action::ClearRecent);
        SendMessageW(view.window(),WM_COMMAND,MAKEWPARAM(id,BN_CLICKED),reinterpret_cast<LPARAM>(GetDlgItem(view.window(),id)));
    };
    ask();
    CHECK(cleared==0);
    if (argc>1) CHECK(render(view.window(),78));
    ask();
    CHECK(cleared==1);
    SendMessageW(view.window(),WM_MOUSEWHEEL,MAKEWPARAM(0,240),0);
    CHECK(view.selection()==0);
    MSG enter{};
    enter.hwnd=list;
    enter.message=WM_KEYDOWN;
    enter.wParam=VK_RETURN;
    CHECK(view.translate(enter) && restored==1);
    enter.lParam=1L<<30;
    CHECK(view.translate(enter) && restored==1);
    SendMessageW(list,LB_SETCURSEL,1,0);
    RECT area{};
    GetClientRect(list,&area);
    // The compact list now fits its rows exactly. Add an empty row-sized
    // region in this fixture so we can still test a click below all entries.
    SetWindowPos(list,nullptr,0,0,area.right,area.bottom+40,SWP_NOACTIVATE|SWP_NOZORDER|SWP_NOMOVE);
    GetClientRect(list,&area);
    SendMessageW(list,WM_LBUTTONUP,0,MAKELPARAM(5,area.bottom-2));
    CHECK(restored==1);
    CHECK(view.selection()==1);
    view.history({});
    CHECK(view.selection() == size_t(-1));
    view.prepare(Page::Desk);
    CHECK(view.editor() == desk && view.text() == L"草稿 🚀\r\nsecond");
    view.prepare(Page::Quick);
    CHECK(view.text() == L"①" && SendMessageW(view.editor(), EM_CANUNDO, 0, 0));
    SetWindowTextW(view.editor(), L"first");
    CHECK(changed == 2 && view.text() == L"first");
    int index{};
    view.history({L"全新的想法", L"earlier\r\nsecond line", L"☀", std::wstring(200, L'a')});
    for (int scale : {96,120,144,192}) {
        RECT r{};
        GetWindowRect(view.window(), &r);
        SendMessageW(view.window(), WM_DPICHANGED, MAKELONG(scale,scale), reinterpret_cast<LPARAM>(&r));
        for (int lang : {0, 1}) for (int theme : {0, 1, 2}) {
            view.appearance(lang != 0, theme);
            wchar_t title[24]{};
            GetWindowTextW(view.window(),title,24);
            CHECK(std::wstring_view(title).starts_with(lang?L"Lefty":L"左助"));
            view.favorites(15);
            for (auto page : {Page::Desk, Page::Quick, Page::History}) {
                view.prepare(page);
                if (page==Page::History) {
                    RECT windowBounds{},listBounds{};
                    GetWindowRect(view.window(),&windowBounds);
                    GetWindowRect(list,&listBounds);
                    CHECK(windowBounds.bottom-listBounds.bottom==MulDiv(12,scale,96));
                }
                if (page == Page::Quick) view.text(L"");
                if (argc > 1) CHECK(render(view.window(), index));
                ++index;
            }
        }
    }
    CHECK(index == 72);
    for (auto page : {Page::Desk, Page::Quick}) {
        view.prepare(page);
        view.text(L"Hello, this is Lefty.");
        view.translation(L"",true,true,true);
        view.translation(L"你好，我是左助。",true,true,false);
        if (argc > 1) CHECK(render(view.window(),index++));
        CHECK(view.text()==L"Hello, this is Lefty.");
        view.translation(L"",false,false,false);
        CHECK(view.text()==L"Hello, this is Lefty.");
    }
    view.prepare(Page::Desk);
    for (int width : {342,372,440,446,520,540}) {
        SetWindowPos(view.window(),nullptr,0,0,width*2,436,SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE);
        int visibleButtons=0;
        for (HWND a=GetWindow(view.window(),GW_CHILD);a;a=GetWindow(a,GW_HWNDNEXT)) {
            if (!(GetWindowLongW(a,GWL_STYLE)&WS_VISIBLE)) continue;
            if (GetDlgCtrlID(a)>=200) ++visibleButtons;
            RECT first{};
            GetWindowRect(a,&first);
            for (HWND b=GetWindow(a,GW_HWNDNEXT);b;b=GetWindow(b,GW_HWNDNEXT)) {
                if (!(GetWindowLongW(b,GWL_STYLE)&WS_VISIBLE)) continue;
                RECT second{},overlap{};
                GetWindowRect(b,&second);
                CHECK(!IntersectRect(&overlap,&first,&second));
            }
        }
        CHECK(visibleButtons==16);
        auto apps=GetDlgItem(view.window(),200+static_cast<int>(Action::Apps));
        CHECK(apps && (GetWindowLongW(apps,GWL_STYLE)&WS_VISIBLE));
        if (width==540) {
            RECT button{};
            GetClientRect(apps,&button);
            CHECK(button.right>2*90);
        }
        if (width==342 && argc>1) CHECK(render(view.window(),76));
    }
    Jump jump;
    const auto apps=GetDlgItem(view.window(),200+static_cast<int>(Action::Apps));
    view.favorite(Action::Apps,false);
    view.prepare(Page::Desk);
    CHECK(!(GetWindowLongW(apps,GWL_STYLE)&WS_VISIBLE));
    view.favorite(Action::Apps,true);
    view.hint(Action::Apps,L"");
    view.prepare(Page::Desk);
    RECT width{};
    GetClientRect(apps,&width);
    CHECK((GetWindowLongW(apps,GWL_STYLE)&WS_VISIBLE) && width.right<=2*34);
    SendMessageW(view.window(),WM_COMMAND,MAKEWPARAM(GetDlgCtrlID(apps),BN_CLICKED),reinterpret_cast<LPARAM>(apps));
    CHECK(appReview==1);
    view.hint(Action::Apps,L"Alt+G");
    view.prepare(Page::Desk);
    GetClientRect(apps,&width);
    CHECK(width.right>2*34);
    if (argc>1) CHECK(render(view.window(),77));
    view.appearance(false,0);
    view.hint(Action::Apps,L"Ctrl+Shift+G");
    view.prepare(Page::Desk);
    view.text(L"");
    view.translation(L"",true,false,false);
    RECT oldBounds{};
    GetWindowRect(view.window(),&oldBounds);
    SendMessageW(view.window(),WM_DPICHANGED,MAKELONG(96,96),reinterpret_cast<LPARAM>(&oldBounds));
    for (int w : {530,342,590}) SetWindowPos(view.window(),nullptr,0,0,w,299,SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOMOVE);
    if (argc>1) CHECK(render(view.window(),79));
    view.translation(L"",false,false,false);
    SendMessageW(view.window(),WM_DPICHANGED,MAKELONG(192,192),reinterpret_cast<LPARAM>(&oldBounds));
    auto icon = LoadIconW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(101));
    bool composed = jump.start(view.window(), icon, RGB(255,255,255), 192);
    std::printf("hidden DComp commit=%d\n", composed);
    jump.stop();
    view.prepare(Page::Quick);
    view.text(L"line one\r\nline two\r\nline three");
    MSG msg{};
    while (PeekMessageW(&msg, view.window(), WM_APP, WM_APP+255, PM_REMOVE)) DispatchMessageW(&msg);
    RECT rect{};
    GetClientRect(view.editor(), &rect);
    CHECK(rect.bottom > 60);
#ifdef LEFTY_UI_TESTS
    CHECK(SUCCEEDED(CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED)));
    CHECK(testPersistence()==0);
    CHECK(testSprite(argc>1));
    CHECK(testDesign(view.window(),argc>1?render:nullptr));
    View regression;
    int callbacks{};
    CHECK(regression.create([&](Action){ ++callbacks; }));
    CHECK(regression.checkLayout() && callbacks==0);
    std::puts("drag, rollback, home/menu, 4 DPI scales, translation on/off, pixel restoration ok");
    CHECK(testPanels(view.window(),argc>1?render:nullptr));
    CoUninitialize();
#endif
    CHECK(!IsWindowVisible(view.window()));
    std::puts("ui offscreen ok");
}
