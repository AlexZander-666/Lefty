#include "scroll.h"
#include <algorithm>
#include <bit>
#include <cstdint>
#include <cstring>
#include <cmath>
#include <emmintrin.h>
#include <intrin.h>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace lefty::core {
namespace {
using media::Frame;
using Row = const unsigned char*;
using Hash = std::size_t;

bool limit(int width, int height) noexcept {
    return width > 16384 || height > 32768 || static_cast<int64_t>(width) * height > 48000000;
}
bool valid(const Frame& f) noexcept {
    return f.width > 0 && f.height > 0 && !limit(f.width, f.height) &&
        f.bgra.size() == static_cast<std::size_t>(f.width) * f.height * 4;
}

struct View {
    Row bytes;
    int stride;
    int height;
    Row row(int y) const { return bytes + y * stride; }
    std::uint32_t pixel(int y, int x) const {
        std::uint32_t p;
        std::memcpy(&p, row(y) + x * 4, 4);
        return p;
    }
};

// Recognize one solid scrollbar, optionally inset by a few pixels. Require
// the same height, track, thumb, and width in both views. A badge, second
// thumb or changed color cannot silently disappear into an ignored margin.
struct Bar {
    int width = 0, margin = 0, top = -1, length = 0;
    std::uint32_t track = 0, thumb = 0;
};
Bar scrollbar(View v) {
    const auto w = v.stride / 4;
    const auto cap = std::min(24, w / 14);
    if (cap < 3) return {};
    Bar result;
    for (int margin = 0; margin <= 4 && margin < cap; ++margin) {
        const auto x = w - margin - 1;
        auto first = v.pixel(0, x);
        int y = 1;
        while (y < v.height && v.pixel(y, x) == first) ++y;
        if (y == v.height) continue;
        const int split = y;
        const auto second = v.pixel(y, x);
        while (y < v.height && v.pixel(y, x) == second) ++y;
        if (y == v.height && split < v.height / 2) {
            result = {0, margin, 0, split, second, first};
        } else {
            result = {0, margin, split, y - split, first, second};
            while (y < v.height && v.pixel(y, x) == first) ++y;
            if (y != v.height) return {};
        }
        if (result.length < 8) return {};
        int width = 1;
        for (; width + margin < cap; ++width) {
            int r = 0;
            while (r < v.height && v.pixel(r, x - width) == v.pixel(r, x)) ++r;
            if (r < v.height) break;
        }
        if (width < 3) return {};
        result.width = width + margin;
        return result;
    }
    return {};
}

bool tint(Row a, Row b, int width) {
    if (width < 64) return false;
    int lighter = 0, darker = 0;
    for (int x = 0; x < width - std::min(96, width / 5); ++x) {
        int lo = 255, hi = -255;
        for (int channel = 0; channel < 3; ++channel) {
            int delta = b[4*x + channel] - a[4*x + channel];
            lo = std::min(lo, delta);
            hi = std::max(hi, delta);
        }
        if (lo < -56 || hi > 56) return false;
        lighter += lo > 0;
        darker += hi < 0;
    }
    return std::max(lighter, darker) >= width / 3;
}

bool verify(View old, View next, int top, int end, int delta, int bytes, bool* exact=nullptr) {
    if (exact) *exact=true;
    int previous = -2, bands = 0, changed = 0;
    for (int y = top; y < end - delta; ++y) {
        const auto a = old.row(y + delta), b = next.row(y);
        if (!std::memcmp(a, b, bytes)) continue;
        if (exact) *exact=false;
        if (previous + 1 != y && ++bands > 2) return false;
        previous = y;
        if (++changed > std::min(192, (end - top - delta) * 2 / 5) || !tint(a, b, bytes / 4))
            return false;
    }
    return true;
}

// A changed clock or a small playing thumbnail should not end automatic
// scrolling. Only ignore compact updates on an otherwise stationary page.
// Never update the reference or add rows from such a refresh.
bool localRefresh(View old,View page,int start) {
    const int height=page.height-start,width=page.stride/4;
    if (height<80 || width<96) return false;
    int changed=0,pixels=0,groups=0,last=-2,texture=0;
    for (int y=start;y<page.height;++y) {
        const auto a=old.row(y),b=page.row(y);
        if (!std::memcmp(a,b,page.stride)) {
            if (y>start && std::memcmp(a,old.row(y-1),page.stride)) ++texture;
            continue;
        }
        if (++changed>height/4 || (last+1!=y && ++groups>2)) return false;
        last=y;
        int first=0,after=width;
        while (first<width && !std::memcmp(a+4*first,b+4*first,4)) ++first;
        while (after>first && !std::memcmp(a+4*(after-1),b+4*(after-1),4)) --after;
        if (after-first>width/3) return false;
        pixels+=after-first;
    }
    return texture>=24 && (!changed || (changed>=3 && pixels>=20 && pixels<=width*height/20));
}

Hash hashBytes(const void* p, std::size_t size) {
    static const bool crc = [] {
        int registers[4]{};
        __cpuid(registers, 1);
        return (registers[2] & (1 << 20)) != 0;
    }();
    if (crc) {
        const auto* data = static_cast<Row>(p);
        std::uint64_t left = 0, right = 0;
        while (size >= 16) {
            std::uint64_t a, b;
            std::memcpy(&a, data, 8);
            std::memcpy(&b, data+8, 8);
            left = _mm_crc32_u64(left, a);
            right = _mm_crc32_u64(right, b);
            data += 16;
            size -= 16;
        }
        std::uint32_t tail = static_cast<std::uint32_t>(right);
        while (size--) tail = _mm_crc32_u8(tail, *data++);
        return (left << 32) | tail;
    }
    return std::hash<std::string_view>{}(std::string_view(static_cast<const char*>(p), size));
}

struct Anchor { int before = -1, after = -1; };
using Anchors = std::unordered_map<Hash, Anchor>;
constexpr int span = 8;
void anchors(View view, int top, int end, int bytes, bool before, Anchors& runs) {
    std::vector<Hash> rows(end);
    for (int y = top; y < end; ++y) {
        rows[y] = hashBytes(view.row(y), bytes);
        if (y < top + span - 1) continue;
        const int start = y - span + 1;
        int changes = 0;
        for (int i = start; i < y; ++i) changes += rows[i] != rows[i+1];
        if (changes < 3) continue;
        auto& run = runs[hashBytes(rows.data() + start, span * sizeof(Hash))];
        auto& position = before ? run.before : run.after;
        position = position == -1 ? start : -2;
    }
}

// Use only textured strips unique in both images. A reverse alignment or
// competing periodic strip is ambiguous, even when the forward match is longer.
int locate(View old, View next, int top, int end, int bytes, bool& exact) {
    const int minimum = std::max(12, next.height / 8);
    if (end - top < minimum) return -1;
    Anchors runs;
    runs.reserve(static_cast<std::size_t>(end - top) * 2);
    anchors(old, top, end, bytes, true, runs);
    anchors(next, top, end, bytes, false, runs);
    std::unordered_map<int,int> candidates;
    for (const auto& [key, run] : runs) {
        if (run.before < 0 || run.after < 0 || run.before == run.after) continue;
        const auto distance = run.before - run.after;
        if (end-top-std::abs(distance)>=minimum) ++candidates[distance];
    }
    // A recurring word or icon can cast a stray vote in the opposite
    // direction. Only a second verified alignment is actually ambiguous.
    if (candidates.size()>64) return -1;
    int delta=0;
    for (auto [shift,votes]:candidates) {
        if (votes<4) continue;
        if (shift<0) {
            if (verify(next,old,top,end,-shift,bytes)) return -1;
        } else {
            bool same=false;
            if (!verify(old,next,top,end,shift,bytes,&same)) continue;
            if (delta) return -1;
            delta=shift;
            exact=same;
        }
    }
    return delta;
}
// A second path for composited pages. Tracking horizontal edge energy, rather
// than the absolute shade of the background, tolerates hover tints and a
// change of subpixel sampling phase. The profile only proposes an offset.
// Confirm it with actual pixels before removing any part of the document.
struct Profile {
    __m128i energy{};
    int total{};
};
using Profiles = std::vector<Profile>;

Profiles profiles(View view, int top, int end, int width) {
    Profiles rows(end);
    for (int y = top; y < end; ++y) {
        const auto* row = view.row(y);
        unsigned char cells[16]{};
        for (int i = 0; i < 16; ++i) {
            const int left = width * i / 16, right = width * (i + 1) / 16;
            int energy = 0;
            for (int x = left + 2; x < right; x += 2) {
                const int difference = std::abs(row[4*x+1] - row[4*x-7]);
                if (difference > 8) energy += difference;
            }
            cells[i] = static_cast<unsigned char>(std::min(255, energy * 4 / (right - left)));
            rows[y].total += cells[i];
        }
        rows[y].energy = _mm_loadu_si128(reinterpret_cast<const __m128i*>(cells));
    }
    return rows;
}

double cost(const Profiles& old, const Profiles& page, int top, int end, int delta) {
    const int first = top + std::max(0, -delta);
    const int last = end - std::max(0, delta);
    int samples = 0, signal = 0;
    auto errors = _mm_setzero_si128();
    const int step = 1 + (last - first) / 180;
    for (int y = first; y < last; y += step) {
        const auto& a = old[y + delta];
        const auto& b = page[y];
        const int energy = a.total + b.total;
        if (energy < 48) continue;
        ++samples;
        signal += energy;
        errors = _mm_add_epi64(errors, _mm_sad_epu8(a.energy, b.energy));
    }
    if (samples < 12 || signal < 2304) return 1;
    const int error = _mm_cvtsi128_si32(errors) + _mm_cvtsi128_si32(_mm_srli_si128(errors, 8));
    return static_cast<double>(error) / signal;
}

struct Fit { int shift = -1; double residual = 0; };

Fit confirmPixels(View old, View page, int top, int end, int width, int delta) {
    // A global offset must explain the contours, not just align the text
    // baselines. Estimate its fractional remainder from both adjacent rows.
    int64_t error = 0, prev = 0, next = 0, texture = 0;
    int bands = 0, lastTint = -2;
    const int step = std::max(1, width / 950);
    for (int y = top + 1; y < end - delta - 1; ++y) {
        auto a = old.row(y + delta), b = page.row(y);
        int med[9]{};
        for (int i = 0; i < 9; ++i) {
            const int p = 4 * (width * (2*i + 1) / 18) + 1;
            med[i] = b[p] - a[p];
        }
        std::sort(std::begin(med), std::end(med));
        const int bias = std::abs(med[4]) <= 56 ? med[4] : 0;
        if (std::abs(bias) > 6) {
            if (lastTint + 1 != y && ++bands > 4) return {};
            lastTint = y;
        }
        int bad = 0;
        for (int x = 0; x < width; x += step) {
            const int p = 4*x + 1;
            const int current = a[p];
            const int prior = a[p-old.stride], following = a[p+old.stride];
            const int incoming = b[p] - bias;
            const int difference = std::abs(current - incoming);
            error += difference;
            prev += std::abs(prior - incoming);
            next += std::abs(following - incoming);
            texture += std::abs(following - current) + std::abs(b[p+page.stride] - b[p]);
            // Half-pixel motion can make a gray antialiased sample differ
            // from BOTH black and white endpoints. Check the interpolation
            // interval, in both directions, instead of the nearest endpoint.
            if (difference > 80 &&
                (incoming + 64 < std::min({prior,current,following}) ||
                 incoming - 64 > std::max({prior,current,following}))) {
                const int upper = b[p-page.stride] - bias, lower = b[p+page.stride] - bias;
                if (current + 64 < std::min({upper,incoming,lower}) ||
                    current - 64 > std::max({upper,incoming,lower})) ++bad;
            }
        }
        if (bad > width / (80 * step)) return {};
    }
    if (texture < 8192 || 100 * error > 36 * texture || !prev || !next) return {};
    const double slope = static_cast<double>(prev - next) / static_cast<double>(prev + next);
    const double magnitude = 2.0 * static_cast<double>(error) / static_cast<double>(texture);
    // The signed difference of neighboring costs underestimates the motion
    // of thin strokes. The ratio of the residual to their contrast slightly
    // overestimates it after interpolation. Combine both only on moving rows.
    const double phase = std::abs(slope) < .025 ? 0 :
        .5 * (slope + std::copysign(magnitude, slope));
    return {delta, std::clamp(phase, -0.65, 0.65)};
}

Fit smooth(View old, View next, int top, int end, int width) {
    if (width < 128 || end - top < 56) return {};
    const int minimum = std::max(48, next.height / 9);
    const int maxShift = end - top - minimum;
    if (maxShift <= 0) return {};
    const auto before = profiles(old, top, end, width);
    const auto after = profiles(next, top, end, width);
    std::vector<double> scores(2*maxShift + 1);
    int best = -maxShift;
    for (int d = -maxShift; d <= maxShift; ++d) {
        scores[d + maxShift] = cost(before, after, top, end, d);
        if (scores[d + maxShift] < scores[best + maxShift]) best = d;
    }
    const auto score = scores[best + maxShift];
    if (score > 0.27) return {};
    Fit fit;
    int alternatives = 0;
    for (int d = -maxShift; d <= maxShift; ++d) {
        const int offset = d + maxShift;
        if (scores[offset] >= 1.22 * score + .035 ||
            (d > -maxShift && scores[offset] > scores[offset-1]) ||
            (d < maxShift && scores[offset] >= scores[offset+1])) continue;
        if (++alternatives > 8) return {};
        const auto candidate = d < 0 ? confirmPixels(next, old, top, end, width, -d)
                                     : confirmPixels(old, next, top, end, width, d);
        if (candidate.shift < 0) continue;
        if (d < 0 || fit.shift >= 0) return {};
        fit = candidate;
    }
    return fit;
}

// When whole rows cannot line up (for example, the conversation list next
// to a moving message pane), sample the changing parts of the selection.
// A stationary panel must not outvote text moving in a narrower column.
constexpr int probes=48;
struct PointSample {
    int x=0, channel=0, strength=0;
};
struct Levels { __m128i lanes[probes/16]; };
struct Scanline {
    Levels first, second;
    int activity=0;
};
struct Motion {
    Fit fit;
    int seam=0, contentTop=0;
};
int distance(const Levels& a,const Levels& b) noexcept {
    auto sum=_mm_setzero_si128();
    for (int i=0;i<probes/16;++i)
        sum=_mm_add_epi64(sum,_mm_sad_epu8(a.lanes[i],b.lanes[i]));
    return _mm_cvtsi128_si32(sum)+_mm_cvtsi128_si32(_mm_srli_si128(sum,8));
}

struct Samples {
    int first=0,last=0;
    std::vector<Scanline> rows;
    int left=0,right=0;

    bool measure(View old,View page,int begin,int end,int width,int previousSeam) {
        if (end-begin<64 || width<64) return false;
        const int inspectFrom=std::clamp(previousSeam,begin,end-48);
        const int step=std::max(1,(end-inspectFrom)/116);
        std::vector<PointSample> moving;
        const int stride=std::max(1,width/640);
        for (int x=0;x<width;x+=stride) {
            int count=0, channels[3]{};
            for (int y=inspectFrom;y<end;y+=step) {
                const auto* a=old.row(y)+4*x;
                const auto* b=page.row(y)+4*x;
                const int db=std::abs(a[0]-b[0]),dg=std::abs(a[1]-b[1]),dr=std::abs(a[2]-b[2]);
                if (std::max({db,dg,dr})<12) continue;
                ++count;
                channels[0]+=db; channels[1]+=dg; channels[2]+=dr;
            }
            if (count<std::max(4,(end-inspectFrom)/(step*16))) continue;
            int channel=channels[0]>channels[1]?0:1;
            if (channels[2]>channels[channel]) channel=2;
            moving.push_back({x,channel,channels[channel]});
        }
        if (moving.size()<24) return false;
        left=moving.front().x;
        right=std::min(width,moving.back().x+stride);
        if (right-left<40) return false;
        // Spread probes by active-column quantile, not raw screen width.
        // Favour the most informative channel in each small neighborhood.
        int offsets[probes]{};
        for (int i=0;i<probes;++i) {
            const auto lo=moving.size()*i/probes;
            const auto hi=moving.size()*(i+1)/probes;
            auto best=lo;
            for (std::size_t j=lo+1;j<hi;++j)
                if (moving[j].strength>moving[best].strength) best=j;
            offsets[i]=4*moving[best].x+moving[best].channel;
        }
        rows.resize(end);
        first=end;
        last=begin;
        int coverage=0;
        for (int y=begin;y<end;++y) {
            auto& row=rows[y];
            auto* a=reinterpret_cast<unsigned char*>(&row.first);
            auto* b=reinterpret_cast<unsigned char*>(&row.second);
            auto before=old.row(y),after=page.row(y);
            for (int i=0;i<probes;++i) {
                a[i]=before[offsets[i]];
                b[i]=after[offsets[i]];
            }
            row.activity=distance(row.first,row.second);
            if (row.activity>=probes*6) {
                first=std::min(first,y);
                last=y+1;
                ++coverage;
            }
        }
        return coverage>=16 && last-first>=std::max(48,(end-begin)/4);
    }

    double score(int delta) const {
        const int begin=first+std::max(-delta,0),end=last-std::max(delta,0);
        const int step=1+(end-begin)/175;
        int error=0,signal=0,count=0;
        for (int y=begin;y<end;y+=step) {
            const auto& a=rows[y+delta];
            const auto& b=rows[y];
            const int activity=a.activity+b.activity;
            if (activity<probes*5) continue;
            // Bound the influence of a bright tooltip or an animated clock.
            signal+=std::min(activity,probes*160);
            error+=std::min(distance(a.first,b.second),probes*80);
            ++count;
        }
        if (count<10 || signal<probes*300) return 2;
        return 2.*error/signal;
    }
};

// Verify distributed support against the real color channels. No bitmap is
// discarded on the basis of a thin row vector or a single animated object.
Motion verifyMotion(View old,View page,const Samples& samples,int delta) {
    constexpr int columns=12;
    struct Cell {
        int error=0,signal=0,gradient=0,prev=0,next=0;
    };
    const int first=samples.first, last=samples.last-delta;
    const int width=samples.right-samples.left;
    const int step=std::max(1,width/450);
    if (last-first<44) return {};
    int64_t signal=0,accepted=0,prev=0,next=0,error=0,texture=0;
    int groups=0,firstMatch=last,lastMatch=first,changes=0,seam=first,isolated=0;
    unsigned support=0;
    double costBest=1.e30;
    const int band=std::clamp((last-first)/14,10,36);
    for (int start=first+1;start<last-1;start+=band) {
        Cell cells[columns]{};
        const auto finish=std::min(last-1,start+band);
        int agreed=0;
        for (int y=start;y<finish;++y) {
            auto a=old.row(y+delta),b=page.row(y);
            auto oldDirect=old.row(y),newDirect=page.row(y+delta);
            int difference=0,edge=0;
            for (int x=0;x<width;x+=step) {
                auto& cell=cells[(columns*x)/width];
                const int i=4*(samples.left+x);
                // Score every channel at nearby positions. Color-only
                // scrolling remains detectable even with constant green.
                for (int channel=0;channel<3;++channel) {
                    const int k=i+channel;
                    int u=a[k],v=b[k];
                    const int change=std::abs(oldDirect[k]-v)+std::abs(newDirect[k]-u);
                    if (change<8 && std::abs(u-v)<8) continue;
                    const int d=std::abs(u-v);
                    isolated+=d>72;
                    const int gradient=std::abs(u-a[k+old.stride])+std::abs(v-b[k+old.stride]);
                    cell.signal+=change;
                    cell.error+=d;
                    cell.prev+=std::abs(a[k-old.stride]-v);
                    cell.next+=std::abs(a[k+old.stride]-v);
                    cell.gradient+=gradient;
                    difference+=d;
                    edge+=gradient;
                }
            }
            if (difference) ++changes;
            // Prefer an early low-error row in a blank gap. A small amount
            // of overlap on both sides avoids cutting through pinned bars.
            const int inset=std::min(12,(last-first)/6);
            if (y>=first+inset && y<=last-inset) {
                const auto cost=double(difference)*8+edge+double(y-first)*width/80.;
                if (cost<costBest) {costBest=cost;seam=y;}
            }
        }
        for (int c=0;c<columns;++c) {
            const auto& cell=cells[c];
            if (cell.signal<600 || cell.gradient<256) continue;
            signal+=cell.signal;
            if (cell.error*100LL>cell.signal*33LL ||
                (cell.error*100LL>cell.gradient*40LL && cell.error*100LL>cell.signal*26LL)) continue;
            ++agreed;
            support|=1u<<c;
            accepted+=cell.signal;
            prev+=cell.prev; next+=cell.next;
            error+=cell.error;
            texture+=cell.gradient;
        }
        if (agreed) {
            ++groups;
            firstMatch=std::min(firstMatch,start);
            lastMatch=finish;
        }
    }
    if (groups<3 || std::popcount(support)<3 || lastMatch-firstMatch<(last-first)/3 ||
        accepted<16000 || accepted*100 < signal*86 || texture<8000 || !prev || !next) return {};
    // A single changed pixel inside an otherwise identical match is not
    // sufficient reason to override the strict clean-overlap checks.
    if ((changes>0 && changes<=3) || (isolated>0 && isolated<=6)) return {};
    const auto slope=static_cast<double>(prev-next)/static_cast<double>(prev+next);
    const auto ratio=2.*static_cast<double>(error)/static_cast<double>(texture);
    const auto residual=std::abs(slope)<.025 || ratio<.04 ? 0 :
        .5*(std::clamp(slope,-ratio*1.25,ratio*1.25)+std::copysign(ratio,slope));
    return {{delta,std::clamp(residual,-.65,.65)},seam,first};
}

Motion track(View old,View page,int begin,int end,int width,int previousSeam) {
    Samples samples;
    if (!samples.measure(old,page,begin,end,width,previousSeam)) return {};
    const int extent=samples.last-samples.first;
    const int radius=extent-std::max(48,extent/10);
    if (radius<=0) return {};
    std::vector<double> costs(2*radius+1);
    double best=2;
    for (int delta=-radius;delta<=radius;++delta) {
        auto& cost=costs[radius+delta];
        cost=samples.score(delta);
        best=std::min(best,cost);
    }
    if (best>.62) return {};
    Motion found;
    int attempts=0;
    for (int delta=-radius;delta<=radius;++delta) {
        const auto i=radius+delta;
        if (costs[i]>best*1.15+.045 ||
            (delta>-radius && costs[i]>costs[i-1]) ||
            (delta<radius && costs[i]>=costs[i+1])) continue;
        if (++attempts>6) return {};
        const auto candidate=delta<0 ? verifyMotion(page,old,samples,-delta) :
                                       verifyMotion(old,page,samples,delta);
        if (candidate.fit.shift<0) continue;
        if (delta<=0 || found.fit.shift>=0) return {};
        found=candidate;
    }
    return found;
}
}

Stitch stitch(Frame& full, const Frame& next) noexcept {
    StitchState state;
    return stitch(full, next, state);
}

Stitch stitch(Frame& full, const Frame& next, StitchState& state) noexcept {
    try {
        if (limit(next.width, next.height) || limit(full.width, full.height)) return Stitch::Limit;
        if (!valid(next)) return Stitch::Retry;
        if (full.bgra.empty() && !full.width && !full.height) {
            full = next;
            state = {};
            return Stitch::Added;
        }
        if (!valid(full) || full.width != next.width || full.height < next.height) return Stitch::Retry;
        const int h = next.height, stride = next.width * 4;
        const int base = full.height - h;
        const View old{full.bgra.data() + base * stride, stride, h};
        const View page{next.bgra.data(), stride, h};
        if (!std::memcmp(old.bytes, page.bytes, next.bgra.size())) return Stitch::Same;
        if (state.width==next.width && state.total==full.height && state.height && state.height!=h)
            return Stitch::Retry;
        const bool continuing=state.width==next.width && state.height==h && state.total==full.height &&
            state.seam>=0 && state.seam<h && state.contentTop>=0 && state.contentTop<h &&
            std::isfinite(state.fraction) && std::abs(state.fraction)<=.5;
        if (continuing && state.seam>0 && state.seam<h) {
            const auto offset=static_cast<std::size_t>(state.seam)*stride;
            if (hashBytes(page.bytes,offset)==state.prefix &&
                !std::memcmp(old.bytes+offset,page.bytes+offset,next.bgra.size()-offset)) return Stitch::Same;
        }
        auto a = scrollbar(old), b = scrollbar(page);
        const int gutter = a.width && a.width == b.width && a.margin == b.margin &&
            a.track == b.track && a.thumb == b.thumb && a.length == b.length && a.top <= b.top ? a.width : 0;
        const int bytes = stride - gutter * 4;
        int top = 0, end = h;
        // After the first join the only copy of the sticky header lives at
        // the very beginning. The footer remains at the tail of the image.
        while (top < (base ? h/3 : h) && !std::memcmp(full.bgra.data() + top * stride, page.row(top), bytes)) ++top;
        while (end > top && !std::memcmp(old.row(end-1), page.row(end-1), bytes)) --end;
        if (top == end) return Stitch::Same;
        const bool preferTracking=continuing && state.tracked;
        bool exact=false;
        int delta = preferTracking?0:locate(old, page, top, end, bytes,exact);
        double fraction = continuing ? state.fraction : 0;
        int seam=top;
        int contentTop=continuing?state.contentTop:0;
        bool tracked=false;
        if (delta <= 0) {
            exact=false;
            if (verify(old, page, top, h, 0, bytes)) return Stitch::Same;
            if (localRefresh(old,page,continuing?state.seam:0)) return Stitch::Same;
            if (delta<0) return Stitch::Retry;
            // A rounded scrollbar or a fading thumb is not a solid rectangle.
            const int body = next.width - std::min(24, next.width/14);
            while (top < h/3 && !std::memcmp(full.bgra.data() + top*stride, page.row(top), body*4)) ++top;
            while (end > top && !std::memcmp(old.row(end-1), page.row(end-1), body*4)) --end;
            if (end <= top) return Stitch::Same;
            auto fit = preferTracking ? Fit{} : smooth(old, page, top, end, body);
            seam=top;
            // A fixed rail can bias the subpixel fit toward zero. Check
            // moving columns before treating a one-pixel step as stationary.
            const bool roundsToZero=fit.shift>0 && fit.shift+fit.residual+fraction<.5;
            if (fit.shift<=0 || roundsToZero || (fit.residual==0 && !verify(old,page,top,end,fit.shift,body*4))) {
                const auto motion=track(old,page,std::max(contentTop,top),end,body,continuing?state.seam:0);
                if (motion.fit.shift<0) return roundsToZero ? Stitch::Same : Stitch::Retry;
                fit=motion.fit;
                seam=motion.seam;
                tracked=true;
                if (!contentTop) contentTop=motion.contentTop;
            }
            const double distance = fit.shift + fit.residual + fraction;
            delta = static_cast<int>(std::round(distance));
            if (delta <= 0) return Stitch::Same;
            fraction = distance - delta;
        }
        const int height = full.height + delta;
        if (limit(full.width, height)) return Stitch::Limit;
        // A byte-verified overlap is already in place. Only copy the new
        // strip and footer in that case. Otherwise repaint from the seam.
        if (seam<0 || seam>=h || seam+delta>h) return Stitch::Retry;
        full.bgra.resize(static_cast<std::size_t>(height) * stride);
        const int copyFrom=exact?end-delta:seam;
        std::memcpy(full.bgra.data() + (base + delta + copyFrom) * stride,
            page.row(copyFrom), static_cast<std::size_t>(h - copyFrom) * stride);
        if (gutter) {
            // Keep just one thumb in the tail viewport for the next match.
            for (int y = 0; y < delta; ++y)
                for (int x = 0; x < gutter - b.margin; ++x)
                    std::memcpy(full.bgra.data() + (base + y)*stride + bytes + x*4, &b.track, 4);
            for (int y = 0; y < h; ++y)
                std::memcpy(full.bgra.data() + (base + delta + y)*stride + bytes,
                    page.row(y) + bytes, gutter * 4);
        }
        full.height = height;
        state={fraction,next.width,h,height,seam,contentTop,seam?
            hashBytes(page.bytes,static_cast<std::size_t>(seam)*stride):0,tracked};
        return Stitch::Added;
    } catch (...) { return Stitch::Limit; }
}
}
