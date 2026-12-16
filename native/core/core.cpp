#include "core.h"
#include "text.h"
#include <utility>

namespace lefty::core {
namespace {
bool publish(const Copy& copy, const std::wstring& text) noexcept {
    try { return copy && copy(text); }
    catch (...) { return false; }
}
}

void Model::edit(bool quick, std::wstring text) {
    (quick ? quick_ : desk_) = std::move(text);
}

const std::wstring& Model::draft(bool quick) const noexcept {
    return quick ? quick_ : desk_;
}

bool Model::restore(bool quick, std::size_t index) {
    if (index >= notes_.size()) return false;
    edit(quick, notes_[index]);
    return true;
}

Result Model::save(bool quick, const Copy& copy) {
    const auto& source = draft(quick);
    if (blank(source)) return Result::Empty;
    if (source.size() > noteLimit) return Result::TooLong;
    if (!validText(source)) return Result::Invalid;
    // Allocate before publishing. Clipboard contention must leave both stores untouched.
    auto note = source;
    notes_.reserve(historyLimit + 1);
    if (!publish(copy, note)) return Result::CopyFailed;
    notes_.insert(notes_.begin(), std::move(note));
    if (notes_.size() > historyLimit) notes_.pop_back();
    if (quick && quick_ == notes_.front()) quick_.clear();
    return Result::Saved;
}

Result Model::copyNote(std::size_t index, const Copy& copy) const {
    if (index >= notes_.size()) return Result::Empty;
    const auto note = notes_[index];
    return publish(copy, note) ? Result::Saved : Result::CopyFailed;
}

void Model::clearHistory() noexcept { notes_.clear(); }

void Model::clear() noexcept {
    clearHistory();
    std::wstring{}.swap(desk_);
    std::wstring{}.swap(quick_);
}
}
