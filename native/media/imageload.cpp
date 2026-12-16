#include "imageload.h"
#include "imageops.h"
#include "paths.h"

#include <shlobj.h>
#include <shlwapi.h>
#include <wincodec.h>
#include <memory>
#include <algorithm>

#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "uuid.lib")
#pragma comment(lib, "windowscodecs.lib")

namespace lefty::media {
namespace {
using winrt::check_hresult;
using winrt::com_ptr;
constexpr size_t maxBytes = 192u * 1024 * 1024;
constexpr HRESULT invalid = HRESULT_FROM_WIN32(ERROR_INVALID_DATA);

com_ptr<IWICImagingFactory> imaging() {
    com_ptr<IWICImagingFactory> factory;
    check_hresult(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(factory.put())));
    return factory;
}

HRESULT decode(std::vector<BYTE>& bytes, Frame& out) {
    if (bytes.empty() || bytes.size() > maxBytes) return E_INVALIDARG;
    auto factory = imaging();
    com_ptr<IWICStream> stream;
    check_hresult(factory->CreateStream(stream.put()));
    check_hresult(stream->InitializeFromMemory(bytes.data(), DWORD(bytes.size())));
    com_ptr<IWICBitmapDecoder> decoder;
    check_hresult(factory->CreateDecoderFromStream(stream.get(), nullptr, WICDecodeMetadataCacheOnDemand, decoder.put()));
    com_ptr<IWICBitmapFrameDecode> source;
    check_hresult(decoder->GetFrame(0, source.put()));
    UINT width{}, height{};
    check_hresult(source->GetSize(&width, &height));
    if (width > 16384 || height > 32768 || !detail::frameSize(int(width), int(height)))
        return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
    com_ptr<IWICBitmapSource> rgb;
    check_hresult(WICConvertBitmapSource(GUID_WICPixelFormat32bppPBGRA, source.get(), rgb.put()));
    Frame image{{}, int(width), int(height)};
    image.bgra.resize(size_t(width) * height * 4);
    check_hresult(rgb->CopyPixels(nullptr, width * 4, UINT(image.bgra.size()), image.bgra.data()));
    // Composite onto white before editing or OCR so transparent RGB data
    // cannot become visible if a later operation discards the alpha channel.
    for (size_t i = 0; i < image.bgra.size(); i += 4) {
        BYTE* p = image.bgra.data() + i;
        if (p[3] == 255) continue;
        for (int c = 0; c < 3; ++c) p[c] = BYTE((std::min)(255, p[c] + 255 - p[3]));
        p[3] = 255;
    }
    com_ptr<IWICMetadataQueryReader> meta;
    if (SUCCEEDED(source->GetMetadataQueryReader(meta.put()))) {
        PROPVARIANT value{};
        if (SUCCEEDED(meta->GetMetadataByName(L"/app1/ifd/{ushort=274}", &value))) {
            auto orientation = value.vt == VT_UI2 ? value.uiVal : 1;
            PropVariantClear(&value);
            if (orientation >= 5 && orientation <= 8) check_hresult(detail::transform(image, 1));
            if (orientation == 2 || orientation == 3 || orientation == 5 || orientation == 8)
                check_hresult(detail::transform(image, 2));
            if (orientation == 3 || orientation == 4 || orientation == 7 || orientation == 8)
                check_hresult(detail::transform(image, 3));
        }
    }
    if (image.width > 16384) return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
    out = std::move(image);
    return S_OK;
}

std::wstring picturesPath() {
    PWSTR raw{};
    check_hresult(SHGetKnownFolderPath(FOLDERID_Pictures, 0, nullptr, &raw));
    std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> owner(raw, CoTaskMemFree);
    std::wstring folder = std::wstring(raw) + L"\\Lefty";
    if (!detail::localTarget(folder)) throw winrt::hresult_error(E_ACCESSDENIED);
    if (!CreateDirectoryW(folder.c_str(), nullptr) && GetLastError() != ERROR_ALREADY_EXISTS) winrt::throw_last_error();
    SYSTEMTIME t{};
    GetLocalTime(&t);
    wchar_t name[90]{};
    swprintf_s(name, L"\\Lefty-%04u%02u%02u-%02u%02u%02u-%03u.png",
               t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
    return folder + name;
}

struct Clipboard {
    explicit Clipboard(HWND owner) {
        if (!owner || !OpenClipboard(owner)) throw winrt::hresult_error(CLIPBRD_E_CANT_OPEN);
    }
    ~Clipboard() { CloseClipboard(); }
};
}

HRESULT detail::transform(Frame& image, int turn) noexcept {
    if (!isFrame(image) || turn < 1 || turn > 3) return E_INVALIDARG;
    const int w = image.width, h = image.height;
    try {
        if (turn == 1) {
            Frame rotated{{}, h, w};
            rotated.bgra.resize(image.bgra.size());
            for (int y = 0; y < h; ++y) {
                for (int x = 0; x < w; ++x) {
                    memcpy(rotated.bgra.data() + 4 * (size_t(x) * h + h - 1 - y),
                           image.bgra.data() + 4 * (size_t(y) * w + x), 4);
                }
            }
            image = std::move(rotated);
        } else if (turn == 2) {
            for (int y = 0; y < h; ++y) {
                auto* row = image.bgra.data() + size_t(y) * w * 4;
                for (int x = 0; x < w / 2; ++x)
                    std::swap_ranges(row + x * 4, row + x * 4 + 4, row + (w - 1 - x) * 4);
            }
        } else {
            const size_t stride = size_t(w) * 4;
            for (int y = 0; y < h / 2; ++y) {
                auto* row = image.bgra.data() + y * stride;
                std::swap_ranges(row, row + stride, image.bgra.data() + (h - 1 - y) * stride);
            }
        }
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT detail::decodeDib(std::span<const BYTE> bytes, Frame& out) noexcept {
    out = {};
    BITMAPINFOHEADER info{};
    if (bytes.size() < sizeof(info)) return invalid;
    memcpy(&info, bytes.data(), sizeof(info));
    const int w = info.biWidth;
    if (w <= 0 || w > 16384 || info.biHeight == LONG_MIN || !frameSize(w, abs(info.biHeight)) ||
        info.biPlanes != 1 || info.biClrUsed || (info.biBitCount != 24 && info.biBitCount != 32) ||
        (info.biSize != sizeof(info) && info.biSize != sizeof(BITMAPV4HEADER) &&
         info.biSize != sizeof(BITMAPV5HEADER)) || bytes.size() < info.biSize) return invalid;
    const int h = abs(info.biHeight);
    const size_t pixel = info.biBitCount / 8, pitch = (size_t(w) * pixel + 3) & ~size_t(3);
    size_t offset = info.biSize;
    if (info.biCompression == BI_BITFIELDS && pixel == 4) {
        constexpr DWORD masks[]{0xff0000, 0xff00, 0xff};
        if (bytes.size() < sizeof(info) + sizeof(masks) || memcmp(bytes.data() + sizeof(info), masks, sizeof(masks))) return invalid;
        if (offset == sizeof(info)) offset += sizeof(masks);
    } else if (info.biCompression != BI_RGB) return invalid;
    bool alpha = false;
    if (info.biSize >= sizeof(BITMAPV4HEADER) && pixel == 4) {
        BITMAPV4HEADER v4{};
        memcpy(&v4, bytes.data(), sizeof(v4));
        if (v4.bV4AlphaMask && v4.bV4AlphaMask != 0xff000000) return invalid;
        alpha = v4.bV4AlphaMask != 0;
    }
    if (info.biSize == sizeof(BITMAPV5HEADER)) {
        BITMAPV5HEADER v5{};
        memcpy(&v5, bytes.data(), sizeof(v5));
        if (v5.bV5ProfileData || v5.bV5ProfileSize) return invalid;
    }
    if (offset + pitch * h > bytes.size()) return invalid;
    try {
        Frame result{{}, w, h};
        result.bgra.resize(size_t(w) * h * 4);
        for (int y = 0; y < h; ++y) {
            auto src = bytes.data() + offset + (info.biHeight < 0 ? y : h - 1 - y) * pitch;
            auto dst = result.bgra.data() + size_t(y) * w * 4;
            for (int x = 0; x < w; ++x) {
                auto* value = src + x * pixel;
                if (alpha && value[3] != 255) {
                    for (int channel = 0; channel < 3; ++channel)
                        dst[x * 4 + channel] = BYTE(255 - ((255 - value[channel]) * value[3] + 127) / 255);
                } else memcpy(dst + x * 4, value, 3);
                dst[x * 4 + 3] = 255;
            }
        }
        out = std::move(result);
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT loadImage(const std::wstring& path, Frame& out) noexcept {
    out = {};
    try {
        if (!detail::localTarget(path)) return E_ACCESSDENIED;
        winrt::handle file(CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                                      FILE_FLAG_SEQUENTIAL_SCAN, nullptr));
        if (!file) return HRESULT_FROM_WIN32(GetLastError());
        if (!detail::localHandle(file.get())) return E_ACCESSDENIED;
        LARGE_INTEGER size{};
        if (!GetFileSizeEx(file.get(), &size)) return HRESULT_FROM_WIN32(GetLastError());
        if (size.QuadPart <= 0 || size.QuadPart > int64_t(maxBytes)) return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
        std::vector<BYTE> bytes(static_cast<size_t>(size.QuadPart));
        DWORD count{};
        if (!ReadFile(file.get(), bytes.data(), DWORD(bytes.size()), &count, nullptr) || count != bytes.size()) return E_FAIL;
        return decode(bytes, out);
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT clipboardImage(HWND owner, Frame& out) noexcept {
    out = {};
    try {
        const auto sequence = GetClipboardSequenceNumber();
        HRESULT status = HRESULT_FROM_WIN32(ERROR_NO_DATA);
        for (UINT format : { RegisterClipboardFormatW(L"PNG"), RegisterClipboardFormatW(L"image/png"),
                              UINT(CF_DIBV5), UINT(CF_DIB) }) {
            std::vector<BYTE> bytes;
            {
                Clipboard clipboard(owner);
                if (sequence && GetClipboardSequenceNumber() != sequence) return HRESULT_FROM_WIN32(ERROR_RETRY);
                if (!format || !IsClipboardFormatAvailable(format)) continue;
                HANDLE data = GetClipboardData(format);
                auto size = data ? GlobalSize(data) : 0;
                if (!size || size > maxBytes) continue;
                bytes.resize(size);
                auto* ptr = GlobalLock(data);
                if (!ptr) continue;
                memcpy(bytes.data(), ptr, size);
                GlobalUnlock(data);
            }
            try {
                status = format == CF_DIB || format == CF_DIBV5 ? detail::decodeDib(bytes, out) : decode(bytes, out);
            } catch (...) { status = winrt::to_hresult(); }
            if (SUCCEEDED(status)) return status;
        }
        return status;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT copyDib(HWND owner, const Frame& image) noexcept {
    if (!detail::isFrame(image)) return E_INVALIDARG;
    try {
        BITMAPINFOHEADER header{};
        header.biSize = sizeof(header);
        header.biWidth = image.width;
        header.biHeight = -image.height;
        header.biBitCount = 32;
        header.biPlanes = 1;
        std::unique_ptr<std::remove_pointer_t<HGLOBAL>, decltype(&GlobalFree)> data(
            GlobalAlloc(GMEM_MOVEABLE, sizeof(header) + image.bgra.size()), GlobalFree);
        if (!data) return E_OUTOFMEMORY;
        auto ptr = static_cast<BYTE*>(GlobalLock(data.get()));
        if (!ptr) return E_FAIL;
        memcpy(ptr, &header, sizeof(header));
        memcpy(ptr + sizeof(header), image.bgra.data(), image.bgra.size());
        GlobalUnlock(data.get());
        Clipboard clipboard(owner);
        if (!EmptyClipboard() || !SetClipboardData(CF_DIB, data.get())) return E_FAIL;
        data.release();
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT savePng(const Frame& image, const std::wstring& path) noexcept {
    if (!detail::isFrame(image)) return E_INVALIDARG;
    std::wstring target;
    bool created{};
    try {
        target = path.empty() ? picturesPath() : path;
        if (!detail::localTarget(target)) return E_ACCESSDENIED;
        auto factory = imaging();
        com_ptr<IStream> stream;
        check_hresult(SHCreateStreamOnFileEx(target.c_str(), STGM_READWRITE | STGM_SHARE_EXCLUSIVE | STGM_FAILIFTHERE,
                                             FILE_ATTRIBUTE_NORMAL, TRUE, nullptr, stream.put()));
        created = true;
        com_ptr<IWICBitmapEncoder> png;
        check_hresult(factory->CreateEncoder(GUID_ContainerFormatPng, nullptr, png.put()));
        check_hresult(png->Initialize(stream.get(), WICBitmapEncoderNoCache));
        com_ptr<IWICBitmapFrameEncode> frame;
        check_hresult(png->CreateNewFrame(frame.put(), nullptr));
        check_hresult(frame->Initialize(nullptr));
        check_hresult(frame->SetSize(image.width, image.height));
        GUID format = GUID_WICPixelFormat24bppBGR;
        check_hresult(frame->SetPixelFormat(&format));
        com_ptr<IWICBitmap> bitmap;
        check_hresult(factory->CreateBitmapFromMemory(image.width, image.height, GUID_WICPixelFormat32bppBGR,
            image.width * 4, UINT(image.bgra.size()), const_cast<BYTE*>(image.bgra.data()), bitmap.put()));
        check_hresult(frame->WriteSource(bitmap.get(), nullptr));
        check_hresult(frame->Commit());
        check_hresult(png->Commit());
        check_hresult(stream->Commit(STGC_DEFAULT));
        return S_OK;
    } catch (...) {
        HRESULT hr = winrt::to_hresult();
        if (created && !DeleteFileW(target.c_str())) return HRESULT_FROM_WIN32(GetLastError());
        return hr;
    }
}
}
