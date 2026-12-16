#pragma once

#include "media.h"
#include <span>

namespace lefty::media::detail {
inline bool frameSize(int width, int height) noexcept {
    return width > 0 && height > 0 && width <= 32768 && height <= 32768 &&
           size_t(width) * height <= 48000000;
}
inline bool isFrame(const Frame& f) noexcept {
    return frameSize(f.width, f.height) && f.bgra.size() == size_t(f.width) * f.height * 4;
}
HRESULT decodeDib(std::span<const BYTE> bytes, Frame& out) noexcept;
// turn = 1 rotates clockwise, 2 flips horizontally, 3 flips vertically.
HRESULT transform(Frame& image, int turn) noexcept;
}
