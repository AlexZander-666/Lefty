#include "programs.h"
#include <msi.h>
#include <msiquery.h>
#include <bit>
#include <memory>
#include <mutex>
#include <stdexcept>

namespace lefty::core::apps {
namespace {
// Windows Installer UI handlers are process-wide. Only one MSI removal
// may bind them, and only for the duration of MsiConfigureProductExW.
std::mutex installerLock;

class Installer {
    const std::unique_ptr<std::remove_pointer_t<HMODULE>,decltype(&FreeLibrary)> module{
        LoadLibraryExW(L"msi.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32),&FreeLibrary};
    template<class T>
    T load(const char* name) {
        const auto symbol=module ? GetProcAddress(module.get(),name) : nullptr;
        if (!symbol) throw std::runtime_error("Windows Installer unavailable");
        return std::bit_cast<T>(symbol);
    }

public:
    decltype(&MsiEnumProductsExW) products = load<decltype(products)>("MsiEnumProductsExW");
    decltype(&MsiGetProductInfoExW) info = load<decltype(info)>("MsiGetProductInfoExW");
    decltype(&MsiQueryProductStateW) state = load<decltype(state)>("MsiQueryProductStateW");
    decltype(&MsiSetInternalUI) internal = load<decltype(internal)>("MsiSetInternalUI");
    decltype(&MsiSetExternalUIRecord) external = load<decltype(external)>("MsiSetExternalUIRecord");
    decltype(&MsiRecordGetInteger) field = load<decltype(field)>("MsiRecordGetInteger");
    decltype(&MsiConfigureProductExW) configure = load<decltype(configure)>("MsiConfigureProductExW");

    bool matchesProduct(const App& app, bool absent, bool location=false) const {
        wchar_t code[39]{};
        MSIINSTALLCONTEXT context=MSIINSTALLCONTEXT_NONE;
        const auto status=products(app.key.c_str(),nullptr,MSIINSTALLCONTEXT_ALL,0,code,&context,nullptr,nullptr);
        if (absent) return msiAbsent(status,state(app.key.c_str()));
        if (status!=ERROR_SUCCESS || !same(code,app.key) ||
            (context==MSIINSTALLCONTEXT_MACHINE)!=app.machine ||
            state(app.key.c_str())!=INSTALLSTATE_DEFAULT) return false;
        // A ProductCode registered in both machine and user contexts is
        // ambiguous for ConfigureProductEx, which takes no explicit context.
        if (products(app.key.c_str(),nullptr,MSIINSTALLCONTEXT_ALL,1,nullptr,nullptr,nullptr,nullptr)
            !=ERROR_NO_MORE_ITEMS) return false;
        auto property=[&](const wchar_t* key,const wstring& expected) {
            wchar_t value[2048]{};
            DWORD count=2048;
            return info(app.key.c_str(),nullptr,context,key,value,&count)==ERROR_SUCCESS &&
                same(wstring_view(value,count),expected);
        };
        if (location) {
            wchar_t value[2048]{};
            DWORD count=2048;
            if (info(app.key.c_str(),nullptr,context,INSTALLPROPERTY_INSTALLLOCATION,value,&count)!=ERROR_SUCCESS)
                return false;
            wstring path(value,count);
            if (path.ends_with(L'\\')) path.pop_back();
            if (!localPath(path) || !same(path,app.location)) return false;
        }
        return property(INSTALLPROPERTY_INSTALLEDPRODUCTNAME,app.name) &&
            (app.version.empty() || property(INSTALLPROPERTY_VERSIONSTRING,app.version)) &&
            (app.publisher.empty() || property(INSTALLPROPERTY_PUBLISHER,app.publisher));
    }
};

struct Handler {
    const Installer& installer;
    std::stop_token stop;
    Progress& ui;
    MsiMeter meter;
    static int WINAPI callback(void* data, UINT type, MSIHANDLE record) noexcept {
        auto& self=*static_cast<Handler*>(data);
        const auto message=type & 0xff000000u;
        if (message!=INSTALLMESSAGE_PROGRESS && message!=INSTALLMESSAGE_ACTIONDATA) return 0;
        if (self.stop.stop_requested()) return IDCANCEL;
        if (message==INSTALLMESSAGE_ACTIONDATA) self.meter.action();
        else if (record) {
            const auto get=self.installer.field;
            self.meter.progress(get(record,1),get(record,2),get(record,3));
        }
        self.ui.percent=self.meter.value();
        return IDOK;
    }
};
}

bool msiProduct(const App& app, bool absent) {
    return Installer{}.matchesProduct(app,absent);
}
bool msiLocation(const App& app) {return Installer{}.matchesProduct(app,false,true);}
bool msiAbsent(DWORD enumeration,int state) noexcept {
    return (enumeration==ERROR_NO_MORE_ITEMS || enumeration==ERROR_UNKNOWN_PRODUCT) &&
        state==INSTALLSTATE_UNKNOWN;
}

Exit removeMsi(const App& app, Progress& progress, std::stop_token stop) {
    std::unique_lock guard(installerLock,std::try_to_lock);
    if (!guard.owns_lock()) return {ERROR_INSTALL_ALREADY_RUNNING};
    const Installer api;
    if (!api.matchesProduct(app,false)) return {ERROR_UNKNOWN_PRODUCT};
    if (stop.stop_requested()) return {ERROR_INSTALL_USEREXIT};
    HWND owner=progress.owner;
    // Preserve Windows Installer's normal errors, files-in-use handling and
    // UAC. Only numeric progress is consumed; no textual records are read.
    const auto old=api.internal(INSTALLUILEVEL_BASIC,&owner);
    if (old==INSTALLUILEVEL_NOCHANGE) return {ERROR_INVALID_PARAMETER};
    Handler handler{api,stop,progress,{}};
    INSTALLUI_HANDLER_RECORD previous=nullptr;
    constexpr DWORD flags=INSTALLLOGMODE_PROGRESS|INSTALLLOGMODE_ACTIONDATA;
    const auto bound=api.external(Handler::callback,flags,&handler,&previous);
    UINT result=bound;
    if (bound==ERROR_SUCCESS) {
        if (previous) result=ERROR_INSTALL_ALREADY_RUNNING;
        else if (stop.stop_requested()) result=ERROR_INSTALL_USEREXIT;
        else result=api.configure(app.key.c_str(),INSTALLLEVEL_DEFAULT,INSTALLSTATE_ABSENT,
            L"REBOOT=ReallySuppress");
        api.external(previous,0,nullptr,nullptr);
    }
    api.internal(old,&owner);
    return {result};
}
}
