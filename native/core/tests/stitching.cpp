#include "../scroll.h"
#include <iostream>
#include <cstring>
#include <limits>

using namespace lefty::core;
using lefty::media::Frame;
#define CHECK(v) do { if (!(v)) {std::cerr << "scroll failure line " << __LINE__ << '\n'; return 1;} ++checks; } while(false)

constexpr int w=168, h=152, top=18, bottom=14;
Frame view(int offset, bool periodic=false, bool blank=false) {
    Frame f{{}, w, h};
    f.bgra.resize(w*h*4);
    for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
        int row = y<top || y>=h-bottom ? y+8000 : periodic ? (y+offset)%100 : y+offset;
        if (blank && row>20 && row<80) row=0;
        int thumb=8+offset/8;
        if (!periodic && x>=w-8) row = x<w-2 && y>=thumb && y<thumb+32 ? 9000 : 10000;
        std::memcpy(&f.bgra[4*(y*w+x)],&row,4);
    }
    return f;
}
Frame list(int start,int pointer) {
    constexpr int width=297,height=414;
    Frame frame{{},width,height};
    frame.bgra.resize(width*height*4);
    for(int y=0;y<height;++y) for(int x=0;x<width;++x) {
        int row=start+y,dy=row%36-10;
        bool hover=pointer>=0 && row/36==(start+pointer)/36;
        bool ink=dy>=0 && dy<15 && x>=14 && x<159 && (x-14)%13<9 && row*((x-14)/13+11)*37%119<37;
        int color=y<20||y>=height-12?22:ink?222:hover&&x>=4&&x<288?66:39;
        std::memset(&frame.bgra[(y*width+x)*4],color,3);
    }
    return frame;
}

int main(){
    int checks=0;
    constexpr int width=416, height=260, stride=113, steps=6;
    Frame page{{},width,height+stride*steps},result;
    page.bgra.resize(4*size_t(page.width)*page.height,255);
    unsigned seed=1337;
    for (int y=0;y<page.height;++y) for (int x=0;x<width;++x) {
        seed=seed*1664525+1013904223;
        if (x<12 || x>width-20 || y%21>=13 || (x/7)%11==0 || !(seed&0x10000)) continue;
        auto i=4*(size_t(y)*width+x);
        page.bgra[i]=92;page.bgra[i+1]=64;page.bgra[i+2]=28;
    }
    for(int i=0;i<=steps;++i) {
        auto start=page.bgra.begin()+4*width*stride*i;
        Frame part{{start,start+4*width*height},width,height};
        CHECK(stitch(result,part)==Stitch::Added && result.height==height+stride*i);
    }
    CHECK(result.bgra==page.bgra);
    std::cout<<"Document byte match\n";
    // Geometry and fractional tracking are transactional even when the
    // caller delivers a changed viewport or a stale frame.
    Frame tracked=view(0);
    StitchState registration;
    CHECK(stitch(tracked,view(51),registration)==Stitch::Added);
    const auto original=tracked.bgra;
    const auto prefix=registration.prefix;
    auto cropped=view(52);
    --cropped.height;
    cropped.bgra.resize(cropped.bgra.size()-4*w);
    CHECK(stitch(tracked,cropped,registration)==Stitch::Retry);
    CHECK(stitch(tracked,view(13),registration)==Stitch::Retry);
    CHECK(stitch(tracked,view(51),registration)==Stitch::Same);
    CHECK(tracked.bgra==original && registration.total==h+51 && registration.prefix==prefix);
    registration.fraction=std::numeric_limits<double>::quiet_NaN();
    registration.seam=-100;
    CHECK(stitch(tracked,view(76),registration)==Stitch::Added && tracked.height==h+76);
    CHECK(registration.fraction==0 && registration.seam>=0);
    auto oldHeight=tracked.height;
    CHECK(stitch(tracked,Frame{{},16384,32768},registration)==Stitch::Limit);
    CHECK(registration.total==oldHeight && tracked.height==oldHeight);
    Frame f;
    CHECK(stitch(f,view(0))==Stitch::Added);
    CHECK(stitch(f,view(0))==Stitch::Same);
    auto corrupt=view(47);
    corrupt.bgra[4*(42*w+40)+2]=128;
    CHECK(stitch(f,corrupt)==Stitch::Retry);
    auto repeat=view(0,true);
    CHECK(stitch(repeat,view(125,true))==Stitch::Retry);
    auto blank=view(0,false,true);
    CHECK(stitch(blank,view(25,false,true))==Stitch::Added && blank.height==h+25);
    for(int pos:{1,47,63,84,131,194,222,285,301,368,422,490,526,592,666,752}) {
        CHECK(stitch(f,view(pos))==Stitch::Added && f.height==h+pos);
        CHECK(stitch(f,view(pos))==Stitch::Same);
        CHECK(stitch(f,view(pos-1))==Stitch::Retry);
    }
    for(int y=0;y<f.height;y++) for(int x=0;x<w-8;x++){
        int expected=y<top?y+8000:y>=f.height-bottom?y-752+8000:y;
        CHECK(!std::memcmp(&f.bgra[(y*w+x)*4],&expected,4));
    }
    auto rows=list(0,-1);
    for(int pos:{37,39,54,139,298,342,596,597}) {
        CHECK(stitch(rows,list(pos,210))==Stitch::Added && rows.height==414+pos);
    }
    CHECK(stitch(rows,list(597,-1))==Stitch::Same);
    CHECK(stitch(rows,list(557,210))==Stitch::Retry);
    CHECK(stitch(rows,list(1100,210))==Stitch::Retry);
    CHECK(stitch(rows,Frame{{},16385,100})==Stitch::Limit);
    CHECK(stitch(rows,Frame{{},100,32769})==Stitch::Limit);
    CHECK(stitch(rows,Frame{{},10000,5000})==Stitch::Limit);
    CHECK(stitch(rows,Frame{{},297,414})==Stitch::Retry);
    std::cout<<"Scroll checks: "<<checks<<" passed\n";
}
