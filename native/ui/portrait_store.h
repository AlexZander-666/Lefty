#pragma once
#include <windows.h>
#include <shlobj.h>
#include <wincodec.h>
#include <wrl/client.h>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace lefty::ui::portraits {
using Microsoft::WRL::ComPtr;
using Image=std::vector<uint32_t>;
constexpr UINT size=256;
constexpr DWORD maxBytes=512*1024;

// The encoder receives only normalized pixels. No path, metadata, thumbnail,
// input file handle, original dimensions or color profile enters this API.
inline bool encode(const Image& pixels,std::vector<BYTE>& png) {
    if (pixels.size()!=size*size) return false;
    std::vector<BYTE> straight(size*size*4);
    bool visible=false;
    for (size_t i=0;i<pixels.size();++i) {
        const auto a=pixels[i]>>24;
        if (a>64) visible=true;
        for (unsigned channel=0;channel<3;++channel) {
            auto p=(pixels[i]>>(channel*8))&255;
            if (p>a) return false;
            straight[4*i+channel]=a?static_cast<BYTE>((p*255+a/2)/a):0;
        }
        straight[i*4+3]=static_cast<BYTE>(a);
    }
    if (!visible) return false;
    ComPtr<IStream> stream;
    ComPtr<IWICImagingFactory> factory;
    ComPtr<IWICBitmapEncoder> encoder;
    ComPtr<IWICBitmapFrameEncode> frame;
    auto format=GUID_WICPixelFormat32bppBGRA;
    if (FAILED(CreateStreamOnHGlobal(nullptr,TRUE,&stream)) ||
        FAILED(CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory))) ||
        FAILED(factory->CreateEncoder(GUID_ContainerFormatPng,nullptr,&encoder)) ||
        FAILED(encoder->Initialize(stream.Get(),WICBitmapEncoderNoCache)) ||
        FAILED(encoder->CreateNewFrame(&frame,nullptr)) || FAILED(frame->Initialize(nullptr)) ||
        FAILED(frame->SetSize(size,size)) || FAILED(frame->SetPixelFormat(&format)) ||
        format!=GUID_WICPixelFormat32bppBGRA ||
        FAILED(frame->WritePixels(size,size*4,size*size*4,straight.data())) ||
        FAILED(frame->Commit()) || FAILED(encoder->Commit())) return false;
    STATSTG info{};
    if (FAILED(stream->Stat(&info,STATFLAG_NONAME)) || !info.cbSize.QuadPart || info.cbSize.QuadPart>maxBytes ||
            FAILED(stream->Seek({},STREAM_SEEK_SET,nullptr))) return false;
    png.resize(info.cbSize.LowPart);
    ULONG n{};
    return SUCCEEDED(stream->Read(png.data(),info.cbSize.LowPart,&n)) && n==png.size();
}

inline bool decode(std::vector<BYTE>& png,Image& pixels) {
    if (png.empty() || png.size()>maxBytes) return false;
    ComPtr<IWICImagingFactory> factory;
    ComPtr<IWICStream> stream;
    ComPtr<IWICBitmapDecoder> decoder;
    ComPtr<IWICBitmapFrameDecode> frame;
    ComPtr<IWICFormatConverter> converter;
    UINT w{},h{},count{};
    GUID format{};
    if (FAILED(CoCreateInstance(CLSID_WICImagingFactory,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&factory))) ||
        FAILED(factory->CreateStream(&stream)) ||
        FAILED(stream->InitializeFromMemory(png.data(),static_cast<DWORD>(png.size()))) ||
        FAILED(factory->CreateDecoderFromStream(stream.Get(),nullptr,WICDecodeMetadataCacheOnLoad,&decoder)) ||
        FAILED(decoder->GetContainerFormat(&format)) || format!=GUID_ContainerFormatPng ||
        FAILED(decoder->GetFrameCount(&count)) || count!=1 || FAILED(decoder->GetFrame(0,&frame)) ||
        FAILED(frame->GetSize(&w,&h)) || w!=size || h!=size ||
        FAILED(factory->CreateFormatConverter(&converter)) ||
        FAILED(converter->Initialize(frame.Get(),GUID_WICPixelFormat32bppPBGRA,WICBitmapDitherTypeNone,
            nullptr,0,WICBitmapPaletteTypeCustom))) return false;
    Image output(size*size);
    if (FAILED(converter->CopyPixels(nullptr,size*4,size*size*4,reinterpret_cast<BYTE*>(output.data())))) return false;
    for (auto p:output) if ((p>>24)>64) { pixels.swap(output);return true; }
    return false;
}

struct Handle {
    HANDLE value{INVALID_HANDLE_VALUE};
    bool valid() const {return value!=INVALID_HANDLE_VALUE && value!=nullptr;}
    ~Handle(){close();}
    Handle()=default;
    Handle(const Handle&)=delete;
    Handle& operator=(const Handle&)=delete;
    void close() {
        if (valid()) CloseHandle(value);
        value=INVALID_HANDLE_VALUE;
    }
};

inline std::wstring baseFolder() {
#ifdef LEFTY_UI_TESTS
    // Even a future fixture that enables persistence cannot reach the real profile.
    return {};
#else
    PWSTR value{};
    if (FAILED(SHGetKnownFolderPath(FOLDERID_LocalAppData,KF_FLAG_DONT_VERIFY,nullptr,&value)) || !value)
        return {};
    std::unique_ptr<wchar_t,decltype(&CoTaskMemFree)> release(value,&CoTaskMemFree);
    return value;
#endif
}

class Store {
    std::wstring root;
    struct Directory {
        Handle locks[3];
        std::wstring path;
        bool open(const std::wstring& base,bool create) {
            if (base.size()<4 || base[1]!=L':' || base[2]!=L'\\' ||
                GetDriveTypeW(base.substr(0,3).c_str())!=DRIVE_FIXED) return false;
            path=base;
            size_t n=0;
            for (const auto* part:{L"\\Luobi",L"\\LeftyNativePreview",L"\\Appearance"}) {
                path+=part;
                if (create && !CreateDirectoryW(path.c_str(),nullptr) && GetLastError()!=ERROR_ALREADY_EXISTS) return false;
                auto& handle=locks[n++];
                handle.value=CreateFileW(path.c_str(),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE,
                    nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
                BY_HANDLE_FILE_INFORMATION info{};
                if (!handle.valid() || !GetFileInformationByHandle(handle.value,&info) ||
                    !(info.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY) ||
                    info.dwFileAttributes&FILE_ATTRIBUTE_REPARSE_POINT) return false;
            }
            return true;
        }
        std::wstring file() const {return path+L"\\avatar.png";}
    };
    static bool ordinary(HANDLE file,BY_HANDLE_FILE_INFORMATION& info) {
        return GetFileType(file)==FILE_TYPE_DISK && GetFileInformationByHandle(file,&info) &&
            !(info.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_SYSTEM)) &&
            info.nNumberOfLinks==1;
    }
public:
    explicit Store(std::wstring base):root(std::move(base)) {}
    bool hasFile() const noexcept try {
        Directory folder;
        if (!folder.open(root,false)) return false;
        auto attrs=GetFileAttributesW(folder.file().c_str());
        return attrs!=INVALID_FILE_ATTRIBUTES && !(attrs&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY));
    } catch (...) {return false;}
    bool load(Image& pixels) const noexcept try {
        Directory folder;
        if (!folder.open(root,false)) return false;
        Handle input;
        input.value=CreateFileW(folder.file().c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,
            FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
        BY_HANDLE_FILE_INFORMATION info{};
        if (!input.valid() || !ordinary(input.value,info) || info.nFileSizeHigh ||
            !info.nFileSizeLow || info.nFileSizeLow>maxBytes) return false;
        std::vector<BYTE> data(info.nFileSizeLow);
        DWORD read{};
        return ReadFile(input.value,data.data(),info.nFileSizeLow,&read,nullptr) &&
            read==data.size() && decode(data,pixels);
    } catch (...) {return false;}
    bool save(const Image& pixels) const noexcept try {
        std::vector<BYTE> data;
        Image check;
        if (!encode(pixels,data) || !decode(data,check)) return false;
        Directory folder;
        if (!folder.open(root,true)) return false;
        const auto file=folder.file();
        const auto attr=GetFileAttributesW(file.c_str());
        if (attr!=INVALID_FILE_ATTRIBUTES &&
            (attr&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_SYSTEM))) return false;
        GUID unique{};
        wchar_t token[40]{};
        if (FAILED(CoCreateGuid(&unique)) || !StringFromGUID2(unique,token,40)) return false;
        const auto temp=folder.path+L"\\"+token+L".tmp";
        Handle output;
        output.value=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
        if (!output.valid()) return false;
        DWORD written{};
        bool ok=WriteFile(output.value,data.data(),static_cast<DWORD>(data.size()),&written,nullptr) &&
             written==data.size() && FlushFileBuffers(output.value);
        output.close();
        if (ok && MoveFileExW(temp.c_str(),file.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)) return true;
        DeleteFileW(temp.c_str());
        return false;
    } catch (...) {return false;}
    bool remove() const noexcept try {
        Directory folder;
        if (!folder.open(root,false)) return false;
        Handle target;
        target.value=CreateFileW(folder.file().c_str(),DELETE|FILE_READ_ATTRIBUTES,FILE_SHARE_READ,nullptr,
            OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
        if (!target.valid()) return GetLastError()==ERROR_FILE_NOT_FOUND;
        BY_HANDLE_FILE_INFORMATION info{};
        if (!ordinary(target.value,info)) return false;
        FILE_DISPOSITION_INFO remove{TRUE};
        return SetFileInformationByHandle(target.value,FileDispositionInfo,&remove,sizeof(remove))!=FALSE;
    } catch (...) {return false;}
};
}
