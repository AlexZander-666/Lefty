#pragma once
#include <windows.h>
#include <atomic>
#include <stop_token>
#include <string>
#include <vector>

namespace lefty::services {
struct Asset {
    std::wstring name,sha256;
    DWORD bytes{};
    unsigned long long id{};
};
enum class Job { None, Download, Dictate, Translate, Release, Import, Update, Looks };
struct Task {
    Job job{};
    bool english{},nano{},toChinese{};
    std::atomic_bool finish{};
    std::atomic_bool paused{};
    std::wstring language=L"auto",mic;
    unsigned seconds=60;
    bool dual{};
    std::vector<std::wstring> files;
    std::atomic_int progress{};
    std::wstring input, output;
    Asset asset;
    HRESULT status{};
    void execute(std::stop_token token) noexcept;
};
bool voiceReady(bool nano);
bool voiceFixture();
bool test();
}
