// No callbacks are submitted. The fixture uses only an invisible dialog
// and synthetic display rows. No drive enumeration, index, shell or clipboard.
#include <windows.h>
#include <commctrl.h>
#include <shlobj.h>
#include <wrl/client.h>
#include <iostream>

namespace fixture {
int submits=0;
BOOL noProvider(PTP_SIMPLE_CALLBACK,void*,PTP_CALLBACK_ENVIRON) {
    ++submits;
    return FALSE;
}
HWND noFocus(HWND) {return nullptr;}
}
#define TrySubmitThreadpoolCallback fixture::noProvider
#define SetFocus fixture::noFocus
#include "../../app/search.cpp"
#undef SetFocus
#undef TrySubmitThreadpoolCallback

#define CHECK(v) do {if (!(v)) { std::cerr<<"File panel failure at "<<__LINE__<<'\n';return 1; } ++checks;} while(false)

int main() {
    using namespace lefty;
    int checks=0;
    INITCOMMONCONTROLSEX init{sizeof(init),ICC_LISTVIEW_CLASSES};
    CHECK(InitCommonControlsEx(&init));
    CHECK(testSearch());
    for (bool english:{false,true}) for (DWORD theme:{0u,1u,2u}) {
        Finder panel;
        panel.en=english;
        panel.theme=theme;
        auto win=CreateDialogParamW(GetModuleHandleW(nullptr),MAKEINTRESOURCEW(201),nullptr,Finder::proc,LPARAM(&panel));
        CHECK(win && !IsWindowVisible(win));
        wchar_t text[150]{};
        GetWindowTextW(win,text,150);
        CHECK(View(text)==(english?L"Where’s My File?":L"找个东西"));
        CHECK(!(GetWindowLongPtrW(win,GWL_STYLE) & WS_CAPTION));
        CHECK(!IsWindowEnabled(GetDlgItem(win,IDOK)));
        GetDlgItemTextW(win,IDOK,text,150);
        CHECK(View(text)==(english?L"Show in folder":L"定位文件"));
        GetDlgItemTextW(win,IDCANCEL,text,150);
        CHECK(View(text)==(english?L"Close":L"关闭"));
        CHECK(SendMessageW(panel.edit,EM_GETLIMITTEXT,0,0)==255);
        CHECK(SendMessageW(panel.edit,EM_GETCUEBANNER,WPARAM(text),150));
        CHECK(View(text)==(english?L"Search this PC by file name":L"按文件名搜索本机"));
        CHECK(panel.layout.header.bottom<panel.layout.field.top);
        CHECK(panel.layout.field.bottom<panel.layout.list.top);
        CHECK(panel.layout.list.bottom<panel.layout.status.top);
        auto region=CreateRectRgn(0,0,0,0);
        CHECK(GetWindowRgn(win,region)!=ERROR && !PtInRegion(region,0,0) && PtInRegion(region,24,24));
        DeleteObject(region);
        panel.composing=true;
        SetWindowTextW(panel.edit,L"合成");
        CHECK(!panel.job && panel.visible.empty());
        panel.composing=false;
        panel.changed();
        CHECK(panel.job && !panel.started);
        auto initial=panel.job;
        SetWindowTextW(panel.edit,L"synthetic");
        CHECK(initial->cancelled && panel.job && panel.job!=initial);
        panel.cancel();
        panel.display({L"D:\\Test\\alpha.txt",L"D:\\Test\\beta.txt"});
        CHECK(panel.selected()==0 && IsWindowEnabled(GetDlgItem(win,IDOK)));
        SendMessageW(panel.list,LB_SETCURSEL,1,0);
        panel.choose();
        panel.display({L"D:\\Test\\beta.txt",L"D:\\Test\\alpha.txt"});
        CHECK(panel.selected()==0 && panel.chosen==L"D:\\Test\\beta.txt");
        panel.display({L"D:\\Test\\alpha.txt"});
        CHECK(panel.selected()==-1 && !IsWindowEnabled(GetDlgItem(win,IDOK)));
        panel.chosen.clear();
        Strings many;
        for(int i=0;i<25;++i) many.push_back(L"D:\\Test\\sample"+std::to_wstring(i)+L".txt");
        panel.display(many);
        SendMessageW(panel.list,LB_SETTOPINDEX,10,0);
        many.insert(many.begin(),L"D:\\Test\\AAA.txt");
        panel.display(many);
        CHECK(SendMessageW(panel.list,LB_GETTOPINDEX,0,0)==11);
        panel.display({});
        panel.job=std::make_shared<Job>(Query(L"none"));
        panel.job->active=0;
        panel.started=true;
        panel.refresh();
        GetDlgItemTextW(win,1003,text,150);
        CHECK(View(text)==(english?L"No matching files in the locations searched.":L"已查位置没有找到匹配的文件。"));
        SetWindowTextW(panel.edit,L"");
        CHECK(panel.chosen.empty() && !panel.job && panel.visible.empty());
        CHECK(DestroyWindow(win));
    }
    CHECK(fixture::submits==0);
    std::cout<<"File panel checks: "<<checks<<" passed offscreen\n";
}
