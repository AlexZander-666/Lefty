#include "settings.h"
#include <dwmapi.h>
#include <windowsx.h>
#include <imm.h>
#include <shlobj.h>
#include <uxtheme.h>
#include <winioctl.h>
#include <wrl/client.h>
#include <algorithm>
#include <atomic>
#include <deque>
#include <memory>
#include <mutex>
#include <string_view>
#include <utility>
#include <vector>

#pragma comment(lib,"normaliz.lib")
#pragma comment(lib,"dwmapi.lib")
#pragma comment(lib,"uxtheme.lib")
#pragma comment(lib,"imm32.lib")

namespace lefty {
namespace {
using Strings = std::vector<std::wstring>;
using View = std::wstring_view;
constexpr size_t limit = 50;
constexpr DWORD skip = FILE_ATTRIBUTE_SYSTEM | FILE_ATTRIBUTE_HIDDEN | FILE_ATTRIBUTE_REPARSE_POINT |
                       FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_OPEN | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS;

// Port of src/Luobi/FileNameQuery.cs and FileSearch.cs, based on the MIT
// Lertaro implementation at 56f8f3cc. See docs/licenses/Lertaro.txt.
bool legal(View value) {
    return !value.empty() && value.size() <= 255 &&
        std::none_of(value.begin(), value.end(), [](wchar_t c) {
            return c < 32 || wcschr(L"<>:\"/\\|?*", c) != nullptr;
        });
}
std::wstring folded(View value) {
    std::wstring text(value);
    bool unicode{};
    for (auto& c : text) {
        if (c == 0x3000) c = L' ';
        else if (c >= 0xff01 && c <= 0xff5e) c = wchar_t(c - 0xfee0);
        if (c >= 'a' && c <= 'z') c -= 'a' - 'A';
        if (c > 127) unicode = true;
    }
    if (!unicode) return text;
    if (!IsNormalizedString(NormalizationC, text.data(), int(text.size()))) {
        int n = NormalizeString(NormalizationC, text.data(), int(text.size()), nullptr, 0);
        if (n > 0) {
            std::wstring normalized(size_t(n), 0);
            n = NormalizeString(NormalizationC, text.data(), int(text.size()), normalized.data(), n);
            if (n > 0) { normalized.resize(n); text = std::move(normalized); }
        }
    }
    std::wstring upper(text.size(), 0);
    int n = LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_UPPERCASE, text.data(), int(text.size()),
                          upper.data(), int(upper.size()), nullptr, nullptr, 0);
    if (n > 0) { upper.resize(n); return upper; }
    return text; // Preserve unusual NTFS UTF-16 names if normalization fails.
}
struct Query {
    Strings terms;
    std::wstring phrase;
    explicit Query(View input) {
        if (!legal(input)) return;
        auto text = folded(input);
        for (size_t pos = 0; (pos = text.find_first_not_of(L' ', pos)) != text.npos;) {
            auto end = text.find(L' ', pos);
            if (!terms.empty()) phrase += L' ';
            terms.emplace_back(text.substr(pos, end - pos));
            phrase += terms.back();
            if (end == text.npos) break;
            pos = end;
        }
    }
    int rank(View name) const {
        if (terms.empty()) return -1;
        auto text = folded(name);
        if (text.starts_with(phrase)) {
            if (text.size() == phrase.size()) return 0;
            return text.rfind(L'.') == phrase.size() ? 1 : 2;
        }
        for (const auto& word : terms) if (text.find(word) == text.npos) return -1;
        return 3;
    }
};

int kind(wchar_t c) {
    if (c >= '0' && c <= '9') return 0;
    if (c < 128) return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ? 1 : 2;
    WORD flags{};
    GetStringTypeW(CT_CTYPE1, &c, 1, &flags);
    return (flags & C1_DIGIT) ? 0 : (flags & C1_ALPHA) ? 1 : 2;
}
int natural(View x, View y) {
    while (!x.empty() && !y.empty()) {
        int a = kind(x.front()), b = kind(y.front());
        if (a != b) return a - b;
        if (!a) {
            auto digits = [](View& name) {
                size_t n = 0;
                while (n < name.size() && kind(name[n]) == 0) ++n;
                auto run = name.substr(0, n);
                name.remove_prefix(n);
                while (run.starts_with(L'0')) run.remove_prefix(1);
                return run;
            };
            auto i = digits(x), j = digits(y);
            if (i.size() != j.size()) return i.size() < j.size() ? -1 : 1;
            if (auto order = i.compare(j)) return order;
        } else {
            if (x.front() != y.front()) return int(x.front()) - int(y.front());
            x.remove_prefix(1);
            y.remove_prefix(1);
        }
    }
    return int(!x.empty()) - int(!y.empty());
}
int ordinal(View a, View b) {
    return CompareStringOrdinal(a.data(), int(a.size()), b.data(), int(b.size()), TRUE) - CSTR_EQUAL;
}
View nameOf(View path) { return path.substr(path.rfind(L'\\') + 1); }
bool containsPath(View dir, View path) {
    return !dir.empty() && path.size() >= dir.size() && !ordinal(dir, path.substr(0, dir.size())) &&
           (path.size() == dir.size() || dir.ends_with(L'\\') || path[dir.size()] == L'\\');
}
struct Hit {
    int rank;
    std::wstring path;
    bool operator<(const Hit& other) const {
        if (rank != other.rank) return rank < other.rank;
        auto n = natural(nameOf(path), nameOf(other.path));
        return n ? n < 0 : ordinal(path, other.path) < 0;
    }
};

struct Best {
    std::vector<Hit> hits;
    bool add(int rank, const std::wstring& path) {
        if (rank < 0 || (hits.size() == limit && rank > hits.back().rank)) return false;
        Hit candidate{rank, path};
        if (hits.size() == limit && !(candidate < hits.back())) return false;
        for (const auto& old : hits) if (!ordinal(old.path, path)) return false;
        auto pos = std::lower_bound(hits.begin(), hits.end(), candidate);
        hits.insert(pos, std::move(candidate));
        if (hits.size() > limit) hits.pop_back();
        return true;
    }
    Strings snapshot() const {
        Strings paths;
        paths.reserve(hits.size());
        for (const auto& item : hits) paths.push_back(item.path);
        return paths;
    }
};

int selection(const Strings& paths, View chosen) {
    if (chosen.empty()) return paths.empty() ? -1 : 0;
    for (size_t i = 0; i < paths.size(); ++i) if (!ordinal(paths[i], chosen)) return int(i);
    return -1;
}

std::wstring sql(const Strings& terms) {
    if (terms.empty()) return {};
    std::wstring s = L"SELECT TOP 100 System.ItemPathDisplay FROM SystemIndex WHERE System.ItemUrl LIKE 'file:%' AND System.ItemType <> 'Directory'";
    for (auto& t : terms) {
        if (!legal(t) || t.find_first_not_of(L" \u3000") == t.npos) return {};
        s += L" AND System.FileName LIKE '%";
        for (auto c : t) {
            if (c == '\'') s += L"''";
            else if (wcschr(L"[%_", c)) { s += L'['; s += c; s += L']'; }
            else s += c;
        }
        s += L"%'";
    }
    return s;
}

bool drivePath(View path) {
    if (path.size() < 3 || path.size() > 32767 || path[1] != ':' || path[2] != '\\' ||
        !((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z'))) return false;
    for (size_t i = 3; i < path.size();) {
        size_t end = path.find(L'\\', i);
        auto component = path.substr(i, end - i);
        if (!legal(component) || component.ends_with(L'.') || component.ends_with(L' ')) return false;
        if (end == path.npos) break;
        i = end + 1;
    }
    return true;
}
bool fixedPath(View path) {
    if (!drivePath(path)) return false;
    const wchar_t drive[]{path[0], L':', L'\\', 0};
    return GetDriveTypeW(drive) == DRIVE_FIXED;
}

// Follow a redirected *known folder* only after inspecting its link target.
// Ordinary directory enumeration never crosses any kind of reparse point.
std::wstring linkTarget(const std::wstring& path) {
    HANDLE h = CreateFileW(path.c_str(), FILE_READ_ATTRIBUTES,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING,
        FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
    if (h == INVALID_HANDLE_VALUE) return {};
    alignas(DWORD) BYTE data[MAXIMUM_REPARSE_DATA_BUFFER_SIZE]{};
    DWORD read{};
    BOOL ok = DeviceIoControl(h, FSCTL_GET_REPARSE_POINT, nullptr, 0, data, sizeof(data), &read, nullptr);
    CloseHandle(h);
    if (!ok || read < 16) return {};
    DWORD tag{};
    WORD lengths[2]{};
    memcpy(&tag, data, sizeof(tag));
    memcpy(lengths, data + 8, sizeof(lengths));
    size_t header = tag == IO_REPARSE_TAG_MOUNT_POINT ? 16 : tag == IO_REPARSE_TAG_SYMLINK ? 20 : 0;
    if (!header || lengths[0] % 2 || lengths[1] % 2 || header + lengths[0] + lengths[1] > read) return {};
    std::wstring target(lengths[1] / 2, 0);
    memcpy(target.data(), data + header + lengths[0], lengths[1]);
    if (target.starts_with(L"\\??\\")) target.erase(0, 4);
    return target;
}
std::wstring resolve(std::wstring path, unsigned hops = 0) {
    if (hops > 8 || !fixedPath(path)) return {};
    while (path.size() > 3 && path.back() == '\\') path.pop_back();
    for (size_t i = 3; i < path.size();) {
        size_t end = path.find(L'\\', i);
        auto prefix = path.substr(0, end);
        auto attrs = GetFileAttributesW(prefix.c_str());
        if (attrs == INVALID_FILE_ATTRIBUTES || !(attrs & FILE_ATTRIBUTE_DIRECTORY) ||
            (attrs & (FILE_ATTRIBUTE_OFFLINE | FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS | FILE_ATTRIBUTE_RECALL_ON_OPEN))) return {};
        if (attrs & FILE_ATTRIBUTE_REPARSE_POINT) {
            auto target = linkTarget(prefix);
            if (target.empty()) return {};
            if (end != path.npos) {
                if (target.back() == '\\') target.pop_back();
                target += path.substr(end);
            }
            return resolve(std::move(target), hops + 1);
        }
        if (end == path.npos) break;
        i = end + 1;
    }
    return path;
}
std::wstring known(REFKNOWNFOLDERID id) {
    PWSTR raw{};
    if (FAILED(SHGetKnownFolderPath(id, KF_FLAG_DONT_VERIFY, nullptr, &raw)) || !raw) return {};
    std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> hold(raw, CoTaskMemFree);
    return raw;
}
struct Roots {
    Strings dirs, blocked;
    std::vector<std::pair<std::wstring, std::wstring>> aliases;
    std::wstring users, profile;

    void add(const std::wstring& path) {
        auto actual = resolve(path);
        if (actual.empty()) return;
        if (ordinal(path, actual)) aliases.emplace_back(path, actual);
        if (selection(dirs, actual) < 0) dirs.push_back(std::move(actual));
    }
    void discover() {
        for (auto folder : {&FOLDERID_Desktop, &FOLDERID_Downloads, &FOLDERID_Documents,
                            &FOLDERID_Pictures, &FOLDERID_Videos, &FOLDERID_Music, &FOLDERID_Profile})
            add(known(*folder));
        profile = resolve(known(FOLDERID_Profile));
        users = resolve(known(FOLDERID_UserProfiles));
        for (auto folder : {&FOLDERID_Windows, &FOLDERID_ProgramFiles, &FOLDERID_ProgramFilesX86, &FOLDERID_ProgramData}) {
            auto path = resolve(known(*folder));
            if (!path.empty()) blocked.push_back(std::move(path));
        }
        DWORD drives = GetLogicalDrives();
        for (unsigned i = 0; i < 26; ++i) if (drives & (1u << i)) {
            wchar_t letter[]{wchar_t(L'A' + i), L':', L'\\', 0};
            add(letter);
        }
    }
    bool excluded(View path) const {
        if (containsPath(users, path) && !containsPath(profile, path)) return true;
        for (const auto& dir : blocked) if (containsPath(dir, path)) return true;
        return false;
    }
    std::wstring verify(std::wstring path) const {
        if (!fixedPath(path) || path.ends_with(L'\\')) return {};
        for (auto& [alias, actual] : aliases) {
            if (containsPath(alias, path)) { path.replace(0, alias.size(), actual); break; }
        }
        if (excluded(path)) return {};
        size_t root{};
        for (auto& dir : dirs) if (containsPath(dir, path)) root = std::max(root, dir.size());
        if (!root || root >= path.size()) return {};
        // Recheck every directory before revealing a potentially stale hit,
        // including links inserted above the known folder since search began.
        for (size_t i = 3; i < path.size();) {
            size_t end = path.find(L'\\', i);
            DWORD attrs = GetFileAttributesW(path.substr(0, end).c_str());
            if (attrs == INVALID_FILE_ATTRIBUTES || (attrs & skip)) return {};
            if (end == path.npos) return attrs & FILE_ATTRIBUTE_DIRECTORY ? std::wstring{} : path;
            if (!(attrs & FILE_ATTRIBUTE_DIRECTORY)) return {};
            i = end + 1;
        }
        return {};
    }
};

struct Value : VARIANT {
    Value() { VariantInit(this); }
    ~Value() { VariantClear(this); }
    Value(const Value&) = delete;
};
bool invoke(IDispatch* obj, const wchar_t* name, Value& result, const wchar_t* arg = nullptr, bool timeout = false) {
    LPOLESTR n = const_cast<LPOLESTR>(name);
    DISPID id{};
    if (FAILED(obj->GetIDsOfNames(IID_NULL, &n, 1, LOCALE_USER_DEFAULT, &id))) return false;
    DISPPARAMS args{};
    Value param;
    DISPID put = DISPID_PROPERTYPUT;
    if (timeout) {
        param.vt = VT_I4;
        param.lVal = 2;
        args.rgdispidNamedArgs = &put;
        args.cNamedArgs = 1;
    } else if (arg) {
        param.vt = VT_BSTR;
        param.bstrVal = SysAllocString(arg);
        if (!param.bstrVal) return false;
    }
    if (arg || timeout) { args.rgvarg = &param; args.cArgs = 1; }
    return SUCCEEDED(obj->Invoke(id, IID_NULL, LOCALE_USER_DEFAULT,
        timeout ? DISPATCH_PROPERTYPUT : DISPATCH_METHOD, &args, timeout ? nullptr : &result, nullptr, nullptr));
}

// Jobs own their results and contain no HWND. A provider may take time to
// release its COM objects after cancellation, independently of the dialog.
struct Job {
    Query query;
    Roots roots;
    std::once_flag prepared;
    std::atomic<bool> cancelled{}, truncated{}, failed{};
    std::atomic<unsigned> active{2};
    ULONGLONG deadline = GetTickCount64() + 3000;
    std::mutex gate;
    Best best;
    unsigned changes{};

    explicit Job(Query input) : query(std::move(input)) {}
    bool current() const { return !cancelled && GetTickCount64() < deadline; }
    void offer(int rank, const std::wstring& path) {
        if (rank < 0 || !current()) return;
        std::lock_guard guard(gate);
        if (current() && best.add(rank, path)) ++changes;
    }
    void indexedHit(const std::wstring& path) {
        int rank = query.rank(nameOf(path));
        if (rank < 0 || !current()) return;
        auto verified = roots.verify(path);
        if (!verified.empty()) offer(rank, verified);
    }
    void indexed() {
        auto command = sql(query.terms);
        if (command.empty() || !current()) return;
        CLSID cls{};
        Microsoft::WRL::ComPtr<IDispatch> db;
        Value opened, rows, data;
        if (FAILED(CLSIDFromProgID(L"ADODB.Connection", &cls)) ||
            FAILED(CoCreateInstance(cls, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&db))) ||
            !invoke(db.Get(), L"ConnectionTimeout", opened, nullptr, true) ||
            !invoke(db.Get(), L"CommandTimeout", opened, nullptr, true) || !current() ||
            !invoke(db.Get(), L"Open", opened, L"Provider=Search.CollatorDSO;Extended Properties='Application=Windows';") ||
            !current() || !invoke(db.Get(), L"Execute", rows, command.c_str()) || rows.vt != VT_DISPATCH ||
            !rows.pdispVal || !current() || !invoke(rows.pdispVal, L"GetRows", data) ||
            data.vt != (VT_ARRAY | VT_VARIANT) || !data.parray || SafeArrayGetDim(data.parray) != 2) return;
        for (LONG i = 0; i < 100 && current(); ++i) {
            LONG at[]{0, i};
            Value cell;
            if (FAILED(SafeArrayGetElement(data.parray, at, &cell))) break;
            if (cell.vt == VT_BSTR && cell.bstrVal && SysStringLen(cell.bstrVal) <= 32767)
                indexedHit(std::wstring(cell.bstrVal, SysStringLen(cell.bstrVal)));
        }
    }

    void walk(unsigned remaining = 200000) {
        std::deque<std::wstring> pending(roots.dirs.begin(), roots.dirs.end());
        size_t queued = 0;
        for (const auto& dir : pending) queued += dir.size();
        while (!pending.empty() && current()) {
            auto dir = std::move(pending.front());
            pending.pop_front();
            queued -= dir.size();
            if (roots.excluded(dir)) continue;
            DWORD flags = GetFileAttributesW(dir.c_str());
            if (flags == INVALID_FILE_ATTRIBUTES || (dir.size() > 3 && (flags & skip)) || !(flags & FILE_ATTRIBUTE_DIRECTORY)) continue;
            if (!dir.ends_with(L'\\')) dir += L'\\';
            WIN32_FIND_DATAW info{};
            HANDLE h = FindFirstFileExW((dir + L"*").c_str(), FindExInfoBasic, &info,
                                        FindExSearchNameMatch, nullptr, FIND_FIRST_EX_LARGE_FETCH);
            if (h == INVALID_HANDLE_VALUE) continue;
            struct SearchHandle { HANDLE value; ~SearchHandle() { FindClose(value); } } close{h};
            do {
                if (!current()) return;
                if (!remaining--) { truncated = true; return; }
                if (info.dwFileAttributes & skip) continue;
                View name = info.cFileName;
                if (name == L"." || name == L"..") continue;
                if (info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
                    auto path = dir + info.cFileName;
                    if (roots.excluded(path) || selection(roots.dirs, path) >= 0) continue;
                    if (queued + path.size() > 4000000) { truncated = true; continue; }
                    queued += path.size();
                    pending.push_back(std::move(path));
                } else {
                    int rank = query.rank(name);
                    if (rank >= 0) offer(rank, dir + info.cFileName);
                }
            } while (FindNextFileW(h, &info));
        }
    }
};

struct Work {
    std::shared_ptr<Job> job;
    bool index;
    static void CALLBACK run(PTP_CALLBACK_INSTANCE, void* raw) noexcept {
        std::unique_ptr<Work> self(static_cast<Work*>(raw));
        Job& j = *self->job;
        static std::atomic_flag lanes[2]{};
        auto& lane = lanes[self->index ? 1 : 0];
        // Limit synchronous providers and slow local storage to one worker
        // each. Never stack disk/index requests for successive keystrokes.
        while (j.current()) {
            if (lane.test_and_set()) { Sleep(20); continue; }
            HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
            try {
                std::call_once(j.prepared, [&] { if (j.current()) j.roots.discover(); });
                if (j.current()) {
                    if (!self->index) j.walk();
                    else if (SUCCEEDED(hr)) j.indexed();
                }
            } catch (...) { if (!self->index) j.failed = true; }
            if (SUCCEEDED(hr)) CoUninitialize();
            lane.clear();
            break;
        }
        if (!j.cancelled && !j.current()) j.truncated = true;
        --j.active;
    }
    static void submit(const std::shared_ptr<Job>& request, bool index) {
        auto work = std::make_unique<Work>(Work{request, index});
        if (TrySubmitThreadpoolCallback(run, work.get(), nullptr)) work.release();
        else {
            if (!index) request->failed = true;
            --request->active;
        }
    }
};

bool reveal(const Roots& roots, const std::wstring& path) {
    auto current = roots.verify(path);
    if (current.empty() || ordinal(current, path)) return false;
    // cidl=0 asks Explorer to select the file in its parent folder. Never open
    // or execute a result, even for a .lnk, .cmd or .exe filename.
    auto pidl = ILCreateFromPathW(current.c_str());
    if (!pidl) return false;
    HRESULT hr = SHOpenFolderAndSelectItems(pidl, 0, nullptr, 0);
    ILFree(pidl);
    return SUCCEEDED(hr);
}

struct Colors { COLORREF paper, layer, ink, muted, edge, accent, onAccent; };
constexpr Colors palettes[]{
    {RGB(255,255,255), RGB(241,241,241), RGB(32,32,32), RGB(96,96,96), RGB(183,183,183), RGB(32,32,32), RGB(255,255,255)},
    {RGB(35,35,35), RGB(54,54,54), RGB(244,244,244), RGB(190,190,190), RGB(104,104,104), RGB(241,241,241), RGB(0,0,0)},
    {RGB(247,243,232), RGB(236,230,215), RGB(48,45,38), RGB(102,95,82), RGB(186,174,148), RGB(48,45,38), RGB(255,255,255)}
};
void fill(HDC dc, RECT r, COLORREF color, bool outline = false) {
    SetDCBrushColor(dc, color);
    if (outline) FrameRect(dc, &r, GetStockBrush(DC_BRUSH));
    else FillRect(dc, &r, GetStockBrush(DC_BRUSH));
}
void label(HDC dc, RECT r, View text, HFONT font, COLORREF ink, UINT flags = DT_LEFT) {
    auto old = SelectObject(dc, font);
    SetTextColor(dc, ink);
    SetBkMode(dc, TRANSPARENT);
    DrawTextW(dc, text.data(), int(text.size()), &r, DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS | flags);
    SelectObject(dc, old);
}
struct Layout {
    RECT header, field, list, status, close, locate;
};
Layout geometry(int width, int height, UINT dpi) {
    auto px = [dpi](int i) { return MulDiv(i, int(dpi), 96); };
    int m = px(width < px(430) ? 12 : 18), right = width - m;
    const int bottom = height - m, buttons = bottom - px(34);
    const int locate = right - std::min(px(120), (right - m) * 3 / 5);
    const int close = std::max(m, locate - px(82));
    const bool narrow = width < px(460);
    const int fieldTop = m + px(39);
    return {{m,m,right,m+px(28)}, {m,fieldTop,right,fieldTop+px(35)},
            {m,fieldTop+px(45),right,buttons-px(narrow?45:10)},
            narrow ? RECT{m,buttons-px(41),right,buttons-px(3)} : RECT{m,buttons,close-px(8),bottom},
            {close,buttons,locate-px(8),bottom}, {locate,buttons,right,bottom}};
}
struct Finder {
    HWND win{}, edit{}, list{}, tooltip{};
    HWND hotButton{};
    bool en{}, composing{}, refreshing{}, closing{}, high{}, started{};
    DWORD theme{};
    UINT dpi = 96;
    int hovered = -1;
    Colors colors{};
    Layout layout{};
    HBRUSH paper{}, layer{};
    HFONT regular{}, bold{}, detailFont{}, titleFont{};
    HIMC ime{}, previousIme{};
    std::wstring chosen, tooltipText;
    Strings visible;
    std::shared_ptr<Job> job;
    unsigned displayed{};

    static constexpr UINT debounce = 1, progress = 2;
    const wchar_t* tr(const wchar_t* zh, const wchar_t* english) const { return en ? english : zh; }
    const wchar_t* title() const { return tr(L"找个东西",L"Where’s My File?"); }
    int px(int value) const { return MulDiv(value, int(dpi), 96); }
    void release() {
        for (auto font : {regular, bold, detailFont, titleFont}) if (font) DeleteObject(font);
        if (paper) DeleteObject(paper);
        if (layer) DeleteObject(layer);
        regular = bold = detailFont = titleFont = nullptr;
        paper = layer = nullptr;
    }
    ~Finder() {
        if (job) job->cancelled = true;
        release();
    }
    void fonts() {
        auto make = [&](int size, int weight) {
            return CreateFontW(-px(size), 0, 0, 0, weight, 0, 0, 0, DEFAULT_CHARSET,
                OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH,
                en ? L"Segoe UI" : L"Microsoft YaHei UI");
        };
        regular = make(13, FW_NORMAL);
        bold = make(13, FW_SEMIBOLD);
        detailFont = make(12, FW_NORMAL);
        titleFont = make(20, FW_SEMIBOLD);
    }
    void style() {
        HIGHCONTRASTW contrast{sizeof(contrast)};
        high = SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(contrast), &contrast, 0) &&
               (contrast.dwFlags & HCF_HIGHCONTRASTON);
        colors = high ? Colors{ GetSysColor(COLOR_WINDOW), GetSysColor(COLOR_BTNFACE),
                               GetSysColor(COLOR_WINDOWTEXT), GetSysColor(COLOR_WINDOWTEXT),
                               GetSysColor(COLOR_WINDOWTEXT), GetSysColor(COLOR_HIGHLIGHT),
                               GetSysColor(COLOR_HIGHLIGHTTEXT) } : palettes[theme <= 2 ? theme : 0];
        BOOL dark = !high && theme == 1;
        DwmSetWindowAttribute(win, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(dark));
        DwmSetWindowAttribute(win, DWMWA_CAPTION_COLOR, &colors.paper, sizeof(colors.paper));
        DwmSetWindowAttribute(win, DWMWA_TEXT_COLOR, &colors.ink, sizeof(colors.ink));
        SetWindowTheme(list, dark ? L"DarkMode_Explorer" : nullptr, nullptr);
        SetWindowTheme(edit, dark ? L"DarkMode_Explorer" : nullptr, nullptr);
        for (int id : {1001,1002,1003,IDOK,IDCANCEL})
            SendDlgItemMessageW(win, id, WM_SETFONT, WPARAM(GetStockObject(DEFAULT_GUI_FONT)), FALSE);
        release();
        paper = CreateSolidBrush(colors.paper);
        layer = CreateSolidBrush(colors.layer);
        fonts();
        for (int id : {1001,1002,1003,IDOK,IDCANCEL})
            SendDlgItemMessageW(win, id, WM_SETFONT, WPARAM(id == 1003 ? detailFont : regular), FALSE);
        SendMessageW(list, LB_SETITEMHEIGHT, 0, px(50));
    }
    void size(const RECT* suggested = nullptr) {
        RECT target{};
        if (suggested) target = *suggested;
        else GetWindowRect(win, &target);
        MONITORINFO info{};
        info.cbSize = sizeof(info);
        if (!GetMonitorInfoW(MonitorFromRect(&target, MONITOR_DEFAULTTONEAREST), &info)) return;
        RECT work = info.rcWork;
        RECT box{0, 0, px(536), px(416)};
        AdjustWindowRectExForDpi(&box, DWORD(GetWindowLongPtrW(win, GWL_STYLE)), FALSE,
                                 DWORD(GetWindowLongPtrW(win, GWL_EXSTYLE)), dpi);
        LONG w = std::min(box.right - box.left, work.right - work.left);
        LONG h = std::min(box.bottom - box.top, work.bottom - work.top);
        LONG x = suggested ? target.left : (target.left + target.right - w) / 2;
        LONG y = suggested ? target.top : (target.top + target.bottom - h) / 2;
        SetWindowPos(win, nullptr, std::clamp(x, work.left, work.right - w), std::clamp(y, work.top, work.bottom - h),
                     w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        const LONG s=px(4), k=2*s;
        POINT edge[]{{k,0},{w-k,0},{w-k,s},{w-s,s},{w-s,k},{w,k},{w,h-k},{w-s,h-k},{w-s,h-s},{w-k,h-s},
            {w-k,h},{k,h},{k,h-s},{s,h-s},{s,h-k},{0,h-k},{0,k},{s,k},{s,s},{k,s}};
        const auto region=CreatePolygonRgn(edge,static_cast<int>(std::size(edge)),WINDING);
        if (region && !SetWindowRgn(win,region,FALSE)) DeleteObject(region);
        RECT client{};
        GetClientRect(win, &client);
        layout = geometry(client.right, client.bottom, dpi);
        auto place = [&](int id, RECT r) {
            SetWindowPos(GetDlgItem(win, id), nullptr, r.left, r.top, std::max(1L,r.right-r.left),
                         std::max(1L,r.bottom-r.top), SWP_NOZORDER | SWP_NOACTIVATE);
        };
        auto input = layout.field;
        input.left += px(10);
        input.right -= px(10);
        input.top += px(8);
        input.bottom -= px(8);
        place(1001, input);
        place(1002, layout.list);
        place(1003, layout.status);
        place(IDCANCEL, layout.close);
        place(IDOK, layout.locate);
        if (tooltip) SendMessageW(tooltip, TTM_SETMAXTIPWIDTH, 0, px(520));
        RedrawWindow(win, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
    }
    void paint(HDC dc) const {
        RECT bounds{};
        GetClientRect(win,&bounds);
        fill(dc,bounds,colors.paper);
        auto region=CreateRectRgnIndirect(&bounds);
        if (region) {
            GetWindowRgn(win,region);
            SetDCBrushColor(dc,colors.ink);
            FrameRgn(dc,region,GetStockBrush(DC_BRUSH),px(2),px(2));
            DeleteObject(region);
        }
        label(dc,layout.header,title(),titleFont,colors.ink);
        RECT r = layout.field;
        fill(dc, r, colors.layer);
        fill(dc, r, GetFocus() == edit ? colors.muted : colors.edge, true);
    }
    void draw(const DRAWITEMSTRUCT& item) const {
        HDC dc = item.hDC;
        RECT r = item.rcItem;
        if (item.CtlID == 1002) {
            if (item.itemID >= visible.size()) { fill(dc, r, colors.paper); return; }
            bool selected = (item.itemState & ODS_SELECTED) != 0;
            bool hover = int(item.itemID) == hovered;
            bool invert = high && selected;
            COLORREF fg = invert ? colors.onAccent : colors.ink;
            COLORREF muted = invert ? colors.onAccent : colors.muted;
            fill(dc, r, invert ? colors.accent : (selected || hover) ? colors.layer : colors.paper);
            if (selected) {
                fill(dc,r,muted,true);
                if (item.itemState & ODS_FOCUS) DrawFocusRect(dc, &r);
            }
            View path = visible[item.itemID], name = nameOf(path);
            label(dc, {r.left+px(11),r.top+px(6),r.right-px(11),r.top+px(25)}, name, bold, fg);
            label(dc, {r.left+px(11),r.top+px(26),r.right-px(11),r.bottom-px(6)},
                  path.substr(0, std::max<size_t>(3, path.rfind(L'\\'))), detailFont, muted, DT_PATH_ELLIPSIS);
        } else {
            bool accept = item.CtlID == IDOK;
            bool enabled = !(item.itemState & ODS_DISABLED);
            bool pressed = (item.itemState & ODS_SELECTED) != 0;
            bool solid = enabled && accept && !pressed;
            fill(dc, r, solid ? colors.accent : colors.layer);
            if (pressed || hotButton==item.hwndItem) fill(dc, r, colors.edge, true);
            auto caption = accept ? tr(L"定位文件", L"Show in folder") : tr(L"关闭", L"Close");
            label(dc, r, caption, regular, solid ? colors.onAccent : enabled ? colors.ink : colors.muted, DT_CENTER);
            if (item.itemState & ODS_FOCUS) { InflateRect(&r,-px(3),-px(3)); DrawFocusRect(dc,&r); }
        }
    }

    int selected() const { return int(SendMessageW(list, LB_GETCURSEL, 0, 0)); }
    void status(const wchar_t* message) const { SetDlgItemTextW(win, 1003, message); }
    void choose() {
        int row = selected();
        if (row >= 0 && size_t(row) < visible.size()) {
            chosen = visible[row];
            if (job && job->cancelled) status(tr(L"回车在资源管理器中定位", L"Press Enter to show in folder"));
        }
        EnableWindow(GetDlgItem(win, IDOK), row >= 0);
    }
    void hover(int row) {
        if (row == hovered) return;
        hovered = row;
        InvalidateRect(list, nullptr, FALSE);
        if (!tooltip) return;
        SendMessageW(tooltip, TTM_POP, 0, 0);
        tooltipText = row >= 0 && size_t(row) < visible.size() ? visible[row] : L"";
        TOOLINFOW tip{sizeof(tip)};
        tip.uFlags = TTF_IDISHWND | TTF_SUBCLASS;
        tip.hwnd = win;
        tip.uId = UINT_PTR(list);
        tip.lpszText = tooltipText.data();
        SendMessageW(tooltip, TTM_UPDATETIPTEXTW, 0, LPARAM(&tip));
    }
    void display(Strings paths) {
        if (paths == visible) return;
        int row = selection(paths, chosen);
        int top = int(SendMessageW(list, LB_GETTOPINDEX, 0, 0));
        if (top > 0 && size_t(top) < visible.size())
            top = selection(paths, visible[top]);
        refreshing = true;
        hover(-1);
        SendMessageW(list, WM_SETREDRAW, FALSE, 0);
        SendMessageW(list, LB_RESETCONTENT, 0, 0);
        visible = std::move(paths);
        for (const auto& value : visible) {
            if (SendMessageW(list, LB_ADDSTRING, 0, LPARAM(value.c_str())) < 0) {
                visible.clear();
                SendMessageW(list, LB_RESETCONTENT, 0, 0);
                row = -1;
                break;
            }
        }
        SendMessageW(list, LB_SETCURSEL, WPARAM(row), 0);
        if (top > 0) SendMessageW(list, LB_SETTOPINDEX, top, 0);
        SendMessageW(list, WM_SETREDRAW, TRUE, 0);
        RedrawWindow(list, nullptr, nullptr, RDW_ERASE | RDW_INVALIDATE | RDW_FRAME);
        refreshing = false;
        EnableWindow(GetDlgItem(win, IDOK), row >= 0);
    }
    void cancel() {
        KillTimer(win, debounce);
        KillTimer(win, progress);
        if (job) job->cancelled = true;
        job.reset();
        displayed = 0;
        started = false;
    }
    void changed() {
        if (closing) return;
        cancel();
        chosen.clear();
        display({});
        InvalidateRect(list, nullptr, TRUE);
        status(L"");
        if (composing) return;
        wchar_t input[256]{};
        GetWindowTextW(edit, input, 256);
        Query request(input);
        if (request.terms.empty()) {
            if (*input && !legal(input)) status(tr(L"请输入文件名，不含路径或通配符", L"Use a name without paths or wildcards"));
            return;
        }
        job = std::make_shared<Job>(std::move(request));
        if (!SetTimer(win, debounce, 140, nullptr)) start();
    }
    void start() {
        KillTimer(win, debounce);
        if (!job || composing || started) return;
        started = true;
        status(tr(L"正在查找…", L"Searching…"));
        job->deadline = GetTickCount64() + 3000;
        Work::submit(job, false);
        Work::submit(job, true);
        if (!SetTimer(win, progress, 75, nullptr)) {
            cancel();
            status(tr(L"查找中断，请重试。", L"Search interrupted. Try again."));
        }
    }
    void refresh() {
        if (!job || !started) return;
        bool final = job->active.load() == 0 || !job->current();
        Strings paths;
        {
            std::lock_guard lock(job->gate);
            if (!final && displayed == job->changes) return;
            displayed = job->changes;
            paths = job->best.snapshot();
        }
        display(std::move(paths));
        if (final) {
            KillTimer(win, progress);
            if (job->active.load() != 0) job->truncated = true;
            job->cancelled = true;
        }
        if (visible.empty()) {
            InvalidateRect(list, nullptr, TRUE);
            if (final) status(job->failed ? tr(L"查找中断，请重试。", L"Search interrupted. Try again.") :
                tr(L"已查位置没有找到匹配的文件。",L"No matching files in the locations searched."));
        } else if (selected() < 0) {
            status(tr(L"结果已更新，请重新选择", L"Results changed. Select a file."));
        } else {
            std::wstring text = std::to_wstring(visible.size());
            text += !final ? tr(L" 项，继续查找中…", L" found · Searching…") :
                job->truncated ? tr(L" 项 · 限时查找，回车定位", L" found · Timed search · Enter to locate") :
                tr(L" 项   ↑ ↓ 选择，回车定位", L" found · ↑ ↓ Select · Enter to locate");
            status(text.c_str());
        }
    }
    void locate() {
        if (!job || composing || closing) return;
        int index = selected();
        if (index < 0 || size_t(index) >= visible.size()) return;
        auto path = visible[index];
        auto current = job;
        bool retained = false;
        {
            std::lock_guard lock(current->gate);
            for (const auto& hit : current->best.hits)
                if (!ordinal(hit.path, path)) { retained = true; break; }
        }
        if (!retained) {
            chosen = path;
            refresh();
            return;
        }
        if (!reveal(current->roots, path)) {
            status(tr(L"无法定位该文件，请重新查找。", L"Could not locate this file. Search again."));
            return;
        }
        finish(1);
    }
    void finish(int result) {
        if (closing) return;
        closing = true;
        cancel();
        chosen.clear();
        visible.clear();
        SetWindowTextW(edit, L"");
        SendMessageW(edit, EM_EMPTYUNDOBUFFER, 0, 0);
        EndDialog(win, result);
    }
    void init(HWND dialog) {
        win = dialog;
        edit = GetDlgItem(win, 1001);
        list = GetDlgItem(win, 1002);
        dpi = GetDpiForWindow(win);
        SetDialogDpiChangeBehavior(win, DDC_DISABLE_ALL, DDC_DISABLE_ALL);
        SetWindowLongPtrW(win,GWL_STYLE,(GetWindowLongPtrW(win,GWL_STYLE)|WS_CLIPCHILDREN) &
                          ~(WS_CAPTION|WS_SYSMENU|DS_MODALFRAME));
        SetWindowLongPtrW(win,GWL_EXSTYLE,GetWindowLongPtrW(win,GWL_EXSTYLE)&~WS_EX_DLGMODALFRAME);
        SetWindowTextW(win,title());
        SetDlgItemTextW(win, IDOK, tr(L"定位文件", L"Show in folder"));
        SetDlgItemTextW(win, IDCANCEL, tr(L"关闭", L"Close"));
        EnableWindow(GetDlgItem(win, IDOK), FALSE);
        for (int id : {IDOK, IDCANCEL}) {
            auto button = GetDlgItem(win, id);
            SetWindowLongPtrW(button, GWL_STYLE, (GetWindowLongPtrW(button, GWL_STYLE) & ~BS_TYPEMASK) | BS_OWNERDRAW);
            SetWindowSubclass(button,childProc,1,DWORD_PTR(this));
        }
        for (auto child : {edit,list}) {
            SetWindowLongPtrW(child, GWL_STYLE, GetWindowLongPtrW(child, GWL_STYLE) & ~WS_BORDER);
            SetWindowLongPtrW(child, GWL_EXSTYLE, GetWindowLongPtrW(child, GWL_EXSTYLE) & ~WS_EX_CLIENTEDGE);
            SetWindowPos(child,nullptr,0,0,0,0,SWP_FRAMECHANGED|SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOSIZE|SWP_NOMOVE);
        }
        style();
        size();
        SetWindowTextW(list, tr(L"匹配的文件", L"Matching files"));
        SetWindowSubclass(edit, childProc, 1, DWORD_PTR(this));
        SetWindowSubclass(list, childProc, 1, DWORD_PTR(this));
        SendMessageW(edit, EM_SETLIMITTEXT, 255, 0);
        SendMessageW(edit, EM_SETCUEBANNER, TRUE, LPARAM(tr(L"按文件名搜索本机", L"Search this PC by file name")));
        if (en) {
            ime = ImmCreateContext();
            if (ime) {
                previousIme = ImmAssociateContext(edit, ime);
                ImmSetOpenStatus(ime, FALSE);
            }
        }
        tooltip = CreateWindowExW(WS_EX_TOPMOST, TOOLTIPS_CLASSW, nullptr,
            WS_POPUP | TTS_ALWAYSTIP | TTS_NOPREFIX, 0,0,0,0, win,nullptr, GetModuleHandleW(nullptr),nullptr);
        if (tooltip) {
            TOOLINFOW tip{sizeof(tip)};
            tip.uFlags = TTF_IDISHWND | TTF_SUBCLASS;
            tip.hwnd = win;
            tip.uId = UINT_PTR(list);
            tip.lpszText = tooltipText.data();
            SendMessageW(tooltip, TTM_ADDTOOLW, 0, LPARAM(&tip));
            SendMessageW(tooltip, TTM_SETMAXTIPWIDTH, 0, px(520));
        }
        SetFocus(edit);
    }

    static LRESULT CALLBACK childProc(HWND w, UINT msg, WPARAM key, LPARAM lp, UINT_PTR, DWORD_PTR data) noexcept try {
        auto& f = *reinterpret_cast<Finder*>(data);
        bool input = w == f.edit;
        const bool button=!input && w!=f.list;
        if (msg == WM_NCDESTROY) {
            if (input && f.ime) {
                ImmAssociateContext(w, f.previousIme);
                ImmDestroyContext(f.ime);
                f.ime = nullptr;
            }
            RemoveWindowSubclass(w, childProc, 1);
        }
        if (input && (msg == WM_IME_STARTCOMPOSITION || msg == WM_IME_ENDCOMPOSITION)) {
            f.composing = true;
            if (msg == WM_IME_STARTCOMPOSITION) f.changed();
            auto result = DefSubclassProc(w, msg, key, lp);
            if (msg == WM_IME_ENDCOMPOSITION) { f.composing = false; f.changed(); }
            return result;
        }
        if (input && (msg == WM_SETFOCUS || msg == WM_KILLFOCUS)) {
            if (msg == WM_KILLFOCUS && f.composing) { f.composing = false; f.changed(); }
            InvalidateRect(f.win, &f.layout.field, FALSE);
        }
        if (msg == WM_GETDLGCODE && lp) {
            if (key == VK_RETURN || key == VK_ESCAPE || (input && (key == VK_UP || key == VK_DOWN)))
                return DefSubclassProc(w, msg, key, lp) | DLGC_WANTMESSAGE;
        }
        if (msg == WM_CHAR && !f.composing && (key == VK_RETURN || key == VK_ESCAPE || key==6)) return 0;
        if (msg == WM_CHAR && w==f.list && key>=32) return 0;
        if (msg == WM_KEYDOWN && !f.composing) {
            bool control = GetKeyState(VK_CONTROL) < 0;
            bool plain = !control && GetKeyState(VK_SHIFT) >= 0 && GetKeyState(VK_MENU) >= 0;
            if (key == VK_ESCAPE) { if (plain) f.finish(0); return 0; }
            if (key == VK_RETURN) {
                if (plain && !(lp & (1L << 30))) {
                    if (button && GetDlgCtrlID(w)==IDCANCEL) f.finish(0);
                    else f.locate();
                }
                return 0;
            }
            if (key == 'F' && control && GetKeyState(VK_SHIFT) >= 0 && GetKeyState(VK_MENU)>=0) {
                SetFocus(f.edit);
                SendMessageW(f.edit, EM_SETSEL, 0, -1);
                return 0;
            }
            if (input && plain && (key == VK_UP || key == VK_DOWN)) {
                int row = f.selected() + (key == VK_UP ? -1 : 1);
                if (!f.visible.empty()) {
                    SendMessageW(f.list, LB_SETCURSEL, std::clamp(row, 0, int(f.visible.size()) - 1), 0);
                    f.choose();
                }
                return 0;
            }
        }
        if (button && (msg==WM_MOUSEMOVE || msg==WM_MOUSELEAVE)) {
            if (msg==WM_MOUSEMOVE && f.hotButton!=w) {
                TRACKMOUSEEVENT tracking{sizeof(tracking), TME_LEAVE,w,0};
                TrackMouseEvent(&tracking);
                f.hotButton=w;
                InvalidateRect(w,nullptr,FALSE);
            } else if (msg==WM_MOUSELEAVE) {
                if (f.hotButton==w) f.hotButton=nullptr;
                InvalidateRect(w,nullptr,FALSE);
            }
        }
        if (w==f.list && (msg == WM_MOUSEMOVE || msg == WM_LBUTTONDOWN || msg == WM_LBUTTONDBLCLK)) {
            auto position = SendMessageW(w, LB_ITEMFROMPOINT, 0, lp);
            int index = LOWORD(position);
            POINT pt{GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
            RECT r{};
            if (HIWORD(position) || size_t(index) >= f.visible.size() ||
                SendMessageW(w, LB_GETITEMRECT, index, LPARAM(&r)) == LB_ERR || !PtInRect(&r, pt)) index = -1;
            if (msg == WM_MOUSEMOVE) {
                f.hover(index);
                TRACKMOUSEEVENT tracking{sizeof(tracking), TME_LEAVE, w, 0};
                TrackMouseEvent(&tracking);
            } else if (index < 0) return 0;
            else if (msg == WM_LBUTTONDBLCLK && ordinal(f.chosen, f.visible[index])) {
                // Ranking changed between clicks. Do not act on the replacement.
                f.status(f.tr(L"结果已更新，请重新选择", L"Results changed. Select a file."));
                return 0;
            }
            else f.chosen = f.visible[index];
        }
        if (w==f.list && msg == WM_MOUSELEAVE) f.hover(-1);
        return DefSubclassProc(w, msg, key, lp);
    } catch (...) { return 0; }

    static INT_PTR CALLBACK proc(HWND w, UINT msg, WPARAM wp, LPARAM lp) noexcept try {
        auto p = reinterpret_cast<Finder*>(GetWindowLongPtrW(w, DWLP_USER));
        if (msg == WM_INITDIALOG) {
            p = reinterpret_cast<Finder*>(lp);
            SetWindowLongPtrW(w, DWLP_USER, lp);
            p->init(w);
            return FALSE;
        }
        if (!p) return FALSE;
        switch (msg) {
        case WM_NCHITTEST: {
            POINT point{GET_X_LPARAM(lp),GET_Y_LPARAM(lp)};
            ScreenToClient(w,&point);
            if (point.y>=0 && point.y<p->layout.field.top) {
                SetWindowLongPtrW(w,DWLP_MSGRESULT,HTCAPTION);
                return TRUE;
            }
            break;
        }
        case WM_PRINTCLIENT: p->paint(HDC(wp));return TRUE;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            auto dc = BeginPaint(w, &ps);
            if (dc) p->paint(dc);
            EndPaint(w, &ps);
            return TRUE;
        }
        case WM_CTLCOLOREDIT: case WM_CTLCOLORLISTBOX: case WM_CTLCOLORSTATIC: {
            bool field = HWND(lp) == p->edit;
            SetTextColor(HDC(wp), msg == WM_CTLCOLORSTATIC ? p->colors.muted : p->colors.ink);
            SetBkColor(HDC(wp), field ? p->colors.layer : p->colors.paper);
            return INT_PTR(field ? p->layer : p->paper);
        }
        case WM_CTLCOLORDLG: return INT_PTR(p->paper);
        case WM_DRAWITEM: p->draw(*reinterpret_cast<DRAWITEMSTRUCT*>(lp)); return TRUE;
        case WM_SETTINGCHANGE: case WM_SYSCOLORCHANGE:
            p->style(); p->size(); return TRUE;
        case WM_DPICHANGED:
            p->dpi = HIWORD(wp);
            p->style();
            p->size(reinterpret_cast<RECT*>(lp));
            return TRUE;
        case WM_TIMER:
            if (wp == debounce) p->start();
            if (wp == progress) p->refresh();
            return TRUE;
        case WM_CLOSE: p->finish(0); return TRUE;
        case WM_COMMAND:
            if (LOWORD(wp) == 1001 && HIWORD(wp) == EN_CHANGE) { p->changed(); return TRUE; }
            if (LOWORD(wp) == 1002 && HIWORD(wp) == LBN_SELCHANGE && !p->refreshing) { p->choose(); return TRUE; }
            if (p->composing) return FALSE;
            if (LOWORD(wp) == IDCANCEL) { p->finish(0); return TRUE; }
            if (LOWORD(wp) == IDOK || (LOWORD(wp) == 1002 && HIWORD(wp) == LBN_DBLCLK)) {
                p->locate();
                return TRUE;
            }
            break;
        }
        return FALSE;
    } catch (...) { EndDialog(w, 0); return TRUE; }
};
}

void fileSearch(HWND owner, bool english, DWORD theme) {
    Finder finder;
    finder.en = english;
    finder.theme = theme;
    DialogBoxParamW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(201), owner, Finder::proc, LPARAM(&finder));
}

void fileSearch(HWND owner, bool english) { fileSearch(owner, english, 0); }

bool testSearch() {
    // No user folders, Windows index, clipboard or shell in the built-in test.
    Query words(L"  年度　Ｒeport  ");
    if (words.terms != Strings{L"年度", L"REPORT"} || words.rank(L"年度 report") != 0 ||
        words.rank(L"年度 REPORT.pdf") != 1 || words.rank(L"年度 report2.pdf") != 2 ||
        words.rank(L"report-年度.pdf") != 3 || words.rank(L"年度总结.pdf") != -1 ||
        Query(L"café.txt").rank(L"Ｃａｆｅ\u0301．ＴＸＴ") != 0 ||
        Query(L"Ｌｅｆｔｙ").rank(L"Lefty.md") != 1 ||
        Query(L"a").rank(L"a.b.pdf") != 2 || Query(L"A.B").rank(L"a.b.pdf") != 1 ||
        Query(L"100%_[v2]").rank(L"100%_[V2].txt") != 1 ||
        Query(L"100%_[v2]").rank(L"100xxv.txt") >= 0 ||
        Query(L"会议：记录100%_").rank(L"会议：记录100%_1.txt") != 2 ||
        !sql(Query(L"会议：记录100%_").terms).empty()) return false;
    if (!Query(L"  　 ").terms.empty() || !Query(L"*.txt").terms.empty() ||
        !Query(std::wstring(256, L'x')).terms.empty() || !sql({L" "}).empty() ||
        !sql({L"x'%_["}).ends_with(L"LIKE '%x''[%][_][[]%'") ||
        drivePath(L"\\\\host\\a") || drivePath(L"C:a") || drivePath(L"C:\\..\\file") ||
        drivePath(L"D:\\test.txt:stream") || !drivePath(L"D:\\Example\\File 1.txt")) return false;
    if (natural(L"文件2.txt", L"文件10.txt") >= 0 || natural(L"file2", L"file02") ||
        natural(L"x99999999999999999999", L"x100000000000000000000") >= 0 ||
        natural(L"a2", L"a2b") >= 0 || natural(L"a2b", L"a2") <= 0 ||
        selection({L"b", L"a"}, {}) != 0 || selection({L"c", L"b", L"a"}, L"B") != 1 ||
        selection({L"c", L"a"}, L"b") != -1) return false;
    Job job(Query(L"sample"));
    for (int i = 100; i > 0; --i) job.offer(2, L"D:\\B\\sample" + std::to_wstring(i) + L".txt");
    if (job.best.hits.size() != limit || nameOf(job.best.hits.front().path) != L"sample1.txt" ||
        nameOf(job.best.hits.back().path) != L"sample50.txt") return false;
    job.offer(1, L"D:\\A\\sample.txt");
    job.offer(1, L"d:\\a\\SAMPLE.TXT");
    job.offer(2, L"D:\\A\\sample049.txt");
    if (job.best.hits.size() != limit || nameOf(job.best.hits.front().path) != L"sample.txt" ||
        nameOf(job.best.hits.back().path) != L"sample049.txt") return false;
    job.cancelled = true;
    job.offer(0, L"D:\\sample");
    if (job.best.hits.front().rank != 1) return false;
    for (unsigned dpi : {96u,120u,144u,192u}) {
        auto g = geometry(MulDiv(390,dpi,96),MulDiv(350,dpi,96),dpi);
        if (g.header.bottom>=g.field.top || g.field.bottom >= g.list.top || g.list.bottom >= g.close.top || g.close.right >= g.locate.left ||
            (g.status.right >= g.close.left && g.status.bottom >= g.close.top) ||
            g.status.left >= g.status.right || g.list.bottom >= g.status.top) return false;
    }
    return true;
}
}
