#pragma once

#include "media.h"

namespace lefty::media {
// Host calls only after the corresponding user action. Paths must be local.
HRESULT loadImage(const std::wstring& path, Frame& out) noexcept;
HRESULT clipboardImage(HWND owner, Frame& out) noexcept;
HRESULT copyDib(HWND owner, const Frame& image) noexcept;
// An empty path selects a new file under Pictures\Lefty.
HRESULT savePng(const Frame& image, const std::wstring& path = {}) noexcept;
}
