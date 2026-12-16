// Native port of Luobi/BcuCore.cs and UninstallService.cs. See programs.h.
#include "programs.h"
#include <objbase.h>
#include <shellapi.h>
#include <shlobj.h>
#include <wintrust.h>
#include <softpub.h>
#include <wincrypt.h>
#include <winver.h>
#pragma comment(lib,"wintrust.lib")
#pragma comment(lib,"crypt32.lib")
#pragma comment(lib,"version.lib")
#include <tlhelp32.h>
#include <algorithm>
#include <array>
#include <memory>
#include <stdexcept>
#include <unordered_map>
#include <utility>

namespace lefty::core::apps {
namespace {
using Key = std::unique_ptr<std::remove_pointer_t<HKEY>,decltype(&RegCloseKey)>;
using Handle = std::unique_ptr<void,decltype(&CloseHandle)>;
constexpr auto rights = KEY_QUERY_VALUE|KEY_ENUMERATE_SUB_KEYS|KEY_WOW64_64KEY;

struct Failure {
    DWORD code;
};
void ensure(bool condition) {
    if (!condition) throw Failure{GetLastError()};
}
void check(std::stop_token token) {
    if (token.stop_requested()) throw Failure{ERROR_CANCELLED};
}
std::uint64_t ticks(FILETIME file) {
    return (std::uint64_t(file.dwHighDateTime) << 32) | file.dwLowDateTime;
}

wstring value(HKEY key, const wchar_t* name) {
    DWORD size=0,type=0;
    auto result=RegQueryValueExW(key,name,nullptr,&type,nullptr,&size);
    if (result==ERROR_FILE_NOT_FOUND) return {};
    if (result!=ERROR_SUCCESS || size>65536) throw Failure{ERROR_INVALID_DATA};
    if (type==REG_DWORD) {
        DWORD n=0;
        size=sizeof(n);
        if (RegGetValueW(key,nullptr,name,RRF_RT_REG_DWORD,nullptr,&n,&size)!=ERROR_SUCCESS)
            throw Failure{ERROR_INVALID_DATA};
        return std::to_wstring(n);
    }
    if (type!=REG_SZ && type!=REG_EXPAND_SZ) throw Failure{ERROR_INVALID_DATA};
    DWORD bytes=0;
    if (RegGetValueW(key,nullptr,name,RRF_RT_REG_SZ,nullptr,nullptr,&bytes)!=ERROR_SUCCESS ||
        bytes>65536 || bytes%2 || !bytes) throw Failure{ERROR_INVALID_DATA};
    wstring text(bytes/sizeof(wchar_t),0);
    if (RegGetValueW(key,nullptr,name,RRF_RT_REG_SZ,nullptr,text.data(),&bytes)!=ERROR_SUCCESS ||
        !bytes || bytes%2 || text[bytes/2-1]) throw Failure{ERROR_INVALID_DATA};
    text.resize(bytes/sizeof(wchar_t)-1);
    if (text.find(L'\0')!=text.npos) throw Failure{ERROR_INVALID_DATA};
    if (auto first=text.find_first_not_of(L' ');first!=text.npos)
        return text.substr(first,text.find_last_not_of(L' ')-first+1);
    return {};
}

Key parent(bool machine,bool wow) {
    constexpr auto normal=LR"(SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall)";
    constexpr auto redirected=LR"(SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall)";
    HKEY key=nullptr;
    auto result=RegOpenKeyExW(machine ? HKEY_LOCAL_MACHINE : HKEY_CURRENT_USER,
        wow ? redirected : normal,REG_OPTION_OPEN_LINK,rights,&key);
    if (result!=ERROR_SUCCESS && result!=ERROR_FILE_NOT_FOUND) throw Failure{static_cast<DWORD>(result)};
    return Key(key,&RegCloseKey);
}

std::optional<App> read(HKEY root,bool machine,bool wow,const wstring& name) {
    if (name.empty() || name.find(L'\\')!=name.npos) throw Failure{ERROR_INVALID_NAME};
    HKEY raw=nullptr;
    auto result=RegOpenKeyExW(root,name.c_str(),REG_OPTION_OPEN_LINK,rights,&raw);
    if (result==ERROR_FILE_NOT_FOUND) return {};
    if (result!=ERROR_SUCCESS) throw Failure{static_cast<DWORD>(result)};
    const Key key(raw,&RegCloseKey);
    DWORD bytes=0;
    if (RegQueryValueExW(raw,L"SymbolicLinkValue",nullptr,nullptr,nullptr,&bytes)!=ERROR_FILE_NOT_FOUND)
        throw Failure{ERROR_INVALID_DATA};
    auto flag=[raw](const wchar_t* field) {
        auto text=value(raw,field);
        return !text.empty() && text!=L"0";
    };
    App app;
    app.machine=machine;
    app.wow=wow;
    app.key=name;
    app.name=value(raw,L"DisplayName");
    app.version=value(raw,L"DisplayVersion");
    app.publisher=value(raw,L"Publisher");
    app.location=value(raw,L"InstallLocation");
    if (app.location.size()>1 && app.location.front()==L'"' && app.location.back()==L'"')
        app.location=app.location.substr(1,app.location.size()-2);
    while (app.location.size()>3 && app.location.back()==L'\\') app.location.pop_back();
    app.command=value(raw,L"UninstallString");
    app.windowsInstaller=flag(L"WindowsInstaller");
    if (app.windowsInstaller && app.command.empty() && name.size()==38) app.command=L"msiexec.exe /X"+name;
    app.protectedEntry=flag(L"SystemComponent") || flag(L"NoRemove") ||
        update(name,app.name,value(raw,L"ParentKeyName"),value(raw,L"ReleaseType")) ||
        update({},value(raw,L""),{},{});
    return app;
}

std::optional<App> current(const App& app) {
    auto root=parent(app.machine,app.wow);
    if (!root) throw Failure{ERROR_FILE_NOT_FOUND};
    return read(root.get(),app.machine,app.wow,app.key);
}

std::vector<App> inventory(bool strict,std::stop_token stop) {
    std::vector<App> result;
    for (auto machine : {false,true}) for (auto wow : {false,true}) {
        Key root(nullptr,&RegCloseKey);
        try {root=parent(machine,wow);}
        catch (...) {if (strict) throw;continue;}
        if (!root) continue;
        for (DWORD i=0;;++i) {
            check(stop);
            wchar_t name[256]{};
            DWORD capacity=256;
            const auto status=RegEnumKeyExW(root.get(),i,name,&capacity,nullptr,nullptr,nullptr,nullptr);
            if (status==ERROR_NO_MORE_ITEMS) break;
            if (status!=ERROR_SUCCESS) {
                if (strict) throw Failure{static_cast<DWORD>(status)};
                break;
            }
            try {
                auto item=read(root.get(),machine,wow,wstring(name,capacity));
                if (item) result.push_back(std::move(*item));
                else if (strict) throw Failure{ERROR_FILE_NOT_FOUND};
            } catch (const Failure&) { if (strict) throw; }
        }
    }
    return result;
}

System systemPaths() {
    wchar_t windows[MAX_PATH]{},system[MAX_PATH]{};
    const auto winLength = GetWindowsDirectoryW(windows,MAX_PATH);
    const auto systemLength = GetSystemDirectoryW(system,MAX_PATH);
    wstring self(32768,0);
    auto length=GetModuleFileNameW(nullptr,self.data(),32768);
    ensure(winLength && winLength<MAX_PATH && systemLength && systemLength<MAX_PATH && length && length<32768);
    self.resize(length);
    return {windows,system,std::move(self)};
}

bool exists(const wstring& file) {
    if (file.empty() || !localPath(file) || GetDriveTypeW(file.substr(0,3).c_str())!=DRIVE_FIXED)
        return false;
    const auto attributes=GetFileAttributesW(file.c_str());
    return attributes!=INVALID_FILE_ATTRIBUTES &&
        !(attributes & (FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_OFFLINE));
}

// Voidtools documents a non-wizard removal interface in the signed product.
// Do not add generic silent switches to arbitrary registry commands.
bool signedProduct(HANDLE file,const wstring& path,const wstring& version) {
    WINTRUST_FILE_INFO source{};
    source.cbStruct=sizeof(source);source.pcwszFilePath=path.c_str();source.hFile=file;
    WINTRUST_DATA trust{};
    trust.cbStruct=sizeof(trust);
    trust.dwUIChoice=WTD_UI_NONE;
    trust.dwUnionChoice=WTD_CHOICE_FILE;trust.pFile=&source;
    trust.dwProvFlags=WTD_CACHE_ONLY_URL_RETRIEVAL;
    trust.dwStateAction=WTD_STATEACTION_VERIFY;
    GUID action=WINTRUST_ACTION_GENERIC_VERIFY_V2;
    bool approved=false;
    if (WinVerifyTrust(nullptr,&action,&trust)==ERROR_SUCCESS) {
        auto data=WTHelperProvDataFromStateData(trust.hWVTStateData);
        auto signer=data?WTHelperGetProvSignerFromChain(data,0,FALSE,0):nullptr;
        auto cert=signer?WTHelperGetProvCertFromChain(signer,0):nullptr;
        wchar_t name[128]{};
        if (cert && cert->pCert && CertGetNameStringW(cert->pCert,CERT_NAME_SIMPLE_DISPLAY_TYPE,0,nullptr,name,128)>1)
            approved=same(name,L"voidtools PTY LTD");
    }
    trust.dwStateAction=WTD_STATEACTION_CLOSE;
    WinVerifyTrust(nullptr,&action,&trust);
    if (!approved) return false;
    const auto length=GetFileVersionInfoSizeW(path.c_str(),nullptr);
    if (!length || length>1024*1024) return false;
    std::vector<unsigned char> bytes(length);
    if (!GetFileVersionInfoW(path.c_str(),0,length,bytes.data())) return false;
    void* value=nullptr;UINT n{};
    if (!VerQueryValueW(bytes.data(),L"\\",&value,&n) || n<sizeof(VS_FIXEDFILEINFO)) return false;
    auto meta=static_cast<const VS_FIXEDFILEINFO*>(value);
    if (meta->dwSignature!=VS_FFI_SIGNATURE ||
        (meta->dwFileType!=VFT_APP && meta->dwFileType!=VFT_UNKNOWN)) return false;
    // Everything 1.4.1.1032 reports VFT_UNKNOWN in its version resource.
    // The signed PE header must identify an executable image, not a DLL.
    IMAGE_DOS_HEADER dos{};
    LARGE_INTEGER pos{};
    DWORD read{};
    if (!SetFilePointerEx(file,pos,nullptr,FILE_BEGIN) ||
        !ReadFile(file,&dos,sizeof(dos),&read,nullptr) || read!=sizeof(dos) ||
        dos.e_magic!=IMAGE_DOS_SIGNATURE || dos.e_lfanew<64 || dos.e_lfanew>0x100000) return false;
    pos.QuadPart=dos.e_lfanew;
    DWORD signature{};
    IMAGE_FILE_HEADER header{};
    if (!SetFilePointerEx(file,pos,nullptr,FILE_BEGIN) ||
        !ReadFile(file,&signature,sizeof(signature),&read,nullptr) || read!=sizeof(signature) || signature!=IMAGE_NT_SIGNATURE ||
        !ReadFile(file,&header,sizeof(header),&read,nullptr) || read!=sizeof(header) ||
        !(header.Characteristics&IMAGE_FILE_EXECUTABLE_IMAGE) || (header.Characteristics&IMAGE_FILE_DLL)) return false;
    auto ver=std::to_wstring(HIWORD(meta->dwFileVersionMS))+L"."+std::to_wstring(LOWORD(meta->dwFileVersionMS))+
        L"."+std::to_wstring(HIWORD(meta->dwFileVersionLS))+L"."+std::to_wstring(LOWORD(meta->dwFileVersionLS));
    if (ver!=version || !VerQueryValueW(bytes.data(),LR"(\VarFileInfo\Translation)",&value,&n) || n<4) return false;
    auto language=static_cast<const WORD*>(value);
    wchar_t key[80]{};
    swprintf_s(key,LR"(\StringFileInfo\%04x%04x\ProductName)",unsigned(language[0]),unsigned(language[1]));
    return VerQueryValueW(bytes.data(),key,&value,&n) && n && same(static_cast<wchar_t*>(value),L"Everything");
}
Handle verifiedImage(const wstring& filename,const App& app,Plan* initial=nullptr) {
    Handle file(CreateFileW(filename.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT,nullptr),&CloseHandle);
    if (file.get()==INVALID_HANDLE_VALUE) throw Failure{ERROR_FILE_NOT_FOUND};
    BY_HANDLE_FILE_INFORMATION meta{};
    ensure(GetFileInformationByHandle(file.get(),&meta)!=0);
    wchar_t actual[32768]{};
    auto len=GetFinalPathNameByHandleW(file.get(),actual,32768,FILE_NAME_NORMALIZED);
    if (!len || len>=32768 || !same(actual,L"\\\\?\\"+filename) || meta.nNumberOfLinks!=1 ||
        meta.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY) ||
        !signedProduct(file.get(),filename,app.version)) throw Failure{ERROR_INVALID_DATA};
    if (initial) {
        initial->provider={meta.dwVolumeSerialNumber,meta.nFileIndexHigh,meta.nFileIndexLow};
        initial->providerModified=ticks(meta.ftLastWriteTime);
        initial->providerSize=(std::uint64_t(meta.nFileSizeHigh)<<32)|meta.nFileSizeLow;
    }
    return file;
}
void chooseProvider(const App& app,Plan& plan) {
    if (!same(app.key,L"Everything") || !same(app.publisher,L"voidtools")) return;
    PWSTR dir=nullptr;
    if (FAILED(SHGetKnownFolderPath(app.wow?FOLDERID_ProgramFilesX86:FOLDERID_ProgramFiles,0,nullptr,&dir))) {
        plan.route=Route::Blocked;return;
    }
    const std::unique_ptr<wchar_t,decltype(&CoTaskMemFree)> cleanup(dir,&CoTaskMemFree);
    if (!directCandidate(app,plan,dir)) {plan.route=Route::Blocked;return;}
    auto file=app.location+L"\\Everything.exe";
    auto image=verifiedImage(file,app,&plan);
    plan.file=file;
    plan.args=L"-uninstall \""+app.location+L"\"";
    plan.route=Route::Direct;
}
Plan inspectFile(const App& app, Handle& file) {
    const auto system=systemPaths();
    auto plan=parse(app,system);
    if (!plan.allowed() || !exists(plan.file)) {
        if (plan.allowed()) plan.route=Route::Blocked;
        return plan;
    }
    const auto raw=CreateFileW(plan.file.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,
        OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT|FILE_FLAG_SEQUENTIAL_SCAN,nullptr);
    ensure(raw!=INVALID_HANDLE_VALUE);
    file.reset(raw);
    BY_HANDLE_FILE_INFORMATION info{};
    ensure(GetFileType(raw)==FILE_TYPE_DISK && GetFileInformationByHandle(raw,&info));
    if ((info.dwFileAttributes & (FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT)) ||
        !info.dwVolumeSerialNumber || (!info.nFileIndexHigh && !info.nFileIndexLow)) return {};
    wstring real(32768,0);
    const auto length=GetFinalPathNameByHandleW(raw,real.data(),32768,FILE_NAME_NORMALIZED);
    if (!length || length>=32768) return {};
    real.resize(length);
    // A whole known profile root can have moved intact to another fixed
    // drive. A product-level junction or unrelated drive is not an alias.
    if (!real.starts_with(L"\\\\?\\") || !knownLocation(plan.file,wstring_view(real).substr(4))) return {};
    if (plan.route!=Route::Msi) {
        if (info.nNumberOfLinks!=1) return {};
        const auto own=CreateFileW(system.self.c_str(),FILE_READ_ATTRIBUTES,
            FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,nullptr,OPEN_EXISTING,0,nullptr);
        if (own==INVALID_HANDLE_VALUE) return {};
        const Handle host(own,&CloseHandle);
        BY_HANDLE_FILE_INFORMATION identity{};
        if (!GetFileInformationByHandle(own,&identity) ||
            (identity.dwVolumeSerialNumber==info.dwVolumeSerialNumber &&
             identity.nFileIndexHigh==info.nFileIndexHigh && identity.nFileIndexLow==info.nFileIndexLow)) return {};
    }
    const auto size=(std::uint64_t(info.nFileSizeHigh)<<32)|info.nFileSizeLow;
    const auto count=static_cast<DWORD>(std::min<std::uint64_t>(size,1024*1024));
    std::vector<unsigned char> bytes(count);
    DWORD readBytes=0;
    ensure(ReadFile(raw,bytes.data(),count,&readBytes,nullptr) && readBytes==count);
    if (count<64 || bytes[0]!='M' || bytes[1]!='Z') return {};
    plan=parse(app,system,nsis(bytes,size));
    if (plan.route==Route::Msi) {
        if (!msiProduct(app,false)) return {};
        plan.locationConfirmed=msiLocation(app);
    }
    plan.id={info.dwVolumeSerialNumber,info.nFileIndexHigh,info.nFileIndexLow};
    plan.modified=ticks(info.ftLastWriteTime);
    plan.size=size;
    chooseProvider(app,plan);
    return plan;
}

struct Process {
    DWORD pid;
    Handle handle;
    std::uint64_t created;
};
Process process(Handle handle) {
    FILETIME created{},exited{},kernel{},user{};
    ensure(handle && GetProcessTimes(handle.get(),&created,&exited,&kernel,&user));
    auto pid=GetProcessId(handle.get());
    ensure(pid!=0);
    return {pid,std::move(handle),ticks(created)};
}

Exit wait(Handle root, std::stop_token stop) {
    std::vector<Process> family;
    family.push_back(process(std::move(root)));
    bool quiet=false;
    for (;;) {
        check(stop);
        auto raw=CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0);
        ensure(raw!=INVALID_HANDLE_VALUE);
        Handle snapshot(raw,&CloseHandle);
        PROCESSENTRY32W entry{};
        entry.dwSize=sizeof(entry);
        ensure(Process32FirstW(raw,&entry)!=FALSE);
        // Never store names of unrelated processes. PID and parent only.
        std::unordered_multimap<DWORD,DWORD> children;
        do {children.emplace(entry.th32ParentProcessID,entry.th32ProcessID);}
        while (Process32NextW(raw,&entry));
        ensure(GetLastError()==ERROR_NO_MORE_FILES);
        Exit code;
        bool done=true;
        for (std::size_t i=0;i<family.size();++i) {
            const auto range=children.equal_range(family[i].pid);
            for (auto it=range.first;it!=range.second;++it) {
                const auto child=it->second;
                if (std::any_of(family.begin(),family.end(),[child](const Process& p){return p.pid==child;}))
                    continue;
                ensure(family.size()<512);
                auto worker=process(Handle(OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,
                    FALSE,child),&CloseHandle));
                ensure(worker.created>=family[i].created);
                family.push_back(std::move(worker));
                quiet=false;
            }
            auto handle=family[i].handle.get();
            const auto status=WaitForSingleObject(handle,0);
            if (status==WAIT_TIMEOUT) {done=false;continue;}
            DWORD value=0;
            ensure(status==WAIT_OBJECT_0 && GetExitCodeProcess(handle,&value));
            if (!code.code && value) code={value,i!=0};
        }
        if (quiet && done) return code;
        quiet=done;
        Sleep(250);
    }
}

Exit runDirect(const Review& review,Progress& progress,std::stop_token stop) {
    const auto& plan=review.plan;
    const auto& app=review.app;
    if (plan.route!=Route::Direct || plan.file!=app.location+L"\\Everything.exe" ||
        plan.args!=L"-uninstall \""+app.location+L"\"") throw Failure{ERROR_INVALID_DATA};
    Plan identity;
    auto original=verifiedImage(plan.file,app,&identity);
    if (identity.provider!=plan.provider || identity.providerModified!=plan.providerModified ||
        identity.providerSize!=plan.providerSize) throw Failure{ERROR_REVISION_MISMATCH};
    wchar_t root[32768]{},resolved[32768]{},guid[40]{};
    auto n=GetTempPathW(32768,root);
    if (!n || n>=32768) throw Failure{ERROR_INVALID_NAME};
    Handle directory(CreateFileW(root,FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
        nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS,nullptr),&CloseHandle);
    if (directory.get()==INVALID_HANDLE_VALUE) throw Failure{ERROR_ACCESS_DENIED};
    auto length=GetFinalPathNameByHandleW(directory.get(),resolved,32768,FILE_NAME_NORMALIZED);
    if (!length || length>=32768 || !wstring_view(resolved).starts_with(L"\\\\?\\")) throw Failure{ERROR_INVALID_NAME};
    wstring base(resolved+4);
    GUID id{};
    if (!localPath(base) || GetDriveTypeW(base.substr(0,3).c_str())!=DRIVE_FIXED ||
        FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id,guid,40)) throw Failure{ERROR_INVALID_DATA};
    const auto dir=base+L"\\Lefty-remove-"+guid;
    const auto program=dir+L"\\Everything.exe";
    ensure(CreateDirectoryW(dir.c_str(),nullptr)!=0);
    struct Stage {
        const wstring& dir;
        const wstring& file;
        bool copied{};
        ~Stage() { if (copied) DeleteFileW(file.c_str());RemoveDirectoryW(dir.c_str()); }
    } stage{dir,program};
    ensure(CopyFileW(plan.file.c_str(),program.c_str(),TRUE)!=0);
    stage.copied=true;
    auto locked=verifiedImage(program,app);
    if (current(app)!=app) throw Failure{ERROR_REVISION_MISMATCH};
    check(stop);
    original.reset();
    SHELLEXECUTEINFOW request{};
    request.cbSize=sizeof(request);
    request.fMask=SEE_MASK_NOCLOSEPROCESS|SEE_MASK_NOASYNC;
    request.hwnd=progress.owner;
    request.lpVerb=L"runas";
    request.lpFile=program.c_str();
    request.lpParameters=plan.args.c_str();
    request.lpDirectory=dir.c_str();
    request.nShow=SW_SHOWNORMAL;
    ensure(ShellExecuteExW(&request)!=FALSE);
    Handle processHandle(request.hProcess,&CloseHandle);
    ensure(processHandle!=nullptr);
    DWORD result{};
    while (WaitForSingleObject(processHandle.get(),120)==WAIT_TIMEOUT) check(stop);
    ensure(GetExitCodeProcess(processHandle.get(),&result)!=0 && result!=STILL_ACTIVE);
    return {result};
}
Handle launch(const Plan& plan) {
    // Use an explicit executable and the already reviewed arguments. Never
    // run a shell command, guess extra switches, or request elevation.
    const auto folder=plan.file.substr(0,plan.file.rfind(L'\\'));
    auto command=L"\""+plan.file+L"\" "+plan.args;
    STARTUPINFOW startup{};
    startup.cb=sizeof(startup);
    PROCESS_INFORMATION processInfo{};
    if (CreateProcessW(plan.file.c_str(),command.data(),nullptr,nullptr,FALSE,0,nullptr,
        folder.c_str(),&startup,&processInfo)) {
        CloseHandle(processInfo.hThread);
        return Handle(processInfo.hProcess,&CloseHandle);
    }
    auto error=GetLastError();
    if (error!=ERROR_ELEVATION_REQUIRED) throw Failure{error};
    // A vendor executable with a requireAdministrator manifest must go
    // through Windows' own consent UI. No custom helper or silent verb.
    SHELLEXECUTEINFOW request{};
    request.cbSize=sizeof(request);
    request.fMask=SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC;
    request.lpVerb=L"open";
    request.lpFile=plan.file.c_str();
    request.lpParameters=plan.args.c_str();
    request.lpDirectory=folder.c_str();
    request.nShow=SW_SHOWNORMAL;
    ensure(ShellExecuteExW(&request)!=FALSE);
    ensure(request.hProcess!=nullptr);
    return Handle(request.hProcess,&CloseHandle);
}
}

std::vector<App> installed(std::stop_token stop) {
    const auto system=systemPaths();
    auto items=inventory(false,stop);
    std::erase_if(items,[&](const App& app) {
        check(stop);
        const auto plan=parse(app,system);
        return plan.file.empty() || !exists(plan.file);
    });
    std::sort(items.begin(),items.end(),[](const App& a,const App& b) {
        const int order=CompareStringOrdinal(a.name.c_str(),-1,b.name.c_str(),-1,TRUE);
        if (order!=CSTR_EQUAL) return order==CSTR_LESS_THAN;
        return a.publisher==b.publisher ? a.version<b.version : a.publisher<b.publisher;
    });
    return items;
}

Review inspect(const App& app,std::stop_token stop) {
    Review result;
    result.app=app;
    check(stop);
    if (current(app)!=app) return result;
    Handle file(nullptr,&CloseHandle);
    result.plan=inspectFile(app,file);
    if (!result.plan.allowed()) return result;
    try {
        auto others=inventory(true,stop);
        if (std::erase(others,app)!=1) throw Failure{ERROR_NOT_FOUND};
        result.items=remaining(app,others,stop,nullptr);
        if (!result.plan.locationConfirmed)
            for (auto& item : result.items) item.trusted=false;
    } catch (...) {result.incomplete=true;}
    return result;
}

Report run(const Review& review,Progress& progress,std::stop_token stop) {
    Handle file(nullptr,&CloseHandle);
    bool started=false;
    const auto& app=review.app;
    Operations ops{
        [&] { return current(app); },
        [&] { return inspectFile(app,file); },
        [&] {
            check(stop);
            if (!file || current(app)!=app) throw Failure{ERROR_REVISION_MISMATCH};
            if (review.plan.route==Route::Direct) {
                file.reset();
                auto result=runDirect(review,progress,stop);
                started=true;
                return result;
            }
            if (review.plan.route==Route::Msi) {
                started=true;
                const auto result=removeMsi(app,progress,stop);
                file.reset();
                return result;
            }
            auto vendor=launch(review.plan);
            started=true;
            file.reset();
            return wait(std::move(vendor),stop);
        },
        [] { Sleep(250); },
        [&] {
            progress.scanning=true;
            auto others=inventory(true,stop);
            if (current(app) || stop.stop_requested() ||
                (review.plan.route==Route::Msi && !msiProduct(app,true)))
                throw Failure{ERROR_REVISION_MISMATCH};
            return remaining(app,others,stop,&review.items);
        }
    };
    try {
        auto result=execute(review,ops,stop);
        if (result.msi && !msiProduct(app,true)) {
            result.status=Status::Unknown;
            result.verified.reset();
            result.offered.clear();
        }
        return result;
    }
    catch (const Failure& error) {
        Report report;
        if (stop.stop_requested()) report.status=Status::Stopped;
        else if (started) report.status=Status::Unknown;
        else if (error.code==ERROR_CANCELLED) report.status=Status::Cancelled;
        else report.status=Status::Blocked;
        return report;
    }
}

bool cleanupSelected(Report& report,const std::vector<Item>& selected,std::stop_token stop) {
    if (!report.verified) return false;
    const auto& app=*report.verified;
    auto absent=[&] {return !current(app) && (!report.msi || msiProduct(app,true));};
    Cleanup ops{absent,[&](const Item& item) {
        auto others=inventory(true,stop);
        if (!absent() || stop.stop_requested()) return false;
        return clean(app,item,others);
    }};
    return cleanSelected(report,selected,ops,stop);
}
}
