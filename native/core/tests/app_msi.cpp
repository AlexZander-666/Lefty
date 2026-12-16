// The loader is replaced at compile time. This binary never loads MSI.DLL,
// calls Windows Installer, starts an executable, or modifies an installation.
#include "../programs.h"
#include <msi.h>
#include <msiquery.h>
#include <bit>
#include <iostream>
#include <memory>
#include <mutex>
#include <stdexcept>
#include <algorithm>

namespace fake {
using namespace lefty::core::apps;
const App source{true,false,L"{CD470ABE-1D4C-4A72-A754-7E87F5431BE8}",
    L"Paper Garden",L"2.3",L"City Garden",L"",LR"(C:\Program Files\Paper Garden)",false,true};
INSTALLSTATE state=INSTALLSTATE_DEFAULT;
INSTALLUILEVEL level=INSTALLUILEVEL_FULL;
INSTALLUI_HANDLER_RECORD receiver=nullptr;
LPVOID receiverData=nullptr;
UINT first=ERROR_SUCCESS,second=ERROR_NO_MORE_ITEMS;
int calls=0;
int fields[4]{};
bool locationMismatch=false;
std::stop_source* interrupt=nullptr;

UINT WINAPI enumerate(LPCWSTR code,LPCWSTR user,DWORD context,DWORD index,LPWSTR product,
                      MSIINSTALLCONTEXT* scope,LPWSTR,LPDWORD) {
    if (user || !same(code,source.key) || context!=MSIINSTALLCONTEXT_ALL) return ERROR_INVALID_PARAMETER;
    if (index) return second;
    std::copy_n(source.key.c_str(),39,product);
    *scope=MSIINSTALLCONTEXT_MACHINE;
    return first;
}
UINT WINAPI property(LPCWSTR,LPCWSTR,MSIINSTALLCONTEXT,LPCWSTR field,LPWSTR value,DWORD* count) {
    auto text=same(field,INSTALLPROPERTY_PUBLISHER)?source.publisher:
        same(field,INSTALLPROPERTY_VERSIONSTRING)?source.version:
        same(field,INSTALLPROPERTY_INSTALLEDPRODUCTNAME)?source.name:
        same(field,INSTALLPROPERTY_INSTALLLOCATION)?(locationMismatch?L"C:\\Other":source.location+L"\\"):L"";
    if (text.empty() || text.size()>=*count) return ERROR_INVALID_DATA;
    *count=static_cast<DWORD>(text.size());
    std::copy_n(text.c_str(),*count+1,value);
    return ERROR_SUCCESS;
}
INSTALLSTATE WINAPI query(LPCWSTR) {return state;}
INSTALLUILEVEL WINAPI internal(INSTALLUILEVEL requested,HWND*) {
    const auto old=level;level=requested;return old;
}
UINT WINAPI external(INSTALLUI_HANDLER_RECORD callback,DWORD filter,LPVOID data,PINSTALLUI_HANDLER_RECORD old) {
    if (callback && filter!=(INSTALLLOGMODE_PROGRESS|INSTALLLOGMODE_ACTIONDATA)) return ERROR_INVALID_DATA;
    if (old) *old=receiver;
    receiver=callback;
    receiverData=data;
    return ERROR_SUCCESS;
}
int WINAPI get(MSIHANDLE,UINT field) {return field<4?fields[field]:0;}
UINT WINAPI configure(LPCWSTR product,int install,INSTALLSTATE mode,LPCWSTR settings) {
    ++calls;
    if (!receiver || !same(product,source.key) || install!=INSTALLLEVEL_DEFAULT ||
        mode!=INSTALLSTATE_ABSENT || !same(settings,L"REBOOT=ReallySuppress") || level!=INSTALLUILEVEL_BASIC)
        return ERROR_INVALID_PARAMETER;
    fields[1]=0;fields[2]=200;fields[3]=0;
    if (receiver(receiverData,INSTALLMESSAGE_PROGRESS,1)!=IDOK) return ERROR_INVALID_DATA;
    if (receiver(receiverData,INSTALLMESSAGE_ERROR,1)!=0) return ERROR_INVALID_DATA;
    fields[1]=2;fields[2]=80;
    if (interrupt) interrupt->request_stop();
    if (receiver(receiverData,INSTALLMESSAGE_PROGRESS,1)==IDCANCEL) return ERROR_INSTALL_USEREXIT;
    fields[1]=1;fields[2]=20;fields[3]=1;
    receiver(receiverData,INSTALLMESSAGE_PROGRESS,1);
    receiver(receiverData,INSTALLMESSAGE_ACTIONDATA,1);
    return ERROR_SUCCESS;
}
HMODULE load(LPCWSTR,HANDLE,DWORD) {return reinterpret_cast<HMODULE>(1);}
BOOL release(HMODULE) {return TRUE;}
FARPROC find(HMODULE,const char* name) {
    const std::string_view fn=name;
    if (fn=="MsiEnumProductsExW") return std::bit_cast<FARPROC>(&enumerate);
    if (fn=="MsiGetProductInfoExW") return std::bit_cast<FARPROC>(&property);
    if (fn=="MsiQueryProductStateW") return std::bit_cast<FARPROC>(&query);
    if (fn=="MsiSetInternalUI") return std::bit_cast<FARPROC>(&internal);
    if (fn=="MsiSetExternalUIRecord") return std::bit_cast<FARPROC>(&external);
    if (fn=="MsiRecordGetInteger") return std::bit_cast<FARPROC>(&get);
    if (fn=="MsiConfigureProductExW") return std::bit_cast<FARPROC>(&configure);
    return nullptr;
}
}
#define LoadLibraryExW fake::load
#define FreeLibrary fake::release
#define GetProcAddress fake::find
#include "../installer.cpp"
#undef LoadLibraryExW
#undef FreeLibrary
#undef GetProcAddress

using namespace lefty::core::apps;
#define CHECK(v) do { if (!(v)) {std::cerr << "Synthetic MSI check failed at " << __LINE__ << '\n';return 1;} ++checks; } while(false)

int main(){
    int checks=0;
    auto app=fake::source;
    Progress ui;
    CHECK(msiProduct(app,false) && msiLocation(app));
    fake::locationMismatch=true;
    CHECK(!msiLocation(app));
    fake::locationMismatch=false;
    app.name=L"Different product";
    CHECK(!msiProduct(app,false) && removeMsi(app,ui,{}).code==ERROR_UNKNOWN_PRODUCT && fake::calls==0);
    app=fake::source;
    app.machine=false;
    CHECK(!msiProduct(app,false));
    app=fake::source;
    app.publisher=L"Others";
    CHECK(!msiProduct(app,false));
    app=fake::source;
    fake::second=ERROR_SUCCESS;
    CHECK(!msiProduct(app,false));
    fake::second=ERROR_NO_MORE_ITEMS;
    CHECK(removeMsi(app,ui,{}).code==0 && fake::calls==1);
    CHECK(ui.percent==50 && !fake::receiver && fake::level==INSTALLUILEVEL_FULL);
    std::stop_source cancel;
    fake::interrupt=&cancel;
    CHECK(removeMsi(app,ui,cancel.get_token()).code==ERROR_INSTALL_USEREXIT && fake::calls==2);
    CHECK(!fake::receiver && fake::level==INSTALLUILEVEL_FULL);
    CHECK(removeMsi(app,ui,cancel.get_token()).code==ERROR_INSTALL_USEREXIT && fake::calls==2);
    fake::first=ERROR_UNKNOWN_PRODUCT;
    CHECK(!msiProduct(app,true));
    fake::state=INSTALLSTATE_UNKNOWN;
    CHECK(msiProduct(app,true));
    fake::first=ERROR_NO_MORE_ITEMS;
    CHECK(msiProduct(app,true));
    fake::first=ERROR_ACCESS_DENIED;
    CHECK(!msiProduct(app,true));
    std::cout<<"MSI checks: "<<checks<<" passed, synthetic API only\n";
}
