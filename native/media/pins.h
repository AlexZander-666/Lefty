#pragma once

#include "media.h"

namespace lefty::media {
// On the UI thread only. at is the preferred rectangle in physical pixels.
bool pin(const Frame& image, RECT at, bool english) noexcept;
bool pin(const Frame& image, RECT at, bool english, DWORD theme) noexcept;
// 0 = hide, 1 = show and restore mouse input, 2 = close.
void pins(int action) noexcept;
bool pinsNeedRestore() noexcept;
}
