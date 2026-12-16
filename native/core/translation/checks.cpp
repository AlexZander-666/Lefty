#include "bridge.h"
#include <iostream>
#include <psapi.h>
#include <thread>
#pragma comment(lib, "psapi.lib")

using lefty::core::translate;

#define CHECK(test) do { if (!(test)) { std::cerr << "Translation test failed at " << __LINE__ \
    << " code=" << result << '\n'; return 1; } ++checks; } while(false)

int main(int argc, char** argv) {
    int result = 0, checks = 0;
    std::wstring output = L"keep";
    if (argc == 2 && std::string_view(argv[1]) == "--missing") {
        CHECK(translate(L"Hello", true, output) == 2 && output == L"keep");
        std::cout << "Missing pack rejected\n";
        return 0;
    }
    wchar_t exe[32768]{};
    CHECK(GetModuleFileNameW(nullptr, exe, 32768));
    bool rejected = false;
    try {
        lefty::core::translation::verified(exe,
            "0000000000000000000000000000000000000000000000000000000000000000");
    } catch (int code) { rejected = code == 2; }
    CHECK(rejected);
    CHECK(translate(L"", false, output) == 1 && output == L"keep");
    const auto cancel = CreateEventW(nullptr, TRUE, TRUE, nullptr);
    CHECK(cancel && translate(L"Hello", true, output, cancel) == 3 && output == L"keep");
    ResetEvent(cancel);
    {
        std::jthread interrupt([cancel]() { Sleep(150); SetEvent(cancel); });
        CHECK(translate(L"I like reading books.", true, output, cancel) == 3 && output == L"keep");
    }
    CloseHandle(cancel);
    const auto before = GetTickCount64();
    result = translate(L"你好", false, output);
    std::cout << "zh-en elapsed ms with warm file cache " << GetTickCount64() - before << '\n';
    CHECK(result == 0 && (output.find(L"Hello") != output.npos || output.find(L"Hi") != output.npos));
    result = translate(L"Hello", true, output);
    CHECK(result == 0 && output.find(L"你好") != output.npos);
    // A short result should not pin the entire 32K-character plugin buffer in the UI.
    CHECK(output.capacity() < 1024);
    const auto hello = output;
    result = translate(L"Thank you.", true, output);
    CHECK(result == 0 && output.find(L"谢") != output.npos);
    const auto thanks = output;
    result = translate(L"  Hello\t\r\nThank you.\u2028Hello \u2029Thank you.\r\nHello", true, output);
    CHECK(!result && output == L"  " + hello + L"\t\r\n" + thanks + L"\u2028" +
        hello + L" \u2029" + thanks + L"\r\n" + hello);
    const auto previous = output;
    const auto cancelled = CreateEventW(nullptr, TRUE, TRUE, nullptr);
    CHECK(cancelled && translate(L"Hello\nHello", true, output, cancelled) == 3 && output == previous);
    CloseHandle(cancelled);
    const auto warm=GetTickCount64();
    result=translate(L"Hello\r\n\r\nThank you.",true,output);
    CHECK(!result && output.find(L"你好")!=output.npos && output.find(L"\r\n\r\n")!=output.npos &&
        output.find(L"谢")!=output.npos);
    std::cout << "cached two segments ms " << GetTickCount64()-warm << '\n';
    CHECK(GetModuleHandleW(L"LeftyTranslation.dll") && !lefty::core::idleRelease());
    result = translate(L"我喜欢读书。", false, output);
    CHECK(result == 0 && output.find(L"read") != output.npos);
    CHECK(lefty::core::idleRelease(true));
    CHECK(!GetModuleHandleW(L"LeftyTranslation.dll"));
    CHECK(!GetModuleHandleW(L"onnxruntime.dll"));
    PROCESS_MEMORY_COUNTERS_EX counters{};
    CHECK(GetProcessMemoryInfo(GetCurrentProcess(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&counters),
        sizeof(counters)));
    std::cout << "Test process peak WS / final WS / final private bytes " <<
        counters.PeakWorkingSetSize << " / " << counters.WorkingSetSize << " / " << counters.PrivateUsage << '\n';
    std::cout << "Translation checks: " << checks << " passed\n";
}
