#pragma once
#include <cstddef>
#include <functional>
#include <string>
#include <vector>

namespace lefty::core {
enum class Result { Saved, Empty, CopyFailed, TooLong, Invalid };
using Copy = std::function<bool(const std::wstring&)>;

class Model {
public:
    static constexpr std::size_t historyLimit = 50;
    static constexpr std::size_t noteLimit = 32767;
    void edit(bool quick, std::wstring text);
    const std::wstring& draft(bool quick) const noexcept;
    // Borrow only for synchronous reads. A save or clear can invalidate entries.
    const std::vector<std::wstring>& history() const & noexcept { return notes_; }
    bool restore(bool quick, std::size_t index);
    Result save(bool quick, const Copy& copy);
    Result copyNote(std::size_t index, const Copy& copy) const;
    void clearHistory() noexcept;
    void clear() noexcept;

private:
    std::wstring desk_, quick_;
    std::vector<std::wstring> notes_;
};
}
