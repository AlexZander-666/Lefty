#pragma once
#include "pixels.h"
#include "capture.h"
#include "../ui/surface.h"
#include <array>
#include <windowsx.h>

namespace lefty::bar {
// Keyboard commands use the same IDs as pointer buttons.
enum Id { Cancel=256, Copy, Save, Pin, Read, Text, Toggle, Undo, Redo, Ink, Long, Movie, Area, Resize,
          Fit, Reselect, Done, Pause, Options };
struct Button { int id; RECT bounds; const wchar_t* tip; bool enabled; const wchar_t* caption{}; };
constexpr COLORREF surface=RGB(38,40,48),accent=RGB(79,223,255),ink=RGB(255,255,255),dim=RGB(115,119,129);
inline void fill(HDC dc,RECT r,COLORREF color) {
    SetDCBrushColor(dc,color);
    FillRect(dc,&r,GetStockBrush(DC_BRUSH));
}
inline void stroke(HDC dc,RECT r,COLORREF color) {
    SetDCBrushColor(dc,color);
    FrameRect(dc,&r,GetStockBrush(DC_BRUSH));
}
inline void box(HDC dc,RECT r,COLORREF color,int radius) {
    ::lefty::surface::roundBox(dc,r,radius,color);
}
class Font {
    HDC dc;
    HFONT handle;
    HGDIOBJ old;
public:
    Font(HDC device,int size,int weight=FW_MEDIUM):dc(device) {
        handle=CreateFontW(-size,0,0,0,weight,0,0,0,DEFAULT_CHARSET,0,0,CLEARTYPE_QUALITY,0,L"Microsoft YaHei UI");
        old=SelectObject(dc,handle);SetBkMode(dc,TRANSPARENT);
    }
    ~Font(){SelectObject(dc,old);DeleteObject(handle);}
};
inline void text(HDC dc,RECT r,const wchar_t* str,COLORREF color=ink) {
    SetTextColor(dc,color);
    DrawTextW(dc,str,-1,&r,DT_SINGLELINE|DT_VCENTER|DT_CENTER|DT_END_ELLIPSIS|DT_NOPREFIX);
}
inline void symbol(HDC dc,int id,POINT c,int size,COLORREF color) {
    auto pen=CreatePen(PS_SOLID,std::max(2,size/12),color);
    auto old=SelectObject(dc,pen);
    auto brush=SelectObject(dc,GetStockBrush(NULL_BRUSH));
    auto x=[&](int n){return c.x+MulDiv(n,size,24);};
    auto y=[&](int n){return c.y+MulDiv(n,size,24);};
    auto line=[&](int a,int b,int d,int e){MoveToEx(dc,x(a),y(b),nullptr);LineTo(dc,x(d),y(e));};
    auto rect=[&](int a,int b,int d,int e){Rectangle(dc,x(a),y(b),x(d),y(e));};
    auto oval=[&](int a,int b,int d,int e){Ellipse(dc,x(a),y(b),x(d),y(e));};
    switch (id) {
    case Area: case Resize:
        line(-10,-6,6,-6);line(-6,-10,-6,6);line(-6,6,10,6);line(6,-6,6,10);break;
    case Long:
        rect(-7,-10,7,10);line(0,-6,0,5);line(-4,1,0,5);line(0,5,4,1);break;
    case Movie:
        rect(-10,-6,3,7);line(3,-1,10,-6);line(10,-6,10,6);line(10,6,3,1);break;
    case 'B': rect(-9,-7,10,8);break;
    case 'E': oval(-10,-8,10,8);break;
    case 'A': line(-8,8,8,-8);line(-1,-8,8,-8);line(8,-8,8,1);break;
    case 'P':case 'H':
        line(-9,9,-7,3);line(-7,3,5,-9);line(5,-9,9,-5);line(9,-5,-3,7);line(-3,7,-9,9);
        if (id=='H') line(-1,9,10,9);else line(1,-5,5,-1);
        break;
    case 'T': line(-8,-8,8,-8);line(0,-8,0,8);line(-4,8,4,8);break;
    case 'N': oval(-10,-10,10,10);line(-3,-3,0,-5);line(0,-5,0,5);line(-3,5,3,5);break;
    case 'M':
        for (int j=-1;j<=1;++j) for(int i=-1;i<=1;++i)
            if ((i+j)%2==0) fill(dc,{x(i*6-3),y(j*6-3),x(i*6+3),y(j*6+3)},color);
        break;
    case 'X': fill(dc,{x(-9),y(-6),x(10),y(7)},color);break;
    case Undo: case Redo: {
        int d=id==Undo?1:-1;
        line(-9*d,-2,5*d,-2);line(5*d,-2,8*d,1);line(8*d,1,8*d,5);line(8*d,5,5*d,8);
        line(5*d,8,-2*d,8);line(-4*d,-7,-9*d,-2);line(-9*d,-2,-4*d,3);break;
    }
    case Read:
        line(-8,7,-8,-7);line(-8,-7,-3,-7);line(3,-7,8,-7);line(8,-7,8,7);
        line(-4,6,0,-3);line(0,-3,4,6);line(-2,2,2,2);break;
    case Text:
        rect(-7,-9,7,9);for (int i=-4;i<=4;i+=4) line(-4,i,4,i);break;
    case Copy:
        rect(-4,-4,9,9);line(-8,4,-8,-8);line(-8,-8,4,-8);break;
    case Toggle: oval(-10,-6,10,6);oval(-3,-3,3,3);break;
    case Pin:
        line(-5,-9,5,-9);line(-4,-9,-4,-1);line(4,-9,4,-1);
        line(-4,-1,-8,3);line(4,-1,8,3);line(-8,3,8,3);line(0,3,0,10);break;
    case Save: line(0,-10,0,3);line(-5,-2,0,3);line(0,3,5,-2);line(-9,4,-9,9);line(-9,9,9,9);line(9,9,9,4);break;
    case Fit: oval(-9,-9,4,4);line(2,2,10,10);line(-6,-3,1,-3);line(-3,-6,-3,1);break;
    case Cancel: line(-7,-7,7,7);line(7,-7,-7,7);break;
    case Done: line(-8,0,-3,6);line(-3,6,9,-7);break;
    case Pause: line(-4,-7,-4,7);line(4,-7,4,7);break;
    }
    SelectObject(dc,brush);SelectObject(dc,old);DeleteObject(pen);
}
struct Bar {
    int dpi=96;
    bool en{},visible=true,canToggle{},showOriginal{},contrast{};
    bool snap=true,scroll=true,record=true,pin=true,copy=true,full=true;
    int active{},hover{};
    RECT plate{},screen{};
    std::vector<Button> buttons;
    int px(int dip) const {return MulDiv(dip,dpi,96);}
    const wchar_t* tr(const wchar_t* zh,const wchar_t* english) const {return en?english:zh;}
    const Button* button(int id) const {
        for (auto& b:buttons) if (b.id==id) return &b;
        return nullptr;
    }
    int hit(POINT p) const {
        if (!visible || !PtInRect(&plate,p)) return 0;
        for (auto& b:buttons) if (PtInRect(&b.bounds,p)) return b.enabled?b.id:-1;
        return -1;
    }
    void layout(RECT client,RECT selection,bool selecting,Mode mode,bool editable,bool undo,bool redo) {
        buttons.clear();
        screen=client;
        const int pad=px(5),unit=px(36),margin=px(8);
        int maxWidth=client.right-2*margin-2*pad;
        int x=0,y=0,width=0;
        auto add=[&](int id,const wchar_t* zh,const wchar_t* english,bool enabled=true){
            int n=std::min(unit,maxWidth);
            if (x+n>maxWidth) {x=0;y+=unit;}
            buttons.push_back({id,{x,y,x+n,y+unit},tr(zh,english),enabled});
            x+=n;width=std::max(width,x);
        };
        if (!selecting && mode==Mode::Record) {
            // The review card follows the compact 370-DIP recorder. Leave
            // the capture rectangle clear for handles whenever space allows.
            int w=std::min<int>(px(370),client.right-2*margin);
            int h=std::min<int>(px(201),client.bottom-2*margin);
            LONG left=selection.right+margin,top=selection.top;
            if (left+w>client.right-margin) {
                if (selection.left>=w+2*margin) left=selection.left-w-margin;
                else {
                    left=selection.right-w;
                    top=selection.bottom+margin;
                    if (top+h>client.bottom-margin) {
                        top=selection.top-h-margin;
                        if (top<margin) top=client.bottom-margin-h;
                    }
                }
            }
            left=std::clamp<LONG>(left,margin,std::max<LONG>(margin,client.right-margin-w));
            top=std::clamp<LONG>(top,margin,std::max<LONG>(margin,client.bottom-margin-h));
            plate={left,top,left+w,top+h};
            buttons.push_back({Cancel,{left+w-px(35),top,left+w,top+px(30)},tr(L"取消   Esc",L"Cancel   Esc"),true,L"×"});
            buttons.push_back({Options,{left+px(13),top+px(63),left+w/2,top+px(92)},
                tr(L"格式、声音和时长",L"Format, audio and duration"),true,tr(L"›  高级设置",L"›  Advanced")});
            buttons.push_back({Reselect,{left+w-px(103),top+px(63),left+w-px(13),top+px(92)},
                tr(L"重新拖选   Backspace",L"Reselect   Backspace"),true,tr(L"重新框选",L"Reselect")});
            buttons.push_back({Done,{left+px(14),top+h-px(50),left+w-px(14),top+h-px(14)},
                tr(L"仅录制选区   Enter",L"Record only this area   Enter"),true,tr(L"开始录制",L"Start recording")});
            return;
        }
        if (selecting) {
            if (snap) add(Area,L"截个der   A",L"Snap It   A");
            if (scroll) add(Long,L"一截到底   S",L"The Long Shot   S");
            if (record) add(Movie,L"开录   R",L"Roll Camera   R");
            if (mode==Mode::Snap && canToggle)
                add(Toggle,showOriginal?L"隐藏左助   B":L"显示左助   B",showOriginal?L"Hide Lefty   B":L"Show Lefty   B");
            active=mode==Mode::Snap?Area:mode==Mode::Record?Movie:Long;
        } else {
            add('B',L"矩形",L"Rectangle");
            add('E',L"椭圆",L"Ellipse");
            add('P',L"画笔",L"Pen");
            add('A',L"箭头",L"Arrow");
            add('T',L"插入文字   T",L"Insert text   T");
            add('N',L"序号",L"Number");
            add('H',L"高亮",L"Highlight");
            add('M',L"马赛克   M",L"Mosaic   M");
            add('X',L"实色遮挡",L"Redact");
            add(Ink,L"颜色和粗细",L"Color and size");
            add(Undo,L"撤销   Ctrl+Z",L"Undo   Ctrl+Z",undo);
            add(Redo,L"重做   Ctrl+Y",L"Redo   Ctrl+Y",redo);
            x+=pad;
            if (mode==Mode::Snap && (editable || undo)) {
                if (scroll) add(Long,L"一截到底   S",L"The Long Shot   S",editable);
                if (record) add(Movie,L"开录   R",L"Roll Camera   R",editable);
            }
            if (mode==Mode::Scroll) add(Fit,L"原大或适应窗口   空格",L"Fit or inspect   Space");
        }
        if (mode!=Mode::Record && (!selecting || mode==Mode::Snap)) {
            if (snap) add(Read,L"薅文字   O",L"Grab Text   O");
            if (full) add(Text,L"全抄走   X",L"Grab All Text   X");
            if (pin) add(Pin,L"贴这儿   P",L"Stick It Here   P");
            if (!selecting) add(Save,L"保存 PNG…   Ctrl+S",L"Save PNG…   Ctrl+S");
            x+=pad;
        }
        if (mode!=Mode::Record || selecting) add(Cancel,L"取消   Esc",L"Cancel   Esc");
        if (copy && mode!=Mode::Record && (!selecting || mode==Mode::Snap)) add(Copy,L"抄张图   C",L"Copy Pic   C");
        int bw=width+pad*2,bh=unit+y+pad*2;
        int left=selecting?client.right-bw-px(12):selection.right-bw;
        int top=selecting?client.bottom-bh-px(12):selection.bottom+px(9);
        if (!selecting && top+bh>client.bottom-margin) {
            top=selection.top-bh-px(9);
            if (top<margin) {
                top=client.bottom-margin-bh;
                if (client.right-selection.right>=bw+2*margin) left=selection.right+margin;
                else if (selection.left>=bw+2*margin) left=selection.left-bw-margin;
            }
        }
        left=std::clamp(left,margin,std::max(margin,int(client.right)-margin-bw));
        top=std::clamp(top,margin,std::max(margin,int(client.bottom)-margin-bh));
        plate={left,top,left+bw,top+bh};
        for (auto& b:buttons) OffsetRect(&b.bounds,left+pad,top+pad);
    }
    void label(HDC dc,std::wstring s,POINT at,bool centered=false) const {
        if (s.empty()) return;
        Font font(dc,px(13));
        SIZE size{};
        GetTextExtentPoint32W(dc,s.c_str(),static_cast<int>(s.size()),&size);
        int w=std::min(size.cx+px(24),screen.right-8),h=px(30);
        int x=std::clamp(int(at.x)-(centered?w/2:0),4,std::max(4,int(screen.right)-w-4));
        int y=std::clamp(int(at.y),4,std::max(4,int(screen.bottom)-h-4));
        RECT boxRect{x,y,x+w,y+h};
        box(dc,boxRect,contrast?GetSysColor(COLOR_WINDOW):surface,px(9));
        if (contrast) ::lefty::surface::outline(dc,boxRect,px(9),GetSysColor(COLOR_WINDOWTEXT));
        text(dc,boxRect,s.c_str(),contrast?GetSysColor(COLOR_WINDOWTEXT):ink);
    }
    void paintBar(HDC dc,COLORREF color) const {
        if (!visible) return;
        const auto face=contrast?GetSysColor(COLOR_WINDOW):RGB(38,43,53);
        const auto front=contrast?GetSysColor(COLOR_WINDOWTEXT):ink;
        const auto ring=contrast?front:RGB(102,111,126);
        box(dc,plate,face,px(12));
        ::lefty::surface::outline(dc,plate,px(12),ring);
        int previous=0;
        for (auto& b:buttons) {
            bool selected=b.id==active,over=b.id==hover;
            COLORREF fg=!b.enabled?(contrast?GetSysColor(COLOR_GRAYTEXT):dim):
                selected?(contrast?GetSysColor(COLOR_HIGHLIGHTTEXT):accent):front;
            auto r=b.bounds;InflateRect(&r,-1,-1);
            if (previous && b.bounds.left-previous>=px(5))
                fill(dc,{previous+px(2),r.top+px(8),previous+px(2)+1,r.bottom-px(8)},ring);
            previous=b.bounds.right;
            if (selected) box(dc,r,contrast?GetSysColor(COLOR_HIGHLIGHT):RGB(43,85,101),px(8));
            else if (over && !contrast) box(dc,r,RGB(65,78,93),px(8));
            if (over && contrast) ::lefty::surface::outline(dc,r,px(8),front);
            POINT c{(r.left+r.right)/2,(r.top+r.bottom)/2};
            if (b.id==Ink) {
                RECT swatch{c.x-px(9),c.y-px(7),c.x+px(5),c.y+px(7)};
                box(dc,swatch,color,px(5));
                ::lefty::surface::outline(dc,swatch,px(5),front);
                fill(dc,{c.x+px(7),c.y,c.x+px(12),c.y+px(2)},front);
                fill(dc,{c.x+px(8),c.y+px(2),c.x+px(11),c.y+px(4)},front);
            } else symbol(dc,b.id,c,px(22),fg);
        }
        if (auto b=button(hover)) {
            auto y=plate.top>px(40)?plate.top-px(36):plate.bottom+px(6);
            label(dc,b->tip,{(b->bounds.left+b->bounds.right)/2,y},true);
        }
    }
};
}
