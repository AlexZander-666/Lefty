#include "../programs.h"
#include <algorithm>
#include <cstring>
#include <iostream>
#include <msi.h>

using namespace lefty::core::apps;
struct SimulatedWatch final : Watch {
    bool unchanged=true;
    bool stable() const noexcept override {return unchanged;}
};
#define CHECK(v) do { if (!(v)) { std::cerr << "App policy check failed at " << __LINE__ << '\n';return 1; } ++checks; } while(false)

int main() {
    int checks = 0;
    const System system{LR"(C:\Windows)", LR"(C:\Windows\System32)", LR"(D:\Tools\Lefty.exe)"};
    const App app{false,false,L"Mosaic", L"Mosaic", L"3.2", L"Bright Cloud",
        LR"("C:\Program Files\Mosaic\unins000.exe" /uninstall "App Name")", LR"(C:\Program Files\Mosaic)"};
    CHECK(matches(app, L"BRIGHT") && matches(app,L"3.2") && matches(app,L"mosaic") && !matches(app,L"missing"));
    CHECK(update(L"",L"KB123456",L"",L"") && update(L"test",L"update",L"parent",L""));
    CHECK(update(L"",L"",L"",L"Security update") && !update(L"test",L"Demo",L"",L""));
    CHECK(within(L"C:\\Root\\App",L"c:\\root") && !within(L"C:\\Root Apps",L"C:\\Root"));
    const auto expected = parse(app,system);
    CHECK(expected.allowed() && expected.args == LR"(/uninstall "App Name")");
    auto command = [&](const wstring& value, Role role = Role::Other) {
        auto temp = app; temp.command = value; return parse(temp,system,role);
    };
    CHECK(command(LR"(C:\Program Files\Mosaic\unins000.exe /uninstall)").allowed());
    for (auto value : {L"", L"cmd.exe /c other", LR"(C:\Windows\System32\cmd.exe /c other)",
            LR"(\\server\share\remove.exe)", LR"(C:\App\..\remove.exe)", LR"(C:\App\a.\remove.exe)",
            LR"(C:\App\a \remove.exe)", LR"(C:\App\a:alt\remove.exe)", LR"(C:\App\.\remove.exe)",
            LR"(C:\App\cmd.exe)", LR"(C:\App\pwsh.exe)", LR"(C:\App\mshta.exe)", LR"(D:\Tools\Lefty.exe)",
            LR"(C:\App\setup.exe)", LR"(C:\App\setup.exe -install)", LR"(C:\App\uninstall.exe /S)",
            LR"(C:\App\uninstall.exe --silent)", LR"(C:\App\uninstall.exe /verySilent)",
            LR"(C:\App\uninstall.exe /repair)", LR"(C:\App\uninstall.exe /quiet=true)",
            LR"("C:\App\uninstall.exe" /qn)", LR"("bad.exe)", LR"(relative.exe)", LR"(C:\x.exe.bad)",
            LR"(C:\Tools\Suite.exe Tools\uninstall.exe)", LR"(msiexec /x{00000000-0000-0000-0000-000000000000})"})
        CHECK(!command(value).allowed());
    CHECK(command(LR"(C:\App\setup.exe /uninstall)").route == Route::Shared);
    CHECK(command(app.command,Role::Silent).route == Route::Silent);
    CHECK(command(app.command,Role::Invalid).route == Route::Blocked);
    CHECK(command(app.command,Role::Uninstaller).route == Route::Nsis);
    const auto programsRoot=LR"(C:\Program Files (x86))";
    const App direct{true,true,L"Everything",L"Everything 1.4.1.1032 (x86)",L"1.4.1.1032",L"voidtools",
        LR"(C:\Program Files (x86)\Everything\Uninstall.exe)",LR"(C:\Program Files (x86)\Everything)"};
    auto installer=parse(direct,system,Role::Uninstaller);
    CHECK(directCandidate(direct,installer,programsRoot));
    CHECK(!directCandidate(direct,installer,LR"(D:\Other)"));
    CHECK(!directCandidate(direct,parse(direct,system,Role::Installer),programsRoot));
    auto changedPublisher=direct;changedPublisher.publisher=L"other";
    CHECK(!directCandidate(changedPublisher,installer,programsRoot));
    installer.args=L"/S";
    CHECK(!directCandidate(direct,installer,programsRoot));
    auto msi = app;
    msi.key = L"{E508F1EE-9730-41AC-9619-76BD02DCE3AB}";
    msi.command = L"MsiExec.exe /I " + msi.key;
    auto msiPlan = parse(msi,system);
    CHECK(msiPlan.route == Route::Msi && msiPlan.args == L"/X" + msi.key + L" /norestart");
    msi.command += L" /qn";
    CHECK(!parse(msi,system).allowed());
    msi.windowsInstaller=true;
    msi.command=L"msiexec.exe /X{E508F1EE-9730-41AC-9619-76BD02DCE3AC}";
    CHECK(!parse(msi,system).allowed());
    msi.command=app.command;
    CHECK(!parse(msi,system).allowed());
    CHECK(msiAbsent(ERROR_NO_MORE_ITEMS,INSTALLSTATE_UNKNOWN));
    CHECK(msiAbsent(ERROR_UNKNOWN_PRODUCT,INSTALLSTATE_UNKNOWN));
    CHECK(!msiAbsent(ERROR_ACCESS_DENIED,INSTALLSTATE_UNKNOWN));
    CHECK(!msiAbsent(ERROR_UNKNOWN_PRODUCT,INSTALLSTATE_ABSENT));
    CHECK(!msiAbsent(ERROR_NO_MORE_ITEMS,INSTALLSTATE_DEFAULT));
    CHECK(!msiAbsent(ERROR_NO_MORE_ITEMS,INSTALLSTATE_ADVERTISED));
    std::vector<unsigned char> header(1024);
    auto write = [&](int index,std::uint32_t word) { std::memcpy(header.data()+512+index, &word,4); };
    CHECK(nsis(header,1024) == Role::Other);
    write(4,0xdeadbeef); std::memcpy(header.data()+520, "NullsoftInst",12);
    write(20,64);write(24,512);
    CHECK(nsis(header,1024) == Role::Installer);
    write(0,1); CHECK(nsis(header,1024) == Role::Uninstaller);
    write(0,2); CHECK(nsis(header,1024) == Role::Silent);
    write(0,16); CHECK(nsis(header,1024) == Role::Invalid);
    write(0,0); CHECK(nsis(header,1023) == Role::Invalid);

    Roots roots{{LR"(C:\Program Files)"},{LR"(D:\Users\Example\AppData\Local)"},{system.self}};
    auto items = candidates(app, {}, roots);
    CHECK(!items.empty());
    auto observer=std::make_shared<SimulatedWatch>();
    for (auto& item : items) {
        if (item.registry) item.parent=observer;
        else item.id={12,43,901};
        item.stamp=123;
    }
    auto unknown=app;
    unknown.location.clear();
    auto risky=candidates(unknown,{},roots);
    CHECK(!risky.empty() && std::none_of(risky.begin(),risky.end(),[](const Item& item){return item.trusted;}));
    unknown.location=LR"(C:\Program Files\Unrelated)";
    risky=candidates(unknown,{},roots);
    CHECK(std::none_of(risky.begin(),risky.end(),[](const Item& item){return item.trusted;}));
    auto other = app; other.key=L"Second"; other.name=L"Second";other.command=L"";
    CHECK(candidates(app,{other},roots).empty());
    other.location = app.location+L"\\Module";CHECK(candidates(app,{other},roots).empty());
    other.location.clear();other.command=app.command;CHECK(candidates(app,{other},roots).empty());
    auto shared=roots;
    shared.aliases.push_back({LR"(D:\Users\Example\AppData\Local)", LR"(C:\Users\Example\AppData\Local)"});
    constexpr auto logical=LR"(C:\Users\Example\AppData\Local\Programs\Mosaic\remove.exe)";
    CHECK(verifiedLocation(logical,LR"(D:\Users\Example\AppData\Local\Programs\Mosaic\remove.exe)",shared));
    CHECK(!verifiedLocation(logical,LR"(E:\Users\Example\AppData\Local\Programs\Mosaic\remove.exe)",shared));
    CHECK(!verifiedLocation(logical,LR"(D:\Users\Example\AppData\Local\Programs\Other\remove.exe)",shared));
    CHECK(!verifiedLocation(LR"(C:\Other\remove.exe)",LR"(D:\Other\remove.exe)",shared));
    other.command.clear();
    for (auto location : {LR"(C:\Users\Example\AppData\Local\Mosaic\Module)",
                           LR"(C:/Users/Example/AppData/Local/Other/../Mosaic/Module)",
                           LR"(D:\Users\Example\AppData\Local\Other\..\Mosaic\Module)"}) {
        other.location=location;
        const auto possible=candidates(app,{other},shared);
        CHECK(std::none_of(possible.begin(),possible.end(),[](const Item& item) {
            return item.trusted && same(item.path,LR"(D:\Users\Example\AppData\Local\Mosaic)");
        }));
    }
    other.location.clear();
    other.command=LR"("C:\Users\Example\AppData\Local\Other\..\Mosaic\Module\remove.exe" /uninstall)";
    auto possible=candidates(app,{other},shared);
    CHECK(std::none_of(possible.begin(),possible.end(),[](const Item& item){
        return item.trusted && same(item.path,LR"(D:\Users\Example\AppData\Local\Mosaic)");
    }));
    auto unsafe = app;
    for (auto name:{L"Settings",L"Microsoft",L"Lefty",L"小左",L"左助",L"Luobi",L"纸波纹",L"Zephyr",
            L"..",L"Programs",L"AppData",L"Windows",L"A\\B",L"Profile.",L"Tools "}) {
        unsafe.name=name;
        CHECK(candidates(unsafe,{},roots).empty());
    }
    unsafe.name=L"小左";
    CHECK(!parse(unsafe,system).allowed());

    MsiMeter meter;
    CHECK(meter.value()==-1);
    meter.progress(0,600,0);
    CHECK(meter.value()==0);
    meter.progress(2,120,0);
    CHECK(meter.value()==20);
    meter.progress(1,30,1);
    meter.action();
    CHECK(meter.value()==25);
    meter.progress(3,400,0);
    CHECK(meter.value()==15);
    meter.progress(0,200,1);
    meter.progress(2,50,0);
    CHECK(meter.value()==75);
    meter.progress(2,INT_MAX,0);
    CHECK(meter.value()==0);
    meter.progress(0,0,0);
    CHECK(meter.value()==-1);
    meter.progress(0,INT_MAX,0);
    meter.progress(3,INT_MAX,0);
    meter.progress(2,INT_MAX,0);
    CHECK(meter.value()==50);

    Review review{app,expected,items};
    int starts=0,cleaned=0,reads=0,scans=0;
    bool mutate=false, replaced=false;
    DWORD code=0;
    Operations fake{
        [&]() -> std::optional<App> {
            ++reads;
            if (mutate) return other;
            if (starts && !replaced) return {};
            return app;
        },
        [&] {return expected;},
        [&] {++starts;return Exit{code,false};},
        [] {},
        [&] {++scans;return items;}
    };
    Cleanup mockCleanup{[&] {return !replaced;},
        [&](const Item& item){ ++cleaned;return item==items[0]; }};
    auto simulate = [&](DWORD status) {
        code=status; starts=cleaned=reads=scans=0;
        return execute(review,fake,{});
    };
    mutate=true; CHECK(simulate(0).status==Status::Changed && !starts && !scans);
    mutate=false; replaced=true;
    CHECK(simulate(0).status==Status::Installed && starts==1 && !scans);
    replaced=false;
    CHECK(simulate(0).status==Status::Removed && !cleaned && scans==1);
    CHECK(simulate(1602).status==Status::Cancelled && !scans);
    CHECK(simulate(3010).status==Status::Restart && !scans);
    CHECK(simulate(2).status==Status::MissingAfterError && !scans);
    auto receipt=simulate(0);
    CHECK(receipt.offered.size()==items.size() && !cleaned);
    review.plan.locationConfirmed=false;
    fake.inspect=[&]{return review.plan;};
    auto uncertain=simulate(0);
    CHECK(uncertain.offered.empty() && uncertain.retained.size()==items.size());
    review.plan.locationConfirmed=true;
    fake.inspect=[&]{return expected;};
    CHECK(cleanSelected(receipt,{items.front()},mockCleanup,{}) && cleaned==1);
    CHECK(!cleanSelected(receipt,{items.front()},mockCleanup,{}) && cleaned==1);
    receipt=simulate(0);
    auto wrong=items[0];++wrong.id.low;
    CHECK(!cleanSelected(receipt,{wrong},mockCleanup,{}) && !cleaned);
    receipt=simulate(0);
    CHECK(!cleanSelected(receipt,{items.front(),items.front()},mockCleanup,{}) && !cleaned);
    receipt=simulate(0);
    replaced=true;
    CHECK(!cleanSelected(receipt,{items.front()},mockCleanup,{}) && !cleaned);
    replaced=false;
    receipt=simulate(0);
    CHECK(cleanSelected(receipt,{items.back()},mockCleanup,{}) && receipt.pending.size()==1 && cleaned==1);
    fake.scan=[&] {auto altered=items;altered.front().stamp++;return altered;};
    receipt=simulate(0);
    CHECK(receipt.offered.size()+1==items.size() && !cleaned);
    CHECK(receipt.retained.size()==1 && receipt.retained[0]==items.front().path);
    fake.scan=[&] {
        auto altered=items;
        altered.front().entries.push_back({L"\\remaining.txt",{12,43,902},100,900,80,0});
        altered.back().stamp++;
        return altered;
    };
    receipt=simulate(0);
    CHECK(receipt.offered.size()==items.size() && receipt.retained.empty());
    CHECK(receipt.offered.back().stamp==items.back().stamp+1 && receipt.offered.front().entries.size()==1);
    CHECK(!cleanSelected(receipt,{items.front()},mockCleanup,{}) && !cleaned);
    observer->unchanged=false;
    receipt=simulate(0);
    CHECK(!receipt.retained.empty() && std::none_of(receipt.offered.begin(),receipt.offered.end(),
        [](const Item& item){ return item.registry; }));
    observer->unchanged=true;
    fake.scan=[]()->std::vector<Item>{ throw 1; };
    receipt=simulate(0);
    CHECK(receipt.incomplete && receipt.offered.empty() && !cleaned);
    std::stop_source cancellation; cancellation.request_stop();
    starts=0;
    CHECK(execute(review,fake,cancellation.get_token()).status==Status::Stopped && !starts);
    auto stale=review;
    stale.plan.id.volume=23;
    CHECK(execute(stale,fake,{}).status==Status::Changed && !starts);
    fake.current=[&]() -> std::optional<App> {
        ++reads;
        if (reads==2) return {};
        return app;
    };
    CHECK(simulate(0).status==Status::Installed && !cleaned);
    fake.current=[&]() -> std::optional<App> {
        if (++reads==10) return {};
        return app;
    };
    CHECK(simulate(0).status==Status::Unknown && !cleaned);
    fake.current=[&]() -> std::optional<App> {
        ++reads;
        if (starts && reads<=10) return {};
        return app;
    };
    CHECK(simulate(0).status==Status::Changed && !cleaned);
    fake.current=[&]() -> std::optional<App> {
        if (!starts) return app;
        return {};
    };
    std::stop_source interrupted;
    fake.pause=[&] {interrupted.request_stop();};
    starts=cleaned=0;
    CHECK(execute(review,fake,interrupted.get_token()).status==Status::Stopped && starts==1 && !cleaned);
    const auto shortApp=App{false,false,L"Wallpaper",L"Wallpaper v3.2 (x64)",L"3.2",L"Bright Cloud",
        LR"("C:\Program Files\Wallpaper\unins.exe")",LR"(C:\Program Files\Wallpaper)"};
    auto paths=candidates(shortApp,{},roots);
    CHECK(std::any_of(paths.begin(),paths.end(),[&](const Item& item){return item.path==shortApp.location;}));
    auto protectedRoots=roots;
    protectedRoots.protectedPaths.push_back(shortApp.location+L"\\Protected");
    paths=candidates(shortApp,{},protectedRoots);
    CHECK(std::none_of(paths.begin(),paths.end(),[&](const Item& item){return item.path==shortApp.location;}));
    std::cout << "App policy checks: " << checks << " passed, only mock calls\n";
}
