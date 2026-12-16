#pragma once
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace lefty::core::detail {
struct Snapshot {
    std::wstring text;
    std::size_t start;
    std::size_t end;
    std::size_t limit;
    unsigned long style;
    bool operator==(const Snapshot&) const = default;
};

// A single attempt. The expected snapshot advances before each send.
// A missing or mismatched readback terminates the attempt. Never retry.
class Session {
public:
    Session(const std::wstring& draft, std::uint64_t now);
    bool expired(std::uint64_t now) const noexcept { return now - startTime_ >= 30000; }
    bool bind(Snapshot before);
    bool matches(const Snapshot& value) const noexcept { return bound_ && expected_ == value; }
    bool done() const noexcept { return next_ == breaks_.size(); }
    std::wstring advance();

private:
    std::uint64_t startTime_;
    std::wstring draft_;
    std::vector<std::size_t> breaks_;
    std::size_t next_ = 0;
    Snapshot expected_{};
    bool bound_ = false;
};
}
