#include "bridge.h"
#include "table.h"
#include <oleauto.h>

// Build the same native codecs as the stable host, without its managed shell
// or a second DLL. Each source sets NOMINMAX itself.
#undef NOMINMAX
#include "../../src/Screen/Ocr.cpp"
#undef NOMINMAX
#include "../../src/Screen/Mp4.cpp"

#pragma comment(lib, "windowsapp.lib")
#pragma comment(lib, "oleaut32.lib")
#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "shcore.lib")

namespace lefty::media {
HRESULT ocr(const std::vector<unsigned char>& bgra, int width, int height,
            std::wstring& result, std::stop_token stop) noexcept {
    return ocr(bgra, width, height, result, stop, false);
}

static HRESULT recognize(const std::vector<unsigned char>& bgra, int width, int height,
                         std::wstring& result, std::stop_token stop, int options) noexcept {
    result.clear();
    if (stop.stop_requested()) return detail::cancelled;
    if (width <= 0 || height <= 0 || int64_t(width) * height > INT_MAX ||
        bgra.size() != size_t(width) * height * 4) return E_INVALIDARG;
    try {
        const int edge = int(std::min(4000u, OcrEngine::MaxImageDimension()));
        if (edge <= 0 || int64_t(width)*height > 48000000 ||
            ((options & 2) && (width > edge || height > edge))) return HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE);
        std::vector<uint8_t> gray;
        std::wstring combined;
        for (int top=0; top<height; top+=edge) for (int left=0; left<width; left+=edge) {
            if (stop.stop_requested()) return detail::cancelled;
            const int w=std::min(edge,width-left), h=std::min(edge,height-top);
            gray.resize(size_t(w)*h);
            for (int y=0;y<h;++y) {
                auto* p=bgra.data()+4*(size_t(top+y)*width+left);
                for (int x=0;x<w;++x,p+=4)
                    gray[size_t(y)*w+x]=static_cast<uint8_t>((29*p[0]+150*p[1]+77*p[2]+128)>>8);
            }
            if (stop.stop_requested()) return detail::cancelled;
            BSTR raw{};
            uint32_t maxSide{};
            auto code = Recognize(gray.data(), int(gray.size()), w, h, options, &maxSide, &raw);
            std::unique_ptr<wchar_t, decltype(&SysFreeString)> owner(raw, SysFreeString);
            if (stop.stop_requested()) return detail::cancelled;
            if (code == 3) return HRESULT_FROM_WIN32(ERROR_RESOURCE_LANG_NOT_FOUND);
            if (code || !raw) return E_FAIL;
            const auto count=SysStringLen(raw);
            if (count) {
                if (!combined.empty()) combined += L"\r\n";
                combined.append(raw,count);
            }
        }
        result=std::move(combined);
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT ocr(const std::vector<unsigned char>& bgra, int width, int height,
            std::wstring& result, std::stop_token stop, bool english) noexcept {
    return recognize(bgra, width, height, result, stop, english);
}

HRESULT table(const std::vector<unsigned char>& bgra, int width, int height,
              std::wstring& result, std::stop_token stop, bool english) noexcept {
    result.clear();
    std::wstring boxes;
    HRESULT hr = recognize(bgra, width, height, boxes, stop, 2 | int(english));
    if (FAILED(hr)) return hr;
    try {
        auto grid = detail::markdown(boxes);
        if (stop.stop_requested()) return detail::cancelled;
        result = std::move(grid);
        return result.empty() ? S_FALSE : S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

namespace detail {
namespace {
// The existing callback ABI has no context argument. Admit only one encoder.
// EncodeMp4 detaches under its callback gate before returning, so no callback
// can access this pointer once the scope owning the supplied function ends.
std::atomic<const SupplyFrame*> active{};
int supply(uint8_t* dst, int count, int64_t* start, int64_t* duration) noexcept {
    try {
        const auto next = active.load();
        if (!next || !dst || count <= 0) return -1;
        const HRESULT hr = (*next)({dst, size_t(count)}, *start, *duration);
        if (hr == S_FALSE) return 0;
        return hr == S_OK && *start >= 0 && *duration > 0 && *duration <= INT64_MAX - *start ? 1 : -1;
    } catch (...) { return -1; }
}
}

HRESULT encode(const std::wstring& path, int width, int height, unsigned fps,
               const SupplyFrame& next, std::stop_token stop) noexcept {
    if (stop.stop_requested()) return cancelled;
    if (path.empty() || path.find(L'\0') != path.npos || !fps || fps > 120 || width < 2 || height < 2 ||
        (width | height) & 1 || int64_t(width) * height > 9100000 || !next) return E_INVALIDARG;
    try {
        winrt::handle abort(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!abort) return HRESULT_FROM_WIN32(GetLastError());
        std::stop_callback cancel(stop, [&]() noexcept { SetEvent(abort.get()); });
        // MediaStreamSource's uncompressed BGRA path expects bottom-up DIB
        // rows. WGC and all public Frame values are top-down.
        const SupplyFrame bottomUp = [&](std::span<unsigned char> pixels, int64_t& time, int64_t& duration) {
            const size_t stride = size_t(width) * 4;
            if (pixels.size() != stride * height) return E_INVALIDARG;
            HRESULT status = next(pixels, time, duration);
            if (status == S_OK) {
                for (int y = 0; y < height / 2; ++y) {
                    auto row = pixels.data() + y * stride;
                    std::swap_ranges(row, row + stride, pixels.data() + (height - y - 1) * stride);
                }
            }
            return status;
        };
        const SupplyFrame* expected{};
        if (!active.compare_exchange_strong(expected, &bottomUp)) return HRESULT_FROM_WIN32(ERROR_BUSY);
        int created{};
        HRESULT hr = EncodeMp4(path.c_str(), width, height, fps, supply, abort.get(), &created);
        active.store(nullptr);
        if (stop.stop_requested()) hr = cancelled;
        if (FAILED(hr) && created && !DeleteFileW(path.c_str())) return HRESULT_FROM_WIN32(GetLastError());
        return hr;
    } catch (...) { return winrt::to_hresult(); }
}
}
}
