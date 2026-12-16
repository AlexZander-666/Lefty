#pragma once
#include <windows.h>
#include <shlobj.h>
#include <array>
#include <algorithm>
#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

// The only accepted local format is documented in docs/lefty-pack.md.
// A fixed-depth reader avoids extension fields, duplicate-key ambiguity,
// arbitrary paths, unconstrained image dimensions and executable content.
namespace lefty::ui::looks {
constexpr DWORD limit=512*1024;
using Image=std::array<char,36*30>;
struct Clip {
    std::wstring id,zh,en;
    unsigned fps{};
    std::vector<Image> frames;
    const Image& at(ULONGLONG ms) const { return frames[ms*fps/1000%frames.size()]; }
};
struct Pack {
    unsigned version{};
    std::vector<Clip> outfits,actions;
};

class Reader {
    struct Invalid {};
    std::wstring_view s;
    unsigned frames{};
    std::vector<std::wstring> ids;

    static void require(bool valid) { if (!valid) throw Invalid{}; }
    void spaces() {
        while (!s.empty() && (s.front()==L' ' || s.front()==L'\t' || s.front()==L'\n' || s.front()==L'\r')) s.remove_prefix(1);
    }
    bool take(wchar_t value) {
        spaces();
        if (s.empty() || s.front()!=value) return false;
        s.remove_prefix(1);
        return true;
    }
    wchar_t next() {
        require(!s.empty());
        auto c=s.front();
        s.remove_prefix(1);
        return c;
    }
    static bool digit(wchar_t c) { return c>=L'0' && c<=L'9'; }
    static bool lower(wchar_t c) { return c>=L'a' && c<=L'z'; }
    std::wstring word() {
        require(take(L'"'));
        std::wstring result;
        for (;;) {
            auto c=next();
            if (c==L'"') break;
            if (c==L'\\') {
                require(next()==L'u');
                int code=0;
                for (int i=0;i<4;++i) {
                    auto h=next();
                    require(digit(h)||(h>=L'a'&&h<=L'f')||(h>=L'A'&&h<=L'F'));
                    code=code*16+(digit(h)?h-L'0':10+((h|32)-L'a'));
                }
                c=static_cast<wchar_t>(code);
            }
            require(c>=32 && result.size()<36);
            result.push_back(c);
        }
        require(!result.empty());
        return result;
    }
    unsigned number() {
        spaces();
        require(!s.empty() && s.front()!=L'0' && digit(s.front()));
        unsigned value=0;
        while (!s.empty() && digit(s.front())) {
            auto d=static_cast<unsigned>(next()-L'0');
            require(value<=(0x7fffffffu-d)/10);
            value=value*10+d;
        }
        return value;
    }
    std::wstring title(bool chinese) {
        auto value=word();
        require(value.size()<=(chinese?16u:32u) && value.front()!=L' ' && value.back()!=L' ');
        bool letter=false;
        for (auto c : value) {
            if (digit(c)||lower(c)||(c>=L'A'&&c<=L'Z')||
                (chinese && ((c>=0x3400&&c<=0x4dbf)||(c>=0x4e00&&c<=0x9fff)))) letter=true;
            else require(c==L'-'||c==L' ');
        }
        require(letter);
        return value;
    }
    template<class F> void array(F add) {
        require(take(L'['));
        if (!take(L']')) {
            do { add(); } while (take(L','));
            require(take(L']'));
        }
    }
    template<class F> void object(unsigned expected,F field) {
        require(take(L'{'));
        unsigned seen=0;
        do {
            auto name=word();
            require(take(L':'));
            unsigned mask=field(name);
            require(mask!=0 && !(seen&mask));
            seen|=mask;
        } while (take(L','));
        require(seen==expected && take(L'}'));
    }
    Image picture() {
        require(++frames<=256);
        Image image{};
        size_t pos{};
        bool visible=false;
        array([&] {
            auto row=word();
            require(row.size()==36 && pos<image.size());
            for (auto c : row) {
                require(wcschr(L".#WsmBrg",c)!=nullptr);
                if (c!=L'.') visible=true;
                image[pos++]=static_cast<char>(c);
            }
        });
        require(pos==image.size() && visible);
        return image;
    }
    void clips(std::vector<Clip>& out) {
        array([&] {
            require(out.size()<24);
            auto& clip=out.emplace_back();
            object(31,[&](const std::wstring& field)->unsigned {
                if (field==L"id") {
                    auto value=word();
                    require(value.size()<=32 && lower(value.front()));
                    for (auto c : value) require(lower(c)||digit(c)||c==L'-');
                    require(std::find(ids.begin(),ids.end(),value)==ids.end());
                    ids.push_back(value);
                    clip.id=std::move(value);
                    return 1;
                }
                if (field==L"zh") {clip.zh=title(true);return 2;}
                if (field==L"en") {clip.en=title(false);return 4;}
                if (field==L"fps") {clip.fps=number();require(clip.fps<=12);return 8;}
                if (field==L"frames") {
                    array([&] {
                        require(clip.frames.size()<48);
                        clip.frames.push_back(picture());
                    });
                    return 16;
                }
                return 0;
            });
            require(!clip.frames.empty() && clip.frames.size()<=4*clip.fps);
        });
    }
public:
    static bool decode(std::string_view data,Pack& value) noexcept try {
        require(!data.empty() && data.size()<=limit);
        std::wstring text(data.size(),0);
        int n=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,data.data(),static_cast<int>(data.size()),
            text.data(),static_cast<int>(text.size()));
        require(n>0);
        Reader reader;
        reader.s=std::wstring_view(text.data(),n);
        Pack result;
        reader.object(7,[&](const std::wstring& field)->unsigned {
            if (field==L"version") {result.version=reader.number();return 1;}
            if (field==L"outfits") {reader.clips(result.outfits);return 2;}
            if (field==L"actions") {reader.clips(result.actions);return 4;}
            return 0;
        });
        reader.spaces();
        require(reader.s.empty() && reader.frames>0);
        value=std::move(result);
        return true;
    } catch (...) { return false; }
};

inline bool readFile(const wchar_t* file, Pack& result) noexcept try {
    HANDLE handle=CreateFileW(file,GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT|FILE_FLAG_SEQUENTIAL_SCAN,nullptr);
    if (handle==INVALID_HANDLE_VALUE) return false;
    struct Close { HANDLE file; ~Close() { CloseHandle(file); } } close{handle};
    BY_HANDLE_FILE_INFORMATION info{};
    if (GetFileType(handle)!=FILE_TYPE_DISK || !GetFileInformationByHandle(handle,&info) ||
        info.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY) ||
        info.nFileSizeHigh || !info.nFileSizeLow || info.nFileSizeLow>limit) return false;
    std::string bytes(info.nFileSizeLow,0);
    DWORD n{};
    if (!ReadFile(handle,bytes.data(),info.nFileSizeLow,&n,nullptr) || n!=info.nFileSizeLow) return false;
    return Reader::decode(bytes,result);
} catch (...) {return false;}

inline std::wstring installedPath() {
    PWSTR raw{};
    if (FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData,KF_FLAG_DONT_VERIFY,nullptr,&raw))) return {};
    std::wstring path(raw);CoTaskMemFree(raw);
    if (path.size()<3 || path[1]!=L':' || GetDriveTypeW(path.substr(0,3).c_str())!=DRIVE_FIXED) return {};
    return path+L"\\Luobi\\LeftyNativePreview\\Lefty-looks-v1.json";
}
inline bool bundled(Pack& result) noexcept try {
    wchar_t path[32768]{};
    auto n=GetModuleFileNameW(nullptr,path,32768);
    if (n<3 || n>=32768 || path[1]!=L':') return false;
    wchar_t drive[]{path[0],L':',L'\\',0};
    if (GetDriveTypeW(drive)!=DRIVE_FIXED && GetDriveTypeW(drive)!=DRIVE_REMOVABLE) return false;
    std::wstring file(path,n);
    auto last=file.find_last_of(L'\\');
    if (last==file.npos) return false;
    file.resize(last+1);
    file+=L"Lefty-looks-v1.json";
    bool found=readFile(file.c_str(),result);
    Pack local;
    const auto pathName=installedPath();
    if (!pathName.empty() && readFile(pathName.c_str(),local) && (!found || local.version>result.version)) {
        result=std::move(local);return true;
    }
    return found;
} catch (...) { return false; }
}
