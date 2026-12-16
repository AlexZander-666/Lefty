// Native port of Luobi/UninstallFolders.cs and UninstallRegistry.cs.
// Based on BCU 30da609, Copyright 2017 Marcin Szeniak, Apache-2.0.
// See docs/licenses/BCU.md. Never traverse links, elevate or clear attributes.
#include "programs.h"
#include <shlobj.h>
#include <ktmw32.h>
#include <algorithm>
#include <bit>
#include <memory>
#include <stdexcept>
#include <utility>

namespace lefty::core::apps {
namespace {
using Handle = std::unique_ptr<void,decltype(&CloseHandle)>;
using Key = std::unique_ptr<std::remove_pointer_t<HKEY>,decltype(&RegCloseKey)>;

void ensure(bool condition) {
    if (!condition) throw std::runtime_error("Unverified leftover");
}
struct Missing {};

// Watch the immediate parent, never pin the product key across uninstall.
// A change to its values is expected, but deletion and replacement of the
// product entry must invalidate its identity even if the name is reused.
class ParentWatch final : public Watch {
    Key key_{nullptr,&RegCloseKey};
    Handle event_{CreateEventW(nullptr,TRUE,FALSE,nullptr),&CloseHandle};
public:
    explicit ParentWatch(HKEY parent) {
        HKEY duplicate=nullptr;
        ensure(event_ && RegOpenKeyExW(parent,L"",0,KEY_NOTIFY|KEY_WOW64_64KEY,&duplicate)==ERROR_SUCCESS);
        key_.reset(duplicate);
        ensure(RegNotifyChangeKeyValue(duplicate,FALSE,REG_NOTIFY_CHANGE_NAME|REG_NOTIFY_THREAD_AGNOSTIC,
            event_.get(),TRUE)==ERROR_SUCCESS);
    }
    bool stable() const noexcept override {return WaitForSingleObject(event_.get(),0)==WAIT_TIMEOUT;}
};

void sortNodes(std::vector<Node>& nodes) {
    std::sort(nodes.begin(),nodes.end(),[](const Node& a,const Node& b){return a.relative<b.relative;});
}

std::uint64_t ticks(FILETIME time) {
    return (std::uint64_t(time.dwHighDateTime) << 32) | time.dwLowDateTime;
}

wstring known(REFKNOWNFOLDERID id) {
    PWSTR raw = nullptr;
    const auto hr = SHGetKnownFolderPath(id, KF_FLAG_DONT_VERIFY, nullptr, &raw);
    const std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> release(raw,&CoTaskMemFree);
    if (FAILED(hr) || !raw || !localPath(raw)) return {};
    return raw;
}

bool fixed(const wstring& path) {
    return localPath(path) && GetDriveTypeW(path.substr(0,3).c_str())==DRIVE_FIXED;
}

// Resolve only known system folders. A user profile relocated intact to
// another fixed drive is allowed. Never resolve a vendor or product leaf.
wstring root(REFKNOWNFOLDERID id, const wstring& suffix) {
    const auto logical = known(id);
    if (!fixed(logical) || !same(wstring_view(logical).substr(3),suffix)) return {};
    HANDLE raw = CreateFileW(logical.c_str(), FILE_READ_ATTRIBUTES,
        FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE, nullptr, OPEN_EXISTING,
        FILE_FLAG_BACKUP_SEMANTICS, nullptr);
    if (raw==INVALID_HANDLE_VALUE) return {};
    const Handle directory(raw,&CloseHandle);
    wchar_t path[1024]{};
    const auto length = GetFinalPathNameByHandleW(raw,path,1024,FILE_NAME_NORMALIZED);
    if (!length || length>=1024 || !wstring_view(path).starts_with(L"\\\\?\\")) return {};
    const wstring physical(path+4);
    if (!fixed(physical) || !same(wstring_view(physical).substr(3),suffix)) return {};
    return physical;
}

Roots paths() {
    Roots scope;
    const auto profile=known(FOLDERID_Profile);
    if (profile.empty()) return scope;
    const auto user = L"Users\\" + profile.substr(profile.rfind(L'\\')+1) + L"\\AppData\\";
    const auto local = root(FOLDERID_LocalAppData, user + L"Local");
    scope.programs = {root(FOLDERID_ProgramFiles,L"Program Files"),
        root(FOLDERID_ProgramFilesX86,L"Program Files (x86)")};
    if (!local.empty()) scope.programs.push_back(local + L"\\Programs");
    scope.data = {local,root(FOLDERID_RoamingAppData,user + L"Roaming"),root(FOLDERID_ProgramData,L"ProgramData")};
    auto alias=[&](const wstring& physical,REFKNOWNFOLDERID id) {
        const auto logical=known(id);
        if (!physical.empty() && !logical.empty() && !same(physical,logical)) scope.aliases.push_back({physical,logical});
    };
    alias(scope.programs[0],FOLDERID_ProgramFiles);
    alias(scope.programs[1],FOLDERID_ProgramFilesX86);
    alias(local,FOLDERID_LocalAppData);
    alias(scope.data[1],FOLDERID_RoamingAppData);
    alias(scope.data[2],FOLDERID_ProgramData);
    std::erase(scope.programs,wstring{});
    std::erase(scope.data,wstring{});
    for (auto id : {FOLDERID_Desktop,FOLDERID_Documents,FOLDERID_Downloads,FOLDERID_Pictures,
         FOLDERID_Videos,FOLDERID_Music,FOLDERID_Profile,FOLDERID_StartMenu,FOLDERID_Programs,
         FOLDERID_Startup,FOLDERID_Public,FOLDERID_CommonPrograms,FOLDERID_RoamingAppData,
         FOLDERID_LocalAppData,FOLDERID_LocalAppDataLow,FOLDERID_ProgramData,FOLDERID_SavedGames,
         FOLDERID_OneDrive,FOLDERID_Favorites,FOLDERID_Fonts}) {
        const auto path=known(id);
        if (!path.empty()) scope.protectedPaths.push_back(path);
    }
    wstring self(32768,0);
    const auto size=GetModuleFileNameW(nullptr,self.data(),static_cast<DWORD>(self.size()));
    ensure(size && size<self.size());
    self.resize(size);
    scope.protectedPaths.push_back(self);
    return scope;
}

// Hold the complete parent chain and every child open before the first
// deletion. A malformed path or an inaccessible entry aborts the preflight.
bool folder(Item& item, bool remove, std::stop_token stop, bool rootOnly=false) {
    ensure(fixed(item.path));
    std::vector<Handle> handles;
    std::vector<Node> nodes;
    auto open = [&](const wstring& path, bool owned) {
        HANDLE raw=CreateFileW(path.c_str(), FILE_READ_ATTRIBUTES|FILE_LIST_DIRECTORY|
            (remove && owned ? DELETE : 0), remove ? FILE_SHARE_READ : FILE_SHARE_READ|FILE_SHARE_WRITE,
            nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
        if (raw==INVALID_HANDLE_VALUE) {
            const auto status=GetLastError();
            if ((!owned || path==item.path) && (status==ERROR_FILE_NOT_FOUND || status==ERROR_PATH_NOT_FOUND))
                throw Missing{};
            ensure(false);
        }
        Handle file(raw,&CloseHandle);
        BY_HANDLE_FILE_INFORMATION info{};
        ensure(GetFileInformationByHandle(raw,&info) && !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT));
        if (owned) ensure(!(info.dwFileAttributes & (FILE_ATTRIBUTE_SYSTEM|FILE_ATTRIBUTE_READONLY)));
        ensure((info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) || info.nNumberOfLinks==1);
        handles.push_back(std::move(file));
        return info;
    };
    for (auto pos=item.path.find(L'\\',3); pos!=wstring::npos; pos=item.path.find(L'\\',pos+1)) {
        const auto info=open(item.path.substr(0,pos),false);
        ensure((info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)!=0);
    }
    const auto parents=handles.size();
    std::vector<wstring> pending{item.path};
    while (!pending.empty()) {
        ensure(!stop.stop_requested() && handles.size()<16384);
        auto path=std::move(pending.back());
        pending.pop_back();
        const auto info=open(path,true);
        const bool directory=(info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)!=0;
        const FileId id{info.dwVolumeSerialNumber,info.nFileIndexHigh,info.nFileIndexLow};
        ensure(id.volume && (id.high || id.low));
        nodes.push_back({path.substr(item.path.size()),id,ticks(info.ftCreationTime),ticks(info.ftLastWriteTime),
            (std::uint64_t(info.nFileSizeHigh)<<32)|info.nFileSizeLow,info.dwFileAttributes});
        if (path==item.path) {
            const auto stamp=ticks(info.ftCreationTime);
            ensure(directory && stamp && item.trusted);
            if (remove) ensure(item.id==id && item.stamp==stamp);
            else { item.id=id;item.stamp=stamp; }
            if (rootOnly && !remove) return true;
        }
        if (!directory) continue;
        WIN32_FIND_DATAW entry{};
        auto raw=FindFirstFileExW((path+L"\\*").c_str(),FindExInfoBasic,&entry,FindExSearchNameMatch,nullptr,0);
        if (raw==INVALID_HANDLE_VALUE && GetLastError()==ERROR_FILE_NOT_FOUND) continue;
        ensure(raw!=INVALID_HANDLE_VALUE);
        const std::unique_ptr<void,decltype(&FindClose)> find(raw,&FindClose);
        do {
            wstring_view name=entry.cFileName;
            if (name==L"." || name==L"..") continue;
            ensure(!(entry.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
                handles.size()+pending.size()<16384 && name.find_first_of(L"\\/:")==name.npos);
            auto child = path + L"\\" + entry.cFileName;
            ensure(localPath(child));
            pending.push_back(std::move(child));
        } while (FindNextFileW(raw,&entry));
        ensure(GetLastError()==ERROR_NO_MORE_FILES);
    }
    sortNodes(nodes);
    if (!remove) {item.entries=std::move(nodes);return true;}
    if (nodes!=item.entries || !item.trusted) return false;
    FILE_DISPOSITION_INFO disposition{TRUE};
    while (handles.size()>parents) {
        if (!SetFileInformationByHandle(handles.back().get(),FileDispositionInfo,
            &disposition,sizeof(disposition))) return false;
        handles.pop_back();
    }
    return GetFileAttributesW(item.path.c_str())==INVALID_FILE_ATTRIBUTES && GetLastError()==ERROR_FILE_NOT_FOUND;
}

class Tree {
    HANDLE transaction_;
    Item& item_;
    int budget_=4096;
    std::vector<Node> nodes_;
    bool rootOnly_;

    // Read only the small set of named installation metadata fields from
    // BCU's SoftwareRegKeyScanner. Any dissenting path vetoes the key.
    bool confirms(HKEY product) const {
        if (!item_.trusted || !localPath(item_.evidence)) return false;
        bool matched=false;
        for (auto name : {L"InstallDir",L"Install_Dir",L"Install Directory",L"InstDir",L"InstallLocation",
                          L"Install folder",L"Last Stable Install Path",L"TARGETDIR",L"ApplicationPath",
                          L"PathToExe",L"ExePath",L"Executable",L"exe32",L"exe64"}) {
            wchar_t location[1024]{};
            DWORD size=sizeof(location);
            const auto status=RegGetValueW(product,nullptr,name,RRF_RT_REG_SZ,nullptr,location,&size);
            if (status==ERROR_FILE_NOT_FOUND) continue;
            if (status!=ERROR_SUCCESS || size<4 || size!=sizeof(wchar_t)*(wcslen(location)+1)) return false;
            wstring path(location);
            if (path.size()>=2 && path.front()==L'"' && path.back()==L'"') path=path.substr(1,path.size()-2);
            if (path.ends_with(L'\\')) path.pop_back();
            if (!localPath(path)) return false;
            const bool executable=path.size()>4 && same(wstring_view(path).substr(path.size()-4),L".exe");
            if (executable) path.resize(path.rfind(L'\\'));
            if (!same(path,item_.evidence)) return false;
            matched=true;
        }
        // No ownership by name alone. Even when the name matches, direct
        // product and VirtualStore keys require an explicit installation path.
        return !item_.direct || matched;
    }

    void walk(HKEY parent, const wstring& name, std::size_t next, int depth, const wstring& relative) {
        ensure(--budget_>=0 && depth<64 && !name.empty() && name.find(L'\\')==name.npos);
        const bool product=next==wstring::npos && relative.empty();
        if (product && !transaction_ && !item_.parent) item_.parent=std::make_shared<ParentWatch>(parent);
        HKEY raw=nullptr;
        const auto rights=KEY_QUERY_VALUE|KEY_ENUMERATE_SUB_KEYS|KEY_WOW64_64KEY;
        // RegOpenKeyTransactedW reserves its options parameter. Inspect with
        // OPEN_LINK on ordinary handles, then stage only exact leaf deletions.
        const auto status=RegOpenKeyExW(parent,name.c_str(),REG_OPTION_OPEN_LINK,rights,&raw);
        if (status==ERROR_FILE_NOT_FOUND && relative.empty()) throw Missing{};
        ensure(status==ERROR_SUCCESS);
        const Key key(raw,&RegCloseKey);
        DWORD size=0;
        ensure(RegQueryValueExW(raw,L"SymbolicLinkValue",nullptr,nullptr,nullptr,&size)==ERROR_FILE_NOT_FOUND);
        if (next!=wstring::npos) {
            const auto slash=item_.path.find(L'\\',next);
            walk(raw,item_.path.substr(next,slash-next),slash==wstring::npos ? slash : slash+1,depth+1,L"");
            return;
        }
        if (product) ensure(confirms(raw) && item_.parent && item_.parent->stable());
        FILETIME modified{};
        DWORD children=0, values=0;
        ensure(RegQueryInfoKeyW(raw,nullptr,nullptr,nullptr,&children,nullptr,nullptr,&values,
            nullptr,nullptr,nullptr,&modified)==ERROR_SUCCESS && ticks(modified));
        if (product) {
            if (transaction_) ensure(item_.stamp==ticks(modified));
            else item_.stamp=ticks(modified);
        }
        Node snapshot{relative,{},0,ticks(modified),values,children};
        if (transaction_) {
            const auto& nodes=item_.entries;
            auto it=std::lower_bound(nodes.begin(),nodes.end(),relative,
                [](const Node& entry,const wstring& path){return entry.relative<path;});
            ensure(it!=nodes.end() && snapshot==*it);
        }
        nodes_.push_back(std::move(snapshot));
        if (rootOnly_) return;
        std::vector<wstring> names;
        for (DWORD i=0;;++i) {
            wchar_t child[256]{};
            DWORD capacity=256;
            const auto result=RegEnumKeyExW(raw,i,child,&capacity,nullptr,nullptr,nullptr,nullptr);
            if (result==ERROR_NO_MORE_ITEMS) break;
            ensure(result==ERROR_SUCCESS && capacity && names.size()<4096);
            names.emplace_back(child,capacity);
        }
        ensure(names.size()==children);
        for (const auto& child : names) walk(raw,child,wstring::npos,depth+1,relative+L"\\"+child);
        if (transaction_) {
            FILETIME latest{};
            ensure(RegQueryInfoKeyW(raw,nullptr,nullptr,nullptr,nullptr,nullptr,nullptr,nullptr,
                nullptr,nullptr,nullptr,&latest)==ERROR_SUCCESS && ticks(latest)==ticks(modified));
            ensure(RegDeleteKeyTransactedW(parent,name.c_str(),KEY_WOW64_64KEY,0,transaction_,nullptr)==ERROR_SUCCESS);
        }
    }

public:
    Tree(Item& item,HANDLE transaction,bool rootOnly=false) :
        transaction_(transaction),item_(item),rootOnly_(rootOnly && !transaction) {
        const auto first=item.path.find(L'\\'), second=item.path.find(L'\\',first+1);
        ensure(first!=item.path.npos && second!=item.path.npos);
        walk(item.machine ? HKEY_LOCAL_MACHINE : HKEY_CURRENT_USER,L"SOFTWARE",second+1,1,L"");
        sortNodes(nodes_);
        ensure(item_.parent && item_.parent->stable());
        if (transaction_) ensure(nodes_==item_.entries);
        else item_.entries=std::move(nodes_);
    }
};

bool registry(Item& item, bool remove, bool rootOnly=false) {
    if (!remove) { Tree preflight(item,nullptr,rootOnly); return true; }
    if (!item.trusted || !item.parent || !item.parent->stable()) return false;
    auto current=item;
    Tree verify(current,nullptr);
    if (current!=item) return false;
    const std::unique_ptr<std::remove_pointer_t<HMODULE>,decltype(&FreeLibrary)> module(
        LoadLibraryExW(L"KtmW32.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32),&FreeLibrary);
    ensure(module!=nullptr);
    auto create = std::bit_cast<decltype(&CreateTransaction)>(GetProcAddress(module.get(),"CreateTransaction"));
    auto commit = std::bit_cast<decltype(&CommitTransaction)>(GetProcAddress(module.get(),"CommitTransaction"));
    auto rollback = std::bit_cast<decltype(&RollbackTransaction)>(GetProcAddress(module.get(),"RollbackTransaction"));
    ensure(create && commit && rollback);
    auto raw=create(nullptr,nullptr,0,0,0,30000,nullptr);
    ensure(raw && raw!=INVALID_HANDLE_VALUE);
    Handle transaction(raw,&CloseHandle);
    try {
        Tree operation(item,raw);
        if (commit(raw)) return true;
    } catch (...) {}
    rollback(raw);
    return false;
}
}

bool knownLocation(wstring_view requested,wstring_view actual) {
    return same(requested,actual) || verifiedLocation(requested,actual,paths());
}

std::vector<Item> remaining(const App& app,const std::vector<App>& others,std::stop_token stop,
                            const std::vector<Item>* before) {
    std::vector<Item> result;
    auto allowed=candidates(app,others,paths());
    // Do not silently discard a prior path that has become shared. Probe
    // existence only and present it as an unselectable item if still present.
    if (before) for (const auto& old : *before) {
        if (std::none_of(allowed.begin(),allowed.end(),[&](const Item& item){return item.path==old.path;})) {
            auto retained=old;
            retained.trusted=false;
            retained.entries.clear();
            retained.parent.reset();
            allowed.push_back(std::move(retained));
        }
    }
    for (auto& item : allowed) {
        if (stop.stop_requested()) break;
        try {
            if (item.registry ? registry(item,false,!before) : folder(item,false,stop,!before))
                result.push_back(std::move(item));
        } catch (const Missing&) {
            continue;
        } catch (...) {
            item.trusted=false;
            item.entries.clear();
            item.parent.reset();
            result.push_back(std::move(item));
        }
    }
    return result;
}

bool clean(const App& app,const Item& item,const std::vector<App>& others) {
    // Only the original identity can authorize a pre-reviewed path. Rebuild
    // the allowlist after the vendor exits, and again for each selection.
    for (auto exact : candidates(app,others,paths())) {
        if (!item.trusted || !exact.trusted || exact.direct!=item.direct ||
            exact.path!=item.path || exact.machine!=item.machine || exact.wow!=item.wow || exact.evidence!=item.evidence ||
            exact.registry!=item.registry) continue;
        exact.id=item.id;
        exact.stamp=item.stamp;
        exact.parent=item.parent;
        exact.entries=item.entries;
        return exact.registry ? registry(exact,true) : folder(exact,true,{});
    }
    return false;
}
}
