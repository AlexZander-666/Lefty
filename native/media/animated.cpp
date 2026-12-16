#include "bridge.h"
#include <bcrypt.h>
#include <shlwapi.h>
#include <wincodec.h>
#include <winrt/base.h>
#include <algorithm>
#include <array>
#include <bit>
#include <memory>

#pragma comment(lib, "windowscodecs.lib")
#pragma comment(lib, "bcrypt.lib")

namespace lefty::media::detail {
namespace {
using winrt::check_hresult;
using winrt::com_ptr;
using Bytes = std::vector<BYTE>;
using Block = std::span<const BYTE>;

void require(bool condition) {
    if (!condition) throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_INVALID_DATA));
}

void put32(Bytes& bytes, uint32_t n, bool little = false) {
    for (unsigned i = 0; i < 4; ++i) bytes.push_back(BYTE(n >> (8 * (little ? i : 3 - i))));
}
void put24(Bytes& bytes, uint32_t n) {
    for (unsigned i = 0; i < 3; ++i) bytes.push_back(BYTE(n >> (8 * i)));
}
uint32_t big32(const BYTE* p) {
    return uint32_t(p[0]) << 24 | uint32_t(p[1]) << 16 | uint32_t(p[2]) << 8 | p[3];
}

struct Output {
    IStream* stream;
    void write(Block bytes) {
        if (bytes.empty()) return;
        require(bytes.size() <= UINT32_MAX);
        ULONG written{};
        check_hresult(stream->Write(bytes.data(), ULONG(bytes.size()), &written));
        if (written != bytes.size()) throw winrt::hresult_error(STG_E_MEDIUMFULL);
    }
    uint64_t tell() {
        ULARGE_INTEGER pos{};
        check_hresult(stream->Seek({}, STREAM_SEEK_CUR, &pos));
        return pos.QuadPart;
    }
    void seek(uint64_t at) {
        LARGE_INTEGER pos{};
        pos.QuadPart = int64_t(at);
        check_hresult(stream->Seek(pos, STREAM_SEEK_SET, nullptr));
    }
};

// Windows WIC supplies both the indexed GIF writer and the PNG deflater.
struct Imaging {
    com_ptr<IWICImagingFactory> factory;
    Imaging() {
        check_hresult(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
                                       IID_PPV_ARGS(factory.put())));
    }
    com_ptr<IWICBitmap> bitmap(Bytes& raw, int width, int height) {
        com_ptr<IWICBitmap> image;
        check_hresult(factory->CreateBitmapFromMemory(width, height, GUID_WICPixelFormat32bppBGR,
                                                       width * 4, UINT(raw.size()), raw.data(), image.put()));
        return image;
    }
    com_ptr<IWICBitmapEncoder> encoder(REFGUID id, IStream* file) {
        com_ptr<IWICBitmapEncoder> codec;
        check_hresult(factory->CreateEncoder(id, nullptr, codec.put()));
        check_hresult(codec->Initialize(file, WICBitmapEncoderNoCache));
        return codec;
    }
    static com_ptr<IWICBitmapFrameEncode> begin(IWICBitmapEncoder* codec, int w, int h, GUID format) {
        com_ptr<IWICBitmapFrameEncode> frame;
        check_hresult(codec->CreateNewFrame(frame.put(), nullptr));
        check_hresult(frame->Initialize(nullptr));
        check_hresult(frame->SetSize(w, h));
        GUID requested = format;
        check_hresult(frame->SetPixelFormat(&format));
        require(format == requested);
        return frame;
    }
};

class Gif {
    Imaging wic;
    com_ptr<IWICBitmapEncoder> codec;
    com_ptr<IWICPalette> palette;

public:
    explicit Gif(Output output) : codec(wic.encoder(GUID_ContainerFormatGif, output.stream)) {
        check_hresult(wic.factory->CreatePalette(palette.put()));
        check_hresult(palette->InitializePredefined(WICBitmapPaletteTypeFixedHalftone256, FALSE));
        check_hresult(codec->SetPalette(palette.get()));
        com_ptr<IWICMetadataQueryWriter> metadata;
        check_hresult(codec->GetMetadataQueryWriter(metadata.put()));
        BYTE app[] = "NETSCAPE2.0", loop[]{3, 1, 0, 0};
        PROPVARIANT tag{};
        tag.vt = VT_UI1 | VT_VECTOR;
        tag.caub = {11, app};
        check_hresult(metadata->SetMetadataByName(L"/appext/application", &tag));
        tag.caub = {4, loop};
        check_hresult(metadata->SetMetadataByName(L"/appext/data", &tag));
    }
    void add(Bytes& pixels, int w, int h, unsigned i) {
        auto bitmap = wic.bitmap(pixels, w, h);
        com_ptr<IWICFormatConverter> indexed;
        check_hresult(wic.factory->CreateFormatConverter(indexed.put()));
        check_hresult(indexed->Initialize(bitmap.get(), GUID_WICPixelFormat8bppIndexed,
            WICBitmapDitherTypeErrorDiffusion, palette.get(), 0, WICBitmapPaletteTypeCustom));
        auto frame = wic.begin(codec.get(), w, h, GUID_WICPixelFormat8bppIndexed);
        com_ptr<IWICMetadataQueryWriter> metadata;
        check_hresult(frame->GetMetadataQueryWriter(metadata.put()));
        PROPVARIANT delay{};
        delay.vt = VT_UI2;
        delay.uiVal = USHORT((i + 1) * 100 / 12 - i * 100 / 12);
        check_hresult(metadata->SetMetadataByName(L"/grctlext/Delay", &delay));
        check_hresult(frame->WriteSource(indexed.get(), nullptr));
        check_hresult(frame->Commit());
    }
    void finish(unsigned) { check_hresult(codec->Commit()); }
};

// Stream APNG frame control and compressed image chunks. Only one frame is
// held at a time. Sequence numbers include fcTL and fdAT but never IDAT.
class Apng {
    Imaging wic;
    Output out;
    unsigned sequence{};
    uint64_t controlAt{};
    static uint32_t crc(Block data) {
        static constexpr auto table = [] {
            std::array<uint32_t, 256> lookup{};
            for (unsigned i = 0; i < 256; ++i) {
                unsigned value = i;
                for (unsigned bit = 0; bit < 8; ++bit)
                    value = (value >> 1) ^ ((value & 1) ? 0xedb88320u : 0u);
                lookup[i] = value;
            }
            return lookup;
        }();
        unsigned sum = 0xffffffffu;
        for (auto byte : data) sum = table[(sum ^ byte) & 255] ^ (sum >> 8);
        return ~sum;
    }
    void chunk(const char* name, Block payload) {
        Bytes bytes;
        bytes.reserve(payload.size() + 12);
        put32(bytes, UINT(payload.size()));
        bytes.insert(bytes.end(), name, name + 4);
        bytes.insert(bytes.end(), payload.begin(), payload.end());
        put32(bytes, crc(Block(bytes).subspan(4)));
        out.write(bytes);
    }
    void control(unsigned count) {
        Bytes data;
        put32(data, count);
        put32(data, 0);
        chunk("acTL", data);
    }
public:
    explicit Apng(Output target) : out(target) {}
    void add(Bytes& pixels, int w, int h, unsigned i) {
        com_ptr<IStream> stream;
        check_hresult(CreateStreamOnHGlobal(nullptr, TRUE, stream.put()));
        auto png = wic.encoder(GUID_ContainerFormatPng, stream.get());
        auto frame = wic.begin(png.get(), w, h, GUID_WICPixelFormat24bppBGR);
        auto bitmap = wic.bitmap(pixels, w, h);
        check_hresult(frame->WriteSource(bitmap.get(), nullptr));
        check_hresult(frame->Commit());
        check_hresult(png->Commit());
        STATSTG stat{};
        check_hresult(stream->Stat(&stat, STATFLAG_NONAME));
        require(!stat.cbSize.HighPart && stat.cbSize.LowPart > 33);
        Bytes bytes(stat.cbSize.LowPart);
        check_hresult(stream->Seek({}, STREAM_SEEK_SET, nullptr));
        ULONG count{};
        check_hresult(stream->Read(bytes.data(), ULONG(bytes.size()), &count));
        require(count == bytes.size() && !memcmp(bytes.data() + 12, "IHDR", 4) &&
                big32(bytes.data() + 8) == 13 && bytes[25] == 2);
        if (!i) {
            out.write(Block(bytes).first(33));
            controlAt = out.tell();
            control(0);
        }
        Bytes descriptor;
        put32(descriptor, sequence++);
        put32(descriptor, w);
        put32(descriptor, h);
        put32(descriptor, 0);
        put32(descriptor, 0);
        descriptor.insert(descriptor.end(), {0, 1, 0, 12, 0, 0});
        chunk("fcTL", descriptor);
        bool found{};
        for (size_t offset = 33; offset + 12 <= bytes.size();) {
            size_t length = big32(bytes.data() + offset);
            require(offset + length + 12 <= bytes.size());
            if (!memcmp(bytes.data() + offset + 4, "IDAT", 4)) {
                found = true;
                if (!i) out.write(Block(bytes).subspan(offset, length + 12));
                else {
                    Bytes payload;
                    payload.reserve(length + 4);
                    put32(payload, sequence++);
                    payload.insert(payload.end(), bytes.data() + offset + 8, bytes.data() + offset + 8 + length);
                    chunk("fdAT", payload);
                }
            }
            offset += length + 12;
        }
        require(found);
    }
    void finish(unsigned count) {
        chunk("IEND", {});
        out.seek(controlAt);
        control(count);
    }
};

// This optional encoder is isolated from startup, screenshots and MP4. Open
// it read-only without sharing changes and check the pinned binary before use.
struct WebpCodec {
    using Encode = size_t (*)(const BYTE*, int, int, int, float, BYTE**);
    using Release = void (*)(void*);
    std::unique_ptr<std::remove_pointer_t<HMODULE>, decltype(&FreeLibrary)> module{nullptr, FreeLibrary};
    Encode encode{};
    Release release{};

    WebpCodec() {
        std::wstring file(32768, 0);
        const DWORD length = GetModuleFileNameW(nullptr, file.data(), DWORD(file.size()));
        require(length > 0 && length < file.size());
        file.resize(length);
        file.resize(file.find_last_of(L'\\') + 1);
        file += L"WebP";
        auto missing = HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND);
        winrt::handle folder(CreateFileW(file.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                        nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT,
                                        nullptr));
        if (!folder) throw winrt::hresult_error(missing);
        BY_HANDLE_FILE_INFORMATION info{};
        require(GetFileInformationByHandle(folder.get(), &info) && !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT));
        file += L"\\LeftyWebP.dll";
        winrt::handle handle(CreateFileW(file.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                                        FILE_FLAG_OPEN_REPARSE_POINT, nullptr));
        if (!handle) throw winrt::hresult_error(missing);
        require(GetFileInformationByHandle(handle.get(), &info) && !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)
                && !info.nFileSizeHigh && info.nFileSizeLow == 407552);
        Bytes contents(info.nFileSizeLow);
        DWORD read{};
        require(ReadFile(handle.get(), contents.data(), DWORD(contents.size()), &read, nullptr) && read == contents.size());
        constexpr BYTE expected[]{
            0x4D,0xEF,0xD2,0x01,0x73,0xCD,0xC2,0x78,0x1F,0x3D,0x21,0x83,0x37,0xF8,0xF2,0xBE,
            0x24,0x38,0xC6,0x75,0xB7,0x9B,0x4E,0x09,0x16,0xDE,0x78,0x7D,0x87,0x62,0xDA,0x06
        };
        BYTE digest[sizeof(expected)]{};
        BCRYPT_ALG_HANDLE alg{};
        require(BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) == 0);
        auto status = BCryptHash(alg, nullptr, 0, contents.data(), ULONG(contents.size()), digest, sizeof(digest));
        BCryptCloseAlgorithmProvider(alg, 0);
        require(status == 0 && !memcmp(expected, digest, sizeof(digest)));
        module.reset(LoadLibraryExW(file.c_str(), nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32));
        if (!module) winrt::throw_last_error();
        encode = std::bit_cast<Encode>(GetProcAddress(module.get(), "WebPEncodeBGR"));
        release = std::bit_cast<Release>(GetProcAddress(module.get(), "WebPFree"));
        require(encode && release);
    }
};

class Webp {
    Output out;
    WebpCodec codec;
    Bytes bgr;
public:
    explicit Webp(Output target) : out(target) {}
    void add(Bytes& pixels, int w, int h, unsigned i) {
        if (!i) {
            Bytes header{'R','I','F','F',0,0,0,0,'W','E','B','P',
                         'V','P','8','X',10,0,0,0,2,0,0,0};
            put24(header, w - 1);
            put24(header, h - 1);
            header.insert(header.end(), {'A','N','I','M',6,0,0,0,0,0,0,0,0,0});
            out.write(header);
        }
        bgr.resize(size_t(w) * h * 3);
        for (size_t n = 0; n < bgr.size() / 3; ++n)
            memcpy(bgr.data() + 3 * n, pixels.data() + 4 * n, 3);
        BYTE* raw{};
        size_t count = codec.encode(bgr.data(), w, h, w * 3, 82.0f, &raw);
        std::unique_ptr<BYTE, WebpCodec::Release> data(raw, codec.release);
        require(count > 20 && raw && count < UINT32_MAX - 16 && !memcmp(raw, "RIFF", 4) &&
                !memcmp(raw + 8, "WEBPVP8 ", 8));
        Bytes frame{'A','N','M','F'};
        put32(frame, UINT(count - 12 + 16), true);
        put24(frame, 0);
        put24(frame, 0);
        put24(frame, w - 1);
        put24(frame, h - 1);
        put24(frame, (i + 1) * 1000 / 12 - i * 1000 / 12);
        frame.push_back(2); // replace entire previous frame
        out.write(frame);
        out.write({raw + 12, count - 12});
    }
    void finish(unsigned) {
        auto count = out.tell() - 8;
        require(count <= UINT32_MAX);
        out.seek(4);
        Bytes bytes;
        put32(bytes, UINT(count), true);
        out.write(bytes);
    }
};

template<class Encoder>
void writeAnimation(Output file, int width, int height, const SupplyFrame& next, std::stop_token stop) {
    Encoder codec(file);
    Bytes pixels(size_t(width) * height * 4);
    unsigned i{};
    while (i < 360) {
        if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
        int64_t time{}, duration{};
        HRESULT hr = next(pixels, time, duration);
        if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
        if (hr == S_FALSE) break;
        check_hresult(hr);
        codec.add(pixels, width, height, i++);
    }
    require(i > 0);
    codec.finish(i);
}
}

HRESULT animate(const std::wstring& path, int width, int height, const SupplyFrame& next, std::stop_token stop) noexcept {
    if (stop.stop_requested()) return cancelled;
    if (!next || width < 1 || height < 1 || width > 16383 || height > 16383 ||
        int64_t(width) * height > 9100000 || path.empty() || path.find(L'\0') != path.npos) return E_INVALIDARG;
    auto dot = path.rfind(L'.');
    if (dot == path.npos) return E_INVALIDARG;
    const wchar_t* ext = path.c_str() + dot;
    auto writer = !_wcsicmp(ext, L".gif") ? writeAnimation<Gif> :
                  !_wcsicmp(ext, L".apng") ? writeAnimation<Apng> :
                  !_wcsicmp(ext, L".webp") ? writeAnimation<Webp> : nullptr;
    if (!writer) return E_INVALIDARG;
    bool created{};
    try {
        com_ptr<IStream> file;
        check_hresult(SHCreateStreamOnFileEx(path.c_str(), STGM_READWRITE | STGM_SHARE_EXCLUSIVE | STGM_FAILIFTHERE,
                                             FILE_ATTRIBUTE_NORMAL, TRUE, nullptr, file.put()));
        created = true;
        writer(Output{file.get()}, width, height, next, stop);
        check_hresult(file->Commit(STGC_DEFAULT));
        if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
        return S_OK;
    } catch (...) {
        HRESULT hr = winrt::to_hresult();
        if (created && !DeleteFileW(path.c_str())) return HRESULT_FROM_WIN32(GetLastError());
        return hr;
    }
}
}
