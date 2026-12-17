#include "services.h"
#include "../media/media.h"
#include <shlobj.h>
#include <roapi.h>
#include <winhttp.h>
#include <bcrypt.h>
#include <intrin.h>
#include <winrt/Windows.Data.Json.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <array>
#include <algorithm>
#include <thread>
#include <stdexcept>
#include <memory>
#include <vector>
#include <span>
#include <string_view>
#include <mmreg.h>
#include <sapi.h>
#include <wrl/client.h>
#pragma comment(lib,"sapi.lib")
#include "../media/paths.h"
#include "../ui/looks.h"
#if __has_include("../core/translation/bridge.h")
#include "../core/translation/bridge.h"
#define LEFTY_TRANSLATION
#endif
#pragma comment(lib,"winhttp.lib")
#pragma comment(lib,"bcrypt.lib")

namespace lefty::services {
namespace {
using Bytes=std::vector<BYTE>;
struct File { const wchar_t* name; const wchar_t* url; DWORD size; const wchar_t* sha; };
// Pinned to the same release and model revisions as assets/voice.json.
constexpr File catalog[]{
    {L"qwen3-asr-0.6b-q4_k.gguf",
     L"https://huggingface.co/cstr/qwen3-asr-0.6b-GGUF/resolve/9583ae4cc0f74c1d1fa0e82f85657dbf876deb30/qwen3-asr-0.6b-q4_k.gguf",
     669367968,L"968e5695eaa8a6cafa2da1e080869072fdba8f3509c4b8dc1f489d519629bc91"},
    {L"cohere-transcribe-2-nano-q8_0.gguf",
     L"https://huggingface.co/cstr/cohere-transcribe-2.0-nano-GGUF/resolve/e6ea048e799a67d0d41085ccb48d72f34a6aaecb/cohere-transcribe-2-nano-q8_0.gguf",
     504498240,L"190d17c4cc5eb57cea55d4b8dae41ec1c033c6f7e8a7bd1efcd526d0cc4e9037"},
    {L"crispasr-windows-x86_64-cpu.zip",
     L"https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.60/crispasr-windows-x86_64-cpu.zip",
     10014052,L"fb8627056e18729c10128e542eb64792ccf77083c2a4f66a14999b37f1d19cbb"},
    {L"crispasr-windows-x86_64-cpu-legacy.zip",
     L"https://github.com/CrispStrobe/CrispASR/releases/download/v0.8.60/crispasr-windows-x86_64-cpu-legacy.zip",
     9424919,L"4b07de82322b5ab40d73e5376a59217867658bab17e11fe5c0eda07d5ca28f34"},
};
void check(bool ok) { if (!ok) throw std::runtime_error("Component unavailable"); }
struct Close { void operator()(HANDLE h) const { if (h!=INVALID_HANDLE_VALUE) CloseHandle(h); } };
using Handle=std::unique_ptr<void,Close>;
using Internet=std::unique_ptr<void,decltype(&WinHttpCloseHandle)>;
const File& engine() {
    int cpu[4]{};
    __cpuid(cpu,1);
    if ((cpu[2]&0x18001000)!=0x18001000 || (_xgetbv(0)&6)!=6) return catalog[3];
    __cpuidex(cpu,7,0);
    return catalog[(cpu[1]&32)?2:3];
}
std::wstring foldersRoot() {
    PWSTR path=nullptr;
    check(SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData,0,nullptr,&path)));
    std::wstring dir(path);
    CoTaskMemFree(path);
    return dir+L"\\Luobi";
}
std::wstring folder(){return foldersRoot()+L"\\LeftyNativePreview\\Voice";}
std::wstring unique() {
    GUID id{};
    wchar_t buf[40]{};
    check(SUCCEEDED(CoCreateGuid(&id)) && StringFromGUID2(id,buf,40)>0);
    return buf;
}
bool installed(const std::wstring& path,const File& item) {
    WIN32_FILE_ATTRIBUTE_DATA a{};
    return GetFileAttributesExW(path.c_str(),GetFileExInfoStandard,&a) &&
        !(a.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY)) &&
        !a.nFileSizeHigh && a.nFileSizeLow==item.size;
}
struct Digest {
    BCRYPT_ALG_HANDLE provider{};
    BCRYPT_HASH_HANDLE hash{};
    ~Digest() {
        if (hash) BCryptDestroyHash(hash);
        if (provider) BCryptCloseAlgorithmProvider(provider,0);
    }
    void add(BYTE* bytes,DWORD length) {
        if (!hash) {
            check(BCryptOpenAlgorithmProvider(&provider,BCRYPT_SHA256_ALGORITHM,nullptr,0)==0);
            check(BCryptCreateHash(provider,&hash,nullptr,0,nullptr,0,0)==0);
        }
        check(BCryptHashData(hash,bytes,length,0)==0);
    }
    std::wstring result() {
        BYTE digest[32]{};
        check(BCryptFinishHash(hash,digest,sizeof(digest),0)==0);
        std::wstring text;
        for (auto b:digest) {
            constexpr auto hex=L"0123456789abcdef";
            text+=hex[b>>4];text+=hex[b&15];
        }
        return text;
    }
};
Handle verify(const std::wstring& path,const File& item,std::stop_token token) {
    check(installed(path,item));
    Handle file(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,
        FILE_FLAG_SEQUENTIAL_SCAN|FILE_FLAG_OPEN_REPARSE_POINT,nullptr));
    check(file.get()!=INVALID_HANDLE_VALUE);
    Digest hash;
    Bytes buffer(256*1024);
    DWORD n{};
    for (;;) {
        check(!token.stop_requested() && ReadFile(file.get(),buffer.data(),static_cast<DWORD>(buffer.size()),&n,nullptr));
        if (!n) break;
        hash.add(buffer.data(),n);
    }
    check(hash.result()==item.sha);
    return file;
}
template<class Sink>
void receive(std::wstring url,DWORD limit,std::stop_token token,Sink write,bool binary=false) {
    URL_COMPONENTS parts{};
    parts.dwStructSize=sizeof(parts);
    parts.dwHostNameLength=parts.dwUrlPathLength=DWORD(-1);
    check(WinHttpCrackUrl(url.c_str(),0,0,&parts) && parts.nScheme==INTERNET_SCHEME_HTTPS);
    std::wstring host(parts.lpszHostName,parts.dwHostNameLength);
    std::wstring uri(parts.lpszUrlPath,parts.dwUrlPathLength);
    Internet session(WinHttpOpen(L"LeftyNativePreview/0.3",WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY,nullptr,nullptr,0),WinHttpCloseHandle);
    check(session && WinHttpSetTimeouts(session.get(),6000,6000,10000,12000));
    Internet connection(WinHttpConnect(session.get(),host.c_str(),parts.nPort,0),WinHttpCloseHandle);
    check(connection!=nullptr);
    Internet request(WinHttpOpenRequest(connection.get(),L"GET",uri.c_str(),nullptr,nullptr,nullptr,WINHTTP_FLAG_SECURE),WinHttpCloseHandle);
    DWORD flags=WINHTTP_DISABLE_COOKIES|WINHTTP_DISABLE_AUTHENTICATION;
    check(request && WinHttpSetOption(request.get(),WINHTTP_OPTION_DISABLE_FEATURE,&flags,sizeof(flags)));
    DWORD redirects=WINHTTP_OPTION_REDIRECT_POLICY_DISALLOW_HTTPS_TO_HTTP;
    check(WinHttpSetOption(request.get(),WINHTTP_OPTION_REDIRECT_POLICY,&redirects,sizeof(redirects))!=0);
    if (binary) check(WinHttpAddRequestHeaders(request.get(),L"Accept: application/octet-stream",DWORD(-1),WINHTTP_ADDREQ_FLAG_ADD)!=0);
    check(!token.stop_requested() && WinHttpSendRequest(request.get(),nullptr,0,nullptr,0,0,0) &&
        WinHttpReceiveResponse(request.get(),nullptr));
    DWORD status{},size=sizeof(status);
    check(WinHttpQueryHeaders(request.get(),WINHTTP_QUERY_STATUS_CODE|WINHTTP_QUERY_FLAG_NUMBER,
        nullptr,&status,&size,nullptr) && status==200);
    Bytes bytes(128*1024);
    DWORD received=0,n{};
    for (;;) {
        check(!token.stop_requested() && WinHttpReadData(request.get(),bytes.data(),static_cast<DWORD>(bytes.size()),&n));
        if (!n) break;
        check(n<=limit-received);
        received+=n;
        write(bytes.data(),n,received);
    }
}
// Only the two pinned GGUF files have a mirror. The engine always comes
// from its release URL. A source succeeds only after size and SHA-256 checks.
template<class Attempt>
bool voiceDownload(const File& item,std::stop_token token,Attempt attempt) {
    if (token.stop_requested()) return false;
    constexpr std::wstring_view origin=L"https://huggingface.co/";
    if ((&item==&catalog[0] || &item==&catalog[1]) && std::wstring_view(item.url).starts_with(origin)) {
        auto mirror=std::wstring(L"https://hf-mirror.com/")+(item.url+origin.size());
        if (attempt(mirror)) return true;
    }
    return !token.stop_requested() && attempt(std::wstring(item.url));
}
void install(const std::wstring& dir,const File& item,Task& task,std::stop_token token) {
    auto path=dir+L"\\"+item.name;
    if (installed(path,item)) {
        try { verify(path,item,token); return; } catch (...) { check(!token.stop_requested()); }
    }
    auto wait=[&] {
        while (task.paused.load() && !token.stop_requested()) Sleep(50);
        check(!token.stop_requested());
    };
    check(voiceDownload(item,token,[&](const std::wstring& url) {
        wait();
        task.progress=0;
        auto tmp=dir+L"\\"+unique()+L".part";
        Handle file(CreateFileW(tmp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));
        check(file.get()!=INVALID_HANDLE_VALUE);
        bool retryable=true;
        try {
            receive(url,item.size,token,[&](BYTE* p,DWORD n,DWORD total) {
                wait();
                DWORD sent{};
                retryable=WriteFile(file.get(),p,n,&sent,nullptr) && sent==n;
                check(retryable);
                task.progress=static_cast<int>(100ull*total/item.size);
            });
            file.reset();
            verify(tmp,item,token);
            retryable=false;
            wait();
            check(MoveFileExW(tmp.c_str(),path.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)!=0);
            return true;
        } catch (...) {
            file.reset();
            DeleteFileW(tmp.c_str());
            if (!retryable || token.stop_requested()) throw;
            return false;
        }
    }));
}
Bytes wav(std::span<const short> pcm) {
    DWORD n=static_cast<DWORD>(pcm.size_bytes());
    Bytes bytes(44+size_t(n));
    const DWORD header[]{0x46464952,36+n,0x45564157,0x20746d66,16,0x00010001,16000,32000,0x00100002,0x61746164,n};
    memcpy(bytes.data(),header,44);
    if (n) memcpy(bytes.data()+44,pcm.data(),n);
    return bytes;
}
struct Stage {
    std::wstring dir;
    ~Stage() {
        if (dir.empty()) return;
        DeleteFileW((dir+L"\\openblas.dll").c_str());
        DeleteFileW((dir+L"\\crispasr.exe").c_str());
        RemoveDirectoryW(dir.c_str());
    }
};
std::string child(const std::wstring& app,const std::wstring& args,const std::wstring& dir,
                  const Bytes& input,std::stop_token token) {
    SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};
    HANDLE a{},b{};
    check(CreatePipe(&a,&b,&sa,0)!=0);
    Handle childIn(a),writer(b);
    check(CreatePipe(&a,&b,&sa,0)!=0);
    Handle reader(a),childOut(b);
    Handle null(CreateFileW(L"NUL",GENERIC_WRITE,FILE_SHARE_READ|FILE_SHARE_WRITE,&sa,OPEN_EXISTING,0,nullptr));
    check(null.get()!=INVALID_HANDLE_VALUE && SetHandleInformation(writer.get(),HANDLE_FLAG_INHERIT,0) &&
        SetHandleInformation(reader.get(),HANDLE_FLAG_INHERIT,0));
    STARTUPINFOEXW si{};
    si.StartupInfo.cb=sizeof(si);
    si.StartupInfo.dwFlags=STARTF_USESTDHANDLES;
    si.StartupInfo.hStdInput=childIn.get();
    si.StartupInfo.hStdOutput=childOut.get();
    si.StartupInfo.hStdError=null.get();
    HANDLE allowed[]{childIn.get(),childOut.get(),null.get()};
    SIZE_T size{};
    InitializeProcThreadAttributeList(nullptr,1,0,&size);
    Bytes storage(size);
    si.lpAttributeList=reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
    check(InitializeProcThreadAttributeList(si.lpAttributeList,1,0,&size)!=0);
    std::unique_ptr<_PROC_THREAD_ATTRIBUTE_LIST,decltype(&DeleteProcThreadAttributeList)> cleanup(si.lpAttributeList,DeleteProcThreadAttributeList);
    check(UpdateProcThreadAttribute(si.lpAttributeList,0,PROC_THREAD_ATTRIBUTE_HANDLE_LIST,allowed,sizeof(allowed),nullptr,nullptr)!=0);
    PROCESS_INFORMATION pi{};
    auto cmd=L"\""+app+L"\" "+args;
    check(!token.stop_requested() && CreateProcessW(app.c_str(),cmd.data(),nullptr,nullptr,TRUE,
        CREATE_NO_WINDOW|EXTENDED_STARTUPINFO_PRESENT,nullptr,dir.c_str(),&si.StartupInfo,&pi));
    Handle process(pi.hProcess),thread(pi.hThread);
    childIn.reset();childOut.reset();
    struct Reaper {
        HANDLE h;
        ~Reaper(){ if (WaitForSingleObject(h,0)!=WAIT_OBJECT_0) { TerminateProcess(h,1); WaitForSingleObject(h,3000); } }
    };
    bool complete=input.empty();
    std::jthread feed;
    Reaper reaper{process.get()};
    if (!complete) feed=std::jthread([&,pipe=std::move(writer)]() mutable {
        DWORD written{};
        complete=WriteFile(pipe.get(),input.data(),static_cast<DWORD>(input.size()),&written,nullptr) && written==input.size();
        pipe.reset();
    });
    writer.reset();
    auto deadline=GetTickCount64()+180000;
    std::string text;
    for (;;) {
        check(!token.stop_requested() && GetTickCount64()<deadline);
        DWORD n{};
        if (PeekNamedPipe(reader.get(),nullptr,0,nullptr,&n,nullptr) && n) {
            check(n<=1024*1024-text.size());
            size_t start=text.size();
            text.resize(start+n);
            DWORD read{};
            check(ReadFile(reader.get(),text.data()+start,n,&read,nullptr) && read==n);
        } else if (WaitForSingleObject(process.get(),0)==WAIT_OBJECT_0) {
            if (!PeekNamedPipe(reader.get(),nullptr,0,nullptr,&n,nullptr) || !n) break;
        } else Sleep(10);
    }
    if (feed.joinable()) feed.join();
    DWORD code{};
    check(complete && GetExitCodeProcess(process.get(),&code) && !code);
    return text;
}
std::wstring available(const File& item) {
    const auto root=foldersRoot();
    for (const auto* sub:{L"\\LeftyNativePreview\\Voice\\",L"\\Lefty Voice\\",L"\\Zephyr Voice\\"}) {
        auto path=root+sub+item.name;
        if (installed(path,item)) return path;
    }
    return {};
}
std::wstring dictate(Task& task,std::stop_token token,std::span<const short> fixture={}) {
    auto dir=fixture.empty()?folder():L"artifacts\\native";
    if (fixture.empty()) {
        int rc=SHCreateDirectoryExW(nullptr,dir.c_str(),nullptr);
        check(rc==ERROR_SUCCESS || rc==ERROR_ALREADY_EXISTS);
    } else {
        wchar_t resolved[32768]{};
        DWORD n=GetFullPathNameW(dir.c_str(),32768,resolved,nullptr);
        check(n && n<32768);
        dir=resolved;
    }
    check(!(GetFileAttributesW(dir.c_str())&FILE_ATTRIBUTE_REPARSE_POINT));
    const File& model=catalog[task.nano?1:0];
    const auto& binary=engine();
    auto archive=available(binary),weights=available(model);
    std::vector<short> pcm;
    if (fixture.empty()) check(media::microphone(pcm,task.finish,token,task.seconds,task.mic)==S_OK && pcm.size()>=1600);
    else pcm.assign(fixture.begin(),fixture.end());
    task.progress=1;
    auto zip=verify(archive,binary,token),gguf=verify(weights,model,token);
    Stage stage;
    auto temp=dir+L"\\"+unique();
    check(CreateDirectoryW(temp.c_str(),nullptr)!=0);
    stage.dir=temp;
    wchar_t system[MAX_PATH]{};
    check(GetSystemDirectoryW(system,MAX_PATH)>0);
    std::wstring stem=binary.name;
    stem.resize(stem.size()-4);
    auto args=L"-xf \""+archive+L"\" --strip-components 1 "+stem+L"/crispasr.exe";
    if (&binary==&catalog[2]) args+=L" "+stem+L"/openblas.dll";
    child(std::wstring(system)+L"\\tar.exe",args,stage.dir,{},token);
    check(task.language==L"auto" || task.language==L"en" || task.language==L"zh");
    auto text=child(stage.dir+L"\\crispasr.exe",L"-m \""+weights+L"\" -l "+task.language+L" -np -nt -f -",
        stage.dir,wav(pcm),token);
    auto result=std::wstring(winrt::to_hstring(text));
    auto start=result.find_first_not_of(L" \t\r\n");
    check(start!=std::wstring::npos && result.find(L'\0')==std::wstring::npos);
    return result.substr(start,result.find_last_not_of(L" \t\r\n")-start+1);
}
std::wstring release(const std::string& text,Asset* update=nullptr,bool looks=false) {
    auto json=winrt::Windows::Data::Json::JsonObject::Parse(winrt::to_hstring(text));
    check(!json.GetNamedBoolean(L"draft") && !json.GetNamedBoolean(L"prerelease"));
    std::wstring tag(json.GetNamedString(L"tag_name"));
    check(!tag.empty() && tag.size()<32);
    auto number=tag.substr(tag.front()==L'v'?1:0);
    check(!number.empty() && number.find_first_not_of(L"0123456789.")==number.npos && number.back()!=L'.');
    std::array<int,3> version{};
    size_t i=0;
    for (size_t begin=0;begin<number.size();++i) {
        const size_t end=std::min(number.size(),number.find(L'.',begin));
        auto part=number.substr(begin,end-begin);
        check(i<3 && !part.empty() && part.size()<=5 && (part.size()==1 || part[0]!=L'0'));
        version[i]=std::stoi(part);
        begin=end+1;
    }
    check(i>=2);
    if (update && (looks || version>std::array<int,3>{0,3,0}) && json.HasKey(L"assets")) {
        auto expected=looks?std::wstring(L"Lefty-looks-v1.json"):L"Lefty-native-v"+number+L"-win-x64.zip";
        for (auto&& item:json.GetNamedArray(L"assets")) {
            auto record=item.GetObject();
            if (record.GetNamedString(L"name")!=expected) continue;
            auto id=record.GetNamedNumber(L"id"),size=record.GetNamedNumber(L"size");
            std::wstring digest(record.GetNamedString(L"digest"));
            if (looks) check(size<=ui::looks::limit);
            check(!update->id && id>0 && id<9007199254740992. && size>0 && size<=1073741824. &&
                digest.size()==71 && digest.starts_with(L"sha256:"));
            digest.erase(0,7);
            check(digest.find_first_not_of(L"0123456789abcdefABCDEF")==digest.npos);
            for (auto& c:digest) if (c>=L'A' && c<=L'F') c+=32;
            *update={expected,digest,static_cast<DWORD>(size),static_cast<unsigned long long>(id)};
            check(static_cast<double>(update->bytes)==size && static_cast<double>(update->id)==id);
        }
    }
    return tag;
}
bool updateLooks(const Asset& asset,std::stop_token token) {
    if (!asset.id) return false;
    check(asset.bytes<=ui::looks::limit && asset.name==L"Lefty-looks-v1.json");
    Bytes data;
    receive(L"https://api.github.com/repos/AlexZander-666/Lefty/releases/assets/"+std::to_wstring(asset.id),
        asset.bytes,token,[&](BYTE* p,DWORD n,DWORD){data.insert(data.end(),p,p+n);},true);
    check(data.size()==asset.bytes && !data.empty());
    Digest digest;
    digest.add(data.data(),asset.bytes);
    check(digest.result()==asset.sha256);
    ui::looks::Pack proposed,current;
    check(ui::looks::Reader::decode({reinterpret_cast<const char*>(data.data()),data.size()},proposed));
    if (ui::looks::bundled(current) && proposed.version<=current.version) return false;
    auto dest=ui::looks::installedPath();
    check(!dest.empty());
    auto dir=dest.substr(0,dest.find_last_of(L'\\'));
    int code=SHCreateDirectoryExW(nullptr,dir.c_str(),nullptr);
    check(code==ERROR_SUCCESS || code==ERROR_ALREADY_EXISTS);
    check(media::detail::localTarget(dest) && !(GetFileAttributesW(dir.c_str())&FILE_ATTRIBUTE_REPARSE_POINT));
    const auto tmp=dir+L"\\"+unique()+L".part";
    Handle file(CreateFileW(tmp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));
    check(file.get()!=INVALID_HANDLE_VALUE);
    try {
        DWORD n{};
        check(WriteFile(file.get(),data.data(),asset.bytes,&n,nullptr) && n==asset.bytes && FlushFileBuffers(file.get()));
        file.reset();
        verify(tmp,{asset.name.c_str(),nullptr,asset.bytes,asset.sha256.c_str()},token);
        auto attrs=GetFileAttributesW(dest.c_str());
        if (attrs!=INVALID_FILE_ATTRIBUTES) {
            check(!(attrs&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT)));
            ui::looks::Pack previous;
            check(ui::looks::readFile(dest.c_str(),previous) && proposed.version>previous.version);
        }
        check(!token.stop_requested() && MoveFileExW(tmp.c_str(),dest.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH));
        return true;
    } catch (...) {file.reset();DeleteFileW(tmp.c_str());throw;}
}
void updateAsset(Task& task,std::stop_token token) {
    const auto& asset=task.asset;
    check(asset.id && asset.bytes && asset.name.starts_with(L"Lefty-native-v") && asset.name.ends_with(L"-win-x64.zip")
        && asset.name.find_first_of(L"\\/:")==asset.name.npos);
    PWSTR path=nullptr;
    check(SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Downloads,0,nullptr,&path)));
    std::wstring base(path); CoTaskMemFree(path);
    auto dest=base+L"\\"+asset.name;
    check(media::detail::localTarget(dest));
    auto tmp=base+L"\\"+unique()+L".part";
    Handle file(CreateFileW(tmp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));
    check(file.get()!=INVALID_HANDLE_VALUE);
    try {
        receive(L"https://api.github.com/repos/AlexZander-666/Lefty/releases/assets/"+std::to_wstring(asset.id),
            asset.bytes,token,[&](BYTE* data,DWORD count,DWORD total) {
                DWORD wrote{};
                check(WriteFile(file.get(),data,count,&wrote,nullptr) && wrote==count);
                task.progress=static_cast<int>(100ull*total/asset.bytes);
            },true);
        DWORD volumeFlags{};
        check(GetVolumeInformationByHandleW(file.get(),nullptr,0,nullptr,nullptr,&volumeFlags,nullptr,0)!=0);
        file.reset();
        verify(tmp,{asset.name.c_str(),nullptr,asset.bytes,asset.sha256.c_str()},token);
        if (volumeFlags&FILE_NAMED_STREAMS) {
            Handle marker(CreateFileW((tmp+L":Zone.Identifier").c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr));
            constexpr char zone[]="[ZoneTransfer]\r\nZoneId=3\r\nHostUrl=https://github.com/AlexZander-666/Lefty/releases/latest\r\n";
            DWORD count{};
            check(marker.get()!=INVALID_HANDLE_VALUE && WriteFile(marker.get(),zone,sizeof(zone)-1,&count,nullptr) && count==sizeof(zone)-1);
        }
        check(!token.stop_requested() && MoveFileExW(tmp.c_str(),dest.c_str(),MOVEFILE_WRITE_THROUGH));
    } catch (...) {file.reset();DeleteFileW(tmp.c_str());throw;}
}
}
bool voiceReady(bool nano) try {
    const auto& binary=engine();
    const auto& model=catalog[nano?1:0];
    return !available(model).empty() && !available(binary).empty();
} catch (...) { return false; }

bool voiceFixture() try {
    // SAPI renders only to an in-memory stream. This test never opens a
    // recording or playback device and never installs a pack.
    using Microsoft::WRL::ComPtr;
    ComPtr<ISpVoice> voice;
    ComPtr<ISpStream> stream;
    ComPtr<IStream> memory;
    check(SUCCEEDED(CoCreateInstance(CLSID_SpVoice,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&voice))));
    check(SUCCEEDED(CoCreateInstance(CLSID_SpStream,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&stream))));
    check(SUCCEEDED(CreateStreamOnHGlobal(nullptr,TRUE,&memory)));
    WAVEFORMATEX fmt{WAVE_FORMAT_PCM,1,16000,32000,2,16,0};
    check(SUCCEEDED(stream->SetBaseStream(memory.Get(),SPDFID_WaveFormatEx,&fmt)));
    check(SUCCEEDED(voice->SetOutput(stream.Get(),FALSE)));
    check(SUCCEEDED(voice->Speak(L"Hello, world. This is a test. One two three.",SPF_IS_NOT_XML,nullptr)));
    STATSTG st{};
    check(SUCCEEDED(memory->Stat(&st,STATFLAG_NONAME)) && !st.cbSize.HighPart &&
        st.cbSize.LowPart>3200 && st.cbSize.LowPart<3200000 && !(st.cbSize.LowPart%2));
    std::vector<short> pcm(st.cbSize.LowPart/2+8000);
    ULONG count{};
    check(SUCCEEDED(memory->Seek({},STREAM_SEEK_SET,nullptr)) &&
        SUCCEEDED(memory->Read(pcm.data(),st.cbSize.LowPart,&count)) && count==st.cbSize.LowPart);
    for (int i=0;i<2;++i) {
        Task t;t.nano=i!=0;t.language=L"en";
        auto start=GetTickCount64();
        auto result=dictate(t,{},pcm);
        bool match=FindNLSStringEx(LOCALE_NAME_INVARIANT,FIND_FROMSTART|NORM_IGNORECASE,
            result.c_str(),-1,L"test",-1,nullptr,nullptr,nullptr,0)>=0;
        std::printf("ASR model=%d duration_ms=%llu synthetic_keyword=%d\n",i,GetTickCount64()-start,match);
        check(match);
    }
    return true;
} catch (...) { std::puts("Voice fixture unavailable or recognition failed");return false; }
void Task::execute(std::stop_token token) noexcept {
    HRESULT hr=RoInitialize(RO_INIT_MULTITHREADED);
    if (FAILED(hr)) { status=hr;return; }
    try {
        check(!token.stop_requested());
        switch (job) {
        case Job::Dictate: output=dictate(*this,token);break;
        case Job::Import:
        case Job::Download: {
            auto dir=folder();
            int code=SHCreateDirectoryExW(nullptr,dir.c_str(),nullptr);
            check(code==ERROR_SUCCESS || code==ERROR_ALREADY_EXISTS);
            check(!(GetFileAttributesW(dir.c_str())&FILE_ATTRIBUTE_REPARSE_POINT));
            if (job==Job::Download) {
                install(dir,engine(),*this,token);
                install(dir,catalog[nano?1:0],*this,token);
                if (dual) install(dir,catalog[nano?0:1],*this,token);
            } else {
                check(!files.empty() && files.size()<=3);
                for (const auto& file:files) {
                    auto name=file.substr(file.find_last_of(L"\\/")+1);
                    auto spec=std::find_if(std::begin(catalog),std::end(catalog),[&](const auto& entry) {
                        return !_wcsicmp(name.c_str(),entry.name);
                    });
                    check(spec!=std::end(catalog) && (spec<&catalog[2] || spec==&engine()));
                    auto source=verify(file,*spec,token);
                    auto dest=dir+L"\\"+spec->name;
                    if (!_wcsicmp(dest.c_str(),file.c_str())) continue;
                    auto temp=dir+L"\\"+unique()+L".part";
                    check(CopyFileW(file.c_str(),temp.c_str(),TRUE)!=0);
                    try {
                        verify(temp,*spec,token);
                        check(!token.stop_requested() && MoveFileExW(temp.c_str(),dest.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH));
                    } catch (...) { DeleteFileW(temp.c_str());throw; }
                }
            }
            break;
        }
        case Job::Looks:
        case Job::Release: {
            std::string body;
            receive(L"https://api.github.com/repos/AlexZander-666/Lefty/releases/latest",4*1024*1024,token,
                [&](BYTE* bytes,DWORD size,DWORD){body.append(reinterpret_cast<const char*>(bytes),size);});
            output=release(body,&asset,job==Job::Looks);
            if (job==Job::Looks && !updateLooks(asset,token)) output.clear();
            break;
        }
        case Job::Update:updateAsset(*this,token);break;
        case Job::Translate: {
#ifdef LEFTY_TRANSLATION
            Handle event(CreateEventW(nullptr,TRUE,FALSE,nullptr));
            check(event!=nullptr);
            std::stop_callback cancel(token,[&]{ SetEvent(event.get()); });
            check(core::translate(input,toChinese,output,event.get())==0);
            break;
#else
            throw std::runtime_error("Translation pack not built");
#endif
        }
        default: throw std::runtime_error("Unsupported operation");
        }
        status=S_OK;
    } catch (...) { status=E_FAIL; }
    RoUninitialize();
}
bool test() try {
    // Exercise mirror selection, a rejected payload and cancellation with
    // fake transfers only. No network request or user model files.
    for (size_t i=0;i<std::size(catalog);++i) {
        const auto& item=catalog[i];
        std::vector<std::wstring> attempts;
        const auto original=std::wstring(item.url);
        if (!voiceDownload(item,{},[&](const std::wstring& url) {
            attempts.push_back(url);
            return url==original;
        })) return false;
        if (i>=2) {
            if (attempts.size()!=1 || attempts.front()!=original) return false;
            continue;
        }
        auto mirror=L"https://hf-mirror.com"+original.substr(original.find(L"/cstr/"));
        if (attempts.size()!=2 || attempts.front()!=mirror || attempts.back()!=original) return false;
        unsigned calls=0;
        if (!voiceDownload(item,{},[&](const std::wstring& url){++calls;return url==mirror;}) || calls!=1) return false;
        calls=0;
        if (voiceDownload(item,{},[&](const auto&){++calls;return false;}) || calls!=2) return false;
        std::stop_source stop;
        calls=0;
        if (voiceDownload(item,stop.get_token(),[&](const auto&){++calls;stop.request_stop();return false;}) ||
            calls!=1) return false;
    }
    Digest d;
    BYTE abc[]{97,98,99};
    d.add(abc,3);
    if (d.result()!=L"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") return false;
    short samples[]{0,-1000,1000};
    auto audio=wav(samples);
    if (audio.size()!=50 || memcmp(audio.data(),"RIFF",4) || memcmp(audio.data()+44,samples,6)) return false;
    if (release(R"({"tag_name":"v1.3","draft":false,"prerelease":false})")!=L"v1.3") return false;
    try { release(R"({"tag_name":"v1.4","draft":false,"prerelease":true})");return false; } catch (...) {}
    Asset asset;
    release(R"({"tag_name":"v1.4","draft":false,"prerelease":false,"assets":[{"name":"Lefty-v1.4-win-x64.zip"}]})",&asset);
    if (asset.id) return false;
    release(R"({"tag_name":"v1.4","draft":false,"prerelease":false,"assets":[{"name":"Lefty-native-v1.4-win-x64.zip","size":123,"id":321,"digest":"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}]})",&asset);
    if (asset.bytes!=123 || asset.id!=321) return false;
    asset={};
    release(R"({"tag_name":"v1.4","draft":false,"prerelease":false,"assets":[{"name":"Lefty-looks-v1.json","size":100,"id":232,"digest":"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}]})",&asset,true);
    if (asset.bytes!=100 || asset.id!=232 || asset.name!=L"Lefty-looks-v1.json") return false;
    try {release(R"({"tag_name":"v1..4","draft":false,"prerelease":false})");return false;} catch (...) {}
    for (auto& item:catalog) if (wcslen(item.sha)!=64 || !item.size) return false;
    return true;
} catch (...) {return false;}
}
