#pragma once
#include <memory>
#include <string>
#include <windows.h>

namespace lefty::core {
enum class TypeResult { Idle, Waiting, Typing, Done, Invalid, Timeout, Refused, Uncertain };

// Use on the host message-loop thread only. Call tick during both Waiting
// and Typing. Only the user's confirmation hotkey may invoke confirm.
class Typing {
public:
    Typing() noexcept;
    ~Typing();
    TypeResult begin(const std::wstring& draft) noexcept;
    TypeResult confirm() noexcept;
    TypeResult tick() noexcept;
    void cancel() noexcept;
    TypeResult state() const noexcept { return result_; }

private:
    struct State;
    std::unique_ptr<State> active_;
    TypeResult result_ = TypeResult::Idle;
    TypeResult finish(TypeResult result) noexcept;
};

// Self-test only. Accepts an empty standard Edit owned by the calling thread.
// Uses a fixed fixture, never the user's draft.
bool testEdit(HWND edit) noexcept;
}
