// Standalone, no window or desktop dependencies. See scripts/pet/README.md.
#include "pet_bank.h"
#include <array>
#include <chrono>
#include <cstdio>
#include <psapi.h>
#pragma comment(lib,"psapi.lib")
using namespace lefty::ui;
using Clock = std::chrono::steady_clock;

int wmain(int argc,wchar_t** argv) {
    if (argc!=3) return 2;
    const bool verify=std::wstring(argv[1])==L"--verify";
    if (!verify && std::wstring(argv[1])!=L"--measure") return 2;
    PetBank bank;
    std::array<uint32_t,1440> a{},b{};
    int x{},y{},u{},v{};
    const auto started=Clock::now();
    if (!bank.load(argv[2]) || !bank.data.frame(49,63,0,a.data(),x,y)) return 3;
    const auto loaded=Clock::now();
    PROCESS_MEMORY_COUNTERS_EX mem{};
    if (!GetProcessMemoryInfo(GetCurrentProcess(),reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&mem),sizeof(mem))) return 4;
    PetData reference;
    if (verify && !reference.load(L"assets/Lefty-pet.bin")) return 5;
    unsigned frames{},digest{};
    const auto begin=Clock::now();
    for (unsigned skin=0;skin<50;++skin) for (unsigned action=0;action<64;++action) {
        auto ms=bank.data.duration(skin,action);
        if (!ms || ms>6000 || (verify && ms!=reference.duration(skin,action))) return 6;
        for (unsigned t=0;t<ms;t+=action?50:125) {
            if (!bank.data.frame(skin,action,t,a.data(),x,y)) return 7;
            if (verify && (!reference.frame(skin,action,t,b.data(),u,v) || u!=x || v!=y || a!=b)) return 8;
            digest=digest*31+a[frames%1440]+x+y;
            ++frames;
        }
    }
    using Millis=std::chrono::duration<double,std::milli>;
    std::printf("frames=%u digest=%08x raw=%zu private=%zu peakWS=%zu loadMs=%.3f loopMs=%.3f\n",
        frames,digest,bank.bytes.size(),mem.PrivateUsage,mem.PeakWorkingSetSize,
        Millis(loaded-started).count(),Millis(Clock::now()-begin).count());
    return 0;
}
