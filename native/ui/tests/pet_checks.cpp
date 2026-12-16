#include "pet.h"
#include <algorithm>
#include <array>
#include <chrono>
#include <cstdio>
using namespace lefty::ui;

static bool invalidResources() {
    constexpr unsigned rows=788,frames=rows+20,quads=frames+148,palette=quads+8,argb=palette+50;
    std::vector<unsigned char> fixture(argb+1032);
    auto put=[&](unsigned offset,uint32_t value){std::memcpy(fixture.data()+offset,&value,4);};
    std::memcpy(fixture.data(),"LEFTYP02",8);
    put(8,1); put(12,64); put(16,1);
    for (unsigned i=20;i<rows;i+=12) { put(i,frames); put(i+4,1); put(i+8,500); }
    put(frames,0xfffd0007);
    fixture[palette+49]=255;
    put(argb+1020,0xff001122);
    put(argb+1024,quads);
    put(argb+1028,palette);
    PetData data;
    int x{},y{};
    std::array<uint32_t,1440> grid;
    if (!data.loadCompact(fixture) || !data.position(49,63,UINT_MAX,x,y) || x!=7 || y!=-3 ||
        !data.frame(49,63,0,grid.data(),x,y) || grid.front()!=0xff001122 || grid.back()!=grid.front() ||
        data.position(50,0,0,x,y) || data.position(0,64,0,x,y) || data.frame(0,0,0,nullptr,x,y)) return false;
    for (auto at:{0u,16u,20u,24u,rows,quads,argb+1024,argb+1028}) {
        auto bad=fixture;
        std::memset(bad.data()+at,0xff,4);
        if (data.loadCompact(bad) || data.duration(0,0)) return false;
    }
    auto late=fixture;
    late[frames+144]=1;
    if (data.loadCompact(late) && data.frame(0,0,0,grid.data(),x,y)) return false;
    return !data.loadCompact({});
}

static void original(const uint32_t* grid,uint32_t* dst,int width,int height) {
    int span=height*40/36,left=(width-span)/2;
    std::fill_n(dst,width*height,0u);
    for (int y=0;y<height;++y) for (int x=0;x<span;++x)
        dst[y*width+left+x]=grid[(y*36/height)*40+x*40/span];
}

int main() {
    if (!invalidResources()) return 1;
    std::array<uint32_t,1440> grid;
    for (unsigned i=0;i<grid.size();++i) grid[i]=i+1;
    for (int w:{60,84,97,156,195,234,312,336,421,672,2048}) {
        const int h=w*5/6;
        std::vector<uint32_t> expected(w*h+2,UINT_MAX),actual(expected);
        original(grid.data(),expected.data()+1,w,h);
        scalePet(grid.data(),actual.data()+1,w,h);
        if (expected!=actual) return 2;
        if (w!=156 && w!=672) continue;
        using Clock=std::chrono::steady_clock;
        const int count=w==156?2048:128;
        for (int i=0;i<12;++i) {
            auto run=i%4==0||i%4==3?original:scalePet;
            const auto start=Clock::now();
            for (int n=0;n<count;++n) run(grid.data(),actual.data()+1,w,h);
            const auto us=std::chrono::duration<double,std::micro>(Clock::now()-start).count()/count;
            if (actual!=expected) return 3;
            std::printf("width=%d version=%s round=%d us=%.3f\n",w,run==original?"Before":"After",i/2,us);
        }
    }
    std::puts("Malformed data rejected. Scale matches at 11 widths.");
}
