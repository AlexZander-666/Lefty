#include "bridge.h"
#include "quirc/quirc.h"

#include <algorithm>
#include <memory>

namespace lefty::media {
namespace {
std::wstring decodeText(const quirc_data& value) {
    if (value.payload_len <= 0 || value.payload_len > QUIRC_MAX_PAYLOAD) return {};
    UINT page = CP_UTF8;
    switch (value.eci) {
    case 0:
        if (value.data_type == QUIRC_DATA_TYPE_KANJI) page = 932;
        break;
    case QUIRC_ECI_UTF_8: break;
    case QUIRC_ECI_SHIFT_JIS: page = 932; break;
    case QUIRC_ECI_ISO_8859_1: case 3: page = 28591; break;
    case 29: page = 54936; break; // GB18030
    default: return {};
    }
    auto text = reinterpret_cast<const char*>(value.payload);
    auto decode = [&](UINT codePage) {
        const int count = MultiByteToWideChar(codePage, MB_ERR_INVALID_CHARS, text, value.payload_len, nullptr, 0);
        if (!count) return std::wstring{};
        std::wstring result(size_t(count), L'\0');
        if (MultiByteToWideChar(codePage, MB_ERR_INVALID_CHARS, text, value.payload_len, result.data(), count)
            != count) return std::wstring{};
        for (auto c : result)
            if (c < L' ' && c != L'\t' && c != L'\n' && c != L'\r') return std::wstring{};
        return result;
    };
    auto result = decode(page);
    if (result.empty() && !value.eci && page == CP_UTF8) result = decode(54936);
    return result;
}

std::wstring tile(const Frame& image, int x0, int y0, int width, int height, int step, std::stop_token stop) {
    std::unique_ptr<quirc, decltype(&quirc_destroy)> decoder(quirc_new(), quirc_destroy);
    if (!decoder || quirc_resize(decoder.get(), width, height) != 0) throw std::bad_alloc{};
    for (bool inverted : {false, true}) {
        auto* gray = quirc_begin(decoder.get(), nullptr, nullptr);
        for (int y = 0; y < height; ++y) {
            if (stop.stop_requested()) return {};
            auto* src = image.bgra.data() + (size_t(y0 + y * step) * image.width + x0) * 4;
            for (int x = 0; x < width; ++x) {
                auto p = src + size_t(x * step) * 4;
                int light = (29 * p[0] + 150 * p[1] + 77 * p[2] + 128) >> 8;
                *gray++ = static_cast<unsigned char>(inverted ? 255 - light : light);
            }
        }
        quirc_end(decoder.get());
        for (int i = 0; i < quirc_count(decoder.get()) && !stop.stop_requested(); ++i) {
            quirc_code code{};
            quirc_data value{};
            quirc_extract(decoder.get(), i, &code);
            if (quirc_decode(&code, &value) != QUIRC_SUCCESS) {
                quirc_flip(&code);
                if (quirc_decode(&code, &value) != QUIRC_SUCCESS) continue;
            }
            auto text = decodeText(value);
            if (!text.empty()) return text;
        }
    }
    return {};
}
}

HRESULT qr(const Frame& image, std::wstring& result, std::stop_token stop) noexcept {
    result.clear();
    if (stop.stop_requested()) return detail::cancelled;
    if (image.width < 1 || image.height < 1 || image.width > 16384 || image.height > 32768 ||
        size_t(image.width) * image.height > 48000000 || size_t(image.width) * image.height * 4 != image.bgra.size())
        return E_INVALIDARG;
    if (image.width < 21 || image.height < 21) return S_FALSE;
    try {
        // First search the whole selection, then overlapping native-resolution
        // tiles. This keeps the decoder's scratch space bounded on long shots.
        constexpr int side = 1024;
        int step = (std::max(image.width, image.height) + side - 1) / side;
        std::wstring text;
        if (image.width / step >= 21 && image.height / step >= 21)
            text = tile(image, 0, 0, image.width / step, image.height / step, step, stop);
        if (step > 1 && text.empty()) {
            int w = std::min(image.width, side), h = std::min(image.height, side);
            for (int y = 0;; y = std::min(y + side / 2, image.height - h)) {
                for (int x = 0;; x = std::min(x + side / 2, image.width - w)) {
                    if (stop.stop_requested()) return detail::cancelled;
                    text = tile(image, x, y, w, h, 1, stop);
                    if (!text.empty() || x + w == image.width) break;
                }
                if (!text.empty() || y + h == image.height) break;
            }
        }
        if (stop.stop_requested()) return detail::cancelled;
        result = std::move(text);
        return result.empty() ? S_FALSE : S_OK;
    } catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
    catch (...) { return E_FAIL; }
}
}
