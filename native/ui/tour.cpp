#include "tour.h"
#include "icons.h"
#include <array>
#include <optional>
#include <windowsx.h>
#include <wincodec.h>
#include <wrl/client.h>
#include <dwmapi.h>
#include <algorithm>
#include <vector>
#include <string>
#pragma comment(lib,"windowscodecs")
#pragma comment(lib,"ole32")
#pragma comment(lib,"dwmapi")

namespace lefty::ui {
namespace {
using Microsoft::WRL::ComPtr;
struct Card {
    Action action;
    const wchar_t *keys, *title, *description, *example;
};
constexpr Card zh[] = {
    {Action::Desk,L"Ctrl+3",L"认识工作台",L"左击托盘图标打开工作台，按住 Léfty 标志移动窗口。点文件图标可以查找文件。",L"写下此刻的想法…"},
    {Action::Favorites,L"Ctrl+B",L"把常用工具拖到首页",L"点「还有呢」，把「真敲了啊」拖到顶栏或底栏。拖回「…」就会收起。移动图标不会启动输入，按 Esc 取消拖动。",L"常用功能"},
    {Action::Quick,L"Ctrl+1",L"随手记下一句话",L"快写与工作台各有一份草稿。按 Ctrl+S 保存并复制，再用 Ctrl+V 粘贴。按 Esc 收起，下次可以继续。",L"周六去天台拍星空。"},
    {Action::History,L"Ctrl+2",L"从最近记录复制笔记",L"按 ↑ 或 ↓ 选择，按 Enter 复制。也可以直接单击一条记录。最近只保留 50 条笔记，退出后清除。",L"带上相机。"},
    {Action::Voice,L"",L"设置离线听写",L"在更多菜单打开语音设置，选择 Qwen、Nano 或双模型，设置识别语言、麦克风和最长录音时间。可在线安装或导入文件，然后点应用。",L"Qwen   /   Nano"},
    {Action::Voice,L"Ctrl+W",L"用麦克风听写",L"点击麦克风开始录音，再点一次在本机转写。按 Esc 取消录音，按 Ctrl+Z 撤销插入的文字。",L"周六晚上九点见。"},
    {Action::Capture,L"Ctrl+4",L"截图、标注与保存",L"拖动框选区域。A 画箭头，T 加文字，V 加实色遮挡。O 识别文字，X 复制文字，C 复制图片，P 贴图。Ctrl+S 将截图保存为 PNG。",L"PNG"},
    {Action::Scroll,L"Ctrl+Shift+4",L"向下滚动截长图",L"点击长截图，拖动框选正文后松开鼠标。把指针移回原窗口的选区内，缓慢向下滚动，每屏保留约三分之一重叠。点预览或按 Enter 完成，Esc 取消。",L"在原窗口内滚动"},
    {Action::Record,L"Ctrl+Shift+3",L"录制屏幕区域",L"框选后设置格式、声音和时长。MP4 可选系统声音或麦克风，动图无声。倒计时后，点控制栏下行暂停或继续，上行停止并保存，右击取消。",L"MP4"},
    {Action::Translate,L"Ctrl+Q",L"中英互译",L"安装配套翻译组件后，点翻译图标查看本机译文。切换方向或复制译文时，原来的草稿会保留。",L"See you Saturday."},
    {Action::StartTyping,L"Ctrl+Shift+D",L"确认后模拟输入",L"只选择允许模拟输入的可编辑文本框。按提示核对目标，再用确认键写入。切换焦点可以停止，左助不会代按回车。",L"请确认目标"},
    {Action::Apps,L"Ctrl+Shift+G",L"核对卸载与可选清理",L"点带叉显示器，选择应用，核对发布者和卸载信息。确认卸载成功后再勾选残留，逐项确认永久删除。不确定时请跳过清理。",L"核对卸载"},
    {Action::Theme,L"Ctrl+R",L"调成喜欢的样子",L"打开「皮肤」，切换语言和主题，核对预览后点「应用」。在「好喜欢」里标星，在「一键搞定」里修改或清空按键。",L"明亮   暗黑   米白"}
};
constexpr Card en[] = {
    {Action::Desk,L"Ctrl+3",L"Explore the workspace",L"Click the tray icon to open Lefty. Drag the Léfty logo to move the window. Click the file icon to search by name. ",L"Write a thought…"},
    {Action::Favorites,L"Ctrl+B",L"Arrange your tools",L"Open More Goodies. Drag Go for It to either toolbar. Drag it back to the three dots to put it away. Press Esc to cancel. Dragging never starts typing.",L"Favorite tools"},
    {Action::Quick,L"Ctrl+1",L"Jot down a thought",L"Quick Note has its own draft. Press Ctrl+S to save and copy, then paste with Ctrl+V. Press Esc to hide the note and continue later.",L"Stars on Saturday."},
    {Action::History,L"Ctrl+2",L"Copy a recent note",L"Choose a note with ↑ or ↓ and press Enter to copy. You can also click a note. Only the last 50 are kept. Quitting clears them.",L"Pack the camera."},
    {Action::Voice,L"",L"Set up offline dictation",L"Open Voice settings in More. Choose Qwen, Nano or both. Set the language, microphone and duration. Install or import the files, then click Apply.",L"Qwen   /   Nano"},
    {Action::Voice,L"Ctrl+W",L"Dictate a note",L"Click the microphone to record. Click it again to transcribe on this device. Esc cancels recording. Ctrl+Z undoes the insertion.",L"Meet me at nine."},
    {Action::Capture,L"Ctrl+4",L"Annotate and save",L"Drag to select. Use A for arrows, T for text, V for a solid cover and O for OCR. X copies text, C copies the image and P pins it. Ctrl+S saves a PNG.",L"PNG"},
    {Action::Scroll,L"Ctrl+Shift+4",L"Take a scrolling capture",L"Click Scroll, drag to select and release. Scroll slowly in the original window inside the selection. Keep a third of each screen visible. Click the preview or press Enter to finish.",L"Scroll in this window"},
    {Action::Record,L"Ctrl+Shift+3",L"Record your screen",L"Select the area, format, audio and duration. Only MP4 supports sound. Click the lower row to pause or resume. Click the upper row to stop and save. Right-click to cancel.",L"MP4"},
    {Action::Translate,L"Ctrl+Q",L"Translate your draft",L"Install the translation pack, then click Translate to see the local preview. Reverse direction or copy the result. Your draft stays intact.",L"周六见。"},
    {Action::StartTyping,L"Ctrl+Shift+D",L"Confirm before typing",L"Choose a permitted text field. Verify the target and press the confirmation key. Switch focus to stop. Lefty never presses Enter for you.",L"Confirm target"},
    {Action::Apps,L"Ctrl+Shift+G",L"Review an uninstall",L"Click the monitor marked X. Check the app, publisher and removal details. After verified removal, select leftovers and confirm each permanent deletion. Skip if unsure.",L"Review uninstall"},
    {Action::Theme,L"Ctrl+R",L"Make it yours",L"Open Make It Mine. Preview your language and theme, then click Apply. Use My Faves to star tools and Hotkeys to set or clear a shortcut.",L"Light   Dark   Ivory"}
};
static_assert(std::size(zh)==std::size(en));
constexpr int lastPage=static_cast<int>(std::size(zh))-1;
thread_local std::array<std::optional<std::wstring>,actionCount> guideKeys;
constexpr int lastTick=92;
thread_local std::wstring trickBinding=L"Ctrl+Space";

struct Image {
    UINT w{},h{};
    std::vector<DWORD> pixels;
    bool load(int id) {
        auto resource=FindResourceW(nullptr,MAKEINTRESOURCEW(id),RT_RCDATA);
        if (!resource) return false;
        auto bytes=static_cast<BYTE*>(LockResource(LoadResource(nullptr,resource)));
        auto size=SizeofResource(nullptr,resource);
        if (!bytes || !size) return false;
        ComPtr<IWICImagingFactory> factory;
        ComPtr<IWICStream> stream;
        ComPtr<IWICBitmapDecoder> decoder;
        ComPtr<IWICBitmapFrameDecode> image;
        ComPtr<IWICFormatConverter> converter;
        if (FAILED(CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory))) ||
            FAILED(factory->CreateStream(&stream)) || FAILED(stream->InitializeFromMemory(bytes,size)) ||
            FAILED(factory->CreateDecoderFromStream(stream.Get(),nullptr,WICDecodeMetadataCacheOnLoad,&decoder)) ||
            FAILED(decoder->GetFrame(0,&image)) || FAILED(image->GetSize(&w,&h)) ||
            !w || !h || w>4096 || h>4096 || FAILED(factory->CreateFormatConverter(&converter)) ||
            FAILED(converter->Initialize(image.Get(),GUID_WICPixelFormat32bppBGR,WICBitmapDitherTypeNone,
                nullptr,0,WICBitmapPaletteTypeCustom))) return false;
        pixels.resize(w*h);
        if (FAILED(converter->CopyPixels(nullptr,w*4,w*h*4,reinterpret_cast<BYTE*>(pixels.data())))) {
            pixels.clear();
            return false;
        }
        return true;
    }
    void draw(HDC dc,RECT bounds) const {
        int width=std::min<int>(bounds.right-bounds.left,MulDiv(bounds.bottom-bounds.top,w,h));
        int height=MulDiv(width,h,w);
        BITMAPINFO info{};
        info.bmiHeader={sizeof(BITMAPINFOHEADER),static_cast<LONG>(w),-static_cast<LONG>(h),1,32,BI_RGB};
        SetStretchBltMode(dc,HALFTONE);
        SetBrushOrgEx(dc,0,0,nullptr);
        StretchDIBits(dc,(bounds.left+bounds.right-width)/2,(bounds.top+bounds.bottom-height)/2,
            width,height,0,0,w,h,pixels.data(),&info,DIB_RGB_COLORS,SRCCOPY);
    }
};

struct Panel {
    bool support{},english{},motion{},contents{};
    int theme{},page{},tick{},dpi=96;
    COLORREF paper{},ink{},layer{};
    HWND hwnd{};
    Image image;
    HFONT title{},body{};
    ~Panel() {
        if (hwnd) DestroyWindow(hwnd);
        if (title) DeleteObject(title);
        if (body) DeleteObject(body);
    }
    int px(int n) const { return MulDiv(n,dpi,96); }
    const wchar_t* tr(const wchar_t* cn,const wchar_t* us) const { return english?us:cn; }
    void choose(int n) {
        page=std::clamp(n,0,support?1:lastPage);
        tick=motion?0:lastTick;
        if (support) {
            image.pixels.clear();
            image.load(401+page);
        } else {
            EnableWindow(GetDlgItem(hwnd,10),page>0);
            SetDlgItemTextW(hwnd,11,page==lastPage?tr(L"完成",L"Done"):tr(L"下一步",L"Next"));
            SetDlgItemTextW(hwnd,14,contents?tr(L"返回教程",L"Back to lesson"):tr(L"目录",L"Contents"));
            for (int i=0;i<=lastPage;++i) {
                wchar_t value[85]{};
                swprintf_s(value,L"%02d    %s",i+1,(english?en:zh)[i].title);
                SetDlgItemTextW(hwnd,100+i,value);
                ShowWindow(GetDlgItem(hwnd,100+i),contents?SW_SHOWNA:SW_HIDE);
            }
            for (int id : {10,11,12}) ShowWindow(GetDlgItem(hwnd,id),contents?SW_HIDE:SW_SHOWNA);
        }
        KillTimer(hwnd,1);
        if (motion && !contents) SetTimer(hwnd,1,support?45:34,nullptr);
        InvalidateRect(hwnd,nullptr,FALSE);
        for (int id=10;id<=14;++id) if (auto h=GetDlgItem(hwnd,id)) InvalidateRect(h,nullptr,FALSE);
    }
    void layout() {
        RECT r{};
        GetClientRect(hwnd,&r);
        int w=r.right, h=r.bottom;
        auto move=[&](int id,int x,int y,int width){
            SetWindowPos(GetDlgItem(hwnd,id),nullptr,x,y,width,px(34),SWP_NOZORDER|SWP_NOACTIVATE);
        };
        if (support) {
            move(10,px(18),px(58),w/2-px(20));
            move(11,w/2+px(2),px(58),w/2-px(20));
        } else {
            move(10,w-px(210),h-px(54),px(92));
            move(11,w-px(110),h-px(54),px(92));
            move(12,px(148),h-px(54),px(88));
            move(13,px(242),h-px(54),px(64));
            move(14,px(20),h-px(54),px(122));
            int span=(w-px(45))/2;
            for (int i=0;i<=lastPage;++i) move(100+i,px(20)+(i/7)*(span+px(5)),px(86+42*(i%7)),span);
        }
    }
    void configure() {
        HIGHCONTRASTW hc{sizeof(hc)};
        SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0);
        BOOL on{};
        bool contrast=(hc.dwFlags&HCF_HIGHCONTRASTON)!=0;
        motion=!contrast && SystemParametersInfoW(SPI_GETCLIENTAREAANIMATION,0,&on,0) && on;
        paper=contrast?GetSysColor(COLOR_WINDOW):theme==1?RGB(35,35,35):theme==2?RGB(247,243,232):RGB(255,255,255);
        ink=contrast?GetSysColor(COLOR_WINDOWTEXT):theme==1?RGB(244,244,244):theme==2?RGB(48,45,38):RGB(32,32,32);
        layer=contrast?GetSysColor(COLOR_BTNFACE):theme==1?RGB(54,54,54):theme==2?RGB(236,230,215):RGB(241,241,241);
        BOOL dark=theme==1 && !contrast;
        DwmSetWindowAttribute(hwnd,DWMWA_USE_IMMERSIVE_DARK_MODE,&dark,sizeof(dark));
        auto font=[&](int size,int weight) {
            return CreateFontW(-px(size),0,0,0,weight,0,0,0,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,
                               CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Microsoft YaHei UI");
        };
        if (title) DeleteObject(title);
        if (body) DeleteObject(body);
        title=font(22,FW_SEMIBOLD);
        body=font(15,FW_NORMAL);
    }
    static void rect(HDC dc,RECT r,COLORREF color) {
        SetDCBrushColor(dc,color);
        FillRect(dc,&r,GetStockBrush(DC_BRUSH));
    }
    void text(HDC dc,RECT r,const wchar_t* value,HFONT font,COLORREF color,UINT flags=DT_CENTER|DT_VCENTER|DT_SINGLELINE) const {
        auto old=SelectObject(dc,font);
        SetBkMode(dc,TRANSPARENT);
        SetTextColor(dc,color);
        DrawTextW(dc,value,-1,&r,flags|DT_NOPREFIX);
        SelectObject(dc,old);
    }

    void scene(HDC dc, const Card& card, int width, int top, int bottom) const {
        RECT stage{px(24),top,width-px(24),bottom};
        rect(dc,stage,layer);
        const int x=width/2, y=(top+bottom)/2;
        auto box=[&](int a,int b,int c,int d,COLORREF color){
            rect(dc,{x+px(a),y+px(b),x+px(c),y+px(d)},color);
        };
        auto glyph=[&](Action a,int l,int t,int n=20) {
            icons::glyph(dc,a,x+px(l),y+px(t),px(n),ink);
        };
        auto caption=[&](const wchar_t* value,int l,int t,int r,int b,COLORREF color,UINT flags=DT_CENTER) {
            text(dc,{x+px(l),y+px(t),x+px(r),y+px(b)},value,body,color,flags|DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS);
        };
        auto animate=[&](int start,int length,int span) {
            return MulDiv(std::clamp(tick-start,0,length),span,length);
        };
        auto frame=[&](int a,int b,int c,int d) {
            box(a,b,c,d,ink);
            box(a+2,b+2,c-2,d-2,paper);
        };
        auto type=[&](int l,int t,int r,const wchar_t* phrase,int start) {
            std::wstring sample(phrase, std::min<size_t>(wcslen(phrase),std::max(0,(tick-start)/2)));
            if (tick<74 && tick>=start) sample+=L"│";
            caption(sample.c_str(),l,t,r,t+32,ink,DT_LEFT);
        };
        auto pointer=[&](int a,int b) {
            for (int i=0;i<9;++i) box(a-1,b+2*i-1,a+3+i*2,b+2*i+3,paper);
            box(a+5,b+17,a+12,b+25,paper);
            for (int i=0;i<9;++i) box(a,b+2*i,a+2+i*2,b+2*i+2,ink);
            box(a+6,b+18,a+11,b+24,ink);
        };
        int saved=SaveDC(dc);
        IntersectClipRect(dc,stage.left,stage.top,stage.right,stage.bottom);
        switch(page) {
        case 0:
        case 1: {
            frame(-175,-76,175,76);
            glyph(Action::Character,-159,-63,24);
            glyph(Action::FileSearch,-94,-62);
            glyph(Action::Theme,-51,-62);
            glyph(Action::Translate,-8,-62);
            glyph(Action::Menu,136,-62);
            box(-160,-29,160,26,layer);
            type(-147,-18,146,card.example,5);
            glyph(Action::Capture,-91,39);
            glyph(Action::History,-47,39);
            glyph(Action::Apps,86,39);
            glyph(Action::Favorites,137,39);
            if (page==1) {
                int a=134-animate(9,28,273)+animate(54,32,273),b=-65+animate(9,28,104)-animate(54,32,104);
                if (tick<12 || tick>85) {
                    frame(3,-35,163,13);
                    glyph(Action::Confirm,11,-22);
                    caption(tr(L"真敲了啊",L"Go for It"),41,-33,154,10,ink);
                } else glyph(Action::Confirm,a,b);
                pointer(a+12,b+12);
            } else pointer(80-animate(14,35,163),15-animate(14,35,62));
            break;
        }
        case 2:
        case 5: {
            frame(-201,-30,201,30);
            glyph(Action::Character,-186,-13,26);
            glyph(Action::Voice,-147,-11,22);
            if (page==2 && tick>72) caption(L"Ctrl+S",116,-18,187,18,ink);
            if (page==5 && tick<40) {
                for (int i=0;i<23;++i) {
                    int h=3+((i*13+tick*2)%16);
                    box(-89+i*9,-h,-86+i*9,h,ink);
                }
            } else type(-108,-16,146,card.example,page==5?40:7);
            break;
        }
        case 3: {
            frame(-166,-77,166,77);
            const wchar_t* rows[]={tr(L"周六去天台拍星空。",L"Stars on Saturday."),card.example,
                tr(L"带上三脚架。",L"Bring the tripod.")};
            for (int i=0;i<3;++i) {
                int a=-66+i*45;
                bool selected=i==(tick<26?0:1);
                if (selected) box(-156,a,156,a+41,ink);
                caption(rows[i],-143,a,143,a+41,selected?paper:ink,DT_LEFT);
            }
            break;
        }
        case 4:
        case 11: {
            frame(-165,-63,165,63);
            glyph(page==4?Action::Voice:Action::Apps,-139,-39,32);
            caption(card.example,-88,-43,134,-7,ink,DT_LEFT);
            box(-134,17,134,31,layer);
            if (page==4) box(-134,17,-134+animate(8,60,268),31,ink);
            else {
                box(-134,17,24,31,ink);
                box(55,10,133,39,ink);
                caption(tr(L"核对",L"Review"),55,10,133,39,paper);
                pointer(-62+animate(7,43,155),61-animate(7,43,35));
            }
            break;
        }
        case 6:
        case 7:
        case 8: {
            int right=page==7?65:159;
            frame(-159,-76,right,76);
            int shift=page==7?animate(9,56,140):0;
            for (int i=0;i<16;++i) {
                int t=-57+i*21-shift;
                if (t>=-62 && t<=52) box(-139,t,right-24-(i%3)*24,t+8,layer);
            }
            if (page==7) {
                int h=animate(0,64,96)+48;
                frame(88,-75,159,-75+h);
                for (int n=0;n<h-14;n+=11) box(95,-68+n,150-(n%3)*5,-63+n,ink);
                box(164,-76+h-40,168,-76+h,ink);
                box(-144,36,50,65,ink);
                caption(card.example,-144,36,50,65,paper);
                pointer(-25+animate(0,17,55),-49+animate(12,37,54));
            } else if (page==6) {
                int x2=-120+animate(7,35,228),y2=-47+animate(7,35,94);
                box(-120,-47,x2,-45,ink);
                box(-120,-47,-118,y2,ink);
                box(x2-2,-47,x2,y2,ink);
                box(-120,y2-2,x2,y2,ink);
                if (tick>47) {
                    box(-88,-11,22,-6,RGB(224,64,80));
                    for (int i=0;i<10;++i) box(19+2*i,-24+i*2,22+2*i,6-i,RGB(224,64,80));
                }
                pointer(x2,y2);
            } else {
                box(-112,-40,112,40,ink);
                int value=std::max(0,3-tick/17);
                if (value) {
                    wchar_t digit[]{static_cast<wchar_t>(L'0'+value),0};
                    caption(digit,-68,-27,68,27,paper);
                } else {
                    box(-88,-23,-76,-11,RGB(242,56,79));
                    caption(tr(L"停止并保存",L"Stop and save"),-70,-37,104,-3,paper);
                    box(-102,0,102,1,paper);
                    bool paused=tick>=71 && tick<82;
                    caption(paused?tr(L"继续",L"Resume"):tr(L"暂停",L"Pause"),-96,3,96,37,paper);
                    pointer(66,19-animate(82,10,38));
                }
            }
            break;
        }
        case 9:
        case 10: {
            frame(-173,-62,173,62);
            glyph(card.action,-149,-43,22);
            caption(page==9?tr(L"周六见。",L"See you Saturday."):card.example,-111,-51,150,-14,ink,DT_LEFT);
            box(-148,-3,148,-2,layer);
            if (tick>19) type(-148,9,145,page==9?card.example:tr(L"集合地点在天台。",L"Meet on the rooftop."),19);
            if (page==10 && tick<22) pointer(85-animate(0,20,74),46-animate(0,20,72));
            break;
        }
        default:
            for (int i=0;i<3;++i) {
                int a=-184+i*128;
                auto surface=i==0?RGB(255,255,255):i==1?RGB(35,35,35):RGB(247,243,232);
                auto color=i==1?RGB(241,241,241):RGB(32,32,32);
                if (i==std::min(2,tick/23)) box(a-3,-55,a+113,55,ink);
                box(a,-52,a+110,52,surface);
                icons::glyph(dc,Action::Theme,x+px(a+13),y-px(40),px(20),color);
                box(a+13,0,a+92,4,color);
                box(a+13,16,a+73,20,color);
            }
            break;
        }
        RestoreDC(dc,saved);
    }
    void paint(HDC dc) {
        RECT r{};
        GetClientRect(hwnd,&r);
        int w=r.right,h=r.bottom;
        rect(dc,r,paper);
        if (support) {
            int jump=(tick<16?std::min(tick,16-tick):0);
            text(dc,{px(15),px(8-jump),px(52),px(55-jump)},L"♥",title,RGB(242,56,79));
            text(dc,{px(50),px(8),w-px(8),px(55)},tr(L"谢啦，祝你天天开心哦！",L"Thanks! Have a lovely day!"),title,ink);
            RECT slot{px(16),px(106),w-px(16),h-px(16)};
            if (!image.pixels.empty()) image.draw(dc,slot);
            else text(dc,slot,tr(L"收款码加载失败",L"Could not load the QR code."),body,ink);
        } else {
            auto& card=english?en[page]:zh[page];
            int gap=px(5), strip=(w-px(48)-lastPage*gap)/(lastPage+1);
            for (int i=0; i<=lastPage; ++i) {
                int x=px(24)+i*(strip+gap);
                rect(dc,{x,px(20),x+strip,px(24)},i<=page?ink:layer);
            }
            if (contents) {
                text(dc,{0,px(36),w,px(74)},tr(L"教程目录",L"Contents"),title,ink);
                return;
            }
            text(dc,{px(24),px(36),w-px(128),px(79)},card.title,title,ink,DT_LEFT|DT_SINGLELINE|DT_VCENTER);
            const auto& assigned=guideKeys[static_cast<size_t>(card.action)];
            auto key=assigned && *card.keys?assigned->c_str():card.keys;
            if (*key) {
                rect(dc,{w-px(147),px(40),w-px(24),px(74)},ink);
                text(dc,{w-px(147),px(40),w-px(24),px(74)},key,body,paper);
            }
            scene(dc,card,w,px(90),px(286));
            std::wstring guide=card.description;
            if (page==0) {
                if (trickBinding.empty()) guide+=tr(L"右击小左可随机换装和动作。",L"Right-click Lefty to shuffle outfits and actions.");
                else guide+=tr(L"按 ",L"Press ")+trickBinding+tr(L" 随机换装和动作。",L" to shuffle outfits and actions.");
            }
            text(dc,{px(26),px(310),w-px(26),h-px(61)},guide.c_str(),body,ink,DT_LEFT|DT_WORDBREAK);
        }
    }

    LRESULT handle(UINT m,WPARAM w,LPARAM l) {
        switch (m) {
        case WM_SIZE: layout(); return 0;
        case WM_DPICHANGED: {
            dpi=HIWORD(w);
            configure();
            auto r=reinterpret_cast<RECT*>(l);
            SetWindowPos(hwnd,nullptr,r->left,r->top,r->right-r->left,r->bottom-r->top,SWP_NOZORDER|SWP_NOACTIVATE);
            return 0;
        }
        case WM_ERASEBKGND: return TRUE;
        case WM_TIMER:
            if (++tick >= (support?16:lastTick)) KillTimer(hwnd,1);
            if (support) {
                RECT region{0,0,px(52),px(58)};
                InvalidateRect(hwnd,&region,FALSE);
            } else InvalidateRect(hwnd,nullptr,FALSE);
            return 0;
        case WM_DRAWITEM: {
            const auto& d=*reinterpret_cast<DRAWITEMSTRUCT*>(l);
            bool dark=support?(d.CtlID==static_cast<UINT>(10+page)):d.CtlID==11;
            if (contents) dark=d.CtlID==static_cast<UINT>(100+page);
            if (d.itemState&ODS_SELECTED) dark=!dark;
            rect(d.hDC,d.rcItem,dark?ink:layer);
            wchar_t value[48]{};
            GetWindowTextW(d.hwndItem,value,48);
            auto box=d.rcItem;
            if (d.CtlID>=100) box.left+=px(10);
            text(d.hDC,box,value,body,dark?paper:ink,DT_VCENTER|DT_SINGLELINE|DT_END_ELLIPSIS|
                (d.CtlID>=100?DT_LEFT:DT_CENTER));
            if (d.itemState&ODS_FOCUS) DrawFocusRect(d.hDC,&d.rcItem);
            return TRUE;
        }
        case WM_COMMAND:
            if (LOWORD(w)>=100 && LOWORD(w)<=100+lastPage) {
                contents=false;
                choose(LOWORD(w)-100);
                if (IsWindowVisible(hwnd)) SetFocus(GetDlgItem(hwnd,11));
                return 0;
            }
            switch(LOWORD(w)) {
            case 10: choose(support?0:page-1); break;
            case 11: if (!support && page==lastPage) DestroyWindow(hwnd); else choose(support?1:page+1); break;
            case 12: choose(page); break;
            case 14:
                contents=!contents;
                choose(page);
                if (IsWindowVisible(hwnd)) SetFocus(GetDlgItem(hwnd,contents?100+page:11));
                break;
            case 13:
                english=!english;
                SetDlgItemTextW(hwnd,10,tr(L"上一步",L"Back"));
                SetDlgItemTextW(hwnd,12,tr(L"重播动画",L"Replay"));
                SetDlgItemTextW(hwnd,13,tr(L"EN",L"中文"));
                SetWindowTextW(hwnd,tr(L"左助 · 动画教程",L"Lefty · Animated tour"));
                choose(page);
                break;
            case IDCANCEL: DestroyWindow(hwnd); break;
            }
            return 0;
        case WM_PRINTCLIENT: paint(reinterpret_cast<HDC>(w)); return 0;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            auto dc=BeginPaint(hwnd,&ps);
            try { paint(dc); } catch (...) {}
            EndPaint(hwnd,&ps);
            return 0;
        }
        }
        return DefWindowProcW(hwnd,m,w,l);
    }
    static LRESULT CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l) noexcept {
        auto self=reinterpret_cast<Panel*>(GetWindowLongPtrW(h,GWLP_USERDATA));
        if (m==WM_NCCREATE) {
            self=static_cast<Panel*>(reinterpret_cast<CREATESTRUCTW*>(l)->lpCreateParams);
            self->hwnd=h;
            SetWindowLongPtrW(h,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(self));
        }
        if (m==WM_NCDESTROY && self) {
            self->hwnd=nullptr;
            SetWindowLongPtrW(h,GWLP_USERDATA,0);
            self=nullptr;
        }
        try { if (self) return self->handle(m,w,l); } catch (...) { return 0; }
        return DefWindowProcW(h,m,w,l);
    }
    bool create(HWND owner) {
        WNDCLASSW wc{};
        wc.hInstance=GetModuleHandleW(nullptr);
        wc.lpszClassName=L"Lefty.Native.Intro";
        wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);
        wc.lpfnWndProc=proc;
        if (!RegisterClassW(&wc) && GetLastError()!=ERROR_CLASS_ALREADY_EXISTS) return false;
        MONITORINFO monitor{sizeof(monitor)};
        if (!GetMonitorInfoW(MonitorFromWindow(owner,MONITOR_DEFAULTTONEAREST),&monitor)) return false;
        auto r=monitor.rcWork;
        dpi=static_cast<int>(owner?GetDpiForWindow(owner):GetDpiForSystem());
        int w=std::min<int>(r.right-r.left,px(support?454:602));
        int h=std::min<int>(r.bottom-r.top,px(support?706:495));
        if (!CreateWindowExW(WS_EX_DLGMODALFRAME,wc.lpszClassName,
            support?tr(L"支持左助",L"Support Lefty"):tr(L"左助 · 动画教程",L"Lefty · Animated tour"),
            WS_POPUP|WS_CAPTION|WS_SYSMENU|WS_CLIPCHILDREN,(r.left+r.right-w)/2,(r.top+r.bottom-h)/2,
            w,h,owner,nullptr,wc.hInstance,this)) return false;
        configure();
        auto add=[&](INT_PTR id,const wchar_t* label) {
            return CreateWindowExW(0,L"BUTTON",label,BS_OWNERDRAW|WS_CHILD|WS_VISIBLE|WS_TABSTOP,0,0,1,1,
                hwnd,reinterpret_cast<HMENU>(id),wc.hInstance,nullptr);
        };
        if (!add(10,support?tr(L"支付宝",L"Alipay"):tr(L"上一步",L"Back")) ||
            !add(11,support?tr(L"微信",L"WeChat"):tr(L"下一步",L"Next"))) return false;
        if (!support && (!add(12,tr(L"重播动画",L"Replay")) || !add(13,tr(L"EN",L"中文")))) return false;
        if (!support) {
            if (!add(14,tr(L"目录",L"Contents"))) return false;
            for (int i=0;i<=lastPage;++i) if (!add(100+i,L"")) return false;
        }
        layout();
        choose(0);
        return true;
    }
    void run(HWND owner) {
        if (!create(owner)) return;
        auto prior=GetFocus();
        bool disable=owner && IsWindowEnabled(owner);
        if (disable) EnableWindow(owner,FALSE);
        ShowWindow(hwnd,SW_SHOW);
        SetFocus(GetDlgItem(hwnd,support?10:11));
        MSG msg{};
        while (hwnd) {
            auto result=GetMessageW(&msg,nullptr,0,0);
            if (!result) PostQuitMessage(static_cast<int>(msg.wParam));
            if (result<=0) break;
            if (msg.message==WM_KEYDOWN && (msg.hwnd==hwnd || IsChild(hwnd,msg.hwnd))) {
                if (msg.wParam==VK_ESCAPE) {
                    if (contents) { SendMessageW(hwnd,WM_COMMAND,14,0); continue; }
                    DestroyWindow(hwnd); break;
                }
                if (contents && msg.wParam>=VK_LEFT && msg.wParam<=VK_DOWN) {
                    int i=GetDlgCtrlID(GetFocus())-100;
                    if (i<0 || i>lastPage) i=page;
                    int delta=msg.wParam==VK_LEFT?-7:msg.wParam==VK_RIGHT?7:msg.wParam==VK_UP?-1:1;
                    SetFocus(GetDlgItem(hwnd,100+std::clamp(i+delta,0,lastPage)));
                    continue;
                }
                if (msg.wParam==VK_LEFT || msg.wParam==VK_RIGHT) {
                    SendMessageW(hwnd,WM_COMMAND,msg.wParam==VK_LEFT?10:11,0);
                    continue;
                }
                if (msg.wParam==VK_RETURN) { SendMessageW(msg.hwnd,BM_CLICK,0,0); continue; }
            }
            if (!IsDialogMessageW(hwnd,&msg)) { TranslateMessage(&msg); DispatchMessageW(&msg); }
        }
        if (disable && IsWindow(owner)) {
            EnableWindow(owner,TRUE);
            if (IsWindowVisible(owner)) {
                SetActiveWindow(owner);
                if (IsWindow(prior)) SetFocus(prior);
            }
        }
    }
};

void display(HWND owner,bool english,int theme,bool support) {
    HRESULT hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
    try {
        Panel panel;
        panel.theme=theme;
        panel.english=english;
        panel.support=support;
        panel.run(owner);
    } catch (...) {}
    if (SUCCEEDED(hr)) CoUninitialize();
}
}
void tutorialHint(Action action,const std::wstring& key) { guideKeys.at(static_cast<size_t>(action))=key; }
void trickHint(const std::wstring& key) { trickBinding=key; }
void tour(HWND owner,bool english,int theme) { display(owner,english,theme,false); }
void thanks(HWND owner,bool english,int theme) { display(owner,english,theme,true); }
#ifdef LEFTY_UI_TESTS
bool testPanels(HWND owner,bool(*render)(HWND,int)) {
    for (bool support : {false,true}) for (bool english : {false,true}) {
        Panel panel;
        panel.support=support;
        panel.english=english;
        panel.theme=english?1:2;
        if (!panel.create(owner) || IsWindowVisible(panel.hwnd)) return false;
        for (int i=0; i<=(support?1:lastPage); ++i) {
            panel.choose(i);
            panel.tick=lastTick;
            if (support && (panel.image.pixels.empty() || panel.image.w!=(i?1242u:1080u) ||
                panel.image.h!=(i?1692u:1620u))) return false;
            if (render && !render(panel.hwnd,100+english*20+support*40+i)) return false;
            if (!support && i==8) {
                panel.tick=75;
                if (render && !render(panel.hwnd,171+english)) return false;
            }
        }
        if (!support) {
            SendMessageW(panel.hwnd,WM_COMMAND,14,0);
            if (!panel.contents || (render && !render(panel.hwnd,113+english*20))) return false;
            SendMessageW(panel.hwnd,WM_COMMAND,105,0);
            if (panel.contents || panel.page!=5) return false;
        }
    }
    return true;
}
#endif
}
