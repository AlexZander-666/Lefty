#pragma once
#include <algorithm>
#include <string_view>

namespace lefty::core {
inline bool validText(std::wstring_view text) noexcept {
    bool high = false;
    for (const auto c : text) {
        if (!c || high != (c >= 0xdc00 && c <= 0xdfff)) return false;
        high = c >= 0xd800 && c <= 0xdbff;
    }
    return !high;
}

// Match String.IsNullOrWhiteSpace independently of the installed C locale.
inline bool blank(std::wstring_view text) noexcept {
    return std::all_of(text.begin(), text.end(), [](wchar_t c) {
        return (c >= 9 && c <= 13) || c == 32 || c == 0x85 || c == 0xa0 ||
            c == 0x1680 || (c >= 0x2000 && c <= 0x200a) || c == 0x2028 ||
            c == 0x2029 || c == 0x202f || c == 0x205f || c == 0x3000;
    });
}
}
