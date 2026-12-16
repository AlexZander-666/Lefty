// Isolated synthetic workload. Compile the same file against either source tree.
#include "core/core.h"
#include "app/pixels.h"
#include <psapi.h>
#include <chrono>
#include <cstdio>
#include <string_view>
#pragma comment(lib,"psapi.lib")
using namespace lefty;
using Clock = std::chrono::steady_clock;

static int report(Clock::time_point start, unsigned result) {
    auto ms=std::chrono::duration<double,std::milli>(Clock::now()-start).count();
    PROCESS_MEMORY_COUNTERS_EX counters{};
    if (!GetProcessMemoryInfo(GetCurrentProcess(),reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&counters),sizeof(counters))) return 2;
    std::printf("%.4f,%zu,%zu,%u\n",ms,counters.PeakWorkingSetSize,counters.PeakPagefileUsage,result);
    return 0;
}

int main(int argc,char** argv) {
    if (argc!=2) return 1;
    std::string_view mode=argv[1];
    if (mode=="history") {
        core::Model m;
        for (int i=0;i<50;++i) {
            m.edit(false,std::wstring(32767,wchar_t(0x4e00+i)));
            if (m.save(false,[](const auto&){return true;})!=core::Result::Saved) return 3;
        }
        auto start=Clock::now();
        unsigned total{};
        for (int i=0;i<100;++i) {
            const auto& notes=m.history();
            if (notes.size()!=50) return 4;
            for (auto& note:notes) total+=note.front()+note.back()+static_cast<unsigned>(note.size());
        }
        return report(start,total);
    }
    if (mode!="badges" && mode!="review") return 5;
    pixels::Frame f{{},3840,2160};
    f.bgra.resize(size_t(f.width)*f.height*4);
    unsigned seed=42;
    for (auto& c:f.bgra) {seed=seed*1664525u+1013904223u;c=static_cast<BYTE>(seed>>24);}
    auto start=Clock::now();
    if (mode=="review") {
        auto base=pixels::crop(f,{0,0,3840,2160});
#ifdef LEFTY_LAZY_CANVAS
        pixels::Overlay layer;
        const auto& shown=layer.image(base);
#else
        auto shown=base;
#endif
        if (shown.bgra!=f.bgra) return 6;
        return report(start,static_cast<unsigned>(shown.bgra.size()));
    }
    for (int i=0;i<24;++i) {
        POINT p{(i*1409)%3840,(i*397)%2160};
        if (i==1) p={3839,2159};
        if (i==2) p={3839,0};
        if (i==3) p={0,2159};
        pixels::mark(f,{'N',{p},{},0xffee4240,4,i==23?256:i+1});
    }
    unsigned hash=2166136261u;
    for (auto b:f.bgra) hash=(hash^b)*16777619u;
    return report(start,hash);
}
