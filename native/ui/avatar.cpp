#include "avatar.h"
#include "pet_bank.h"
#include "pet_labels.h"
#include "tour.h"
#include "looks.h"
#include "portrait_store.h"
#include <windows.h>
#include <windowsx.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <commctrl.h>
#include <wincodec.h>
#include <wrl/client.h>
#include <algorithm>
#include <array>
#include <cstdint>
#include <cmath>
#include <numbers>
#include <random>
#include <vector>
#ifdef LEFTY_UI_TESTS
#include <cstdio>
#endif

#pragma comment(lib, "windowscodecs")
#pragma comment(lib, "ole32")
#pragma comment(lib, "shell32")
#pragma comment(lib, "uuid")

namespace lefty::ui {
namespace {
using Microsoft::WRL::ComPtr;
using Pixel = uint32_t;
using Portrait = std::vector<Pixel>;
constexpr Pixel ink = 0xff353535, accent = 0xffffffff, shade = 0xffcecece;
constexpr int side = 256;
struct Band { int l,t,r,b; Pixel color; };
// Pixel bands from the project's original TypingAvatar.Lefty.cs. No external artwork.
constexpr Band bolt[] = {
        {563,303,860,341,ink},
        {522,338,890,415,ink},
        {482,398,853,459,ink},
        {443,451,815,499,ink},
        {443,492,786,536,ink},
        {404,508,750,566,ink},
        {365,560,735,604,ink},
        {365,566,978,663,ink},
        {329,603,1013,663,ink},
        {295,652,977,707,ink},
        {263,707,942,745,ink},
        {263,745,904,789,ink},
        {232,762,865,827,ink},
        {266,826,830,860,ink},
        {371,846,830,871,ink},
        {371,868,788,908,ink},
        {338,897,747,943,ink},
        {371,934,708,967,ink},
        {574,341,851,413,accent},
        {547,381,810,455,accent},
        {523,417,774,492,accent},
        {485,453,745,533,accent},
        {449,509,706,599,accent},
        {410,562,706,604,accent},
        {410,599,971,659,accent},
        {372,604,933,703,accent},
        {335,653,902,741,accent},
        {304,709,861,785,accent},
        {275,759,820,827,accent},
        {418,823,786,866,accent},
        {418,857,745,900,accent},
        {385,893,702,937,accent},
        {275,797,445,826,shade},
        {418,823,445,845,shade},
        {385,904,702,937,shade},
        {406,956,516,1022,ink},
        {600,956,708,1022,ink},
        {439,961,482,1000,accent},
        {632,961,675,1000,accent},
};

constexpr Pixel gray=0xff969696;
constexpr Pixel tones[]={accent,0xffe2e2e2,0xffc9c9c9,0xffb2b2b2,0xff949494};
enum class Outfit { Plain,Santa,Spring,Scarf,Detective,Scholar,Night,Crown,Headphones };
enum class Move { Rest,Nap,Sip,Peek,Doodle,Read,Spark,Stretch,Snow,Watch,Hop,
                  Flip,Headstand,Box,Sneeze,Battery,Ride,Skate,Fly };
constexpr double pi=std::numbers::pi_v<double>;
int integer(double value) { return static_cast<int>(std::lround(value)); }
double ease(double value) {
    value=std::clamp(value,0.,1.);
    return value*value*(3-2*value);
}
bool travels(Move move) {
    return move==Move::Hop || move==Move::Ride || move==Move::Skate || move==Move::Fly;
}
Move chooseMove(Move previous, unsigned value) {
    constexpr auto count=static_cast<unsigned>(Move::Fly);
    auto exclude=static_cast<unsigned>(previous);
    if (!exclude || exclude>count) return static_cast<Move>(1+value%count);
    auto selected=1+value%(count-1);
    return static_cast<Move>(selected>=exclude?selected+1:selected);
}
// Home and work areas use physical coordinates, including negative monitors.
POINT travelPosition(RECT home,RECT area,double time,Move move) {
    double width=home.right-home.left,height=home.bottom-home.top;
    double left=home.left-area.left,right=area.right-home.right,up=home.top-area.top,down=area.bottom-home.bottom;
    POINT pt{home.left,home.top};
    if (time<=.07 || time>=.93 || std::min({left,right,up,down})<0) return pt;
    double sign=right>left?1.:-1.;
    if (move==Move::Hop) {
        double distance=std::min(width*1.55,std::max(left,right))*sign;
        double jump=up>height*.4?-std::min(up,height*1.16):std::min(down,height*.88);
        auto arc=[&](double start,double end,double from,double to,double scale) {
            double t=std::clamp((time-start)/(end-start),0.,1.);
            pt.x+=integer(distance*(from+t*(to-from)));
            pt.y+=integer(jump*scale*4*t*(1-t));
        };
        if (time<.46) arc(.10,.40,0,1,1);
        else if (time<.74) arc(.46,.68,1,.55,.65);
        else arc(.74,.93,.55,0,.46);
        return pt;
    }
    auto t=(time-.07)/.86;
    double reach=std::min(std::max(left,right)*.92,(area.right-area.left)*.64)*sign;
    pt.x+=integer(reach*(.5-.5*std::cos(2*pi*t)));
    if (move==Move::Fly) {
        double altitude=std::min(std::max(up,down)*.9,(area.bottom-area.top)*.52)*(up>down?-1.:1.);
        pt.y+=integer(altitude*std::sin(pi*t)*(.68+.32*std::sin(2*pi*t)));
    } else {
        double bounce=std::min(height*.12,up);
        pt.y-=integer(bounce*(move==Move::Skate?std::max(0.,1-std::pow((t-.5)/.16,2)):std::abs(std::sin(8*pi*t))));
    }
    return pt;
}
struct Pose {
    const looks::Image* accessory{};
    const looks::Image* extraAction{};
    int x{}, y{}, lift{}, strike{}, heart{};
    Move move{};
    int frame{};
    int direction{1};
    bool blink{};
    bool operator==(const Pose&) const = default;
};
// User-requested gestures still have a visible result under reduced motion.
// Hold one representative pose with no tween, window travel, or idle timer.
constexpr UINT_PTR stillTimer=2;
constexpr UINT stillHoldMs=2000;
Pose stillPose(Move action) {
    Pose p{};
    p.move=action;
    p.frame=action>=Move::Flip?44:10;
    if (action==Move::Sneeze) p.frame=46;
    if (action==Move::Battery || action==Move::Headstand) p.frame=60;
    if (action==Move::Fly) p.frame=34;
    if (action==Move::Hop) p.lift=110;
    if (action==Move::Nap) p.blink=true;
    if (action==Move::Peek) p.x=32;
    return p;
}
struct Sprite {
    Pixel* data;
    int width, height;
    int verticalShift{};
    struct BodyTransform {
        double cx{},cy{},sx{},sy{},cosine{},sine{};
    } transform{};
    void local(double sx,double sy,double floor,double degrees=0,double sway=0) {
        double angle=degrees*pi/180;
        transform={624+sway,floor-422*sy,sx,sy,std::cos(angle),std::sin(angle)};
    }
    void transformed(int x,int y,int r,int b,Pixel color) {
        // Rasterize each actual pixel-art band against its local origin.
        // Geometry for feet, hats, eyes and hands shares one body pivot.
        const auto& f=transform;
        double u=((x+r)*.5-624)*f.sx,v=((y+b)*.5-600)*f.sy;
        double cx=f.cx+u*f.cosine-v*f.sine,cy=f.cy+u*f.sine+v*f.cosine;
        double halfWidth=(r-x)*.5*f.sx,halfHeight=(b-y)*.5*f.sy;
        double dx=std::abs(f.cosine)*halfWidth+std::abs(f.sine)*halfHeight;
        double dy=std::abs(f.sine)*halfWidth+std::abs(f.cosine)*halfHeight;
        double unit=1248./width;
        int u0=std::max(0,integer((cx-dx)/unit)-1),u1=std::min(width,integer((cx+dx)/unit)+1);
        int v0=std::max(0,integer((cy-dy)/unit)-1),v1=std::min(height,integer((cy+dy)/unit)+1);
        for (int j=v0;j<v1;++j) for (int i=u0;i<u1;++i) {
            double a=(i+.5)*unit-cx,d=(j+.5)*unit-cy;
            if (std::abs(a*f.cosine+d*f.sine)<=halfWidth &&
                std::abs(d*f.cosine-a*f.sine)<=halfHeight) data[j*width+i]=color;
        }
    }
    int px(int v) const { return MulDiv(v,width,1248); }
    void box(int x, int y, int r, int b, Pixel color) {
        if (r<=x || b<=y) return;
        if (transform.sx>0) { transformed(x,y,r,b,color); return; }
        auto from = std::clamp(px(x),0,width), to = std::clamp(px(r),0,width);
        for (int j = std::max(0,px(y-verticalShift)); j < std::min(px(b-verticalShift),height); ++j)
            std::fill(data+j*width+from, data+j*width+to, color);
    }

    template<size_t N>
    void stamp(int x, int y, int n, const char* const (&rows)[N]) {
        for (auto row : rows) {
            for (int i=0; row[i]; ++i) {
                Pixel value{};
                switch(row[i]) {
                    case '#': value=ink; break;
                    case 'W': value=accent; break;
                    case 'm': value=gray; break;
                    case 's': value=shade; break;
                    case 'r': value=0xffcb3342; break;
                    case 'g': value=0xfff5c146; break;
                    default: continue;
                }
                box(x+i*n,y,x+(i+1)*n,y+n,value);
            }
            y+=n;
        }
    }
    void hand(int x, int y) {
        box(x-53,y-49,x+53,y+49,ink);
        box(x-30,y-26,x+30,y+26,accent);
    }
    static constexpr const char* Santa[] = {
        "........########....",
        "......##rrrrrrrr#...",
        ".....#rrrrrrrrrrr#..",
        "....#rrrrrrrrr##rr#.",
        "...#rrrrrrrrrr#.###.",
        "..#rrrrrrrrrrr##WWW#",
        ".###############WWW#",
        "#WWWWWWWWWWWWWW#sss#",
        "#ssssssssssssss####.",
        ".##############....."
    };
    static constexpr const char* Spring[] = {
        ".......###.......",
        "......#ggg#......",
        "....#########....",
        "..##rr#rrr#rr##..",
        ".#rrr#rrrrr#rrr#.",
        ".#rrr#rrrrr#rrr#.",
        "#################",
        "#gggggg###gggggg#",
        "#rrrrr#ggg#rrrrr#",
        "#################"
    };
    static constexpr const char* Knot[] = {
        "..g..",".rgr.","rg#gr",".rgr.","..g..",".r.r.",".r.r."
    };
    static constexpr const char* Detective[] = {
        "......####......",
        "....##ssss##....",
        "...#mmWmmWmm#...",
        "..#WWmWWWWmWW#..",
        "..#mmWmmWmmWm#..",
        ".#sssWssWssWs#..",
        "################",
        "#mmmmmmmm#ssss#.",
        ".########.####.."
    };
    static constexpr const char* Scholar[] = {
        ".........####.........",
        "......###mmmm###......",
        "...###mmmmmmmmmm###...",
        "###mmmmmmmWWmmmmmmm###",
        "..###mmmmmmmssssssss#.",
        "....###mmmmmm###....#.",
        ".....##########.....#.",
        ".....#mmmmmmmm#....###",
        ".....##########....#s#",
        "...................#s#"
    };
    static constexpr const char* Night[] = {
        "....##########......",
        "...#ss#mmssmmm##....",
        "..#ss#mmssmmssmm#...",
        ".#ss#mmssmmss##mm#..",
        ".#s#mmssmmssm#.##m#.",
        "#s#mmssmmssmm#...##.",
        "###############..##.",
        "#WWWWWWWWWWWWW#.#WW#",
        "###############.#ss#",
        ".................##."
    };
    static constexpr const char* Crown[] = {
        ".......##.......",
        "##....#WW#....##",
        "#W#...#WW#...#W#",
        "#WW#.#WWWW#.#WW#",
        "#WWW#WWWWWW#WWW#",
        ".#WWWWmmWWWWWW#.",
        ".#ssssmmssssss#.",
        ".##############."
    };
    static constexpr const char* Scarf[] = {
        ".....###################",
        "....#msmmsmmsmmsmmsmmsm#",
        "....#msmmsmmsmmsmmsmmsm#",
        "...####################.",
        "..#msmm#................",
        ".#msmm#.................",
        "#msmm#..................",
        ".####..................."
    };
    static constexpr const char* EarPad[] = {
        ".###.","#mmm#","#Wsm#","#Wsm#","#Wsm#","#mmm#",".###."
    };
    static constexpr const char* Zed[] = {"#######","#WWWWW#","####W##","..#W#..",".#W###.","#WWWWW#","#######"};
    static constexpr const char* Flash[] = {"...##..","..#W#..",".#WW#..","#WWWWW#","..#WW#.","..#W#..","..##..."};
    static constexpr const char* Flake[] = {"..#..",".#W#.","#WWW#",".#W#.","..#.."};
    void dress(Outfit costume) {
        switch (costume)
        {
            case Outfit::Plain: break;
            case Outfit::Santa: stamp(535,175,18,Santa); break;
            case Outfit::Spring:
                stamp(533,171,20,Spring);
                stamp(808,359,14,Knot);
                break;
            case Outfit::Scarf: stamp(272,798,22,Scarf); break;
            case Outfit::Detective: stamp(471,177,22,Detective); break;
            case Outfit::Scholar: stamp(466,181,22,Scholar); break;
            case Outfit::Night: stamp(536,171,20,Night); break;
            case Outfit::Crown: stamp(535,178,22,Crown); break;
            case Outfit::Headphones:
                box(506,232,857,269,ink);
                box(450,267,526,306,ink);
                box(835,267,903,306,ink);
                box(416,305,458,382,ink);
                box(387,378,425,627,ink);
                box(896,301,932,631,ink);
                stamp(324,588,24,EarPad);
                stamp(860,588,24,EarPad);
                break;
        }
    }
    void gesture(Move move, int frame, int bob) {
        const int lift=std::min({3,frame+1,24-frame});
        const int pulse=frame%3;
        switch (move)
        {
            case Move::Rest: break;
            case Move::Nap:
                stamp(246,383-22*(frame/2%4),20,Zed);
                if (frame%8 >= 4) stamp(151,248,12,Zed);
                break;
            case Move::Sip:
            {
                int top = 886-30*lift;
                box(240,top,428,top+188,ink);
                box(266,top+21,402,top+165,accent);
                box(266,top+65,402,top+165,gray);
                box(222,top,446,top+24,ink);
                box(358,top-26,380,top+38,ink);
                box(358,top-26,590,top-7,ink);
                if (lift == 3) box(309,top+125-22*pulse,332,top+143-22*pulse,accent);
                hand(247,top+94);
                break;
            }
            case Move::Peek:
            {
                int edge = 136+46*lift;
                box(119,498,edge,1022,ink);
                box(143,519,edge-21,1000,shade);
                hand(edge,729+12*pulse);
                break;
            }
            case Move::Doodle:
            {
                box(330,871,923,1020,ink);
                box(353,893,900,999,accent);
                int strokes = std::clamp(frame-3,0,12);
                for (int i = 0; i <= strokes; i++)
                {
                    int y = 923+(i/2%2)*23;
                    box(401+28*i,y,429+28*i,y+23,gray);
                }
                int x = 401+28*strokes, tip = 923+(strokes/2%2)*23 - (3-lift)*12;
                for (int j = 0; j < 5; j++)
                {
                    box(x+j*21,tip-j*21,x+41+j*21,tip+42-j*21,ink);
                    box(x+10+j*21,tip+9-j*21,x+31+j*21,tip+30-j*21,shade);
                }
                box(x,tip,x+23,tip+23,0xff000000);
                hand(x+101,tip-82);
                break;
            }
            case Move::Read:
            {
                int y = 872-22*lift;
                box(331,y,875,y+198,ink);
                box(354,y+22,589,y+170,accent);
                box(615,y+22,852,y+170,accent);
                for (int i = 0; i < 3; ++i)
                {
                    int row = y+48+i*36;
                    box(377,row,538+(i%2)*23,row+15,gray);
                    box(642,row,791+(i%2)*23,row+15,gray);
                }
                int page = 821-35*(frame%7);
                box(page,y+18,page+20,y+167,shade);
                hand(329,y+119);
                hand(874,y+119);
                break;
            }
            case Move::Spark:
                stamp(195,435-40*pulse,15+pulse*2,Flash);
                stamp(989,308+46*pulse,18,Flash);
                if (pulse != 1) stamp(961,824,13,Flash);
                break;
            case Move::Stretch:
            {
                int top = 637-80*lift+10*pulse;
                box(231,top,272,731,ink);
                box(231,692,354,731,ink);
                box(1040,top,1081,647,ink);
                box(974,608,1080,647,ink);
                hand(251,top);
                hand(1060,top);
                break;
            }
            case Move::Snow:
                for (int i = 0; i < 5; ++i)
                    stamp(i%2 == 0 ? 115+17*((frame+i)%4) : 1017,183+(i*149+29*frame)%716,16,Flake);
                break;
            case Move::Watch:
            {
                int y = 972-32*lift;
                box(602,y-42,898,y+55,ink);
                box(718,y-92,896,y+101,ink);
                box(740,y-70,874,y+78,accent);
                box(795,y-52,817,y+14,ink);
                if (pulse == 0) box(757,y-8,810,y+14,ink);
                else if (pulse == 1) box(806,y-8,856,y+14,ink);
                else box(795,y+5,817,y+58,ink);
                hand(600,y);
                break;
            }
            case Move::Hop: {
                int reach = 102 - bob/2;
                box(557-reach,1024,557+reach,1042,gray);
                if (bob > 0)
                {
                    box(296,876,312,952,gray);
                    box(837,874,854,941,gray);
                }
                break;
            }
            default: break;
        }
    }
    void pixels(const looks::Image& image) {
        for (int j=0;j<30;++j) for (int i=0;i<36;++i) {
            Pixel color{};
            switch (image[j*36+i]) {
            case '#': color=ink;break;
            case 'W': color=accent;break;
            case 's': color=shade;break;
            case 'm': color=gray;break;
            case 'B': color=0xff000000;break;
            case 'r': color=0xffcb3342;break;
            case 'g': color=0xfff5c146;break;
            default: continue;
            }
            box(84+30*i,150+30*j,114+30*i,180+30*j,color);
        }
    }
    void body(Pose p,Outfit costume,Pixel tint,bool feet=true) {
            for (auto& band : bolt) if (feet || band.t<956) box(band.l,band.t-p.lift,band.r,band.b-p.lift,
                band.color==accent?tint:band.color);
            verticalShift=p.lift;
            if (p.accessory) pixels(*p.accessory);
            else dress(costume);
            verticalShift=0;
            for (int eye : {489,694}) {
                int x = eye + p.x, y = 652 + p.y - p.lift;
                if (p.heart) {
                    box(x-18,y+47,x+2,y+70,ink);
                    box(x+2,y+24,x+40,y+47,ink);
                    box(x+40,y+47,x+60,y+70,ink);
                } else if (p.blink) box(x-14,y+51,x+56,y+74,ink);
                else box(x,y,x+42,y+93,0xff000000);
            }
    }

    // Timings, pivots and props follow TypingAvatar.Tricks.cs and .Travel.cs.
    void trick(Pose p,Outfit costume,Pixel tint) {
        const double t=std::clamp(p.frame/120.,0.,1.);
        auto ramp=[=](double a,double b){return ease((t-a)/(b-a));};
        auto hold=[&](double a,double b,double c,double d){return ramp(a,b)-ramp(c,d);};
        auto pop=[&](int x,int y,int size){if (size>1) stamp(x,y,size,Flake);};
        auto drawBody=[&](double sx,double sy,double floor,double angle=0,double sway=0,bool kick=false) {
            local(sx,sy,floor,angle,sway);
            body(p,costume,tint,!kick);
            if (kick) {
                int wiggle=integer(63*std::sin(t*65));
                box(441,952,475,1024+wiggle,ink);
                box(637,952,671,1024-wiggle,ink);
                hand(458+wiggle/3,1024+wiggle);
                hand(654-wiggle/3,1024-wiggle);
            }
            transform={};
        };
        switch (p.move) {
        case Move::Flip: {
            double tuck=hold(.13,.29,.55,.70);
            double squash=hold(.02,.12,.14,.22)+hold(.62,.70,.71,.81);
            double air=std::clamp((t-.15)/.54,0.,1.), heightFactor=4*air*(1-air);
            double scale=1-.36*tuck;
            p.heart=t>.72&&t<.91;
            drawBody(scale+.14*squash,scale-.26*squash,1022-215*heightFactor,360*ramp(.20,.64));
            int reach=integer(146-74*heightFactor);
            box(590-reach,1025,590+reach,1040,gray);
            pop(201,533,integer(19*tuck));
            pop(986,366,integer(17*tuck));
            break;
        }
        case Move::Headstand: {
            double stuck=hold(.09,.34,.72,.93),air=hold(.05,.23,.24,.34)+hold(.72,.81,.82,.96);
            double spin=ramp(.11,.31)+ramp(.76,.93),shake=hold(.34,.4,.68,.74);
            bool kick=t>.33&&t<.74;
            double scale=1-.24*stuck-.23*air;
            p.blink=(t>.29&&t<.41)||(t>.85&&t<.92);
            drawBody(scale,scale,1022+(costume==Outfit::Plain?75:-13)*stuck-air*200,
                spin*180+shake*std::sin(t*43)*5,0,kick);
            if (kick) {
                int grass=integer(12+10*std::sin(t*55));
                box(427,1010,781,1035,ink);
                box(383,990-grass,430,1010,gray);
                box(779,990+grass,823,1020+grass,gray);
                pop(321,408,12+p.frame%4);
            }
            break;
        }
        case Move::Box: {
            double rise=hold(0,.17,.82,1),hide=hold(.12,.29,.65,.82),peek=hold(.34,.42,.53,.60);
            int top=integer(1020-310*rise),dx=integer(18*std::sin(t*59)*(hide-peek));
            p.x=t<.48?-34:34;
            drawBody(1-.53*hide,1-.55*hide,1022+155*hide-165*peek,0,dx);
            if (rise<.03) break;
            box(271+dx,top,939+dx,1030,ink);
            box(301+dx,top+27,909+dx,1005,shade);
            box(553+dx,top+15,648+dx,1005,accent);
            box(254+dx,top,954+dx,top+46,ink);
            box(181+dx,top-46,307+dx,top+5,ink);
            box(903+dx,top-46,1029+dx,top+5,ink);
            if (rise>.99) stamp(745+dx,802,14,Flash);
            break;
        }
        case Move::Sneeze: {
            double inhale=hold(.02,.29,.31,.37)+.62*hold(.53,.66,.68,.74);
            double recoil=hold(.29,.37,.4,.51)+hold(.66,.74,.78,.92);
            p.blink=inhale>.8||recoil>.2;
            drawBody(1-.18*inhale-.05*recoil,1-.08*inhale-.36*recoil,1022,0,
                -55*inhale+99*recoil+inhale*12*std::sin(t*110));
            pop(314-integer(179*recoil),722,integer(20*recoil));
            pop(324-integer(102*recoil),576,integer(14*recoil));
            pop(408-integer(181*recoil),896,integer(11*recoil));
            break;
        }
        case Move::Battery: {
            double flat=hold(.06,.28,.74,.87),spring=hold(.77,.87,.88,.98);
            p.blink=flat>.65;
            p.heart=spring>.6;
            drawBody(1+.13*flat-.1*spring,1-.73*flat-.09*spring,1022-56*spring);
            if (flat<.3) break;
            box(387,351,822,561,ink);
            box(820,407,862,504,ink);
            box(416,382,793,532,accent);
            int level=integer(4*ramp(.3,.74));
            for (int i=0;i<level;++i) box(439+i*89,408,506+i*89,509,ink);
            if (level==0&&p.frame%6<3) box(439,408,506,509,gray);
            if (level==4) pop(894,302,20);
            break;
        }
        default: {
            double progress=std::clamp((t-.07)/.86,0.,1.);
            double speed=p.direction*std::sin(2*pi*progress);
            double launch=hold(0,.07,.93,1);
            p.x=integer(28*speed);
            if (p.move==Move::Ride) {
                double effort=ease(std::abs(speed)/.46);
                if (effort<.04) { body(p,costume,tint); break; }
                double scale=1-.119*effort;
                int bottom=967-integer(96*effort),center=557+integer(speed*48);
                local(scale,scale,bottom+55*scale,0,center-557);
                body(p,costume,tint,false);
                transform={};
                double stride=p.direction*(.5-.5*std::cos(2*pi*progress))*18*pi;
                for (int sign : {-1,1}) {
                    int x=center+sign*104;
                    box(x-13,bottom-12,x+13,bottom+65,ink);
                    for (int i=0;i<=54;++i) {
                        double u=i/54.,angle=stride+u*8.3+sign*pi/2;
                        int a=x+integer((10+60*u)*std::cos(angle));
                        int b=bottom+64+integer((10+60*u)*std::sin(angle));
                        box(a-8,b-8,a+8,b+8,ink);
                        if (i>45) box(a,b,a+10,b+10,accent);
                    }
                }
            } else if (p.move==Move::Skate) {
                double tilt=hold(.37,.50,.50,.63);
                int sole=1022-integer(116*launch+40*tilt),center=557+integer(60*speed);
                int half=integer(260*launch);
                if (launch>.08) {
                    box(center-half,sole,center+half,sole+39,ink);
                    box(center-half,sole+9,center+half,sole+23,accent);
                    for (int sign : {-1,1}) {
                        int truck=center+sign*integer(167*launch),tip=center+sign*half;
                        box(tip-23,sole-22,tip+23,sole+18,ink);
                        box(truck-23,sole+34,truck+23,sole+101,ink);
                        box(truck-35,sole+48,truck+35,sole+87,ink);
                        int pin=(p.frame%3-1)*7;
                        box(truck-12+pin,sole+55,truck+12+pin,sole+79,accent);
                    }
                }
                drawBody(1-.17*launch,1-.17*launch,sole,0,center-557);
            } else {
                double turn=ramp(.35,.65),tuck=hold(.30,.42,.58,.70);
                double beat=std::sin(p.frame*pi/4),zoom=1-launch*(.31+.05*tuck);
                int y=600+integer(launch*beat*18),sz=integer(launch*(20-9*tuck));
                double rotation=p.direction*360*turn+speed*6;
                local(1,1,y+422,rotation);
                if (sz>6) for (int sign : {-1,1}) {
                    for (int i=0;i<16;++i) {
                        int x=624+sign*(156+i*sz),a=std::min(x,x+sign*sz);
                        int top=600+57+(integer(i*(.22+.65*beat)*(1-tuck))-8)*sz;
                        for (int j=0;j<12;++j) {
                            constexpr const char* plume[]{"..........######",".......###WWWWW#",".....##WWWWWWW#.",
                                "....#WWWWWW###..","...#WWWWss#WWW#.","..#WWWWsWWWWW#..",".#WWWWWWWW###...",
                                "#WWWWss###WW#...","#WWWsWWWWWW#....","#WsWWWWWW##.....",".#ssWWW##.......","..#####........."};
                            char c=plume[j][i];
                            if (c!='.') box(a,top+j*sz,a+sz,top+(j+1)*sz,c=='#'?ink:c=='W'?accent:shade);
                        }
                    }
                }
                p.y=integer(-18*beat);
                p.heart=turn>.4&&turn<.6;
                drawBody(zoom,zoom,y+422*zoom,rotation);
            }
            break;
        }
        }
    }
    void draw(Pose p, const Portrait* photo, Outfit costume, Pixel tint) {
        std::fill_n(data, width*height, 0);
        if (!photo && p.extraAction) { pixels(*p.extraAction); return; }
        if (!photo && p.move>=Move::Flip) {
            trick(p,costume,tint);
            return;
        }
        if (!photo) body(p,costume,tint);
        else {
            int size = px(784), left = (width-size)/2, top = px(238-p.lift);
            for (int y=0; y<size; ++y)
                for (int x=0; x<size; ++x)
                    data[(y+top)*width+left+x] = (*photo)[(y*side/size)*side + x*side/size];
        }
        if (p.move!=Move::Rest) gesture(p.move,p.frame,p.lift);
        if (p.strike) {
            box(195,842,1052,1024,ink);
            box(221,865,1026,996,shade);
            for (int row : {883,942}) for (int x=246; x<=944; x+=87)
                box(x,row,x+64,row+36,ink);
            for (int x : {346,748}) {
                int y = (x<500) == (p.strike<0) ? 787 : 738;
                box(x,y,x+144,y+154,ink);
                box(x+24,y+24,x+120,y+130,accent);
            }
        }
        if (p.heart) {
            constexpr const char* art[] = {".##.##.","#WW#WW#","#WWWWW#",".#WWW#.","..#W#..","...#..."};
            for (int y=0; y<6; ++y) for (int x=0; x<7; ++x) {
                char c=art[y][x];
                int l=225+x*25,t=228+y*25-p.heart;
                if (c!='.') box(l,t,l+25,t+25,c=='#'?ink:0xfff2384f);
            }
        }
    }
};

bool decode(const wchar_t* path, Portrait& photo) {
    if (!path || !path[0] || path[1]!=L':' || path[2]!=L'\\') return false;
    wchar_t root[]{path[0],L':',L'\\',0};
    if (GetDriveTypeW(root)!=DRIVE_FIXED && GetDriveTypeW(root)!=DRIVE_REMOVABLE) return false;
    WIN32_FILE_ATTRIBUTE_DATA info{};
    if (!GetFileAttributesExW(path, GetFileExInfoStandard, &info) || info.nFileSizeHigh ||
        info.nFileSizeLow>16*1024*1024 || info.dwFileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY)) return false;
    ComPtr<IWICImagingFactory> factory;
    ComPtr<IWICBitmapDecoder> decoder;
    ComPtr<IWICBitmapFrameDecode> frame;
    ComPtr<IWICBitmapClipper> crop;
    ComPtr<IWICBitmapScaler> scale;
    ComPtr<IWICFormatConverter> convert;
    GUID format{};
    UINT width{},height{};
    if (FAILED(CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory))) ||
        FAILED(factory->CreateDecoderFromFilename(path,nullptr,GENERIC_READ,WICDecodeMetadataCacheOnDemand,&decoder)) ||
        FAILED(decoder->GetContainerFormat(&format)) || (format!=GUID_ContainerFormatPng && format!=GUID_ContainerFormatJpeg) ||
        FAILED(decoder->GetFrame(0,&frame)) || FAILED(frame->GetSize(&width,&height)) ||
        !width || !height || width>16384 || height>16384 || width*height>25000000) return false;
    int s = static_cast<int>(std::min(width,height));
    WICRect region{(static_cast<int>(width)-s)/2,(static_cast<int>(height)-s)/2,s,s};
    Portrait buffer(side*side);
    if (FAILED(factory->CreateBitmapClipper(&crop)) || FAILED(crop->Initialize(frame.Get(),&region)) ||
        FAILED(factory->CreateBitmapScaler(&scale)) || FAILED(scale->Initialize(crop.Get(),side,side,WICBitmapInterpolationModeFant)) ||
        FAILED(factory->CreateFormatConverter(&convert)) ||
        FAILED(convert->Initialize(scale.Get(),GUID_WICPixelFormat32bppPBGRA,WICBitmapDitherTypeNone,nullptr,0,WICBitmapPaletteTypeCustom)) ||
        FAILED(convert->CopyPixels(nullptr,side*4,side*side*4,reinterpret_cast<BYTE*>(buffer.data())))) return false;
    if (std::none_of(buffer.begin(),buffer.end(),[](Pixel p){return (p>>24)>64;})) return false;
    photo.swap(buffer);
    return true;
}
}
struct Avatar::Impl {
    static constexpr auto options=L"Software\\Luobi\\LeftyNativePreview";
    struct Settings {
        int size=156, outfit{}, tint{}, x{}, y{};
        DWORD hidden{}, still{}, stationary{}, placed{}, quiet{}, paused{};
        bool valid() const {
            return size>=84 && size<=336 && outfit>=0 && outfit<=8 && tint>=0 && tint<=4
                && x>=-100000 && x<=100000 && y>=-100000 && y<=100000 &&
                hidden<=1 && still<=1 && stationary<=1 && placed<=1 && quiet<=1 && paused<=1;
        }
    } prefs;
    HWND hwnd{},router{};
    Portrait photo;
    bool storedPhoto{},sessionOnly{};
    bool english{}, portrait{}, reduced{}, right{}, dragging{}, held{}, hover{};
    int width = 156;
    POINT press{};
    ULONGLONG keyUntil{}, loveUntil{}, closeUntil{}, blinkAt{};
    Pose pose{};
    Move move{},previousMove{};
    bool restorePortrait{},holdingStill{};
    ULONGLONG holdUntil{};
    ULONGLONG moveStart{},nextIdle{};
    unsigned cycle{};
    bool persist{},traveling{},menuOpen{};
    HWND bubble{};
    unsigned phrase{};
    ULONGLONG chatAfter{},chatEnd{};
    RECT home{}, work{};
    unsigned day{},daily{};
    std::wstring trickKey=L"Ctrl+Space";
    looks::Pack pack;
    size_t accessory=SIZE_MAX,extraAction=SIZE_MAX;
    bool loadedPack{};
    std::unique_ptr<PetBank> pet;
    bool resumePet{};
    unsigned skin=50,clip{},lastClip{};
    double scaleX{},scaleY{};
    std::array<Pixel,1440> grid{};
    bool gridPresented{};
    static double fitAxis(int low,int high,LONG before,LONG after,double unit) {
        if (-low>high) return -fitAxis(-high,-low,before,after,unit);
        if (!high) return 0;
        double scale=std::min(unit,static_cast<double>(std::max(before,after))/high);
        return before>after?-scale:scale;
    }
    void planPet() {
        int l=0,r=0,t=0,b=0;
        unsigned ms=pet->data.duration(0,clip);
        if (ms>6000) { traveling=false; return; }
        for (unsigned i=0;i<ms;i+=50) {
            int x{},y{};
            if (!pet->data.position(skin,clip,i,x,y)) { traveling=false; return; }
            l=std::min(l,x); r=std::max(r,x);
            t=std::min(t,y); b=std::max(b,y);
        }
        double unit=(home.bottom-home.top)/36.;
        scaleX=fitAxis(l,r,home.left-work.left,work.right-home.right,unit);
        scaleY=fitAxis(t,b,home.top-work.top,work.bottom-home.bottom,unit);
        traveling=scaleX!=0 || scaleY!=0;
    }
    bool samplePet(ULONGLONG now) {
        auto& data=pet->data;
        auto ms=data.duration(0,clip);
        auto elapsed=now-moveStart;
        if (clip && !reduced && elapsed>=ms) {
            interrupt();
            ms=data.duration(0,0);
            elapsed=0;
        }
        int dx{},dy{};
        unsigned t=reduced?ms/2:static_cast<unsigned>(elapsed%ms);
        std::array<Pixel,1440> next;
        if (!data.frame(skin,clip,t,next.data(),dx,dy)) {
            interrupt();
            pet.reset();
            return false;
        }
        if (traveling) {
            // Fit the path into the available work area and ease back to the anchor.
            double gain=std::min(1.,(ms-t)/(ms*.16));
            gain=gain*gain*(3-2*gain);
            auto axis=[gain](LONG start,LONG end,LONG lo,LONG hi,double delta) {
                LONG d=static_cast<LONG>(std::round(gain*delta));
                return start+std::clamp(d,lo-start,hi-end);
            };
            if (scaleX<0) for (int y=0;y<36;++y)
                std::reverse(next.begin()+40*y,next.begin()+40*(y+1));
            moveTo({axis(home.left,home.right,work.left,work.right,dx*scaleX),
                    axis(home.top,home.bottom,work.top,work.bottom,dy*scaleY)});
        }
        // The window may move even when its bitmap is unchanged.
        if (next!=grid) {
            grid=next;
            gridPresented=false;
        }
        return true;
    }
    bool playPet(unsigned nextSkin,unsigned action) {
        if (!pet) {
            auto next=std::make_unique<PetBank>();
            if (!next->load()) return false;
            pet=std::move(next);
        }
        interrupt();
        portrait=false;
        pose={};
        skin=nextSkin;
        clip=action;
        if (clip) lastClip=clip;
        moveStart=GetTickCount64();
        if (clip && !reduced && !prefs.stationary) {
            MONITORINFO mi{sizeof(mi)};
            if (GetWindowRect(hwnd,&home) && GetMonitorInfoW(MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST),&mi)) {
                work=mi.rcWork;
                traveling=home.left>=work.left && home.right<=work.right && home.top>=work.top && home.bottom<=work.bottom;
                if (traveling) planPet();
            }
        }
        step();
        return pet!=nullptr;
    }
    void restoreAccessory(const wchar_t* id) {
        accessory=SIZE_MAX;
        if (id && *id) for (size_t i=0;i<pack.outfits.size();++i)
            if (pack.outfits[i].id==id) {accessory=i;break;}
    }
    bool loadPack() {
        auto selected=accessory<pack.outfits.size()?pack.outfits[accessory].id:std::wstring{};
        loadedPack=true;
        looks::Pack next;
        if (!looks::bundled(next) || next.version<pack.version) return false;
        extraAction=SIZE_MAX;
        pose={};
        pack=std::move(next);
        restoreAccessory(selected.c_str());
        return true;
    }
    Outfit outfit{};
    size_t tint{};

    ~Impl() {
        endChat();
        if (hwnd) DestroyWindow(hwnd);
    }
    void endChat() {
        if (bubble) DestroyWindow(bubble);
        bubble=nullptr;
    }
    void chat(ULONGLONG now) {
        if (bubble) {
            if (now>=chatEnd || move!=Move::Rest || portrait || prefs.quiet) endChat();
            return;
        }
        if (now<chatAfter || prefs.quiet || held || move!=Move::Rest || portrait || GetCapture()) return;
        static constexpr const wchar_t* lines[][2]={{L"我就闪一下。",L"Back in a flash."},
            {L"偷喝一口，嘘。",L"Just a little sip…"},
            {L"要不要一起伸个懒腰？",L"Stretch break together?"},
            {L"我刚才数了三朵云。",L"I just counted three clouds."},
            {L"我帮你看着键盘。",L"I’ll watch the keyboard."}};
        chatEnd=now+4200;
        chatAfter=now+120000+(now%120001);
        bubble=CreateWindowExW(WS_EX_NOACTIVATE|WS_EX_TOPMOST|WS_EX_TRANSPARENT,TOOLTIPS_CLASSW,nullptr,
            WS_POPUP|TTS_ALWAYSTIP|TTS_NOPREFIX|TTS_BALLOON,0,0,0,0,hwnd,nullptr,GetModuleHandleW(nullptr),nullptr);
        if (!bubble) return;
        TOOLINFOW tip{sizeof(tip)};
        tip.hwnd=hwnd;
        tip.uFlags=TTF_TRACK|TTF_TRANSPARENT;
        tip.uId=1;
        tip.lpszText=const_cast<wchar_t*>(lines[phrase++%std::size(lines)][english]);
        RECT rect{};
        GetWindowRect(hwnd,&rect);
        SendMessageW(bubble,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&tip));
        SendMessageW(bubble,TTM_TRACKPOSITION,0,MAKELPARAM((rect.left+rect.right)/2,rect.top));
        SendMessageW(bubble,TTM_TRACKACTIVATE,TRUE,reinterpret_cast<LPARAM>(&tip));
    }
    void checkDay() {
        SYSTEMTIME time{};
        GetLocalTime(&time);
        const unsigned today=time.wYear*10000+time.wMonth*100+time.wDay;
        if (today!=day) { day=today; daily=0; }
    }
    void save() {
        if (!persist) return;
        prefs.size=width;
        prefs.outfit=static_cast<int>(outfit);
        prefs.tint=static_cast<int>(tint);
        if (hwnd && !traveling) {
            RECT r{};
            if (GetWindowRect(hwnd,&r)) {
                prefs.x=r.left;
                prefs.y=r.top;
                prefs.placed=1;
            }
        }
        RegSetKeyValueW(HKEY_CURRENT_USER,options,L"Character",REG_BINARY,&prefs,sizeof(prefs));
        if (loadedPack) {
            const auto* id=accessory<pack.outfits.size()?pack.outfits[accessory].id.c_str():L"";
            RegSetKeyValueW(HKEY_CURRENT_USER,options,L"Wear",REG_SZ,id,
                static_cast<DWORD>((wcslen(id)+1)*sizeof(wchar_t)));
        }
    }
    void load(bool enabled) {
        persist=enabled;
        if (!enabled) return;
        Settings value;
        DWORD n=sizeof(value);
        auto result=RegGetValueW(HKEY_CURRENT_USER,options,L"Character",RRF_RT_REG_BINARY,nullptr,&value,&n);
        if (result==ERROR_SUCCESS && n==sizeof(value) && value.valid()) {
            prefs=value;
            width=value.size;
            outfit=static_cast<Outfit>(value.outfit);
            tint=static_cast<size_t>(value.tint);
        } else if (result!=ERROR_FILE_NOT_FOUND) prefs.paused=1;
        wchar_t selected[33]{};
        n=sizeof(selected);
        if (RegGetValueW(HKEY_CURRENT_USER,options,L"Wear",RRF_RT_REG_SZ,nullptr,selected,&n)==ERROR_SUCCESS &&
                selected[0] && loadPack()) restoreAccessory(selected);
        // A stored choice is only a selector, never a path or an image.
        DWORD usePhoto{};
        n=sizeof(usePhoto);
        if (RegGetValueW(HKEY_CURRENT_USER,options,L"ShowPortrait",RRF_RT_REG_DWORD,nullptr,&usePhoto,&n)==ERROR_SUCCESS
            && usePhoto==1) {
            portraits::Store store(portraits::baseFolder());
            storedPhoto=store.hasFile();
            if (storedPhoto && store.load(photo)) portrait=true;
        }
    }
    bool setPhotoPreference(bool enabled) {
        if (!persist) return false;
        DWORD value=enabled?1u:0u;
        return RegSetKeyValueW(HKEY_CURRENT_USER,options,L"ShowPortrait",REG_DWORD,&value,sizeof(value))==ERROR_SUCCESS;
    }
    void refreshPortrait() {
        if (!persist) return;
        portraits::Store store(portraits::baseFolder());
        storedPhoto=store.hasFile();
        if (storedPhoto && photo.empty()) store.load(photo);
    }
    void moveTo(POINT point) {
        SetWindowPos(hwnd,nullptr,point.x,point.y,0,0,SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE);
    }
    void interrupt(bool land=true) {
        clip=0;
        endChat();
        if (holdingStill) {
            KillTimer(hwnd,stillTimer);
            holdingStill=false;
        }
        if (restorePortrait) {
            restorePortrait=false;
            portrait=!photo.empty();
        }
        if (land) chatAfter=GetTickCount64()+45000;
        extraAction=SIZE_MAX;
        if (traveling && land) moveTo({home.left,home.top});
        traveling=false;
        move=Move::Rest;
        nextIdle=GetTickCount64()+23000;
    }
    void restoreStill() {
        if (!holdingStill) return;
        interrupt();
        pose={};
        if (accessory<pack.outfits.size()) pose.accessory=&pack.outfits[accessory].at(0);
        draw();
    }
    void showStill() {
        holdingStill=true;
        draw();
        holdUntil=GetTickCount64()+stillHoldMs;
        if (!SetTimer(hwnd,stillTimer,stillHoldMs,nullptr)) restoreStill();
    }
    void motionSettings() {
        BOOL on{};
        HIGHCONTRASTW hc{sizeof(hc)};
        SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0);
        const bool value=!SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION,0,&on,0) || !on ||
            (hc.dwFlags&HCF_HIGHCONTRASTON);
        if (value==reduced) return;
        restoreStill();
        interrupt();
        reduced=value;
        if (reduced) KillTimer(hwnd,1);
        pose={};
    }
    void play(Move action) {
        pet.reset();
        interrupt();
        bool useAvatar=portrait;
        portrait=false;
        if (reduced) {
            previousMove=action;
            restorePortrait=useAvatar;
            pose=stillPose(action);
            if (accessory<pack.outfits.size()) pose.accessory=&pack.outfits[accessory].at(0);
            showStill();
            return;
        }
        start(action);
        restorePortrait=useAvatar;
        step();
    }
    void start(Move action) {
        const auto deadline=chatAfter;
        interrupt();
        chatAfter=deadline;
        if (reduced || portrait || held) return;
        move=action;
        previousMove=action;
        moveStart=GetTickCount64();
        loveUntil=keyUntil=0;
        if (travels(move)&&!prefs.stationary) {
            MONITORINFO monitor{sizeof(monitor)};
            if (GetWindowRect(hwnd,&home) && GetMonitorInfoW(MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST),&monitor)) {
                work=monitor.rcWork;
                traveling=home.left>=work.left && home.right<=work.right && home.top>=work.top && home.bottom<=work.bottom;
            }
        }
    }
    void hide() {
        if (!hwnd) return;
        interrupt();
        ShowWindow(hwnd,SW_HIDE);
        KillTimer(hwnd,1);
        if (pet) {
            resumePet=true;
            pet.reset();
            gridPresented=false;
        }
        prefs.hidden=1;
        save();
    }
    void restorePet(const std::filesystem::path& path) {
        if (!resumePet) return;
        resumePet=false;
        auto next=std::make_unique<PetBank>();
        if (!next->load(path)) return; // Keep the classic character usable.
        pet=std::move(next);
        moveStart=GetTickCount64();
        samplePet(moveStart);
    }

    void draw() {
        gridPresented=false;
        int w=MulDiv(width,static_cast<int>(GetDpiForWindow(hwnd)),96), h=w*5/6;
        if (w<60 || w>2048) return;
        HDC dc=CreateCompatibleDC(nullptr);
        if (!dc) return;
        BITMAPINFO bmi{};
        bmi.bmiHeader={sizeof(BITMAPINFOHEADER),w,-h,1,32,BI_RGB};
        void* pixels{};
        auto bmp=CreateDIBSection(dc,&bmi,DIB_RGB_COLORS,&pixels,nullptr,0);
        if (bmp) {
            auto old=SelectObject(dc,bmp);
            if (pet) scalePet(grid.data(),static_cast<Pixel*>(pixels),w,h);
            else Sprite{static_cast<Pixel*>(pixels),w,h}.draw(pose,portrait?&photo:nullptr,outfit,tones[tint]);
            SIZE size{w,h};
            POINT origin{};
            BLENDFUNCTION blend{AC_SRC_OVER,0,255,AC_SRC_ALPHA};
            if (UpdateLayeredWindow(hwnd,nullptr,nullptr,&size,dc,&origin,0,&blend,ULW_ALPHA))
                gridPresented=pet!=nullptr;
            SelectObject(dc,old);
            DeleteObject(bmp);
        }
        DeleteDC(dc);
    }
    void step() {
        if (menuOpen) return;
        auto now=GetTickCount64();
        Pose p{};
        if (pet) {
            if (samplePet(now)) {
                if (!gridPresented) draw();
                if (!reduced) {
                    if (!clip && !prefs.still && !held && now>=nextIdle) {
                        playPet(skin,1+cycle++%63);
                        return;
                    }
                    if (!clip) chat(now);
                    SetTimer(hwnd,1,clip?50:125,nullptr);
                }
                return;
            }
            draw();
        }
        bool animatedOutfit=accessory<pack.outfits.size() && pack.outfits[accessory].frames.size()>1;
        if (accessory<pack.outfits.size()) p.accessory=&pack.outfits[accessory].at(reduced?0:now);
        if (!reduced) {
            if (now>=blinkAt) { closeUntil=now+120; blinkAt=now+4500; }
            p.blink=now<closeUntil;
            if (now<keyUntil) {
                p.strike=right?1:-1;
                p.lift=keyUntil-now>225?44:14;
            }
            if (now<loveUntil) p.heart=1+static_cast<int>((920-(loveUntil-now))/5);
            POINT pt{};
            RECT r{};
            GetCursorPos(&pt);
            GetWindowRect(hwnd,&r);
            p.x=std::clamp((pt.x-(r.left+r.right)/2)/8L,-32L,32L);
            p.y=std::clamp((pt.y-(r.top+r.bottom)/2)/10L,-20L,20L);
            if (move!=Move::Rest && (p.heart || p.strike || portrait || now-moveStart>=4000)) {
                auto deadline=chatAfter;
                interrupt();
                chatAfter=deadline;
            }
            if (extraAction<pack.actions.size()) {
                if (now>=moveStart+4000) extraAction=SIZE_MAX;
                else p.extraAction=&pack.actions[extraAction].at(now-moveStart);
            }
            if (move==Move::Rest && !p.extraAction && !prefs.still && !portrait && !held && !p.heart && !p.strike && now>=nextIdle) {
                unsigned index=cycle++%18+1;
                start(static_cast<Move>(index));
                now=moveStart;
            }
            if (move!=Move::Rest) {
                p.move=move;
                bool fast=move>=Move::Flip;
                p.frame=static_cast<int>((now-moveStart)*(fast?120:24)/4000);
                if (traveling) {
                    p.direction=(home.left-work.left>=work.right-home.right)?-1:1;
                    moveTo(travelPosition(home,work,static_cast<double>(now-moveStart)/4000.,move));
                }
                if (move==Move::Nap) p.blink=true;
                if (move==Move::Peek) p.x=(p.frame%8<4?-32:32);
                if (move==Move::Hop) {
                    int phase=p.frame%8;
                    p.lift=phase*(8-phase)*7;
                }
            }
            if (!p.extraAction) chat(now);
        }
        if (!(pose==p)) { pose=p; draw(); }
        if (!reduced) SetTimer(hwnd,1,traveling||p.move>=Move::Flip?33:
            p.heart || p.extraAction || animatedOutfit?50:p.strike||p.blink||p.move!=Move::Rest?100:320,nullptr);
    }
    void love() {
        if (reduced) return;
        if (pet) {
            if (!clip) playPet(skin,11);
            return;
        }
        interrupt();
        loveUntil=GetTickCount64()+920;
        step();
    }
    bool keepPortrait(const Portrait& candidate) {
        portraits::Store store(portraits::baseFolder());
        if (!store.save(candidate)) {
            MessageBoxW(hwnd,english?
                L"Could not save the cropped copy. This portrait will be used for this session only. Any earlier saved copy is unchanged.":
                L"无法保存裁切副本。该头像仅本次使用，原有的本机副本保持不变。",
                english?L"Lefty":L"小左",MB_OK|MB_ICONWARNING);
            return false;
        }
        storedPhoto=true;
        if (!setPhotoPreference(true))
            MessageBoxW(hwnd,english?
                L"The cropped copy was saved, but the startup choice could not be updated. Find it under Local portrait next time.":
                L"已保存裁切副本，但未能更新启动偏好。下次请从「本地头像」选择。",
                english?L"Lefty":L"小左",MB_OK|MB_ICONWARNING);
        return true;
    }
    void applyPortrait(Portrait& candidate,int answer) {
        if (answer!=IDYES && answer!=IDNO) return;
        if (candidate.size()!=side*side) return;
        interrupt();
        sessionOnly=answer!=IDYES || !persist || !keepPortrait(candidate);
        photo.swap(candidate);
        pet.reset();
        portrait=true;
        pose={};
        draw();
    }
    void usePortrait(const wchar_t* file) {
        Portrait candidate;
        bool accepted=false;
        try { accepted=decode(file,candidate); } catch (...) {}
        if (!accepted) {
            MessageBoxW(hwnd,english?L"Use a local PNG or JPEG, up to 16 MB and 25 MP.":
                L"请选择 16 MB 和 2500 万像素以内的本地 PNG 或 JPG。",
                english?L"Lefty":L"小左",MB_OK|MB_ICONINFORMATION);
            return;
        }
        int answer=persist?MessageBoxW(hwnd,english?
            L"Use this portrait next time?\n\nYes saves a 256 × 256 center crop on this device and replaces the previous copy. "
            L"Lefty keeps no original file or source path. Remove the copy later from the character menu.\n\n"
            L"No uses it for this session only. Cancel keeps your current portrait.":
            L"下次启动时继续使用这张头像吗？\n\n选「是」只在本机保存 256 × 256 的居中裁切副本，替换之前的副本。"
            L"小左不保存原图和来源路径。之后可从人物菜单中移除。\n\n选「否」仅本次使用，选「取消」保留当前头像。",
            english?L"Lefty · Remember portrait":L"小左 · 保留头像",MB_YESNOCANCEL|MB_DEFBUTTON2|MB_ICONQUESTION):IDNO;
        applyPortrait(candidate,answer);
    }
    void forgetPortrait() {
        if (storedPhoto) {
            if (MessageBoxW(hwnd,english?
                L"Remove the saved crop and clear the current portrait? Lefty will return to the lightning bolt. The original image stays in place.":
                L"移除本机裁切副本并清除当前头像，恢复小闪电吗？原图会保留。",
                english?L"Lefty · Remove portrait":L"小左 · 移除头像",MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION)!=IDYES)
                return;
            if (!portraits::Store(portraits::baseFolder()).remove()) {
                MessageBoxW(hwnd,english?L"The saved portrait could not be removed. Check file access and try again.":
                    L"未能移除本机头像，请检查文件是否被占用或受保护。",english?L"Lefty":L"小左",MB_OK|MB_ICONWARNING);
                return;
            }
            setPhotoPreference(false);
        }
        interrupt();
        portrait=false;
        storedPhoto=false;
        sessionOnly=false;
        Portrait().swap(photo);
        pose={};
        draw();
    }
    // Only the explicit Import command enters this user-facing picker.
    // No image, original path or file dialog history enters application settings.
    void importPortrait() {
        ComPtr<IFileOpenDialog> picker;
        constexpr COMDLG_FILTERSPEC filter{L"PNG / JPEG",L"*.png;*.jpg;*.jpeg"};
        if (FAILED(CoCreateInstance(CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&picker))) ||
            FAILED(picker->SetOptions(FOS_DONTADDTORECENT|FOS_FILEMUSTEXIST|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST|
                                       FOS_NOCHANGEDIR|FOS_NODEREFERENCELINKS)) ||
            FAILED(picker->SetFileTypes(1,&filter))) return;
        picker->SetTitle(english?L"Choose a portrait · Center square crop":L"选择头像 · 居中裁切为正方形");
        if (FAILED(picker->Show(hwnd))) return;
        ComPtr<IShellItem> item;
        PWSTR file{};
        if (SUCCEEDED(picker->GetResult(&item)) && SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&file))) {
            usePortrait(file);
            CoTaskMemFree(file);
        }
    }
    void requestLooks() const {
        DWORD process{};
        if (router && GetWindowThreadProcessId(router,&process) && process==GetCurrentProcessId())
            PostMessageW(router,WM_APP+44,0,0);
    }
    void menu(bool nearAvatar=false) {
        restoreStill();
        interrupt();
        if (!loadedPack) loadPack();
        refreshPortrait();
        HMENU popup=CreatePopupMenu();
        if (!popup) return;
        AppendMenuW(popup,MF_STRING|(portrait||pet?0:MF_CHECKED),1,english?L"Lefty":L"小左");
        AppendMenuW(popup,MF_STRING|(portrait?MF_CHECKED:0)|(photo.empty()?MF_GRAYED:0),2,
            sessionOnly?(english?L"Session portrait":L"临时头像"):(english?L"Local portrait":L"本地头像"));
        AppendMenuW(popup,MF_STRING,9,english?L"Import portrait…":L"导入人物头像…");
        if (storedPhoto && sessionOnly) AppendMenuW(popup,MF_STRING,53,
            english?L"Restore saved portrait":L"恢复已保存的头像");
        AppendMenuW(popup,MF_STRING|(photo.empty()&&!storedPhoto?MF_GRAYED:0),3,
            english?L"Remove portrait…":L"移除头像…");
        constexpr const wchar_t* looks[][2]={{L"原样",L"Plain"},{L"圣诞帽",L"Santa hat"},{L"新春帽",L"New Year"},
            {L"围巾",L"Scarf"},{L"侦探帽",L"Detective"},{L"学士帽",L"Scholar"},{L"睡帽",L"Nightcap"},
            {L"皇冠",L"Crown"},{L"耳机",L"Headphones"}};
        constexpr const wchar_t* moves[][2]={{L"打盹",L"Nap"},{L"喝饮料",L"Sip"},{L"偷看",L"Peek"},
            {L"涂鸦",L"Doodle"},{L"看书",L"Read"},{L"抖出电花",L"Spark"},{L"伸懒腰",L"Stretch"},
            {L"玩雪",L"Snow"},{L"看表",L"Watch"},{L"连蹦三下",L"Hop"},
            {L"原地翻跟头",L"Somersault"},{L"倒栽葱",L"Headstand"},{L"躲进纸箱",L"Hide in a box"},
            {L"打个喷嚏",L"Sneeze"},{L"没电了",L"Recharge"},{L"小短腿开转",L"Whirlwind dash"},
            {L"滑一圈",L"Skate break"},{L"空中翻个跟头",L"Loop the loop"}};
        constexpr const wchar_t* shades[][2]={{L"白",L"White"},{L"雾",L"Mist"},{L"银",L"Silver"},
            {L"灰",L"Gray"},{L"石",L"Stone"}};
        auto submenu=[&](const auto& labels, const wchar_t* title, size_t base, size_t selected, bool enabled) {
            HMENU sub=CreatePopupMenu();
            if (!sub) return;
            for (size_t i=0; i<std::size(labels); ++i)
                AppendMenuW(sub,MF_STRING|(i==selected?MF_CHECKED:0),base+i,labels[i][english]);
            if (base==10 || base==30) {
                const auto& extras=base==10?pack.outfits:pack.actions;
                if (!extras.empty()) AppendMenuW(sub,MF_SEPARATOR,0,nullptr);
                for (size_t i=0;i<extras.size();++i)
                    AppendMenuW(sub,MF_STRING|((!pet && base==10 && accessory==i)?MF_CHECKED:0),
                        (base==10?100:150)+i,(english?extras[i].en:extras[i].zh).c_str());
            }
            if (!AppendMenuW(popup,MF_POPUP|(enabled?0:MF_GRAYED),reinterpret_cast<UINT_PTR>(sub),title))
                DestroyMenu(sub);
        };
        submenu(looks,english?L"Dress up":L"换装",10,!pet && accessory==SIZE_MAX?static_cast<size_t>(outfit):SIZE_MAX,!portrait);
        submenu(shades,english?L"Color":L"配色",20,tint,!portrait);
        submenu(moves,reduced?(english?L"Hold a pose":L"摆个造型"):(english?L"Do a trick":L"来个活"),30,size_t(-1),!portrait);
        auto catalog=[&](const auto& groups,const auto& items,UINT base,const wchar_t* title) {
            HMENU list=CreatePopupMenu();
            if (!list) return;
            unsigned i=0;
            for (auto& group:groups) {
                HMENU page=CreatePopupMenu();
                unsigned end=i+(base==300 && !i?13:10);
                for (;i<end;++i) {
                    bool checked=pet && (base==200?skin==i:lastClip==i+1);
                    AppendMenuW(page,MF_STRING|(checked?MF_CHECKED:0),base+i,items[i][english]);
                }
                if (!AppendMenuW(list,MF_POPUP,reinterpret_cast<UINT_PTR>(page),group[english])) DestroyMenu(page);
            }
            if (!AppendMenuW(popup,MF_POPUP,reinterpret_cast<UINT_PTR>(list),title)) DestroyMenu(list);
        };
        static_assert(std::size(petSkins)==50 && std::size(petClips)==63);
        catalog(skinGroups,petSkins,200,english?L"Pixel outfits":L"像素皮肤");
        catalog(clipGroups,petClips,300,english?L"Pixel actions":L"像素动作");
        std::wstring trick=english?L"Shuffle outfit and action":L"随机换装和动作";
        if (!trickKey.empty()) trick+=L"\t"+trickKey;
        AppendMenuW(popup,MF_STRING,50,trick.c_str());
        AppendMenuW(popup,MF_STRING,51,english?L"Reload local looks pack":L"重载本地服饰与动作包");
        AppendMenuW(popup,MF_STRING|(router?0:MF_GRAYED),52,
            english?L"Get new looks · Update outfits and tricks":L"有新花样吗 · 更新服饰和动作");
        AppendMenuW(popup,MF_STRING|(prefs.still?0:MF_CHECKED),5,english?L"Idle actions":L"闲时小动作");
        AppendMenuW(popup,MF_STRING|(prefs.stationary?0:MF_CHECKED),6,english?L"Desktop travel":L"桌面跑跳和飞行");
        AppendMenuW(popup,MF_STRING|(prefs.quiet?0:MF_CHECKED),8,english?L"Occasional chat":L"偶尔冒泡");
        checkDay();
        wchar_t count[100]{};
        swprintf_s(count,english?L"Lefty keys today · %u":L"小左今日按键 · %u",daily);
        AppendMenuW(popup,MF_STRING|(prefs.paused?0:MF_CHECKED),7,count);
        AppendMenuW(popup,MF_SEPARATOR,0,nullptr);
        AppendMenuW(popup,MF_STRING,4,english?L"Hide Lefty":L"隐藏小左");
        POINT pt{};
        GetCursorPos(&pt);
        if (nearAvatar) {
            RECT r{};
            if (GetWindowRect(hwnd,&r)) pt={(r.left+r.right)/2,(r.top+r.bottom)/2};
        }
        menuOpen=true;
        UINT cmd=TrackPopupMenu(popup,TPM_RETURNCMD|TPM_NONOTIFY|TPM_RIGHTBUTTON,pt.x,pt.y,0,hwnd,nullptr);
        menuOpen=false;
        DestroyMenu(popup);
        if ((cmd>=200 && cmd<250) || (cmd>=300 && cmd<363)) {
            if (!playPet(cmd<300?cmd-200:skin%50,cmd<300?0:cmd-299))
                MessageBoxW(hwnd,english?L"Check Lefty-pet.lzms next to Lefty.exe.":L"请检查程序旁的 Lefty-pet.lzms。",
                    english?L"Lefty":L"小左",MB_OK|MB_ICONWARNING);
            return;
        }
        if (pet && (cmd==1 || cmd==2 || (cmd>=10 && cmd<50) || (cmd>=100 && cmd<200))) {
            pet.reset();
            pose={};
            draw();
        }
        if (cmd==52) {
            requestLooks();
            return;
        }
        if (cmd>=10 && cmd<10+std::size(looks)) {
            accessory=SIZE_MAX;
            pose.accessory=nullptr;
            outfit=static_cast<Outfit>(cmd-10);
            draw();
        }
        if (cmd>=20 && cmd<20+std::size(shades)) { tint=cmd-20; draw(); }
        if (cmd>=30 && cmd<30+std::size(moves)) {
            play(static_cast<Move>(cmd-29));
        }
        if (cmd==4) hide();
        if (cmd==5) prefs.still^=1;
        if (cmd==6) prefs.stationary^=1;
        if (cmd==7) prefs.paused^=1;
        if (cmd==8) prefs.quiet^=1;
        if (cmd==50) randomTrick();
        if (cmd==51) {
            bool loaded=loadPack();
            step();
            draw();
            MessageBoxW(hwnd,loaded?(english?L"Looks reloaded. Open Dress up or Do a trick.":L"已重新载入，在「换装」或「来个活」查看。"):
                (english?L"Check Lefty-looks-v1.json next to Lefty.exe. Existing looks were kept.":L"请检查程序旁的 Lefty-looks-v1.json。已保留原有装扮。"),
                english?L"Lefty":L"小左",MB_OK|MB_ICONINFORMATION);
        }
        if (cmd>=100 && cmd<100+pack.outfits.size()) {
            accessory=cmd-100;
            step();
        }
        if (cmd>=150 && cmd<150+pack.actions.size() && !portrait) {
            extraAction=cmd-150;
            moveStart=GetTickCount64();
            loveUntil=keyUntil=0;
            if (reduced) {
                pose.extraAction=&pack.actions[extraAction].at(0);
                showStill();
            } else step();
        }
        if (cmd==9) {
            menuOpen=true;
            importPortrait();
            menuOpen=false;
        }
        if (cmd==53 && storedPhoto && sessionOnly) {
            if (portraits::Store(portraits::baseFolder()).load(photo)) {
                sessionOnly=false;
                cmd=2;
            } else MessageBoxW(hwnd,english?L"Could not restore the saved portrait.":L"无法读取已保存的头像。",
                english?L"Lefty":L"小左",MB_OK|MB_ICONWARNING);
        }
        if (cmd==3) forgetPortrait();
        if (cmd==1 || cmd==2) {
            portrait=cmd==2 && !photo.empty();
            if (storedPhoto && (!portrait || !sessionOnly)) setPhotoPreference(portrait);
            draw();
        }
        if (pet && cmd!=4 && cmd!=50) step();
        if (cmd) save();
    }

    LRESULT handle(UINT m,WPARAM w,LPARAM l) {
        switch (m) {
        case WM_MOUSEACTIVATE: return MA_NOACTIVATE;
        case WM_SETTINGCHANGE:
            if (IsWindowVisible(hwnd)) {
                motionSettings();
                if (!holdingStill) { step(); draw(); }
            }
            return 0;
        case WM_TIMER:
            if (w==stillTimer) {
                // KillTimer does not discard a timer message already in the queue.
                // A rapid second request must receive the whole display interval.
                auto now=GetTickCount64();
                if (holdingStill && (now>=holdUntil ||
                    !SetTimer(hwnd,stillTimer,static_cast<UINT>(holdUntil-now),nullptr))) restoreStill();
                return 0;
            }
            if (w!=1 || reduced || holdingStill) return 0;
            if (IsWindowVisible(hwnd)) step();
            else KillTimer(hwnd,1);
            return 0;
        case WM_CLOSE: hide(); return 0;
        case WM_LBUTTONDOWN:
            restoreStill();
            interrupt(false);
            held=true;
            press={GET_X_LPARAM(l),GET_Y_LPARAM(l)};
            SetCapture(hwnd);
            return 0;
        case WM_LBUTTONUP: {
            bool tap=held&&!dragging;
            held=dragging=false;
            ReleaseCapture();
            if (tap) love(); else save();
            return 0;
        }
        case WM_CAPTURECHANGED: held=dragging=false; return 0;
        case WM_MOUSEMOVE:
            if (held && (w & MK_LBUTTON)) {
                auto dx=GET_X_LPARAM(l)-press.x, dy=GET_Y_LPARAM(l)-press.y;
                if (dragging || abs(dx)>4 || abs(dy)>4) {
                    dragging=true;
                    POINT pt{};
                    GetCursorPos(&pt);
                    SetWindowPos(hwnd,nullptr,pt.x-press.x,pt.y-press.y,0,0,SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE);
                }
            } else if (!hover) {
                TRACKMOUSEEVENT event{sizeof(event),TME_LEAVE|TME_HOVER,hwnd,600};
                hover=TrackMouseEvent(&event)!=FALSE;
            }
            return 0;
        case WM_MOUSELEAVE: hover=false; return 0;
        case WM_MOUSEHOVER: if (!held) love(); return 0;
        case WM_RBUTTONUP: menu(); return 0;
        case WM_MOUSEWHEEL:
            restoreStill();
            interrupt();
            width=std::clamp(width+(GET_WHEEL_DELTA_WPARAM(w)>0?12:-12),84,336);
            draw();
            save();
            return 0;
        case WM_DPICHANGED: draw(); return 0;
        case WM_DROPFILES: {
            auto drop=reinterpret_cast<HDROP>(w);
            wchar_t path[MAX_PATH]{};
            if (DragQueryFileW(drop,0,nullptr,0)<MAX_PATH) DragQueryFileW(drop,0,path,MAX_PATH);
            DragFinish(drop);
            if (menuOpen) return 0;
            interrupt();
            menuOpen=true;
            usePortrait(path);
            menuOpen=false;
            return 0;
        }
        }
        return DefWindowProcW(hwnd,m,w,l);
    }
    static LRESULT CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l) noexcept {
        auto self=reinterpret_cast<Impl*>(GetWindowLongPtrW(h,GWLP_USERDATA));
        if (m==WM_NCCREATE) {
            self=static_cast<Impl*>(reinterpret_cast<CREATESTRUCTW*>(l)->lpCreateParams);
            self->hwnd=h;
            SetWindowLongPtrW(h,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(self));
        }
        if (m==WM_NCDESTROY && self) {
            self->hwnd=nullptr;
            SetWindowLongPtrW(h,GWLP_USERDATA,0);
            self=nullptr;
        }
        try { if (self) return self->handle(m,w,l); }
        catch (...) { return 0; }
        return DefWindowProcW(h,m,w,l);
    }
    void randomTrick() {
        if (!hwnd || !IsWindowVisible(hwnd)) show();
        if (!hwnd || held || menuOpen) return;
        motionSettings();
        LARGE_INTEGER seed{};
        QueryPerformanceCounter(&seed);
        static thread_local std::minstd_rand random(static_cast<unsigned>(seed.QuadPart));
        auto nextSkin=nextPetIndex(random,50,skin);
        auto action=1+nextPetIndex(random,63,lastClip-1);
        if (!playPet(nextSkin,action)) play(chooseMove(previousMove,random()));
    }
    void show() {
        pose={};
        keyUntil=loveUntil=closeUntil=0;
        move=Move::Rest;
        nextIdle=GetTickCount64()+23000;
        chatAfter=GetTickCount64()+45000;
        if (!hwnd) {
            WNDCLASSW wc{};
            wc.hCursor=LoadCursorW(nullptr,IDC_HAND);
            wc.hInstance=GetModuleHandleW(nullptr);
            wc.lpfnWndProc=proc;
            wc.lpszClassName=L"Lefty.Native.Avatar";
            if (!RegisterClassW(&wc) && GetLastError()!=ERROR_CLASS_ALREADY_EXISTS) return;
            RECT r{};
            SystemParametersInfoW(SPI_GETWORKAREA,0,&r,0);
            auto edge=MulDiv(192,static_cast<int>(GetDpiForSystem()),96);
            if (!CreateWindowExW(WS_EX_LAYERED|WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE|WS_EX_TOPMOST|WS_EX_ACCEPTFILES,
                wc.lpszClassName,english?L"Lefty":L"小左",WS_POPUP,r.right-edge,r.bottom-edge,1,1,nullptr,nullptr,wc.hInstance,this)) return;
        }
        if (prefs.placed) moveTo({prefs.x,prefs.y});
        motionSettings();
        if (resumePet) restorePet(PetBank::path());
        blinkAt=GetTickCount64()+4000;
        draw();
        RECT bounds{};
        MONITORINFO monitor{sizeof(monitor)};
        if (GetWindowRect(hwnd,&bounds) && GetMonitorInfoW(MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST),&monitor)) {
            auto& area=monitor.rcWork;
            auto x=std::clamp(bounds.left,area.left,std::max(area.left,area.right-bounds.right+bounds.left));
            auto y=std::clamp(bounds.top,area.top,std::max(area.top,area.bottom-bounds.bottom+bounds.top));
            if (x!=bounds.left || y!=bounds.top) moveTo({x,y});
        }
        if (prefs.hidden) { prefs.hidden=0; save(); }
        ShowWindow(hwnd,SW_SHOWNOACTIVATE);
        step();
    }
};

Avatar::Avatar() : impl_(std::make_unique<Impl>()) {}
LaunchLight::~LaunchLight() { stop(); }
void LaunchLight::stop() {
    if (sprite_) DestroyWindow(sprite_);
    sprite_=nullptr;
}
bool LaunchLight::frame(HWND owner,int dpi,double seconds) {
    if (seconds>=1.6 || seconds<0 || !IsWindowVisible(owner) || GetForegroundWindow()!=owner) return false;
    MONITORINFO monitor{sizeof(monitor)};
    if (!GetMonitorInfoW(MonitorFromWindow(owner,MONITOR_DEFAULTTONEAREST),&monitor)) return false;
    auto area=monitor.rcMonitor;
    const int size=MulDiv(184,dpi,96);
    if (size<64 || size>1200) return false;
    if (!sprite_) {
        sprite_=CreateWindowExW(WS_EX_LAYERED|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TRANSPARENT|WS_EX_TOPMOST,
            L"STATIC",L"",WS_POPUP,0,0,size,size,owner,nullptr,GetModuleHandleW(nullptr),nullptr);
        if (!sprite_) return false;
    }
    HDC dc=CreateCompatibleDC(nullptr);
    if (!dc) return false;
    BITMAPINFO bmi{};
    bmi.bmiHeader={sizeof(BITMAPINFOHEADER),size,-size,1,32,BI_RGB};
    void* pixels{};
    auto bmp=CreateDIBSection(dc,&bmi,DIB_RGB_COLORS,&pixels,nullptr,0);
    bool ok=false;
    if (bmp) {
        auto old=SelectObject(dc,bmp);
        Pose pose{};
        pose.blink=seconds>.91 && seconds<1.05;
        Sprite{static_cast<Pixel*>(pixels),size,size}.draw(pose,nullptr,Outfit::Plain,accent);
        double lift=16*(1-ease(seconds/.42));
        double hop=11*std::sin(pi*std::clamp((seconds-.42)/.53,0.,1.));
        double opacity=ease(seconds/.36)*(1-ease((seconds-1.1)/.5));
        POINT origin{},destination{(area.right+area.left-size)/2,
            (area.top+area.bottom-size)/2+MulDiv(integer(lift-hop),dpi,96)};
        SIZE sz{size,size};
        BLENDFUNCTION blend{AC_SRC_OVER,0,static_cast<BYTE>(integer(255*opacity)),AC_SRC_ALPHA};
        ok=UpdateLayeredWindow(sprite_,nullptr,&destination,&sz,dc,&origin,0,&blend,ULW_ALPHA)!=FALSE;
        SelectObject(dc,old);
        DeleteObject(bmp);
    }
    DeleteDC(dc);
    if (ok && !IsWindowVisible(sprite_)) ShowWindow(sprite_,SW_SHOWNOACTIVATE);
    return ok;
}
Avatar::~Avatar()=default;
#ifdef LEFTY_UI_TESTS
bool testSprite(bool render) {
    {
        PetBank bank;
        if (!bank.load(L"assets/Lefty-pet.lzms")) return false;
        PetData reference;
        bool compare=reference.load(L"assets/Lefty-pet.bin");
        std::array<Pixel,1440> a{},b{};
        std::minstd_rand rng(31);
        unsigned skin=50,action=63;
        std::array<bool,50> skins{};
        std::array<bool,63> actions{};
        for (int i=0;i<5000;++i) {
            unsigned s=nextPetIndex(rng,50,skin),m=nextPetIndex(rng,63,action);
            if (s>=50 || s==skin || m>=63 || m==action) return false;
            skins[skin=s]=actions[action=m]=true;
        }
        if (std::count(skins.begin(),skins.end(),true)!=50 ||
            std::count(actions.begin(),actions.end(),true)!=63) return false;
        FILE* preview{};
        if (render && fopen_s(&preview,"artifacts/ui/pet.bgra","wb")) return false;
        unsigned frames{};
        for (unsigned s=0;s<50;++s) for (unsigned m=0;m<64;++m) {
            auto duration=bank.data.duration(s,m);
            if (!duration || duration>6000 || (compare && duration!=reference.duration(s,m))) return false;
            for (unsigned t=0;t<duration;t+=m?50:125) {
                int x{},y{},u{},v{};
                if (!bank.data.frame(s,m,t,a.data(),x,y)) return false;
                if (compare && (!reference.frame(s,m,t,b.data(),u,v) || x!=u || y!=v || a!=b)) return false;
                if (preview && s==m%50 && t==duration/100*50) fwrite(a.data(),4,a.size(),preview);
                ++frames;
            }
        }
        if (preview) fclose(preview);
        std::printf("pet frames=%u Android comparison=%d shuffle=5000\n",frames,compare);
    }
    {
        // Never call show() or register a global shortcut from this fixture.
        Avatar avatar;
        auto& state=*avatar.impl_;
        state.hwnd=CreateWindowExW(WS_EX_LAYERED|WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,L"STATIC",L"",
            WS_POPUP,0,0,156,130,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
        if (!state.hwnd || IsWindowVisible(state.hwnd)) return false;
        MSG request{};
        avatar.host(nullptr);
        state.requestLooks();
        if (PeekMessageW(&request,state.hwnd,WM_APP+44,WM_APP+44,PM_REMOVE)) return false;
        avatar.host(state.hwnd);
        state.requestLooks();
        if (!PeekMessageW(&request,state.hwnd,WM_APP+44,WM_APP+44,PM_REMOVE) || request.wParam || request.lParam)
            return false;
        state.reduced=true;
        Portrait temporary(side*side,0xffaabbcc);
        state.applyPortrait(temporary,IDCANCEL);
        if (state.portrait || !state.photo.empty()) return false;
        state.applyPortrait(temporary,IDNO);
        if (!state.portrait || !state.sessionOnly || state.storedPhoto || state.photo.front()!=0xffaabbcc) return false;
        state.play(Move::Fly);
        if (state.portrait || !state.holdingStill || state.pose.move!=Move::Fly || state.traveling) return false;
        auto began=GetTickCount64();
        state.play(Move::Hop);
        if (state.portrait || !state.holdingStill || state.pose.move!=Move::Hop || state.traveling) return false;
        state.handle(WM_TIMER,stillTimer,0);
        if (!state.holdingStill) return false;
        MSG message{};
        while (!PeekMessageW(&message,state.hwnd,WM_TIMER,WM_TIMER,PM_REMOVE)) {
            if (GetTickCount64()-began>7000) return false;
            Sleep(5);
        }
        if (message.wParam!=stillTimer) return false;
        state.handle(WM_TIMER,stillTimer,0);
        auto elapsed=GetTickCount64()-began;
        std::printf("reduced motion hold=%llu ms\n",elapsed);
        if (elapsed<stillHoldMs) return false;
        if (!state.portrait || state.holdingStill || state.pose.move!=Move::Rest || IsWindowVisible(state.hwnd)) return false;
        state.forgetPortrait();
        if (state.portrait || !state.photo.empty() || state.sessionOnly) return false;
        state.prefs.paused=0;
        avatar.keyPress();
        state.prefs.paused=1;
        avatar.keyPress();
        if (state.daily!=1) return false;
        state.pet=std::make_unique<PetBank>();
        if (state.fitAxis(0,100,1000,36,4)!=-4 || state.fitAxis(-100,0,1000,36,4)!=4 ||
            state.fitAxis(-100,0,0,200,4)!=-2 || state.fitAxis(0,0,0,0,4)!=0) return false;
        if (!state.pet->load(L"assets/Lefty-pet.lzms") || !state.playPet(49,63) ||
            state.traveling || state.clip!=63 || IsWindowVisible(state.hwnd)) return false;
        state.reduced=false;
        state.prefs.stationary=1;
        if (!state.playPet(3,17) || state.traveling || !state.samplePet(state.moveStart+6000) ||
            state.clip || state.skin!=3 || !state.pet) return false;
        state.hide();
        state.hide();
        if (state.pet || !state.resumePet || state.gridPresented) return false;
        state.restorePet(L"assets/Lefty-pet.lzms");
        if (!state.pet || state.resumePet || state.skin!=3 || state.clip) return false;
        state.hide();
        state.restorePet({});
        if (state.pet || state.resumePet || IsWindowVisible(state.hwnd)) return false;
    }
    for (int previous=0;previous<=18;++previous) {
        std::array<bool,19> seen{};
        for (unsigned j=0;j<36;++j) {
            auto selected=static_cast<size_t>(chooseMove(static_cast<Move>(previous),j));
            if (!selected || selected>=seen.size() || selected==static_cast<size_t>(previous)) return false;
            seen[selected]=true;
        }
        if (std::count(seen.begin(),seen.end(),true)!=(previous?17:18)) return false;
    }
    for (auto m:{Move::Hop,Move::Ride,Move::Fly,Move::Skate}) {
        RECT home{-1430,-590,-1274,-460}, work{-1440,-900,0,0};
        for (int j=0;j<=120;++j) {
            auto pt=travelPosition(home,work,j/120.,m);
            if (pt.x<work.left || pt.x+156>work.right || pt.y<work.top || pt.y+130>work.bottom) return false;
            if ((j==0 || j==120) && (pt.x!=home.left||pt.y!=home.top)) return false;
        }
    }
    Portrait photo(side*side,0xffeeffee);
    for (auto path : {L"src\\Luobi\\Tips\\Alipay.jpg",L"src\\Luobi\\Tips\\WeChat.png"}) {
        wchar_t absolute[MAX_PATH]{};
        auto n=GetFullPathNameW(path,MAX_PATH,absolute,nullptr);
        Portrait decoded;
        if (!n || n>=MAX_PATH || !decode(absolute,decoded) || decoded.size()!=side*side) return false;
        if (decode(L"",decoded) || decoded.size()!=side*side) return false;
    }
    for (int w : {84,156,336,672}) {
        int h=w*5/6;
        std::vector<Pixel> pixels(2+w*h,0x12345678);
        Sprite frame{pixels.data()+1,w,h};
        for (int i=1;i<=18;++i) {
            auto action=static_cast<Move>(i);
            auto p=stillPose(action);
            if (p.move!=action || !(p==stillPose(action))) return false;
            frame.draw(p,nullptr,Outfit::Plain,accent);
            if (pixels.front()!=0x12345678 || pixels.back()!=0x12345678 ||
                std::none_of(pixels.begin()+1,pixels.end()-1,[](Pixel c){return c!=0;})) return false;
        }
        if (render && w==156) {
            FILE* fp{};
            if (fopen_s(&fp,"artifacts/ui/poses.bgra","wb")) return false;
            for (int n=0;n<24;++n) {
                Pose pose{};
                pose.strike=n==1?-1:n==2?1:0;
                pose.heart=n==3?128:0;
                pose.blink=n==4;
                pose.move=n>5?static_cast<Move>(n-5):Move::Rest;
                pose.frame=n>=16?47:9;
                pose.lift=n==15?112:0;
                frame.draw(pose,nullptr,static_cast<Outfit>(n%9),accent);
                if (fwrite(frame.data,sizeof(Pixel),w*h,fp)!=static_cast<size_t>(w*h)) {
                    fclose(fp);
                    return false;
                }
            }
            fclose(fp);
        }
        for (int i=0;i<=18;++i) for (int j=0;j<24;++j) {
            Pose p{};
            p.frame=i>=11?j*5:j;
            p.move=static_cast<Move>(i);
            p.lift=i==10?112:0;
            p.blink=j==1;
            p.heart=i==0?j*6:0;
            p.strike=i==0?j%3-1:0;
            frame.draw(p,i==0 && j==0?&photo:nullptr,static_cast<Outfit>(j%9),tones[j%5]);
            if (pixels.front()!=0x12345678 || pixels.back()!=0x12345678 ||
                std::none_of(pixels.begin()+1,pixels.end()-1,[](Pixel c){return c!=0;})) return false;
        }
    }
    return true;
}
#endif
void Avatar::show(bool english) { language(english); impl_->show(); }
void Avatar::showOptions(bool english) {
    language(english);
    if (!visible()) impl_->show();
    else if (!impl_->menuOpen) impl_->menu(true);
}
void Avatar::language(bool english) {
    impl_->english=english;
    if (impl_->hwnd) SetWindowTextW(impl_->hwnd,english?L"Lefty":L"小左");
}
void Avatar::randomTrick(bool english) {
    language(english);
    impl_->randomTrick();
}
void Avatar::trickShortcut(const std::wstring& value) {
    impl_->trickKey=value;
    trickHint(value);
}
void Avatar::host(HWND router) {
    DWORD process{};
    impl_->router=router && GetWindowThreadProcessId(router,&process) && process==GetCurrentProcessId()?router:nullptr;
}
void Avatar::reloadLooks() {
    impl_->interrupt();
    if (!impl_->loadPack()) return;
    if (visible()) {
        impl_->step();
        impl_->draw();
    }
}
void Avatar::hide() {
    impl_->hide();
}
void Avatar::preferences(bool persist) { impl_->load(persist); }
bool Avatar::preferredVisible() const { return !impl_->prefs.hidden; }
void Avatar::keyPress() {
    if (impl_->prefs.paused) return;
    impl_->checkDay();
    if (impl_->daily<UINT_MAX) ++impl_->daily;
}
bool Avatar::visible() const { return impl_->hwnd && IsWindowVisible(impl_->hwnd); }
void Avatar::pulse() {
    if (!visible() || impl_->reduced) return;
    if (impl_->pet) {
        if (!impl_->clip) impl_->playPet(impl_->skin,6);
        return;
    }
    impl_->interrupt();
    impl_->right=!impl_->right;
    impl_->keyUntil=GetTickCount64()+380;
    impl_->step();
}
}
