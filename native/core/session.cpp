#include "session.h"
#include "text.h"
#include <windows.h>
#include <icu.h>
#include <bit>
#include <memory>
#include <stdexcept>
#include <type_traits>
#include <utility>

namespace lefty::core::detail {
namespace {
template<class Proc>
Proc symbol(HMODULE module, const char* name) {
    auto address = GetProcAddress(module, name);
    if (!address) throw std::runtime_error("Character boundaries unavailable");
    return std::bit_cast<Proc>(address);
}

bool splits(const std::wstring& text, std::size_t pos) noexcept {
    return pos > 0 && pos < text.size() &&
        ((text[pos] >= 0xdc00 && text[pos] <= 0xdfff) ||
        (text[pos - 1] == L'\r' && text[pos] == L'\n'));
}
}

Session::Session(const std::wstring& draft, std::uint64_t now) : startTime_(now) {
    if (draft.empty() || draft.size() > 4096 || !validText(draft))
        throw std::invalid_argument("Invalid draft");
    for (std::size_t i = 0; i < draft.size(); ++i) {
        const auto c = draft[i];
        if (c == L'\r' || c == L'\n' || c == 0x2028 || c == 0x2029) {
            if (c == L'\r' && i + 1 < draft.size() && draft[i + 1] == L'\n') ++i;
            draft_ += L"\r\n";
        } else {
            if (c < 32 || (c >= 0x7f && c <= 0x9f))
                throw std::invalid_argument("Unsupported control character");
            draft_ += c;
        }
    }

    // Windows ICU supplies extended grapheme boundaries (including emoji and CRLF).
    const std::unique_ptr<std::remove_pointer_t<HMODULE>, decltype(&FreeLibrary)> icu(
        LoadLibraryExW(L"icu.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32), &FreeLibrary);
    if (!icu) throw std::runtime_error("Character boundaries unavailable");
    const auto open = symbol<decltype(&ubrk_open)>(icu.get(), "ubrk_open");
    const auto close = symbol<decltype(&ubrk_close)>(icu.get(), "ubrk_close");
    const auto next = symbol<decltype(&ubrk_next)>(icu.get(), "ubrk_next");
    UErrorCode status = U_ZERO_ERROR;
    const std::basic_string<UChar> utf16(draft_.begin(), draft_.end());
    const std::unique_ptr<UBreakIterator, decltype(&ubrk_close)> iter(
        open(UBRK_CHARACTER, "root", utf16.data(), static_cast<int32_t>(utf16.size()), &status), close);
    if (!iter || U_FAILURE(status)) throw std::runtime_error("Character boundaries unavailable");
    for (auto end = next(iter.get()); end != UBRK_DONE; end = next(iter.get()))
        breaks_.push_back(static_cast<std::size_t>(end));
    if (breaks_.empty() || breaks_.back() != draft_.size())
        throw std::runtime_error("Incomplete character boundaries");
}

bool Session::bind(Snapshot before) {
    if (bound_ || before.start > before.end || before.end > before.text.size() ||
        before.text.size() > 32767 || !validText(before.text) ||
        splits(before.text, before.start) || splits(before.text, before.end) ||
        (!(before.style & ES_MULTILINE) && draft_.find(L'\n') != std::wstring::npos)) return false;
    const auto length = before.text.size() - (before.end - before.start) + draft_.size();
    if (length > before.limit || length > 32767) return false;
    expected_ = std::move(before);
    bound_ = true;
    return true;
}

std::wstring Session::advance() {
    if (!bound_ || done()) throw std::logic_error("No active insertion");
    const auto start = next_ ? breaks_[next_ - 1] : 0;
    auto cluster = draft_.substr(start, breaks_[next_] - start);
    expected_.text.replace(expected_.start, expected_.end - expected_.start, cluster);
    expected_.start += cluster.size();
    expected_.end = expected_.start;
    ++next_;
    return cluster;
}
}
