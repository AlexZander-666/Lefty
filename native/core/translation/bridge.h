#pragma once
#include <windows.h>
#include <bcrypt.h>
#include <bit>
#include <memory>
#include <mutex>
#include <string>
#include <type_traits>
#include <vector>
#include "../text.h"
#include "manifest.h"

#pragma comment(lib, "bcrypt.lib")

namespace lefty::core {
namespace translation {
using File = std::unique_ptr<void, decltype(&CloseHandle)>;
using Module = std::unique_ptr<std::remove_pointer_t<HMODULE>, decltype(&FreeLibrary)>;

inline File verified(const std::wstring& path, const char* expected) {
    // Keep each file locked against replacement for the duration of inference.
    auto fd = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr,
        OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN | FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
    if (fd == INVALID_HANDLE_VALUE) throw 2;
    File file(fd, &CloseHandle);
    BY_HANDLE_FILE_INFORMATION info{};
    if (!GetFileInformationByHandle(fd, &info) || info.nFileSizeHigh || info.nFileSizeLow > 64000000 ||
        (info.dwFileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_DIRECTORY))) throw 2;
    BCRYPT_HASH_HANDLE handle = nullptr;
    if (BCryptCreateHash(BCRYPT_SHA256_ALG_HANDLE, &handle, nullptr, 0, nullptr, 0, 0) < 0) throw 2;
    const std::unique_ptr<void, decltype(&BCryptDestroyHash)> hash(handle, &BCryptDestroyHash);
    std::vector<UCHAR> bytes(131072);
    for (;;) {
        DWORD count = 0;
        if (!ReadFile(fd, bytes.data(), static_cast<DWORD>(bytes.size()), &count, nullptr)) throw 2;
        if (!count) break;
        if (BCryptHashData(handle, bytes.data(), count, 0) < 0) throw 2;
    }
    UCHAR digest[32]{};
    if (BCryptFinishHash(handle, digest, sizeof(digest), 0) < 0) throw 2;
    constexpr char hex[] = "0123456789ABCDEF";
    for (auto c : digest)
        if (hex[c >> 4] != *expected++ || hex[c & 15] != *expected++) throw 2;
    return file;
}
struct Graph {
    using Run=int(__stdcall*)(const wchar_t*,int,wchar_t*,unsigned,HANDLE);
    using Release=void(__stdcall*)();
    std::vector<File> locks;
    std::vector<Module> dependencies;
    Module plugin{nullptr,&FreeLibrary};
    Run run{};
    Release release{};
    bool chinese{};
    ULONGLONG last{};
    ~Graph() { if (release) release(); }
};
inline std::mutex exclusive;
inline std::unique_ptr<Graph> graph;
inline int infer(Graph& g,const std::wstring& text,std::wstring& output,HANDLE cancelEvent) {
    std::wstring buffer(32768,0);
    int result=g.run(text.c_str(),g.chinese,buffer.data(),static_cast<unsigned>(buffer.size()),cancelEvent);
    g.last=GetTickCount64();
    if (result==0) {
        auto n=buffer.find(L'\0');
        if (n==buffer.npos) return 4;
        buffer.resize(n);
        if (!validText(buffer) || blank(buffer)) return 4;
        // The UI keeps this string after inference. Release the fixed-size
        // scratch allocation for short results before handing it off.
        if (n < buffer.capacity() / 2) buffer.shrink_to_fit();
        output.swap(buffer);
    }
    return result;
}
}
inline bool idleRelease(bool force=false) noexcept {
    std::unique_lock lock(translation::exclusive,std::try_to_lock);
    if (!lock) return false;
    if (translation::graph && !force && GetTickCount64()-translation::graph->last<30000) return false;
    translation::graph.reset();
    return true;
}

// Synchronous and CPU-intensive. Call on a worker thread. The component
// receives UTF-16 buffers only. Never write input, output or errors to disk.
inline int translate(const std::wstring& text, bool toChinese, std::wstring& output,
                     HANDLE cancelEvent = nullptr) noexcept {
    using namespace translation;
    try {
        if (text.size() > 32767 || blank(text) || !validText(text)) return 1;
        std::lock_guard guard(exclusive);
        if (cancelEvent && WaitForSingleObject(cancelEvent, 0) != WAIT_TIMEOUT) return 3;
        if (graph && graph->chinese==toChinese) return infer(*graph,text,output,cancelEvent);
        graph.reset();
        auto candidate=std::make_unique<Graph>();
        candidate->chinese=toChinese;
        std::wstring path(32768, 0);
        const auto size = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
        if (!size || size >= path.size()) return 2;
        path.resize(size);
        path.resize(path.rfind(L'\\') + 1);
        path += L"Translation\\";
        const std::wstring direction = toChinese ? L"en-zh\\" : L"zh-en\\";
        if ((GetFileAttributesW(path.c_str()) & FILE_ATTRIBUTE_REPARSE_POINT) ||
            (GetFileAttributesW((path + direction).c_str()) & FILE_ATTRIBUTE_REPARSE_POINT)) return 2;
        for (const auto& file : manifest) {
            if (file.direction >= 0 && file.direction != static_cast<int>(toChinese)) continue;
            if (cancelEvent && WaitForSingleObject(cancelEvent,0)!=WAIT_TIMEOUT) return 3;
            candidate->locks.push_back(verified(path + file.name, file.digest));
        }
        // Load only verified dependency paths, in import order. Other imports
        // (including system helpers) must not be resolved from the pack.
        for (const auto* name : {L"vcruntime140.dll", L"vcruntime140_1.dll", L"msvcp140.dll",
                                 L"msvcp140_1.dll", L"onnxruntime.dll"}) {
            Module library(LoadLibraryExW((path + name).c_str(), nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32),
                &FreeLibrary);
            if (!library || (std::wstring_view(name) == L"onnxruntime.dll" &&
                GetModuleHandleW(name) != library.get())) return 2;
            candidate->dependencies.push_back(std::move(library));
        }
        candidate->plugin.reset(LoadLibraryExW((path+L"LeftyTranslation.dll").c_str(),nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32));
        if (!candidate->plugin) return 2;
        candidate->run=std::bit_cast<Graph::Run>(GetProcAddress(candidate->plugin.get(),"LeftyTranslate"));
        candidate->release=std::bit_cast<Graph::Release>(GetProcAddress(candidate->plugin.get(),"LeftyRelease"));
        if (!candidate->release || !candidate->run) return 2;
        graph=std::move(candidate);
        return infer(*graph,text,output,cancelEvent);
    } catch (...) { return 2; }
}
}
