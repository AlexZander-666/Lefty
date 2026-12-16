#include "../app/pixels.h"
#include <cstdio>
int main() {
    using namespace lefty::pixels;
    Frame g{std::vector<unsigned char>(96*180*4),96,180};
    Overlay layer;
    if (&layer.image(g)!=&g) return 2;
    Mark cover{'X',{{0,0},{95,179}},{}};
    mark(layer.edit(g),cover);
    if (layer.image(g).bgra==g.bgra || g.bgra.front()) return 3;
    auto masked=layer.image(g).bgra;
    mark(layer.edit(g),{'N',{{0,0}},{},0xffee4240,4,256});
    if (layer.image(g).bgra==masked) return 4;
    layer.replay(g,{cover});
    if (layer.image(g).bgra!=masked) return 5;
    layer.replay(g,{});
    if (&layer.image(g)!=&g) return 6;
    mark(layer.edit(g),cover);
    if (layer.image(g).bgra!=masked) return 7;
    mark(g,{'X',{{0,0},{95,179}},{}});
    int missed=0;
    for (size_t i=0;i<g.bgra.size();i+=4) if (!g.bgra[i]) ++missed;
    std::printf("Uncovered pixels: %d\n",missed);
    return missed?1:0;
}
