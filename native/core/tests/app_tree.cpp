// All registry operations and the file disposition API are replaced in this
// test binary. The only real test files are new fixtures under artifacts/core.
#include "../programs.h"
#include <shlobj.h>
#include <ktmw32.h>
#include <algorithm>
#include <cstring>
#include <iostream>
#include <map>
#include <stdexcept>

namespace mock {
using std::wstring;
struct Node {
    std::map<wstring,Node> children;
    DWORD stamp=1;
    bool link=false;
    wstring install;
};
Node tree;
std::vector<wstring> staged;
int dispositions=0;
HANDLE changed=nullptr;

Node& node(HKEY handle) {
    if (handle==HKEY_CURRENT_USER || handle==HKEY_LOCAL_MACHINE) return tree;
    return *reinterpret_cast<Node*>(handle);
}
LSTATUS open(HKEY parent,LPCWSTR name,DWORD flags,REGSAM,HKEY* out) {
    if (!*name) { *out=parent; return ERROR_SUCCESS; }
    if (flags!=REG_OPTION_OPEN_LINK) return ERROR_ACCESS_DENIED;
    auto& directory=node(parent).children;
    auto child=directory.find(name);
    if (child==directory.end()) return ERROR_FILE_NOT_FOUND;
    *out=reinterpret_cast<HKEY>(&child->second);
    return ERROR_SUCCESS;
}
LSTATUS close(HKEY) {return ERROR_SUCCESS;}
LSTATUS notify(HKEY,BOOL subtree,DWORD filters,HANDLE event,BOOL async) {
    changed=event;
    return !subtree && async && filters==(REG_NOTIFY_CHANGE_NAME|REG_NOTIFY_THREAD_AGNOSTIC)?
        ERROR_SUCCESS:ERROR_INVALID_PARAMETER;
}
LSTATUS query(HKEY key,LPCWSTR,LPDWORD,LPDWORD,LPBYTE,LPDWORD) {
    return node(key).link?ERROR_SUCCESS:ERROR_FILE_NOT_FOUND;
}
LSTATUS read(HKEY key,LPCWSTR,LPCWSTR name,DWORD,LPDWORD,void* data,DWORD* bytes) {
    const auto& path=node(key).install;
    if (std::wstring_view(name)!=L"InstallDir" || path.empty()) return ERROR_FILE_NOT_FOUND;
    const auto length=static_cast<DWORD>((path.size()+1)*sizeof(wchar_t));
    if (length>*bytes) return ERROR_MORE_DATA;
    std::memcpy(data,path.c_str(),length);
    *bytes=length;
    return ERROR_SUCCESS;
}
LSTATUS info(HKEY key,LPWSTR,LPDWORD,LPDWORD,DWORD* children,LPDWORD,LPDWORD,DWORD* values,
             LPDWORD,LPDWORD,LPDWORD,FILETIME* time) {
    if (children) *children=static_cast<DWORD>(node(key).children.size());
    if (values) *values=1;
    *time={node(key).stamp,0};
    return ERROR_SUCCESS;
}
LSTATUS enumerate(HKEY key,DWORD index,LPWSTR name,DWORD* capacity,LPDWORD,LPWSTR,LPDWORD,FILETIME*) {
    auto& children=node(key).children;
    if (index>=children.size()) return ERROR_NO_MORE_ITEMS;
    const auto& child=std::next(children.begin(),index)->first;
    if (child.size()>=*capacity) return ERROR_MORE_DATA;
    std::copy_n(child.c_str(),child.size()+1,name);
    *capacity=static_cast<DWORD>(child.size());
    return ERROR_SUCCESS;
}
LSTATUS stage(HKEY,LPCWSTR name,DWORD,DWORD,HANDLE,void*) {
    staged.emplace_back(name);
    return ERROR_SUCCESS;
}
BOOL dispose(HANDLE,FILE_INFO_BY_HANDLE_CLASS,void*,DWORD) {
    ++dispositions;
    return FALSE;
}
}

#define RegOpenKeyExW mock::open
#define RegCloseKey mock::close
#define RegNotifyChangeKeyValue mock::notify
#define RegGetValueW mock::read
#define RegQueryValueExW mock::query
#define RegQueryInfoKeyW mock::info
#define RegEnumKeyExW mock::enumerate
#define RegDeleteKeyTransactedW mock::stage
#define SetFileInformationByHandle mock::dispose
#include "../residuals.cpp"
#undef RegOpenKeyExW
#undef RegCloseKey
#undef RegNotifyChangeKeyValue
#undef RegGetValueW
#undef RegQueryValueExW
#undef RegQueryInfoKeyW
#undef RegEnumKeyExW
#undef RegDeleteKeyTransactedW
#undef SetFileInformationByHandle

using namespace lefty::core::apps;
#define CHECK(v) do { if (!(v)) {std::cerr << "Tree check failed at " << __LINE__ << '\n';return 1;} ++checks; } while(false)

bool inspectKey(Item& item) {
    try { Tree check(item,nullptr);return true; }
    catch (...) {return false;}
}
bool stageKey(Item& item) {
    try {
        mock::staged.clear();
        Tree check(item,reinterpret_cast<HANDLE>(1));
        return true;
    } catch (...) {return false;}
}
bool checkDirectory(Item& item,bool attempt) {
    try {return folder(item,attempt,{});}
    catch (...) {return false;}
}

wstring fixture() {
    wchar_t path[32768]{};
    const auto size=GetModuleFileNameW(nullptr,path,32768);
    if (!size || size>=32768) throw std::runtime_error("Fixture root unavailable");
    wstring directory(path);
    directory.resize(directory.find_last_of(L'\\'));
    if (!directory.ends_with(L"\\artifacts\\core")) throw std::runtime_error("Only artifacts/core is allowed");
    directory+=L"\\synthetic-"+std::to_wstring(GetCurrentProcessId())+L"-"+std::to_wstring(GetTickCount64());
    if (!CreateDirectoryW(directory.c_str(),nullptr)) throw std::runtime_error("Fixture creation failed");
    auto raw=CreateFileW(directory.c_str(),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE,
        nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    if (raw==INVALID_HANDLE_VALUE) throw std::runtime_error("Fixture inaccessible");
    const auto count=GetFinalPathNameByHandleW(raw,path,32768,FILE_NAME_NORMALIZED);
    CloseHandle(raw);
    if (!count || count>=32768 || !wstring_view(path).starts_with(L"\\\\?\\") ||
        !same(wstring_view(path+6),wstring_view(directory).substr(2)))
        throw std::runtime_error("Unverified fixture root");
    return path+4;
}

bool append(const wstring& file,bool create) {
    auto handle=CreateFileW(file.c_str(),FILE_APPEND_DATA,0,nullptr,
        create?CREATE_NEW:OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    if (handle==INVALID_HANDLE_VALUE) return false;
    DWORD size=0;
    const bool written=WriteFile(handle,"fixture",7,&size,nullptr) && size==7;
    CloseHandle(handle);
    return written;
}

int main(){
    int checks=0;
    auto& leaf=mock::tree.children[L"SOFTWARE"].children[L"Publisher"].children[L"Example"];
    auto& nested=leaf.children[L"Preferences"].children[L"Profile"];
    Item key;
    key.registry=true;
    key.trusted=true;
    key.path=L"HKEY_CURRENT_USER\\SOFTWARE\\Publisher\\Example";
    key.evidence=LR"(C:\Program Files\Example)";
    CHECK(inspectKey(key) && key.entries.size()==3);
    CHECK(stageKey(key) && mock::staged==std::vector<wstring>({L"Profile",L"Preferences",L"Example"}));
    ++nested.stamp;
    CHECK(!stageKey(key) && mock::staged.empty());
    CHECK(inspectKey(key));
    nested.children[L"Added"]={};
    CHECK(!stageKey(key) && mock::staged.empty());
    nested.link=true;
    CHECK(!inspectKey(key));
    nested.link=false;
    leaf.install=LR"(C:\OtherApp)";
    CHECK(!inspectKey(key));
    leaf.install.clear();
    key.direct=true;
    CHECK(!inspectKey(key));
    leaf.install=key.evidence;
    CHECK(inspectKey(key));
    CHECK(SetEvent(mock::changed) && !stageKey(key));
    Item folderEntry;
    folderEntry.path=fixture();
    folderEntry.trusted=true;
    const auto deep=folderEntry.path+L"\\Files";
    const auto original=deep+L"\\note.txt";
    CHECK(CreateDirectoryW(deep.c_str(),nullptr));
    CHECK(append(original,true));
    CHECK(checkDirectory(folderEntry,false) && folderEntry.entries.size()==3);
    CHECK(!checkDirectory(folderEntry,true) && mock::dispositions==1);
    mock::dispositions=0;
    CHECK(append(original,false));
    CHECK(!checkDirectory(folderEntry,true) && mock::dispositions==0);
    CHECK(checkDirectory(folderEntry,false));
    CHECK(append(deep+L"\\added.txt",true));
    CHECK(!checkDirectory(folderEntry,true) && mock::dispositions==0);
    CHECK(checkDirectory(folderEntry,false));
    auto swapped=folderEntry;
    ++swapped.id.low;
    CHECK(!checkDirectory(swapped,true) && mock::dispositions==0);
    CHECK(CreateHardLinkW((deep+L"\\alias.txt").c_str(),original.c_str(),nullptr));
    CHECK(!checkDirectory(folderEntry,false));
    CHECK(!checkDirectory(folderEntry,true) && mock::dispositions==0);
    std::cout << "Tree checks: " << checks << " passed; registry mocked, file disposition intercepted\n";
}
