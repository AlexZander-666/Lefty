#include "uninstall.h"
#include "programs.h"
#include <commctrl.h>
#include <dwmapi.h>
#include <objbase.h>
#include <shellapi.h>
#include <uxtheme.h>
#include <windowsx.h>
#include <algorithm>
#include <array>
#include <cwctype>
#include <atomic>
#include <stdexcept>
#include <thread>
#include <utility>

#pragma comment(lib, "comctl32.lib")
#pragma comment(lib, "dwmapi.lib")
#pragma comment(lib, "uxtheme.lib")

namespace lefty::core {
namespace {
using namespace apps;

struct alignas(DWORD) Template {
    DLGTEMPLATE box{WS_POPUP|WS_CLIPCHILDREN|DS_CENTER,WS_EX_TOOLWINDOW,0,0,0,330,280};
    WORD menu{},windowClass{},title{};
};

enum class Page { Loading, Apps, Review, Waiting, Leftovers, Result };
enum class Work { List, Inspect, Run, Cleanup };
constexpr int refresh=110, settings=111, nextPage=112, search=113, applications=114, cleanup=115;
constexpr UINT_PTR complete=180;

struct Panel {
    bool en;
    int theme;
    const wchar_t* label(const wchar_t* zh,const wchar_t* english) const noexcept { return en?english:zh; }
    const wchar_t* caption() const noexcept {return label(L"滚 · 卸载软件",L"Good Riddance · Uninstall software");}
    HWND window{},heading{},guide{},filter{},list{},paths{},detail{},status{},reload{},system{},primary{},cancel{};
    HWND bar{};
    Progress progress;
    int shownPercent=-2;
    HFONT body{},title{},strong{},subtitle{};
    HBRUSH paperBrush{},fieldBrush{};
    COLORREF paper{},ink{},field{},muted{};
    int dpi=96;
    int hotRow=-1;
    Page page=Page::Loading;
    std::vector<App> apps;
    std::vector<std::size_t> rows;
    Review review;
    Report report;
    std::vector<Item> chosen;
    Work operation=Work::List;
    bool failed=false, busy=false, closing=false, confirming=false;
    std::atomic_bool ready{};
    std::jthread worker;

    Panel(bool english,int value) : en(english),theme(value) {}
    ~Panel() {
        if (worker.joinable()) {worker.request_stop();worker.join();}
        DeleteObject(body); DeleteObject(title); DeleteObject(strong); DeleteObject(subtitle);
        DeleteObject(paperBrush); DeleteObject(fieldBrush);
    }

    int px(int logical) const { return MulDiv(logical,dpi,96); }
    HWND add(const wchar_t* cls, int id, DWORD style, const wchar_t* text=L"", DWORD extended=0) {
        HWND control=CreateWindowExW(extended,cls,text,WS_CHILD|style,0,0,1,1,window,
            reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),GetModuleHandleW(nullptr),nullptr);
        if (!control) throw std::runtime_error("Dialog initialization");
        return control;
    }
    void column(HWND control,int i,const wchar_t* text) {
        LVCOLUMNW col{};
        col.mask=LVCF_TEXT|LVCF_WIDTH;
        col.pszText=const_cast<wchar_t*>(text);
        col.cx=px(130);
        if (ListView_InsertColumn(control,i,&col)==-1) throw std::runtime_error("Columns");
    }
    void insert(HWND control,int row,int sub,const wstring& text) {
        LVITEMW item{};
        item.mask=LVIF_TEXT;
        item.iItem=row;
        item.iSubItem=sub;
        item.pszText=const_cast<wchar_t*>(text.c_str());
        if (!sub) {
            if (ListView_InsertItem(control,&item)!=row) throw std::runtime_error("Row");
        } else if (!ListView_SetItem(control,&item)) throw std::runtime_error("Column");
    }
    void style() {
        HIGHCONTRASTW hc{};
        hc.cbSize=sizeof(hc);
        const bool contrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0) &&
            (hc.dwFlags&HCF_HIGHCONTRASTON);
        BOOL dark=!contrast && theme==1;
        const bool ivory=!contrast && theme==2;
        paper=contrast?GetSysColor(COLOR_WINDOW):dark?RGB(35,35,35):ivory?RGB(247,243,232):RGB(255,255,255);
        field=contrast?GetSysColor(COLOR_BTNFACE):dark?RGB(54,54,54):ivory?RGB(236,230,215):RGB(241,241,241);
        ink=contrast?GetSysColor(COLOR_WINDOWTEXT):dark?RGB(244,244,244):ivory?RGB(48,45,38):RGB(32,32,32);
        muted=contrast?ink:dark?RGB(190,190,190):ivory?RGB(102,95,82):RGB(96,96,96);
        DeleteObject(paperBrush);DeleteObject(fieldBrush);
        paperBrush=CreateSolidBrush(paper);fieldBrush=CreateSolidBrush(field);
        DwmSetWindowAttribute(window,DWMWA_USE_IMMERSIVE_DARK_MODE,&dark,sizeof(dark));
        for (auto control:{list,paths}) {
            SetWindowTheme(control,contrast?nullptr:dark?L"DarkMode_Explorer":L"Explorer",nullptr);
            ListView_SetBkColor(control,paper);
            ListView_SetTextBkColor(control,paper);
            ListView_SetTextColor(control,ink);
        }
        auto makeFont=[&](int size,int weight) {
            return CreateFontW(-px(size),0,0,0,weight,FALSE,FALSE,FALSE,DEFAULT_CHARSET,
                OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,
                en?L"Segoe UI":L"Microsoft YaHei UI");
        };
        auto oldBody=body,oldTitle=title,oldStrong=strong,oldSubtitle=subtitle;
        body=makeFont(13,FW_NORMAL);
        title=makeFont(20,FW_SEMIBOLD);
        strong=makeFont(13,FW_SEMIBOLD);
        subtitle=makeFont(12,FW_NORMAL);
        for (auto control:{heading,guide,filter,list,paths,detail,status,reload,system,primary,cancel})
            SendMessageW(control,WM_SETFONT,reinterpret_cast<WPARAM>(control==heading?title:body),TRUE);
        DeleteObject(oldBody);DeleteObject(oldTitle);DeleteObject(oldStrong);DeleteObject(oldSubtitle);
        InvalidateRect(window,nullptr,TRUE);
    }

    void frame(HDC dc) const {
        RECT r{};
        GetClientRect(window,&r);
        FillRect(dc,&r,paperBrush);
        auto outline=CreateRectRgnIndirect(&r);
        if (outline) {
            GetWindowRgn(window,outline);
            SetDCBrushColor(dc,ink);
            FrameRgn(dc,outline,GetStockBrush(DC_BRUSH),px(2),px(2));
            DeleteObject(outline);
        }
        if (page==Page::Apps) {
            RECT area{};
            GetWindowRect(list,&area);
            MapWindowPoints(nullptr,window,reinterpret_cast<POINT*>(&area),2);
            SetDCBrushColor(dc,muted);
            for (LONG y:{area.top-px(3),area.bottom+px(3)}) {
                RECT line{area.left,y,area.right,y+1};
                FillRect(dc,&line,GetStockBrush(DC_BRUSH));
            }
        }
    }

    void draw(const DRAWITEMSTRUCT& item) const {
        const auto dc=item.hDC;
        RECT r=item.rcItem;
        auto text=[&](const wchar_t* line,RECT box,HFONT font,COLORREF color,UINT align=DT_LEFT) {
            const auto previous=SelectObject(dc,font);
            SetBkMode(dc,TRANSPARENT);
            SetTextColor(dc,color);
            DrawTextW(dc,line,-1,&box,DT_SINGLELINE|DT_NOPREFIX|DT_VCENTER|DT_END_ELLIPSIS|align);
            SelectObject(dc,previous);
        };
        const bool selected=(item.itemState & ODS_SELECTED)!=0;
        if (item.CtlID==applications) {
            FillRect(dc,&r,(selected || hotRow==int(item.itemID))?fieldBrush:paperBrush);
            if (item.itemID>=rows.size() || rows[item.itemID]>=apps.size()) return;
            const auto& app=apps[rows[item.itemID]];
            const LONG middle=(r.top+r.bottom)/2;
            RECT mark{r.left+px(5),middle-px(7),r.left+px(19),middle+px(7)};
            SetDCBrushColor(dc,selected?ink:muted);
            FrameRect(dc,&mark,GetStockBrush(DC_BRUSH));
            if (selected) {InflateRect(&mark,-px(3),-px(3)); FillRect(dc,&mark,GetStockBrush(DC_BRUSH));}
            const auto version=app.version.empty()?wstring(label(L"版本未知",L"Unknown version")):
                label(L"版本 ",L"Version ")+app.version;
            const auto description=(app.publisher.empty()?label(L"未知发布者",L"Unknown publisher"):app.publisher)+
                L"  ·  "+version;
            text(app.name.c_str(),{r.left+px(29),r.top+px(5),r.right-px(5),middle},strong,ink);
            text(description.c_str(),{r.left+px(29),middle+px(1),r.right-px(5),r.bottom-px(5)},subtitle,muted);
        } else {
            wchar_t captionText[128]{};
            GetWindowTextW(item.hwndItem,captionText,128);
            const bool enabled=!(item.itemState&ODS_DISABLED);
            const bool accent=enabled && item.hwndItem==primary && !selected;
            SetDCBrushColor(dc,accent?ink:field);
            FillRect(dc,&r,GetStockBrush(DC_BRUSH));
            if (selected || (item.itemState&ODS_HOTLIGHT)) {
                SetDCBrushColor(dc,muted);
                FrameRect(dc,&r,GetStockBrush(DC_BRUSH));
            }
            text(captionText,r,body,accent?paper:enabled?ink:muted,DT_CENTER);
        }
        if (item.itemState&ODS_FOCUS) {InflateRect(&r,-px(2),-px(2));DrawFocusRect(dc,&r);}
    }

    static LRESULT CALLBACK track(HWND control,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR,DWORD_PTR data) noexcept {
        auto& panel=*reinterpret_cast<Panel*>(data);
        if (msg==WM_NCDESTROY) RemoveWindowSubclass(control,track,1);
        if (msg==WM_MOUSEMOVE || msg==WM_MOUSELEAVE) {
            int hot=-1;
            if (msg==WM_MOUSEMOVE) {
                LVHITTESTINFO hit{};
                hit.pt={GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
                hot=ListView_HitTest(control,&hit);
                TRACKMOUSEEVENT motion{sizeof(motion),TME_LEAVE,control,0};
                TrackMouseEvent(&motion);
            }
            if (hot!=panel.hotRow) {
                panel.hotRow=hot;
                InvalidateRect(control,nullptr,FALSE);
            }
        }
        return DefSubclassProc(control,msg,wp,lp);
    }

    void layout() {
        RECT rect{};
        GetClientRect(window,&rect);
        const int w=rect.right,h=rect.bottom,pad=px(rect.right<px(480)?14:20),gap=px(8);
        const int content=w-2*pad;
        auto place=[](HWND control,int x,int y,int width,int height) {
            MoveWindow(control,x,y,std::max(1,width),std::max(1,height),TRUE);
        };
        place(heading,pad,pad,content,px(30));
        place(guide,pad,pad+px(35),content,px(58));
        const int start=pad+px(page==Page::Apps?40:98);
        const int buttons=h-pad-px(34), bottom=buttons-px(40);
        place(filter,pad,start,content-px(90),px(33));
        place(reload,w-pad-px(82),start,px(82),px(33));
        SendMessageW(filter,EM_SETMARGINS,EC_LEFTMARGIN|EC_RIGHTMARGIN,MAKELPARAM(px(7),px(7)));
        place(list,pad,start+px(46),content,bottom-start-px(46));
        const int details=std::clamp((bottom-start)/3,px(60),px(132));
        place(detail,pad,start,content,page==Page::Leftovers?details:bottom-start);
        place(paths,pad,start+details+gap,content,bottom-start-details-gap);
        place(bar,pad,start+px(16),content,px(22));
        const int usable=std::max(px(270),content-GetSystemMetricsForDpi(SM_CXVSCROLL,dpi)-px(5));
        ListView_SetColumnWidth(list,0,usable);
        ListView_SetColumnWidth(paths,0,px(125));
        ListView_SetColumnWidth(paths,1,std::max(px(250),usable-px(125)));
        place(status,pad,bottom+px(5),content,px(32));
        const int mainWidth=std::min(px(en?140:112),content/3), shortWidth=std::min(px(104),content/4);
        const int settingsWidth=std::min(px(250),content-mainWidth-shortWidth-2*gap);
        SetWindowTextW(system,settingsWidth<px(en?220:182)?label(L"Windows 设置",L"Settings"):
            label(L"打开 Windows 已安装的应用",L"Open installed apps in Windows"));
        place(system,pad,buttons,settingsWidth,px(34));
        place(primary,w-pad-mainWidth,buttons,mainWidth,px(34));
        const bool single=page==Page::Waiting || page==Page::Loading;
        place(cancel,w-pad-shortWidth-(single?0:mainWidth+gap),buttons,shortWidth,px(34));
        InvalidateRect(window,nullptr,FALSE);
    }

    void resize(RECT preferred) {
        MONITORINFO info{};
        info.cbSize=sizeof(info);
        if (!GetMonitorInfoW(MonitorFromRect(&preferred,MONITOR_DEFAULTTONEAREST),&info)) return;
        const auto r=info.rcWork;
        const LONG width=std::min<LONG>(px(556),r.right-r.left),height=std::min<LONG>(px(546),r.bottom-r.top);
        const auto x=std::clamp<LONG>((preferred.left+preferred.right-width)/2,r.left,r.right-width);
        const auto y=std::clamp<LONG>((preferred.top+preferred.bottom-height)/2,r.top,r.bottom-height);
        SetWindowPos(window,nullptr,x,y,width,height,SWP_NOZORDER|SWP_NOACTIVATE);
        const LONG s=px(4),k=2*s,w=width,h=height;
        POINT edge[]{{k,0},{w-k,0},{w-k,s},{w-s,s},{w-s,k},{w,k},{w,h-k},{w-s,h-k},{w-s,h-s},{w-k,h-s},
            {w-k,h},{k,h},{k,h-s},{s,h-s},{s,h-k},{0,h-k},{0,k},{s,k},{s,s},{k,s}};
        auto region=CreatePolygonRgn(edge,static_cast<int>(std::size(edge)),WINDING);
        if (region && !SetWindowRgn(window,region,TRUE)) DeleteObject(region);
        layout();
    }

    void init(HWND dlg) {
        window=dlg;
        dpi=static_cast<int>(GetDpiForWindow(window));
        progress.owner=window;
        SetDialogDpiChangeBehavior(window,DDC_DISABLE_ALL,DDC_DISABLE_ALL);
        SetWindowTextW(window,caption());
        heading=add(L"STATIC",-1,WS_VISIBLE|SS_ENDELLIPSIS|SS_NOPREFIX);
        guide=add(L"STATIC",-1,WS_VISIBLE|SS_NOPREFIX);
        filter=add(L"EDIT",search,WS_TABSTOP|ES_AUTOHSCROLL,L"",WS_EX_CLIENTEDGE);
        SendMessageW(filter,EM_LIMITTEXT,256,0);
        SendMessageW(filter,EM_SETCUEBANNER,TRUE,reinterpret_cast<LPARAM>(
            label(L"搜索名称、版本或发布者",L"Search name, version or publisher")));
        constexpr DWORD listStyle=WS_TABSTOP|LVS_REPORT|LVS_SHOWSELALWAYS|LVS_SINGLESEL|LVS_NOSORTHEADER;
        list=add(WC_LISTVIEWW,applications,listStyle|LVS_OWNERDRAWFIXED|LVS_NOCOLUMNHEADER);
        SetWindowSubclass(list,track,1,reinterpret_cast<DWORD_PTR>(this));
        paths=add(WC_LISTVIEWW,cleanup,listStyle,L"",WS_EX_CLIENTEDGE);
        ListView_SetExtendedListViewStyle(list,LVS_EX_DOUBLEBUFFER|LVS_EX_FULLROWSELECT|LVS_EX_LABELTIP);
        ListView_SetExtendedListViewStyle(paths,LVS_EX_DOUBLEBUFFER|LVS_EX_FULLROWSELECT|LVS_EX_CHECKBOXES|LVS_EX_LABELTIP);
        column(list,0,label(L"应用",L"Application"));
        column(paths,0,label(L"类别",L"Category"));
        column(paths,1,label(L"残留路径",L"Remaining path"));
        detail=add(L"EDIT",-1,ES_READONLY|ES_MULTILINE|WS_VSCROLL|WS_TABSTOP,L"",WS_EX_CLIENTEDGE);
        bar=add(PROGRESS_CLASSW,-1,PBS_SMOOTH);
        SendMessageW(bar,PBM_SETRANGE32,0,100);
        status=add(L"STATIC",-1,WS_VISIBLE|SS_NOPREFIX|SS_ENDELLIPSIS);
        const auto button=WS_TABSTOP|BS_OWNERDRAW;
        reload=add(L"BUTTON",refresh,button,label(L"刷新",L"Refresh"));
        system=add(L"BUTTON",settings,button,label(L"Windows 设置",L"Windows Settings"));
        primary=add(L"BUTTON",nextPage,button);
        cancel=add(L"BUTTON",IDCANCEL,WS_VISIBLE|button,label(L"关闭",L"Close"));
        SendMessageW(window,DM_SETDEFID,IDCANCEL,0);
        style();
        RECT location{};
        GetWindowRect(window,&location);
        resize(location);
    }

    void show(Page value,const wstring& name,const wstring& note,const wstring& feedback) {
        page=value;
        auto visible=[](HWND control,bool on){ShowWindow(control,on?SW_SHOWNA:SW_HIDE);};
        const bool browsing=page==Page::Apps, reviewPage=page==Page::Review, result=page==Page::Result;
        SetWindowTextW(heading,name.c_str());
        SetWindowTextW(guide,note.c_str());
        SetWindowTextW(status,feedback.c_str());
        visible(guide,!note.empty());
        const bool leftovers=page==Page::Leftovers;
        const bool msi=review.plan.route==Route::Msi;
        visible(filter,browsing); visible(list,browsing); visible(paths,leftovers);
        visible(detail,reviewPage||result||leftovers);
        visible(bar,page==Page::Waiting && msi);
        visible(reload,browsing); visible(system,(reviewPage && !review.plan.allowed()) ||
            (result && (failed || report.status!=Status::Removed)));
        visible(primary,browsing||reviewPage||result||leftovers);
        EnableWindow(primary,!browsing && !leftovers && (!reviewPage || review.plan.allowed()));
        SetWindowTextW(primary,browsing?label(L"卸载…",L"Uninstall…"):reviewPage?
            label(L"确认卸载",L"Confirm uninstall"):leftovers?label(L"清理已选项…",L"Clean selected…"):label(L"刷新",L"Refresh"));
        SetWindowTextW(cancel,reviewPage?label(L"取消",L"Cancel"):leftovers?label(L"跳过清理",L"Skip"):page==Page::Waiting?
            (msi?label(L"取消 MSI",L"Cancel MSI"):label(L"停止等待",L"Stop waiting")):label(L"关闭",L"Close"));
        EnableWindow(cancel,TRUE);
        layout();
        if (IsWindowVisible(window)) SetFocus(browsing?filter:cancel);
    }

    void applyFilter() {
        wchar_t text[257]{};
        GetWindowTextW(filter,text,257);
        wstring_view query=text;
        while (!query.empty() && iswspace(query.front())) query.remove_prefix(1);
        while (!query.empty() && iswspace(query.back())) query.remove_suffix(1);
        const int prior=ListView_GetNextItem(list,-1,LVNI_SELECTED);
        const auto selected=prior>=0 && static_cast<std::size_t>(prior)<rows.size()?rows[prior]:apps.size();
        hotRow=-1;
        rows.clear();
        EnableWindow(primary,FALSE);
        SendMessageW(list,WM_SETREDRAW,FALSE,0);
        ListView_DeleteAllItems(list);
        for (std::size_t i=0;i<apps.size();++i) {
            const auto& app=apps[i];
            if (!matches(app,query)) continue;
            const auto index=static_cast<int>(rows.size());
            rows.push_back(i);
            insert(list,index,0,app.name+L"  "+app.publisher+L"  "+app.version);
            if (i==selected)
                ListView_SetItemState(list,index,LVIS_SELECTED|LVIS_FOCUSED,LVIS_SELECTED|LVIS_FOCUSED);
        }
        SendMessageW(list,WM_SETREDRAW,TRUE,0);
        InvalidateRect(list,nullptr,TRUE);
        wstring message=apps.empty()?label(L"未找到可卸载的软件。",L"No uninstallable apps found."):
            rows.empty()?label(L"没有找到匹配的软件。",L"No matching apps."):L"";
        SetWindowTextW(status,message.c_str());
    }

    void browse() {
        review={};report={};chosen.clear();
        show(Page::Apps,caption(),L"",L"");
        applyFilter();
    }

    void displayReview() {
        const auto& app=review.app;
        const auto& plan=review.plan;
        const auto scope=app.machine?label(L"所有用户",L"All users"):label(L"当前用户",L"Current user");
        wstring description=app.name+L"  "+app.version+L"\r\n"+app.publisher+L"   ·   "+scope+L"\r\n\r\n";
        description+=app.machine?L"HKEY_LOCAL_MACHINE\\SOFTWARE\\":L"HKEY_CURRENT_USER\\SOFTWARE\\";
        if (app.wow) description+=L"Wow6432Node\\";
        description+=L"Microsoft\\Windows\\CurrentVersion\\Uninstall\\"+app.key+L"\r\n\r\n";
        if (plan.route==Route::Nsis)
            description+=label(L"已识别为 NSIS 卸载程序。选语言时可能显示“安装向导”。请核对软件名，只在明确显示“卸载”时继续。\r\n\r\n",
                L"This NSIS uninstaller may say “Setup” when choosing a language. Check the app name and continue only if you see “Uninstall”.\r\n\r\n");
        if (plan.route==Route::Shared)
            description+=label(L"此软件共用安装和卸载程序。左助会使用已登记的卸载参数。请核对软件名，只在明确显示“卸载”时继续。\r\n\r\n",
                L"Lefty will use the vendor’s registered uninstall option in Setup. Check the app name and continue only if you see “Uninstall”.\r\n\r\n");
        if (plan.route==Route::Direct) {
            description+=label(L"左助内卸载 · 已验证 voidtools 数字签名\r\n",L"Direct removal · verified voidtools signature\r\n");
            description+=plan.file+L"\r\n"+plan.args;
        } else if (plan.route==Route::Msi) {
            description+=label(L"Windows Installer 产品代码\r\n",L"Windows Installer product code\r\n");
            description+=app.key;
        } else {
            description+=label(L"已登记的卸载程序\r\n",L"Registered uninstaller\r\n");
            description+=plan.file+L"\r\n"+plan.args;
        }
        if (!app.location.empty()) {
            description+=label(L"\r\n\r\n安装位置\r\n",L"\r\n\r\nInstall location\r\n");
            description+=app.location;
        }
        SetWindowTextW(detail,description.c_str());
        const auto note=plan.route==Route::Direct?
            label(L"直接移除 Everything、系统服务和可重建索引。保留个人设置，Windows 可能要求授权。",
                  L"Remove Everything, the service and rebuildable indexes. Keep user preferences. Windows may ask for consent.") :
            plan.route==Route::Msi?
            label(L"左助将通过 Windows Installer 卸载，进度在此窗口显示。请按 Windows 提示核对权限。",
                  L"Lefty will use Windows Installer and show its progress here. Review Windows consent prompts.") :
            plan.allowed() ? label(L"卸载可能删除应用数据，请先保存工作。请核对应用、发布者和卸载命令。",
                L"Uninstalling may remove app data. Save your work and review the app, publisher and command.") :
            plan.route==Route::Silent?label(L"该命令可能静默卸载。请改用 Windows 设置。",L"Silent removal blocked. Use Windows Settings.") :
            plan.route==Route::Install?label(L"该命令可能安装或修复软件，已拦截。",L"Install or repair command blocked.") :
            label(L"无法核实卸载命令，已拦截。",L"Unverified uninstaller blocked.");
        show(Page::Review,plan.allowed()?label(L"确认卸载此软件？",L"Uninstall this app?"):
            label(L"未启动卸载",L"Uninstall not started"),note,!plan.allowed()?L"":(review.incomplete || !review.plan.locationConfirmed)?
            label(L"无法核实清理范围。本次仅可卸载。",L"Cleanup unavailable. Only uninstall is allowed.") :
            label(L"确认卸载成功后会再次扫描，清理项目由你另行选择。",
                  L"After removal, choose which verified leftovers to clean."));
    }

    bool readSelection(std::vector<std::size_t>& selected) const {
        if (ListView_GetItemCount(paths)!=static_cast<int>(report.offered.size())) return false;
        for (std::size_t i=0;i<report.offered.size();++i) {
            const auto state=ListView_GetCheckState(paths,static_cast<int>(i));
            if (state==1) selected.push_back(i);
            else if (state!=0) return false;
        }
        return true;
    }

    void selection() {
        int folders=0,keys=0,checked=0;
        std::vector<std::size_t> selectionIndices;
        if (!readSelection(selectionIndices)) {
            EnableWindow(primary,FALSE);
            SetWindowTextW(status,label(L"选项状态异常，请跳过清理。",L"Invalid selection state. Skip cleanup."));
            return;
        }
        checked=static_cast<int>(selectionIndices.size());
        for (std::size_t i=0;i<report.offered.size();++i) {
            if (report.offered[i].registry) ++keys; else ++folders;
        }
        wstring counts=label(L"文件夹 ",L"Folders ");
        counts+=std::to_wstring(folders)+label(L"    注册表项 ",L"    Registry keys ")+std::to_wstring(keys)+
            label(L"    已选 ",L"    Selected ")+std::to_wstring(checked);
        if (!report.retained.empty()) counts+=label(L"    保留待核对 ",L"    Kept ")+std::to_wstring(report.retained.size());
        SetWindowTextW(status,counts.c_str());
        EnableWindow(primary,checked && !report.consumed);
        const int selected=ListView_GetNextItem(paths,-1,LVNI_SELECTED);
        wstring text=review.app.name+L"  "+review.app.version;
        if (selected>=0 && static_cast<std::size_t>(selected)<report.offered.size()) {
            const auto& item=report.offered[selected];
            text+=item.registry?label(L"\r\n注册表项及其全部子项\r\n",L"\r\nRegistry key and all subkeys\r\n"):
                label(L"\r\n文件夹及其中全部文件\r\n",L"\r\nFolder and all files inside\r\n");
            text+=item.path;
        } else text+=label(L"\r\n选择一行可查看完整路径。权限不足或被占用的项目会保留，不自动提权。",
                           L"\r\nSelect a row for its full path. Locked or protected items are kept. No elevation for cleanup.");
        SetWindowTextW(detail,text.c_str());
    }

    void leftovers() {
        ListView_DeleteAllItems(paths);
        chosen.clear();
        for (std::size_t i=0;i<report.offered.size();++i) {
            const auto& item=report.offered[i];
            insert(paths,static_cast<int>(i),0,item.registry?label(L"注册表",L"Registry"):label(L"文件夹",L"Folder"));
            insert(paths,static_cast<int>(i),1,item.path);
            ListView_SetCheckState(paths,static_cast<int>(i),FALSE);
        }
        show(Page::Leftovers,label(L"已确认卸载 · 可选清理",L"Removal verified · Optional cleanup"),
            label(L"永久删除可能影响个人数据。Program Files 或 HKLM 项可能因权限不足或占用而保留，清理不会自动提权。",
                L"Deletion can affect personal data. Protected or locked Program Files and HKLM items may remain. Cleanup never elevates."),L"");
        selection();
    }

    const wchar_t* outcome() const {
        switch(report.status) {
        case Status::Blocked:return label(L"未启动卸载",L"Uninstall not started");
        case Status::Changed:return label(L"安装信息已更改",L"Installation changed");
        case Status::Failed:return label(L"卸载失败",L"Uninstall failed");
        case Status::Stopped:return label(L"已停止等待",L"Stopped waiting");
        case Status::Cancelled:return label(L"已取消卸载",L"Uninstall cancelled");
        case Status::Restart:return label(L"需要重启",L"Restart required");
        case Status::Installed:return label(L"未能验证卸载结果",L"Removal not verified");
        case Status::MissingAfterError:return label(L"请核对卸载结果",L"Check removal status");
        case Status::Removed:return label(L"卸载成功",L"Uninstalled");
        default:return label(L"未能验证卸载结果",L"Removal not verified");
        }
    }

    const wchar_t* advice() const noexcept {
        switch (report.status) {
        case Status::Cancelled:
            return label(L"卸载已取消，未清理文件或注册表。请刷新列表查看当前状态。",
                L"Removal was cancelled. No cleanup was performed. Refresh to verify the current state.");
        case Status::Stopped:
            return label(L"已停止等待，厂商卸载程序可能仍在运行。请等待结束再刷新，未执行清理。",
                L"The vendor uninstaller may still be running. Wait for it to finish, then refresh. No cleanup was performed.");
        case Status::Restart:
            return label(L"卸载程序要求重启。本次未清理残留。请保存工作并重启 Windows 后刷新。",
                L"Restart required. Save your work and restart Windows before checking again. No cleanup was performed.");
        case Status::Failed:
            return label(L"卸载进程返回了错误。请核对退出码和安装状态，未执行清理。",
                L"The uninstaller returned an error. Check the exit code and installation state. No cleanup was performed.");
        case Status::Installed:
            return label(L"安装记录仍存在。卸载可能尚未结束，请等待后刷新。未执行清理。",
                L"The app is still registered. Wait for the uninstaller to finish before refreshing. No cleanup was performed.");
        case Status::MissingAfterError:
            return label(L"安装记录已消失，但有进程异常退出。未清理残留，请核对状态，避免重复卸载。",
                L"A process failed and the installation entry disappeared. No cleanup was performed. Check before trying again.");
        case Status::Changed:
            return label(L"信息与确认时不一致。请刷新后重新核对，未执行清理。",
                L"Installation details changed. Refresh and review the app again. No cleanup was performed.");
        case Status::Removed:
            if (report.incomplete) return label(L"已确认卸载，但无法完成残留核验，未执行清理。",
                L"Removal verified. Could not verify all leftovers. No cleanup was performed.");
            if (!report.pending.empty()) return label(L"权限不足、文件占用或内容变化可能造成清理失败。未自动提权，请核对下方路径。",
                L"Items may be locked, changed or protected. No elevation was attempted. Check the paths below.");
            if (!report.retained.empty()) return label(L"部分项目归属或身份不确定，已保留。请核对下方路径。",
                L"Some items were kept because ownership or identity was uncertain. Review the paths below.");
            if (report.consumed) return label(L"所选项目已处理。其他项目和无法确认归属的内容均保留。",
                L"Selected items were processed. Unselected and unverified items were kept.");
            if (report.offered.empty()) return label(L"复扫未找到可确认归属的残留。其他位置可能仍有数据。",
                L"No verified leftovers were found. Data may remain elsewhere.");
            return label(L"你已跳过清理。文件夹和注册表项均保留。",L"Cleanup skipped. Folders and registry keys were kept.");
        default:
            return label(L"未能确认卸载结果。请刷新列表或在 Windows 设置中核对，未执行清理。",
                L"Removal could not be verified. Refresh or check Windows Settings. No cleanup was performed.");
        }
    }

    void result() {
        auto text=review.app.name+L"\r\n"+review.app.version+L"  "+review.app.publisher;
        if (report.exit) {
            text+=review.plan.route==Route::Msi?label(L"\r\nWindows Installer 返回码 ",L"\r\nWindows Installer result "):
                report.exit->worker?label(L"\r\n辅助进程退出码 ",L"\r\nWorker exit code "):
                label(L"\r\n卸载程序退出码 ",L"\r\nUninstaller exit code ");
            text+=std::to_wstring(report.exit->code);
        }
        text+=label(L"\r\n\r\n残留清理\r\n",L"\r\n\r\nLeftover cleanup\r\n");
        if (report.status==Status::Removed && report.consumed) {
            const auto pending=std::min(chosen.size(),report.pending.size());
            text+=pending==0?label(L"清理完成",L"Cleanup complete"):pending==chosen.size()?
                label(L"清理未完成",L"Cleanup incomplete"):label(L"部分项目未清理",L"Partial cleanup");
            text+=label(L"\r\n已核实处理 ",L"\r\nVerified cleanup ")+
                std::to_wstring(chosen.size()-pending)+L" / "+std::to_wstring(chosen.size());
            if (report.offered.size()>chosen.size()) text+=label(L"    未勾选 ",L"    Unchecked ")+
                std::to_wstring(report.offered.size()-chosen.size());
        } else text+=label(L"未执行清理",L"Cleanup skipped");
        if (!report.pending.empty()) {
            text+=label(L"\r\n未清理的路径",L"\r\nUnresolved paths");
            for (const auto& path : report.pending) text+=L"\r\n"+path;
        }
        if (!report.retained.empty()) {
            text+=label(L"\r\n\r\n保留待核对（归属不明、身份变化或无法访问）",
                        L"\r\n\r\nKept for review (unverified, changed or inaccessible)");
            for (const auto& path : report.retained) text+=L"\r\n"+path;
        }
        SetWindowTextW(detail,text.c_str());
        show(Page::Result,outcome(),advice(),L"");
    }

    void start(Work task) {
        if (busy) return;
        failed=false;
        operation=task;
        ready=false;
        progress.percent=-1;
        progress.scanning=false;
        shownPercent=-2;
        if (!SetTimer(window,complete,60,nullptr)) throw std::runtime_error("Timer unavailable");
        busy=true;
        if (task==Work::Run) {
            const bool msi=review.plan.route==Route::Msi;
            SendMessageW(bar,PBM_SETPOS,0,0);
            show(Page::Waiting,review.plan.route==Route::Direct?label(L"左助正在卸载",L"Uninstalling in Lefty"):
                msi?label(L"Windows Installer 正在卸载",L"Windows Installer removal"):
                label(L"等待厂商卸载程序",L"Waiting for the uninstaller"),review.app.name,
                review.plan.route==Route::Direct?label(L"请核对 Windows 的管理员授权提示。",L"Review the Windows consent prompt."):
                msi?label(L"正在核实产品代码…",L"Verifying product code…"):
                label(L"停止等待不会终止卸载程序。",L"Stopping observation will not close the uninstaller."));
        } else if (task==Work::Cleanup) {
            show(Page::Loading,label(L"正在重新核对并清理",L"Rechecking and cleaning"),review.app.name,
                label(L"已变更、共享或无法核实的项目将保留。",L"Changed, shared or unverified items will be kept."));
            EnableWindow(cancel,FALSE);
        } else show(Page::Loading,caption(),L"",
            task==Work::List?label(L"正在读取已安装的应用…",L"Loading installed apps…"):
                label(L"正在核对卸载程序和专用路径…",L"Checking the uninstaller and product paths…"));
        if (task==Work::List) {
            rows.clear();
            ListView_DeleteAllItems(list);
        }
        worker=std::jthread([this,task](std::stop_token stop) {
            const auto hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED);
            try {
                if (FAILED(hr)) throw std::runtime_error("COM unavailable");
                if (task==Work::List) apps=installed(stop);
                else if (task==Work::Inspect) review=inspect(review.app,stop);
                else if (task==Work::Run) report=run(review,progress,stop);
                else if (!cleanupSelected(report,chosen,stop)) failed=true;
            } catch (...) {failed=true;}
            if (SUCCEEDED(hr)) CoUninitialize();
            ready=true;
        });
    }

    void updateProgress() {
        if (operation!=Work::Run || !busy) return;
        const int percent=progress.scanning.load() ? 101 : progress.percent.load();
        if (percent==shownPercent) return;
        shownPercent=percent;
        if (percent==101) {
            ShowWindow(bar,SW_HIDE);
            SetWindowTextW(heading,label(L"正在复扫残留",L"Scanning for leftovers"));
            SetWindowTextW(status,label(L"核对文件夹和注册表项的归属与身份…",L"Verifying folder and registry ownership…"));
            SetWindowTextW(cancel,label(L"停止扫描",L"Stop scan"));
        } else if (percent>=0) {
            SendMessageW(bar,PBM_SETPOS,percent,0);
            const auto value=label(L"当前阶段  ",L"Current phase  ")+std::to_wstring(percent)+L"%";
            SetWindowTextW(status,value.c_str());
        }
    }

    void finish() {
        if (!busy) return;
        if (!ready.load()) {updateProgress();return;}
        KillTimer(window,complete);
        worker.join();
        busy=false;
        if (closing) { EndDialog(window,IDCANCEL); return; }
        if (failed && operation==Work::Cleanup) {
            // Preserve the verified uninstall outcome even if a later cleanup
            // was interrupted. Never turn an unverified path into a success.
            if (report.pending.empty())
                for (const auto& item : chosen) report.pending.push_back(item.path);
            report.consumed=true;
            result();
        } else if (failed) {
            SetWindowTextW(detail,L"");
            show(Page::Result,label(L"无法核实状态",L"Status unavailable"),
                label(L"请检查访问权限，刷新列表后核对。",L"Check access permissions, then refresh the list."),L"");
        } else if (operation==Work::List) browse();
        else if (operation==Work::Inspect) displayReview();
        else if (operation==Work::Run && report.status==Status::Removed && !report.offered.empty()) leftovers();
        else result();
    }

    void confirm() {
        if (confirming || !review.plan.allowed()) return;
        confirming=true;
        const bool direct=review.plan.route==Route::Direct || review.plan.route==Route::Msi;
        auto question=wstring(direct?label(L"确认在左助内卸载以下应用？\r\n\r\n",L"Uninstall this application in Lefty?\r\n\r\n"):
            label(L"此应用需要厂商卸载向导。确认打开向导？\r\n\r\n",L"This app requires its vendor's removal wizard. Open it?\r\n\r\n"))+
            review.app.name+L"  "+review.app.version+L"\r\n"+review.app.publisher+
            label(L"\r\n\r\n残留清理需要另行选择和确认。",L"\r\n\r\nCleanup requires separate selection and confirmation.");
        const auto answer=MessageBoxW(window,question.c_str(),label(L"确认卸载",L"Confirm removal"),
            MB_YESNO|MB_DEFBUTTON2|MB_ICONWARNING);
        confirming=false;
        if (answer==IDYES) start(Work::Run);
    }

    void confirmCleanup() {
        if (confirming || !report.verified || report.consumed || report.status!=Status::Removed) return;
        std::vector<std::size_t> indices;
        if (!readSelection(indices) || indices.empty()) { EnableWindow(primary,FALSE);return; }
        confirming=true;
        chosen.clear();
        for (const auto i : indices) {
            const auto& item=report.offered[i];
            const auto warning=item.registry?
                label(L"永久删除此注册表项及其所有值和子项？",L"Permanently delete this key, all values and subkeys?"):
                label(L"永久删除此文件夹及其所有文件？其中可能有个人数据。",L"Permanently delete this folder and all its files? It may contain personal data.");
            auto question=wstring(warning)+L"\r\n\r\n"+item.path+
                label(L"\r\n\r\n选择“否”将取消本次全部清理。",L"\r\n\r\nNo cancels this entire cleanup.");
            if (MessageBoxW(window,question.c_str(),review.app.name.c_str(),
                MB_YESNO|MB_DEFBUTTON2|MB_ICONWARNING)!=IDYES) { chosen.clear(); confirming=false; return; }
            chosen.push_back(item);
        }
        confirming=false;
        std::vector<std::size_t> finalIndices;
        if (readSelection(finalIndices) && finalIndices==indices) start(Work::Cleanup);
        else {chosen.clear();EnableWindow(primary,FALSE);}
    }

    void command(int id,int event) {
        if (confirming) return;
        if (id==IDCANCEL) {
            if (busy) {
                if (operation==Work::Cleanup) return;
                if (ready.load()) {finish();return;}
                if (operation==Work::Run && review.plan.route==Route::Msi && !progress.scanning) {
                    confirming=true;
                    const auto answer=MessageBoxW(window,label(L"请求 Windows Installer 取消本次卸载？",
                        L"Ask Windows Installer to cancel removal?"),review.app.name.c_str(),
                        MB_YESNO|MB_DEFBUTTON2|MB_ICONQUESTION);
                    confirming=false;
                    if (answer!=IDYES || !busy) return;
                }
                closing=operation!=Work::Run;
                worker.request_stop();
                SetWindowTextW(status,label(L"正在停止…",L"Stopping…"));
                EnableWindow(cancel,FALSE);
                return;
            }
            if (page==Page::Review) browse();
            else if (page==Page::Leftovers) result();
            else EndDialog(window,IDCANCEL);
            return;
        }
        if (busy) return;
        if (id==search && event==EN_CHANGE && page==Page::Apps) applyFilter();
        else if (id==settings) {
            if (reinterpret_cast<INT_PTR>(ShellExecuteW(window,L"open",L"ms-settings:appsfeatures",nullptr,nullptr,SW_SHOW))<=32)
                SetWindowTextW(status,label(L"请按 Win + I，打开「应用」中的「已安装的应用」核对。",
                    L"Press Win + I, then check Apps → Installed apps."));
        }
        else if (id==refresh && page==Page::Apps) start(Work::List);
        else if (id==nextPage) {
            if (page==Page::Apps) {
                const auto selected=ListView_GetNextItem(list,-1,LVNI_SELECTED);
                if (selected<0 || static_cast<std::size_t>(selected)>=rows.size()) return;
                review.app=apps[rows[selected]];
                start(Work::Inspect);
            } else if (page==Page::Review) confirm();
            else if (page==Page::Leftovers) confirmCleanup();
            else if (page==Page::Result) start(Work::List);
        }
    }

    static INT_PTR CALLBACK proc(HWND dlg,UINT msg,WPARAM wp,LPARAM lp) noexcept {
        auto p=reinterpret_cast<Panel*>(GetWindowLongPtrW(dlg,DWLP_USER));
        try {
            if (msg==WM_INITDIALOG) {
                p=reinterpret_cast<Panel*>(lp);
                SetWindowLongPtrW(dlg,DWLP_USER,lp);
                p->init(dlg);
#ifndef LEFTY_UNINSTALL_FIXTURE
                p->start(Work::List);
#endif
                return TRUE;
            }
            if (p && msg==WM_MEASUREITEM && wp==applications) {
                reinterpret_cast<MEASUREITEMSTRUCT*>(lp)->itemHeight=p->px(50);
                return TRUE;
            }
            if (!p || !p->cancel) return FALSE;
            switch (msg) {
            case WM_PAINT: {
                PAINTSTRUCT paint{};
                auto dc=BeginPaint(dlg,&paint);
                if (dc) p->frame(dc);
                EndPaint(dlg,&paint);
                return TRUE;
            }
            case WM_PRINTCLIENT:p->frame(reinterpret_cast<HDC>(wp));return TRUE;
            case WM_DRAWITEM:p->draw(*reinterpret_cast<DRAWITEMSTRUCT*>(lp));return TRUE;
            case WM_NCHITTEST: {
                POINT point{GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
                ScreenToClient(dlg,&point);
                if (point.y>=0 && point.y<p->px(p->page==Page::Apps?54:108)) {
                    SetWindowLongPtrW(dlg,DWLP_MSGRESULT,HTCAPTION);
                    return TRUE;
                }
                break;
            }
            case WM_SETTINGCHANGE:case WM_SYSCOLORCHANGE:p->style();p->layout();return TRUE;
            case WM_CLOSE: p->command(IDCANCEL,0); return TRUE;
            case WM_COMMAND: p->command(LOWORD(wp),HIWORD(wp));return TRUE;
            case WM_NOTIFY: {
                const auto info=reinterpret_cast<NMHDR*>(lp);
                if (info->hwndFrom==p->list && p->page==Page::Apps) {
                    if (info->code==LVN_ITEMCHANGED)
                        EnableWindow(p->primary,ListView_GetSelectedCount(p->list)>0);
                    if (info->code==NM_DBLCLK || info->code==NM_RETURN) p->command(nextPage,0);
                }
                if (info->hwndFrom==p->paths && p->page==Page::Leftovers && info->code==LVN_ITEMCHANGED)
                    p->selection();
                break;
            }
            case WM_TIMER: if (wp==complete && !p->confirming) p->finish();return TRUE;
            case WM_DPICHANGED:
                p->dpi=HIWORD(wp);p->style();p->resize(*reinterpret_cast<RECT*>(lp));return TRUE;
            case WM_CTLCOLORDLG:return reinterpret_cast<INT_PTR>(p->paperBrush);
            case WM_CTLCOLORSTATIC:
            case WM_CTLCOLOREDIT: {
                const auto dc=reinterpret_cast<HDC>(wp);
                const auto control=reinterpret_cast<HWND>(lp);
                const bool field=control==p->detail || control==p->filter;
                SetTextColor(dc,control==p->guide || control==p->status ? p->muted:p->ink);
                SetBkColor(dc,field?p->field:p->paper);
                return reinterpret_cast<INT_PTR>(field?p->fieldBrush:p->paperBrush);
            }
            }
            return FALSE;
        } catch (...) {EndDialog(dlg,-1);return TRUE;}
    }
};
}

bool showUninstaller(HWND owner,bool english,int theme) noexcept {
    try {
        INITCOMMONCONTROLSEX init{sizeof(init),ICC_LISTVIEW_CLASSES|ICC_PROGRESS_CLASS};
        if (!InitCommonControlsEx(&init)) return false;
        Template resource;
        Panel panel(english,theme);
        return DialogBoxIndirectParamW(GetModuleHandleW(nullptr),&resource.box,owner,Panel::proc,
            reinterpret_cast<LPARAM>(&panel))!=-1;
    } catch (...) {return false;}
}
}
