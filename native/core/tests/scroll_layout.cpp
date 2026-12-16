#include "../scroll.h"
#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstring>
#include <iostream>
#include <stdexcept>
#include <string>

#pragma comment(lib, "gdi32.lib")

using namespace lefty::core;
using lefty::media::Frame;
namespace {
constexpr int header = 65, footer = 39;
void require(bool ok) {
    if (!ok) throw std::runtime_error("Offscreen GDI fixture failed");
}

// Rasterize into an owned memory DC. Never enumerate, sample or activate
// actual windows. Offset in eighths of a device pixel like a smooth scroller.
Frame document(int width, int height, bool dark, bool periodic) {
    BITMAPINFO bmi{};
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = width;
    bmi.bmiHeader.biHeight = -height;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    auto dc = CreateCompatibleDC(nullptr);
    void* bits = nullptr;
    auto bmp = CreateDIBSection(dc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
    auto font = CreateFontW(-21, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        ANTIALIASED_QUALITY, DEFAULT_PITCH, L"Microsoft YaHei UI");
    require(dc && bmp && bits && font);
    auto oldBmp = SelectObject(dc, bmp);
    auto oldFont = SelectObject(dc, font);
    std::memset(bits, dark ? 30 : 250, static_cast<std::size_t>(width) * height * 4);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, dark ? RGB(227, 230, 234) : RGB(29, 38, 52));
    for (int i = 0, y = 4; y < height; ++i, y += 36) {
        const int n = periodic ? i % 3 : i;
        if (!periodic && n % 23 == 6) continue;
        const auto text = std::to_wstring(n + 1) + (n % 3 == 0 ?
            L"  Meeting notes   今天讨论下周的计划和安排。" :
            n % 3 == 1 ? L"  请核对本月的账单，明天交给我就可以。" :
            L"  A few more lines from our shared notebook.");
        const auto x = 10 + n * 29 % 81;
        require(TextOutW(dc, x, y, text.data(), static_cast<int>(text.size())) != FALSE);
    }
    GdiFlush();
    const auto pixels = static_cast<unsigned char*>(bits);
    Frame result{{pixels, pixels + static_cast<std::size_t>(width) * height * 4}, width, height};
    SelectObject(dc, oldFont);
    SelectObject(dc, oldBmp);
    DeleteObject(font);
    DeleteObject(bmp);
    DeleteDC(dc);
    return result;
}

Frame viewport(const Frame& doc, int height, int phase, bool hover, bool thumb, bool bars) {
    Frame f{{},doc.width,height};
    const int pitch = f.width * 4;
    f.bgra.resize(static_cast<std::size_t>(pitch) * height);
    const int offset = phase / 8, blend = phase % 8;
    require(offset >= 0 && offset + height < doc.height);
    for (int y = 0; y < height; ++y) {
        auto* dst = f.bgra.data() + y * pitch;
        const bool fixed = bars && (y < header || y >= height - footer);
        const bool highlighted = hover && (y + offset) / 36 == (height / 2 + offset) / 36;
        const auto* src = doc.bgra.data() + (offset + y) * pitch;
        for (int x = 0; x < pitch; ++x) {
            int value = (src[x] * (8 - blend) + src[x + pitch] * blend + 4) / 8;
            if (highlighted) value = std::min(255, value + 26);
            if (fixed) value = y % 14 ? 182 : 141;
            dst[x] = static_cast<unsigned char>(x % 4 == 3 ? 255 : value);
        }
        if (thumb) {
            const int distance = std::abs(y - 110 - offset / 14);
            if (distance < 50) {
                const int inset = std::max(0, distance - 46);
                std::memset(dst + pitch - 44 + 4*inset, 121, (9 - 2 * inset) * 4);
            }
        }
    }
    return f;
}
}

namespace {
struct Feed {
    static constexpr int width=1040,height=688;
    static constexpr int left=224,right=132;
    int mode;
    Frame source;
    explicit Feed(int style):mode(style),source(document(width,3900,style==2,false)) {
        // Build a photo-like color field and an isoluminant article. Neither
        // has clean whole rows when the browser composites a partial step.
        if (mode==1 || mode==4) {
            unsigned noise=13039;
            for (int y=0;y<source.height;++y) for (int x=0;x<width;++x) {
                noise=noise*1103515245+12345;
                auto* c=&source.bgra[(y*width+x)*4];
                if (mode==1) {
                    c[0]=static_cast<unsigned char>((x/4+y/3+(noise>>26))%256);
                    c[1]=static_cast<unsigned char>((x/5+y/8+(noise>>24))%231);
                    c[2]=static_cast<unsigned char>((x/7+y/2+(noise>>25))%239);
                } else {
                    c[1]=38;
                    c[0]=49;
                }
            }
        }
    }
    Frame page(int phase,int clock,bool competing=false) const {
        const bool sides=mode!=1 && mode!=4;
        constexpr int pitch=width*4;
        auto reading=viewport(source,height,phase,false,false,true);
        for (int y=0;y<height;++y) {
            auto* row=reading.bgra.data()+y*pitch;
            if (sides) {
                // Scrollable article flanked by a pinned conversation list
                // and a differently textured navigation rail.
                std::memmove(row+4*left,row,4*(width-left-right));
                for (int x=0;x<width;++x) {
                    if (x>=left && x<width-right) continue;
                    const int r=competing && x<left ? y+phase/16 : y;
                    const auto value=static_cast<unsigned char>((x*37+r*17+(r/8)*121)%198+26);
                    std::memset(row+4*x,value,3);
                }
            }
            if (mode>=2 && mode!=4) {
                // A clock in the sticky bar plus a small independently
                // changing floating preview. Neither is evidence of travel.
                if (y>=17 && y<=40)
                    std::memset(row+4*663,60+clock%120,4*76);
                if (y>=455 && y<508)
                    std::memset(row+4*786,static_cast<unsigned char>(clock*73),4*89);
            }
        }
        return reading;
    }
};

bool narrowLayout() {
    // A narrow reading pane in a 1080p selection. The pinned areas are
    // substantially larger than the article. A whole-frame vote favors zero.
    constexpr int width=1920,height=1080,start=830,body=314;
    const auto source=document(width,3400,false,false);
    auto page=[&](int phase) {
        auto image=viewport(source,height,phase,false,false,true);
        for(int y=0;y<height;++y) {
            auto* row=image.bgra.data()+4*y*width;
            std::memmove(row+4*start,row,4*body);
            std::memset(row,(y*43)%173,4*start);
            std::memset(row+4*(start+body),(y*71)%193,4*(width-start-body));
        }
        return image;
    };
    auto full=page(0);
    int phase=0,passed=0;
    StitchState state;
    double total=0,worst=0;
    for (int movement : {144,48,107,118,164,39,288,6,73,255,111,84}) {
        phase+=movement*8;
        auto incoming=page(phase);
        auto before=std::chrono::steady_clock::now();
        auto result=stitch(full,incoming,state);
        const auto ms=std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-before).count();
        total+=ms;worst=std::max(worst,ms);
        if (result==Stitch::Added && full.height==height+phase/8) ++passed;
    }
    std::cout<<"1080p narrow document passed="<<passed<<"/12 mean-ms="<<total/12<<" max-ms="<<worst<<'\n';
    if (passed!=12) return false;
    auto expected=viewport(source,full.height,0,false,false,true);
    for(int y=0; y<full.height-footer; ++y)
        if (std::memcmp(&full.bgra[4*(y*width+start)],&expected.bgra[4*y*width],4*body)) return false;
    return true;
}

bool feedChecks() {
    int wrong=0,missed=0,bad=0,duplicates=0,stationary=0,edgeMisses=0;
    double elapsed=0,worst=0;
    for (int mode=0; mode<5;++mode) {
        const Feed page(mode);
        auto full=page.page(0,0);
        StitchState state{};
        int phase=0;
        int prior=missed,drift=wrong;
        for (int i=1;i<=14;++i) {
            phase+=8*(47+i*53%115)+(mode==0||mode==2 ? 0 : (i*5)%8);
            auto next=page.page(phase,i);
            auto start=std::chrono::steady_clock::now();
            auto result=stitch(full,next,state);
            const auto ms=std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-start).count();
            elapsed+=ms;
            worst=std::max(worst,ms);
            if (result!=Stitch::Added) {std::cout<<"feed miss "<<mode<<'/'<<i<<" delta="<<phase/8.0-(full.height-Feed::height)<<'\n';++missed;continue;}
            if (std::abs(full.height-Feed::height-phase/8.0)>1) ++wrong;
            if (stitch(full,next,state)!=Stitch::Same) ++duplicates;
            if ((mode==2 || mode==3) && i%3==1) {
                const auto pixels=full.bgra;
                if (stitch(full,page.page(phase,i+29),state)!=Stitch::Same || full.bgra!=pixels)
                    ++stationary;
            }
        }
        if (mode==0 && missed==prior && drift==wrong) {
            // Integer scrolling must produce exactly one copy of every
            // article pixel. Height alone cannot detect a torn seam.
            auto expected=viewport(page.source,full.height,0,false,false,true);
            auto tail=viewport(page.source,Feed::height,phase,false,false,true);
            std::copy_n(tail.bgra.end()-4*footer*Feed::width,4*footer*Feed::width,
                expected.bgra.end()-4*footer*Feed::width);
            for (int y=0;y<full.height;++y)
                if (std::memcmp(&full.bgra[4*(y*Feed::width+Feed::left)],&expected.bgra[4*y*Feed::width],
                        4*(Feed::width-Feed::left-Feed::right))) {std::cout<<"seam row "<<y<<'\n';++wrong;break;}
        }
        for (int shift : {0,-1,-15,-42,-100,-176,-241,-354,614,690,752,978,1279}) {
            auto original=page.page(1000*8,0);
            auto trial=original;
            const auto result=stitch(trial,page.page((1000+shift)*8,17));
            if (result==Stitch::Added || trial.bgra!=original.bgra) {
                std::cout<<"false match mode "<<mode<<" shift "<<shift<<'\n';
                ++bad;
            }
            if (shift==0 && result!=Stitch::Same) ++stationary;
        }
        for (int shift : {1,5,25,310,419}) {
            auto trial=page.page(828*8,0);
            if (stitch(trial,page.page((828+shift)*8,2))!=Stitch::Added || trial.height!=Feed::height+shift) {
                std::cout<<"edge miss "<<mode<<" shift "<<shift<<'\n';
                ++edgeMisses;
            }
        }
        std::cout<<"feed "<<mode<<" misses="<<missed-prior<<" wrong="<<wrong-drift<<'\n';
    }
    const Feed split(0);
    auto multi=split.page(0,0,true);
    if (stitch(multi,split.page(140*8,1,true))==Stitch::Added) ++bad;
    std::cout<<"feeds correct="<<70-missed-wrong<<" wrong="<<wrong<<" rejected="<<missed<<" bad="<<bad
        <<" duplicates="<<duplicates<<" stationary misses="<<stationary<<" edge misses="<<edgeMisses
        <<" ms="<<elapsed/70<<" max="<<worst<<'\n';
    return !wrong && !missed && !bad && !duplicates && !stationary && !edgeMisses;
}
}

int main() {
    using Clock = std::chrono::steady_clock;
    bool ok = true;
    int accepted = 0, wrong = 0, rejected = 0, falsePositive = 0;
    double elapsed = 0, peak = 0;
    for (int scenario = 0; scenario < 5; ++scenario) {
        const auto doc = document(scenario == 4 ? 1540 : 736, 4800, scenario % 2 == 1, false);
        const int h = scenario == 4 ? 940 : 610;
        const bool thumb = scenario == 1 || scenario == 3, hover = scenario % 2 == 1;
        const bool bars = scenario != 0;
        auto make = [&](int phase){return viewport(doc, h, phase,hover,thumb,bars);};
        Frame full = make(0);
        StitchState state{};
        const int priorRejects = rejected, priorWrong = wrong;
        for (int step = 1; step <= 18; ++step) {
            const int phase = scenario < 2 ? step * 91 * 8 :
                scenario == 2 ? step * (72*8+2) : step * 103 * 8 + (step * 3) % 8;
            auto frame = make(phase);
            const auto start = Clock::now();
            auto status = stitch(full, frame, state);
            const auto ms = std::chrono::duration<double, std::milli>(Clock::now() - start).count();
            peak = std::max(peak, ms);
            elapsed += ms;
            if (status != Stitch::Added) {
                std::cout << "reject " << scenario << '/' << step << " residual=" << state.fraction << '\n';
                ++rejected;
            }
            else if (std::abs(full.height - h - phase / 8.0) > 1) {
                std::cout << "drift " << scenario << '/' << step << ": " <<
                    full.height - h + state.fraction - phase / 8.0 << '\n';
                ++wrong;
            }
            else ++accepted;
            if (status == Stitch::Added) {
                auto duplicate = stitch(full, frame, state);
                if (duplicate != Stitch::Same) {
                    std::cout << "duplicate " << scenario << '/' << step << " status " << int(duplicate) << '\n';
                    ++falsePositive;
                }
            }
        }
        std::cout << "layout " << scenario << " rejected=" << rejected - priorRejects
            << " wrong=" << wrong - priorWrong << " height=" << full.height << '\n';
        if (scenario == 0) {
            auto expected = viewport(doc, full.height, 0, false, false, false);
            require(expected.bgra == full.bgra);
        }
        Frame first = make(1000*8);
        auto corrupted = make(1120*8);
        corrupted.bgra[4 * ((h/3) * doc.width + 60) + 1] ^= 0xff;
        auto copy = first;
        if (stitch(copy,corrupted)==Stitch::Added) {std::cout<<"corrupted accepted "<<scenario<<'\n';++falsePositive;}
        for (int shift : {-159, -46, h+15, 2*h+31}) {
            auto trial = first;
            auto status = stitch(trial, make((1000+shift)*8+3));
            if (status == Stitch::Added || trial.bgra != first.bgra) {
                std::cout << "jump " << scenario << '/' << shift << " status " << int(status) << '\n';
                ++falsePositive;
            }
        }
    }
    const auto repeated = document(736, 1800, false, true);
    auto initial = viewport(repeated,610,0,false,false,true);
    if (stitch(initial, viewport(repeated,610,8*357+3,false,false,true)) == Stitch::Added)
        ++falsePositive;
    Frame empty{{},736,610};
    empty.bgra.assign(4*736*610, 247);
    auto noise = empty;
    noise.bgra[7263] ^= 64;
    if (stitch(empty, noise) == Stitch::Added) ++falsePositive;
    std::cout << "correct=" << accepted << " wrong=" << wrong << " rejected=" << rejected
        << " false-positive=" << falsePositive << " mean-ms=" << elapsed/90 << " max-ms=" << peak << '\n';
    ok = accepted == 90 && !wrong && !rejected && !falsePositive;
    unsigned seed = 781;
    int successes = 0, skipped = 0, mistakes = 0;
    for (int mode = 0; mode < 4; ++mode) {
        auto source = document(781, 5800, mode % 2 == 1, false);
        auto make = [&](int phase) {
            return viewport(source, 656, phase, mode % 2 == 1, mode >= 2, true);
        };
        int phase = 0;
        Frame full = make(0);
        StitchState state;
        for (int i = 0; i < 36; ++i) {
            seed = seed*1664525 + 1013904223;
            phase += 3*8 + static_cast<int>(seed % 1450);
            if (stitch(full, make(phase), state) != Stitch::Added) {
                std::cout << "random miss " << mode << '/' << i << " expected shift=" <<
                    (phase/8.0 - (full.height - 656 + state.fraction)) << '\n';
                ++skipped;
                continue;
            }
            if (std::abs(full.height - 656 - phase/8.0) > 1) {
                std::cout << "random drift " << mode << '/' << i << ": " <<
                    full.height - 656 + state.fraction - phase/8.0 << '\n';
                ++mistakes;
            } else ++successes;
        }
    }
    std::cout << "random correct=" << successes << " skipped=" << skipped << " mistakes=" << mistakes << '\n';
    ok = ok && !mistakes && !skipped;
    return feedChecks() && narrowLayout() && ok ? 0 : 1;
}
