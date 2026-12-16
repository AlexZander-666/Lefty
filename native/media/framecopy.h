#pragma once

#include "media.h"
#include <dxgi1_2.h>
#include <d3d11.h>
#include <cstdint>
#include <cstring>
#include <span>

namespace lefty::media::detail {
// A recording must always specify an explicit source rectangle. Only the
// still-image path may request an empty crop for the initial frozen preview.
inline bool regionBox(RECT region, int width, int height, bool recording, D3D11_BOX& box) noexcept {
    box = {};
    if (width <= 0 || height <= 0 || width > 16384 || height > 16384) return false;
    auto [left, top, right, bottom] = region;
    if (!recording && !(left || top || right || bottom)) { right=width; bottom=height; }
    if (left < 0 || top < 0 || right <= left || bottom <= top ||
        right > width || bottom > height) return false;
    if (recording && int64_t(right-left) * (bottom-top) > 9100000) return false;
    box = {UINT(left), UINT(top), 0, UINT(right), UINT(bottom), 1};
    return true;
}

inline bool physical(RECT screen, int width, int height) noexcept {
    return width > 0 && height > 0 && width <= 16384 && height <= 16384 &&
           int64_t(screen.right) - screen.left == width &&
           int64_t(screen.bottom) - screen.top == height;
}

// Only an already selected monitor with a known graphics bridge failure can
// use duplication. Never try it on a window, a black image, a permission
// error, a closed target, an unsupported session, or a first-frame timeout.
inline bool mayDuplicate(HRESULT reason, bool selectedMonitor, bool recording) noexcept {
    return selectedMonitor && !recording && reason == DXGI_ERROR_UNSUPPORTED;
}

// Read only visible pixels. GPU row padding can contain unrelated values.
inline HRESULT copyRows(Frame& dest, const void* data, size_t pitch, bool changesOnly) noexcept {
    if (!data || dest.width <= 0 || dest.height <= 0 || dest.width > 16384 || dest.height > 16384)
        return E_INVALIDARG;
    const size_t row = size_t(dest.width) * 4;
    if (pitch < row || pitch > UINT32_MAX || row * dest.height != dest.bgra.size()) return E_INVALIDARG;
    bool changed = !changesOnly;
    for (int y = 0; y < dest.height; ++y) {
        auto* output = dest.bgra.data() + y * row;
        const auto* input = static_cast<const unsigned char*>(data) + y * pitch;
        if (!changed && !memcmp(output, input, row)) continue;
        changed = true;
        memcpy(output, input, row);
    }
    return changed ? S_OK : S_FALSE;
}

// H.264 encoders require even dimensions. Never expand the actual capture
// rectangle. Repeat an edge pixel from inside the user's original selection.
inline HRESULT pack(const Frame& image, int width, int height, std::span<BYTE> dest) noexcept {
    if (image.width < 1 || image.height < 1 || width < image.width || height < image.height ||
        width - image.width > 1 || height - image.height > 1 ||
        dest.size() != size_t(width) * height * 4 ||
        image.bgra.size() != size_t(image.width) * image.height * 4) return E_INVALIDARG;
    if (image.width == width) memcpy(dest.data(), image.bgra.data(), image.bgra.size());
    else {
        const size_t bytes = size_t(image.width) * 4;
        for (int y = 0; y < image.height; ++y) {
            auto* row = dest.data() + size_t(y) * width * 4;
            memcpy(row, image.bgra.data() + size_t(y) * bytes, bytes);
            memcpy(row + bytes, row + bytes - 4, 4);
        }
    }
    if (height != image.height) {
        const size_t row = size_t(width) * 4;
        memcpy(dest.data() + row * image.height, dest.data() + row * (image.height - 1), row);
    }
    return S_OK;
}
}
