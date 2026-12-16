// No real inventory, registry, installer or cleanup backend is linked.
#define LEFTY_UNINSTALL_FIXTURE
#include "../uninstall.cpp"
#include <iostream>

namespace lefty::core::apps {
std::vector<App> installed(std::stop_token) { throw std::logic_error("Unexpected inventory"); }
Review inspect(const App&,std::stop_token) { throw std::logic_error("Unexpected inspection"); }
Report run(const Review&,Progress&,std::stop_token) { throw std::logic_error("Unexpected launch"); }
bool cleanupSelected(Report&,const std::vector<Item>&,std::stop_token) { throw std::logic_error("Unexpected cleanup"); }
}

#define CHECK(v) do { if (!(v)) {std::cerr << "Panel failure at " << __LINE__ << '\n';return 1;} ++checks; } while(false)

int main() {
    using namespace lefty::core;
    using namespace lefty::core::apps;
    INITCOMMONCONTROLSEX init{sizeof(init),ICC_LISTVIEW_CLASSES|ICC_PROGRESS_CLASS};
    int checks=0;
    CHECK(InitCommonControlsEx(&init));
    for (bool english : {false,true}) for (int theme : {0,1,2}) {
        Panel panel(english,theme);
        Template resource;
        const auto window=CreateDialogIndirectParamW(GetModuleHandleW(nullptr),&resource.box,nullptr,
            Panel::proc,reinterpret_cast<LPARAM>(&panel));
        CHECK(window && !IsWindowVisible(window));
        panel.apps = {{false,false,L"Mosaic",L"Mosaic",L"3.2",L"Bright Cloud",
            LR"("C:\Demo\Mosaic\remove.exe")",LR"(C:\Demo\Mosaic)"},
            {false,false,L"Paint",L"图画",L"1.0",L"Example",LR"("D:\Demo\Paint\remove.exe")",LR"(D:\Demo\Paint)"}};
        panel.browse();
        wchar_t heading[160]{},caption[160]{},button[160]{};
        GetWindowTextW(window,caption,160);
        GetWindowTextW(panel.heading,heading,160);
        GetWindowTextW(panel.primary,button,160);
        CHECK(std::wstring_view(caption)==(english?L"Good Riddance · Uninstall software":L"滚 · 卸载软件"));
        CHECK(std::wstring_view(caption)==heading);
        CHECK(std::wstring_view(button)==(english?L"Uninstall…":L"卸载…"));
        CHECK(!(GetWindowLongPtrW(window,GWL_STYLE)&WS_CAPTION));
        auto region=CreateRectRgn(0,0,0,0);
        CHECK(GetWindowRgn(window,region)!=ERROR && !PtInRegion(region,0,0) && PtInRegion(region,24,24));
        DeleteObject(region);
        RECT field{},reloadBox{},item{};
        CHECK(GetWindowRect(panel.filter,&field) && GetWindowRect(panel.reload,&reloadBox));
        CHECK(field.right<reloadBox.left && field.top==reloadBox.top);
        CHECK(ListView_GetItemRect(panel.list,0,&item,LVIR_BOUNDS));
        CHECK(item.bottom-item.top>=panel.px(40));
        CHECK(ListView_GetItemCount(panel.list)==2 && !IsWindowEnabled(panel.primary));
        ListView_SetItemState(panel.list,0,LVIS_SELECTED,LVIS_SELECTED);
        CHECK(IsWindowEnabled(panel.primary));
        SetWindowTextW(panel.filter,L"  Bright   ");
        CHECK(panel.rows.size()==1 && panel.rows[0]==0 && IsWindowEnabled(panel.primary));
        SetWindowTextW(panel.filter,L"图画");
        CHECK(panel.rows.size()==1 && panel.rows[0]==1 && !IsWindowEnabled(panel.primary));
        SetWindowTextW(panel.filter,L"No such entry");
        GetWindowTextW(panel.status,button,160);
        CHECK(std::wstring_view(button)==(english?L"No matching apps.":L"没有找到匹配的软件。"));
        SetWindowTextW(panel.filter,L"图画");
        panel.review.app=panel.apps[1];
        panel.review.plan.route=Route::Interactive;
        panel.review.items.resize(2);
        panel.review.items[0].path=LR"(C:\Synthetic\Example\图画)";
        panel.review.items[1].path=LR"(HKEY_CURRENT_USER\SOFTWARE\Example\图画)";
        panel.review.items[1].registry=true;
        panel.displayReview();
        GetWindowTextW(panel.heading,heading,160);
        CHECK(std::wstring_view(heading)==(english?L"Uninstall this app?":L"确认卸载此软件？"));
        GetWindowTextW(panel.primary,button,160);
        CHECK(std::wstring_view(button)==(english?L"Confirm uninstall":L"确认卸载"));
        panel.review.plan.route=Route::Nsis;
        panel.displayReview();
        wchar_t wizard[1024]{};
        GetWindowTextW(panel.detail,wizard,1024);
        CHECK(std::wstring_view(wizard).find(L"NSIS")!=std::wstring_view::npos);
        CHECK(std::wstring_view(wizard).find(L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\Paint")!=std::wstring_view::npos);
        CHECK(IsWindowEnabled(panel.primary) && ListView_GetItemCount(panel.paths)==0);
        panel.busy=true;
        panel.operation=Work::Run;
        panel.review.plan.route=Route::Msi;
        panel.show(Page::Waiting,L"MSI",L"",L"");
        panel.progress.percent=42;
        panel.updateProgress();
        CHECK(SendMessageW(panel.bar,PBM_GETPOS,0,0)==42);
        panel.progress.scanning=true;
        panel.updateProgress();
        CHECK(panel.shownPercent==101);
        panel.busy=false;
        panel.report.status=Status::Removed;
        panel.report.verified=panel.review.app;
        panel.report.offered=panel.review.items;
        panel.leftovers();
        CHECK(!IsWindowEnabled(panel.primary) && ListView_GetItemCount(panel.paths)==2);
        CHECK(!ListView_GetCheckState(panel.paths,0) && !ListView_GetCheckState(panel.paths,1));
        ListView_SetCheckState(panel.paths,0,TRUE);
        CHECK(IsWindowEnabled(panel.primary));
        wchar_t counts[256]{};
        GetWindowTextW(panel.status,counts,256);
        CHECK(std::wstring_view(counts).find(english?L"Registry keys 1":L"注册表项 1")!=std::wstring_view::npos);
        ListView_SetItemState(panel.paths,1,0,LVIS_STATEIMAGEMASK);
        panel.selection();
        CHECK(!IsWindowEnabled(panel.primary));
        std::vector<std::size_t> selected;
        CHECK(!panel.readSelection(selected));
        ListView_SetCheckState(panel.paths,1,FALSE);
        ListView_DeleteItem(panel.paths,1);
        panel.selection();
        CHECK(!IsWindowEnabled(panel.primary));
        panel.report.retained.push_back(L"Example retained item");
        panel.command(IDCANCEL,0);
        CHECK(panel.page==Page::Result && !panel.report.consumed);
        wchar_t detail[512]{};
        GetWindowTextW(panel.detail,detail,512);
        CHECK(std::wstring_view(detail).find(L"Example retained item")!=std::wstring_view::npos);
        panel.report.pending.push_back(L"Example locked folder");
        panel.report.consumed=true;
        panel.chosen.push_back(panel.review.items.front());
        panel.result();
        GetWindowTextW(panel.detail,detail,512);
        CHECK(std::wstring_view(detail).find(L"Example locked folder")!=std::wstring_view::npos);
        CHECK(std::wstring_view(detail).find(L"0 / 1")!=std::wstring_view::npos);
        CHECK(std::wstring_view(detail).find(english?L"Leftover cleanup":L"残留清理")!=std::wstring_view::npos);
        CHECK(std::wstring_view(panel.advice()).find(english?L"elevation":L"提权")!=std::wstring_view::npos);
        panel.review.plan.route=Route::Silent;
        panel.displayReview();
        CHECK(!IsWindowEnabled(panel.primary));
        panel.command(IDCANCEL,0);
        CHECK(panel.page==Page::Apps && panel.review.items.empty());
        for (auto code:{Status::Blocked,Status::Changed,Status::Failed,Status::Stopped,Status::Cancelled,
            Status::Restart,Status::Installed,Status::Unknown,Status::MissingAfterError,Status::Removed}) {
            panel.report.status=code;
            panel.result();
            CHECK(GetWindowTextLengthW(panel.heading)>0 && !IsWindowVisible(window));
        }
        CHECK(DestroyWindow(window));
    }
    std::cout<<"App panel checks: "<<checks<<" passed offscreen\n";
}
