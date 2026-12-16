// Native port of the BCU-derived Lefty review policy. See programs.h.
#include "programs.h"
#include "text.h"
#include <shellapi.h>
#include <objbase.h>
#include <algorithm>
#include <cstring>
#include <memory>

namespace lefty::core::apps {
using namespace std::literals;
namespace {
bool visible(wstring_view text) noexcept {
    return validText(text) && std::none_of(text.begin(), text.end(), [](wchar_t c) {
        return c < 32 || (c >= 0x7f && c <= 0x9f) || (c >= 0x2028 && c <= 0x202e) ||
            (c >= 0x2066 && c <= 0x2069);
    });
}

wstring_view trim(wstring_view value) {
    while (value.starts_with(L' ')) value.remove_prefix(1);
    while (value.ends_with(L' ')) value.remove_suffix(1);
    return value;
}

bool contains(wstring_view source, wstring_view part) noexcept {
    if (part.empty()) return true;
    if (part.size() > source.size()) return false;
    for (std::size_t i = 0; i <= source.size() - part.size(); ++i)
        if (same(source.substr(i, part.size()), part)) return true;
    return false;
}

bool oneOf(wstring_view value, std::initializer_list<wstring_view> choices) {
    return std::any_of(choices.begin(), choices.end(), [value](auto item) { return same(value,item); });
}

bool kb(wstring_view value) noexcept {
    return value.size() > 6 && same(value.substr(0,2), L"KB") &&
        value[2] >= L'0' && value[2] <= L'9' && value.back() >= L'0' && value.back() <= L'9';
}

bool guid(const wstring& value) {
    if (value.size()!=38 || value.front()!=L'{' || value.back()!=L'}') return false;
    GUID id{};
    return SUCCEEDED(CLSIDFromString(value.c_str(), &id)) && !IsEqualGUID(id, GUID_NULL);
}

Route classify(const Plan& plan) {
    if (plan.role == Role::Invalid) return Route::Blocked;
    if (plan.role == Role::Silent) return Route::Silent;
    const auto basename = plan.file.substr(plan.file.rfind(L'\\') + 1);
    const bool setup = plan.role == Role::Installer || oneOf(basename,{L"setup.exe",L"installer.exe",L"install.exe"});
    bool remove = false;
    int count = 0;
    auto raw = CommandLineToArgvW((L"app.exe " + plan.args).c_str(), &count);
    if (!raw) return Route::Blocked;
    const std::unique_ptr<void,decltype(&LocalFree)> release(raw, &LocalFree);
    for (int i = 1; i < count; ++i) {
        wstring_view token = raw[i];
        if (!token.starts_with(L'/') && !token.starts_with(L'-')) continue;
        token.remove_prefix(token.starts_with(L"--") ? 2 : 1);
        const auto option = token.substr(0,token.find_first_of(L"=:"));
        if (oneOf(option,{L"install", L"reinstall", L"repair", L"modify", L"i"})) return Route::Install;
        if (oneOf(option,{L"s",L"silent",L"verysilent",L"quiet",L"q",L"qn",L"qb",L"passive",L"force-uninstall",
                L"force",L"noconfirm",L"suppressmsgboxes",L"quietuninstall",L"forcereboot",L"restart"}))
            return Route::Silent;
        if (oneOf(token,{L"uninstall",L"uninst",L"remove",L"x"})) remove = true;
    }
    if (plan.role == Role::Uninstaller) return Route::Nsis;
    if (setup) return remove ? Route::Shared : Route::Install;
    return Route::Interactive;
}

bool product(wstring_view name) {
    if (name.size()<2 || name.size()>255 || name.front()==L'.' || name.back()==L'.' ||
        trim(name)!=name || !visible(name)) return false;
    bool letter = false;
    for (auto c : name) {
        letter |= IsCharAlphaW(c) != FALSE;
        if (!IsCharAlphaNumericW(c) && L" .,_-+()&'"sv.find(c)==wstring_view::npos) return false;
    }
    return letter && !oneOf(name,{
        L"Luobi", L"Lefty", L"Zephyr", L"Lefty Voice", L"Zephyr Voice", L"小左", L"左助", L"纸波纹",
        L"Microsoft", L"Microsoft Shared", L"Microsoft Games", L"Microsoft.NET", L"Windows", L"Windows NT",
        L"WindowsApps", L"Windows Defender", L"Windows Mail", L"Windows Media Player", L"Windows Photo Viewer",
        L"Internet Explorer", L"Common", L"Common Files", L"Shared", L"Packages", L"Package Cache", L"Programs",
        L"Installer", L"InstallShield Installation Information", L"Reference Assemblies", L"Uninstall Information",
        L"System", L"System32", L"System Volume Information", L"Temp", L"TMP", L"Users", L"Public", L"ProgramData",
        L"Program Files", L"Program Files (x86)", L"Desktop", L"Downloads", L"Documents", L"Pictures", L"Videos",
        L"Music", L"OneDrive", L"AppData", L"Local", L"Roaming", L"Application Data", L"Start Menu", L"Startup",
        L"Config", L"Configuration", L"Settings", L"Install", L"Data", L"Cache", L"Google", L"Adobe", L"Apple",
        L"NVIDIA", L"NVIDIA Corporation", L"Intel", L"AMD", L"Oracle", L"Mozilla", L"Java", L"dotnet", L"NuGet",
        L"Default", L"Unknown", L"Application", L"Applications", L"Software", L"Security", L"Services", L"Drivers",
        L"Components", L"Update", L"Updater", L"Clients", L"PackageManagement", L"Microsoft Corporation",
        L"Microsoft Windows", L"Windows Kits", L"WindowsPowerShell", L"PowerShell", L"ModifiableWindowsApps",
        L"SystemApps", L"AppRepository", L"Application Verifier", L"Microsoft SDKs", L"StartMenu", L"LocalLow",
        L"History", L"VirtualStore", L"ConnectedDevicesPlatform", L"CrashDumps", L"Publishers",
        L"Common Data", L"My Documents", L"My Pictures", L"My Music", L"My Videos",
        L"Tools", L"Utilities", L"Libraries", L"Library", L"Runtime", L"Runtimes", L"Plugins", L"Extensions",
        L"Support", L"Backups", L"Backup", L"Setup", L"Browser", L"Profiles", L"Vendor", L"Resources", L"Assets",
        L"Modules", L"Shared Files", L"Installers", L"Program Files (Arm)", L"Classes", L"Policies", L"Uninstall",
        L"Wow6432Node", L"WowAA32Node", L"RegisteredApplications", L"CurrentVersion", L"CON", L"AUX", L"NUL", L"PRN"
    });
}

wstring shortName(const App& app) {
    auto name = app.name;
    const auto stripPlatform = [&] {
        const auto pos = name.rfind(L' ');
        if (pos == name.npos) return;
        wstring_view suffix = wstring_view(name).substr(pos+1);
        if (suffix.size() > 2 && suffix.front()==L'(' && suffix.back()==L')')
            suffix = suffix.substr(1,suffix.size()-2);
        if (oneOf(suffix,{L"x86",L"x64",L"arm64",L"32-bit",L"64-bit",L"32bit",L"64bit"})) name.resize(pos);
    };
    stripPlatform();
    if (auto pos = name.rfind(L' '); pos != name.npos) {
        auto suffix = name.substr(pos+1);
        if (suffix.starts_with(L'v') || suffix.starts_with(L'V')) suffix.erase(0,1);
        auto version = app.version;
        if (version.starts_with(L'v') || version.starts_with(L'V')) version.erase(0,1);
        if (suffix == version && suffix.find(L'.') != suffix.npos &&
            suffix.find_first_not_of(L"0123456789.") == suffix.npos) {
            name.resize(pos);
            if (name.size()>8 && same(wstring_view(name).substr(name.size()-8),L" version")) name.resize(name.size()-8);
            stripPlatform();
        }
    }
    if (name == app.name || name.size() <= 4 || contains(app.publisher,name) || !product(name)) return {};
    return name;
}

wstring normalize(wstring path) {
    std::replace(path.begin(),path.end(),L'/',L'\\');
    if (path.size()<3 || path[1]!=L':' || path[2]!=L'\\') return {};
    wstring full(path.size()+8,0);
    auto size=GetFullPathNameW(path.c_str(),static_cast<DWORD>(full.size()),full.data(),nullptr);
    if (!size || size>=full.size()) return {};
    full.resize(size);
    while (full.size()>3 && full.ends_with(L'\\')) full.pop_back();
    return full;
}

wstring physical(const wstring& path,const Roots& roots) {
    for (const auto& alias : roots.aliases) {
        if (within(path,alias.logical)) return alias.physical + path.substr(alias.logical.size());
    }
    return path;
}

bool conflict(const std::vector<App>& others, const wstring& path,const Roots& roots) {
    if (path.empty()) return false;
    const auto base=physical(path,roots);
    for (const auto& other : others) {
        auto command=other.command;
        std::replace(command.begin(),command.end(),L'/',L'\\');
        if (contains(command, base + L"\\")) return true;
        for (const auto& alias : roots.aliases)
            if (within(base,alias.physical) &&
                contains(command, alias.logical + base.substr(alias.physical.size()) + L"\\")) return true;
        if (command.starts_with(L'"')) {
            auto end=command.find(L'"',1);
            if (end!=command.npos && within(physical(normalize(command.substr(1,end-1)),roots),base)) return true;
        } else if (command.size()>3 && command[1]==L':') {
            for (std::size_t i=3;i+4<=command.size();++i)
                if (same(wstring_view(command).substr(i,4),L".exe")) {
                    if (within(physical(normalize(command.substr(0,i+4)),roots),base)) return true;
                    break;
                }
        }
        if (other.location.empty()) continue;
        const auto location=physical(normalize(other.location),roots);
        if (location.empty() || location.size()==3 || within(base,location) || within(location,base)) return true;
    }
    return false;
}
}

bool same(wstring_view a, wstring_view b) noexcept {
    return a.size()==b.size() && (a.empty() ||
        CompareStringOrdinal(a.data(),static_cast<int>(a.size()),b.data(),static_cast<int>(b.size()),TRUE)==CSTR_EQUAL);
}
bool within(wstring_view child, wstring_view parent) noexcept {
    return !parent.empty() && child.size()>=parent.size() && same(child.substr(0,parent.size()),parent) &&
        (child.size()==parent.size() || child[parent.size()]==L'\\');
}
bool verifiedLocation(wstring_view requested,wstring_view actual,const Roots& roots) noexcept {
    if (!localPath(requested) || !localPath(actual)) return false;
    if (same(requested,actual)) return true;
    if (!same(requested.substr(2),actual.substr(2))) return false;
    for (const auto& alias : roots.aliases)
        if (within(requested,alias.logical) && within(actual,alias.physical) &&
            same(requested.substr(alias.logical.size()),actual.substr(alias.physical.size()))) return true;
    return false;
}
bool matches(const App& app, wstring_view filter) noexcept {
    return contains(app.name,filter) || contains(app.publisher,filter) || contains(app.version,filter);
}
bool update(wstring_view key, wstring_view name, wstring_view parent, wstring_view type) noexcept {
    return !parent.empty() || kb(key) || kb(name) || contains(type,L"update") || contains(type,L"hotfix");
}

bool localPath(wstring_view path) noexcept {
    if (path.size()<4 || path.size()>32760 || !visible(path) ||
        !((path[0]>=L'A' && path[0]<=L'Z') || (path[0]>=L'a' && path[0]<=L'z')) ||
        path.substr(1,2)!=L":\\" || path.substr(3).find_first_of(L"/:\"*?<>|")!=path.npos) return false;
    for (auto rest=path.substr(3);;) {
        const auto slash=rest.find(L'\\');
        const auto part=rest.substr(0,slash);
        if (part.empty() || part.back()==L'.' || part.back()==L' ') return false;
        if (slash==path.npos) return true;
        rest.remove_prefix(slash+1);
    }
}

Role nsis(std::span<const unsigned char> data, std::uint64_t length) noexcept {
    const auto limit = std::min<std::size_t>(data.size(),1024*1024);
    for (std::size_t i=512;i+20<=limit;i+=512) {
        auto read = [&](int offset) {
            std::uint32_t n;
            std::memcpy(&n,data.data()+i+offset,sizeof(n));
            return n;
        };
        if (read(4)!=0xdeadbeef || std::memcmp(data.data()+i+8,"NullsoftInst",12)) continue;
        if (i+28>limit || read(0)>15 || !read(20) || read(20)>INT32_MAX ||
            read(24)<=28 || read(24)>INT32_MAX || read(24)+i>length) return Role::Invalid;
        if (read(0)&2) return Role::Silent;
        return (read(0)&1) ? Role::Uninstaller : Role::Installer;
    }
    return Role::Other;
}

bool Plan::allowed() const noexcept {
    return route==Route::Interactive || route==Route::Msi || route==Route::Shared || route==Route::Nsis || route==Route::Direct;
}

bool directCandidate(const App& app,const Plan& plan,wstring_view programs) {
    if (!app.machine || app.windowsInstaller || app.protectedEntry || !same(app.key,L"Everything") ||
        !same(app.publisher,L"voidtools") || !app.version.starts_with(L"1.4.") || app.version.size()>24 ||
        app.version.find_first_not_of(L"0123456789.")!=wstring::npos || !localPath(programs) ||
        plan.route!=Route::Nsis || plan.role!=Role::Uninstaller || !plan.args.empty()) return false;
    return same(app.name,L"Everything "+app.version+(app.wow?L" (x86)":L" (x64)")) &&
        same(app.location,wstring(programs)+L"\\Everything") &&
        same(plan.file,app.location+L"\\Uninstall.exe");
}

Plan parse(const App& app, const System& system, Role role) {
    const auto raw = trim(app.command);
    if (oneOf(app.name,{L"小左",L"左助",L"纸波纹",L"Luobi",L"Lefty",L"Zephyr"})) return {};
    if (app.protectedEntry || blank(app.name) || !visible(app.name) || !visible(app.publisher) ||
        !visible(app.version) || !visible(app.location) || !visible(app.key) ||
        raw.empty() || raw.size()>32700 || !visible(raw) || role == Role::Invalid) return {};
    std::size_t end = 0;
    if (raw.front()==L'"') {
        end = raw.find(L'"',1);
        if (end==raw.npos) return {};
        ++end;
    } else if (same(raw.substr(0,8),L"msiexec ")) end = 7;
    else {
        for (std::size_t i=0;i+4<=raw.size();++i)
            if (same(raw.substr(i,4),L".exe")) {
                if (end) return {};
                end = i+4;
            }
    }
    if (!end || (end<raw.size() && raw[end]!=L' ')) return {};
    Plan result;
    result.file = raw.front()==L'"' ? raw.substr(1,end-2) : raw.substr(0,end);
    result.args = trim(raw.substr(end));
    result.role = role;
    const auto msi = system.system + L"\\msiexec.exe";
    if (oneOf(result.file,{L"msiexec",L"msiexec.exe",msi})) {
        if (!guid(app.key) || result.args.size()<3 || result.args[0]!=L'/' ||
            L"iIxX"sv.find(result.args[1])==wstring_view::npos ||
            !same(trim(wstring_view(result.args).substr(2)),app.key)) return {};
        result.file = msi;
        result.args = L"/X" + app.key + L" /norestart";
        result.route = Route::Msi;
        return result;
    }
    if (app.windowsInstaller) return {};
    const auto& file=result.file;
    if (file.size()<7 || !localPath(file) || !same(wstring_view(file).substr(file.size()-4),L".exe") ||
        within(file,system.windows) || same(file,system.self)) return {};
    if (oneOf(wstring_view(file).substr(file.rfind(L'\\')+1),
        {L"cmd.exe",L"powershell.exe",L"pwsh.exe",L"rundll32.exe",L"mshta.exe",L"msiexec.exe",
         L"regsvr32.exe",L"wscript.exe",L"cscript.exe",L"reg.exe",L"python.exe",L"bash.exe",L"wsl.exe"})) return {};
    result.route = classify(result);
    return result;
}

std::vector<Item> candidates(const App& app, const std::vector<App>& others, const Roots& roots) {
    if (app.protectedEntry || !product(app.name) || !product(app.publisher) ||
        (!app.location.empty() && !localPath(app.location)) || conflict(others,app.location,roots)) return {};
    std::vector<Item> result;
    for (const auto& name : {app.name,shortName(app)}) {
        if (name.empty()) continue;
        bool shared = false;
        for (const auto& item : others) {
            if ((item.machine==app.machine && item.wow==app.wow && same(item.key,app.key)) ||
                (!app.command.empty() && same(item.command,app.command)) ||
                contains(item.name,name) || contains(item.publisher,name) || same(item.key,name) ||
                (same(item.publisher,app.publisher) && !item.name.empty() && contains(name,item.name))) {
                shared = true; break;
            }
        }
        if (shared) continue;
        bool corroborated = false;
        auto folder = [&](const wstring& path) {
            if (!localPath(path) || conflict(others,path,roots)) return;
            for (const auto& special : roots.protectedPaths) if (within(physical(special,roots),path)) return;
            Item item;
            item.path = path;
            item.trusted=corroborated;
            item.evidence=app.location;
            result.push_back(std::move(item));
        };
        for (const auto& root : roots.programs) {
            for (const auto& candidate : {root + L"\\" + name, root + L"\\" + app.publisher + L"\\" + name})
                if (same(candidate,physical(app.location,roots))) {
                    corroborated = true;
                    folder(candidate);
                }
        }
        if (name!=app.name && !corroborated) continue;
        for (const auto& root : roots.data) {
            folder(root + L"\\" + name);
            folder(root + L"\\" + app.publisher + L"\\" + name);
        }
        for (bool machine : {false,true}) for (bool wow : {false,true}) for (bool virtualized : {false,true}) {
            Item item;
            item.registry = true;
            item.machine = machine;
            item.wow = wow;
            item.evidence=app.location;
            item.trusted=corroborated;
            item.path = machine ? L"HKEY_LOCAL_MACHINE\\SOFTWARE\\" : L"HKEY_CURRENT_USER\\SOFTWARE\\";
            if (virtualized) item.path += L"Classes\\VirtualStore\\MACHINE\\SOFTWARE\\";
            if (wow) item.path += L"Wow6432Node\\";
            if (!same(app.publisher,name) && name.size()>=5) {
                auto direct = item;
                direct.path += name;
                direct.direct = true;
                result.push_back(std::move(direct));
            }
            item.direct=virtualized;
            item.path += app.publisher + L"\\" + name;
            result.push_back(std::move(item));
        }
    }
    return result;
}

void MsiMeter::progress(int kind, int number, int mode) noexcept {
    if (number < 0) return;
    switch (kind) {
    case 0:
        total=number;
        reverse=mode==1;
        position=reverse?total:0;
        actionTicks=0;
        break;
    case 1: actionTicks=mode==1?number:0;break;
    case 2:
        position=std::clamp<std::int64_t>(position+(reverse?-number:number),0,total);
        break;
    case 3: total=std::min<std::int64_t>(total+number,INT64_MAX/256);break;
    }
}
void MsiMeter::action() noexcept { progress(2,static_cast<int>(actionTicks),0); }
int MsiMeter::value() const noexcept { return total?static_cast<int>(100*position/total):-1; }

Report execute(const Review& review, Operations& ops, std::stop_token stop) {
    Report report;
    const auto finish = [&](Status status) { report.status=status; return report; };
    if (!review.plan.allowed()) return report;
    if (stop.stop_requested()) return finish(Status::Stopped);
    if (ops.current()!=review.app || ops.inspect()!=review.plan) return finish(Status::Changed);
    if (stop.stop_requested()) return finish(Status::Stopped);
    report.exit = ops.launch();
    const auto code=report.exit->code;
    if (code==1223 || code==1602 || code==0xc000013a ||
        (code==1 && (review.plan.role==Role::Uninstaller || review.plan.role==Role::Installer)))
        return finish(Status::Cancelled);
    if (code==3010 || code==1641) return finish(Status::Restart);
    if (stop.stop_requested()) return finish(Status::Stopped);
    int missing=0;
    for (int i=0;i<=8;++i) {
        if (i) ops.pause();
        if (stop.stop_requested()) return finish(Status::Stopped);
        auto current=ops.current();
        if (!current) { ++missing; continue; }
        if (*current!=review.app) return finish(Status::Changed);
        if (missing) return finish(Status::Installed);
    }
    if (!missing) return finish(code && !report.exit->worker ? Status::Failed : Status::Installed);
    if (missing<2) return finish(Status::Unknown);
    if (code) return finish(Status::MissingAfterError);
    if (ops.current()) return finish(Status::Changed);
    report.verified=review.app;
    report.msi=review.plan.route==Route::Msi;
    report.incomplete=review.incomplete;
    if (!review.incomplete) {
        try {
            const auto remaining=ops.scan();
            for (const auto& item : remaining) {
                const auto original=std::find_if(review.items.begin(),review.items.end(),[&](const Item& prior) {
                    return prior.path==item.path && prior.registry==item.registry && prior.machine==item.machine &&
                        prior.wow==item.wow && prior.evidence==item.evidence && prior.direct==item.direct;
                });
                // The vendor may have changed files or key values. Only the
                // original root must survive. Freeze the *post*-removal tree
                // for the user's new, separate cleanup decision.
                const bool identity=review.plan.locationConfirmed && item.trusted &&
                    original!=review.items.end() && original->trusted &&
                    (item.registry ? (item.parent && item.parent->stable() && original->parent && original->parent->stable()) :
                    (item.id.volume && (item.id.high || item.id.low) && item.stamp &&
                     item.id==original->id && item.stamp==original->stamp));
                if (identity) report.offered.push_back(item);
                else report.retained.push_back(item.path);
            }
        } catch (...) {
            report.incomplete=true;
            report.offered.clear();
        }
    }
    if (report.incomplete)
        for (const auto& item : review.items) report.retained.push_back(item.path);
    return finish(Status::Removed);
}

bool cleanSelected(Report& report, const std::vector<Item>& selected, Cleanup& ops, std::stop_token stop) {
    if (!report.verified || report.status!=Status::Removed || !report.exit || report.exit->code ||
        report.incomplete || report.consumed || selected.empty()) return false;
    report.consumed=true;
    // One successful removal, one explicit cleanup. A stale path, duplicate
    // or forged identity invalidates the entire request before any action.
    for (const auto& item : selected)
        if (!item.trusted || std::find(report.offered.begin(),report.offered.end(),item)==report.offered.end() ||
            std::count(selected.begin(),selected.end(),item)!=1) return false;
    for (const auto& item : selected) report.pending.push_back(item.path);
    for (const auto& item : selected) {
        if (stop.stop_requested() || !ops.absent()) return false;
        try {
            if (ops.clean(item)) std::erase(report.pending,item.path);
        } catch (...) {}
    }
    return true;
}
}
