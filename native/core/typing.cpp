#include "typing.h"
#include "session.h"
#include <iterator>
#include <stdexcept>
#include <utility>

namespace lefty::core {
namespace {
using detail::Session;
using detail::Snapshot;

struct Refusal {};
void require(bool value) {
    if (!value) throw Refusal{};
}

DWORD_PTR query(HWND edit, UINT message, WPARAM first = 0, LPARAM second = 0) {
    DWORD_PTR answer = 0;
    constexpr auto flags = SMTO_ABORTIFHUNG | SMTO_BLOCK | SMTO_ERRORONEXIT;
    require(SendMessageTimeoutW(edit, message, first, second, flags, 150, &answer) != 0);
    return answer;
}

bool standardEdit(HWND edit) noexcept {
    wchar_t name[32]{};
    return edit && IsWindowUnicode(edit) && IsWindowEnabled(edit) &&
        GetClassNameW(edit, name, static_cast<int>(std::size(name))) == 4 &&
        CompareStringOrdinal(name, 4, L"Edit", 4, TRUE) == CSTR_EQUAL;
}

DWORD checkedStyle(HWND edit) {
    require(standardEdit(edit));
    const auto style = static_cast<DWORD>(GetWindowLongW(edit, GWL_STYLE));
    constexpr DWORD denied = ES_PASSWORD | ES_READONLY | ES_NUMBER | ES_UPPERCASE | ES_LOWERCASE | ES_OEMCONVERT;
    require((style & WS_CHILD) && !(style & denied) && query(edit, EM_GETPASSWORDCHAR) == 0);
    return style;
}

Snapshot read(HWND edit) {
    const auto style = checkedStyle(edit);
    const auto limit = query(edit, EM_GETLIMITTEXT);
    require(limit > 0 && limit <= 0x7fffffff);
    const auto length = query(edit, WM_GETTEXTLENGTH);
    require(length <= 32767);
    std::wstring text(length + 2, L'\0');
    require(query(edit, WM_GETTEXT, text.size(), reinterpret_cast<LPARAM>(text.data())) == length);
    require(text[length] == 0);
    text.resize(length);
    const auto sel = query(edit, EM_GETSEL);
    require(checkedStyle(edit) == style && query(edit, EM_GETLIMITTEXT) == limit);
    return {std::move(text), LOWORD(sel), HIWORD(sel), limit, style};
}

void replace(HWND edit, const std::wstring& cluster) {
    // Targeted, undoable text insertion. No key events, Return, or clipboard.
    query(edit, EM_REPLACESEL, TRUE, reinterpret_cast<LPARAM>(cluster.c_str()));
}

std::wstring caption(HWND window) {
    wchar_t title[1024]{};
    SetLastError(ERROR_SUCCESS);
    const auto size = GetWindowTextW(window, title, static_cast<int>(std::size(title)));
    require((size > 0 || GetLastError() == ERROR_SUCCESS) && size < 1023);
    return std::wstring(title, static_cast<std::size_t>(size));
}

bool held(int key) noexcept { return (GetAsyncKeyState(key) & 0x8000) != 0; }
bool modified() noexcept {
    return held(VK_SHIFT) || held(VK_CONTROL) || held(VK_MENU) || held(VK_LWIN) || held(VK_RWIN);
}
HWND hit() {
    POINT cursor{};
    require(GetCursorPos(&cursor) != FALSE);
    return WindowFromPoint(cursor);
}

// Only watch the selected thread while bound. No keyboard or mouse hooks.
class Target {
public:
    Target() = default;
    Target(const Target&) = delete;
    Target& operator=(const Target&) = delete;
    ~Target() {
        if (current_ == this) current_ = nullptr;
        if (hook_) UnhookWinEvent(hook_);
    }

    void capture(HWND edit) {
        require(!current_ && standardEdit(edit));
        field = edit;
        root_ = GetAncestor(field, GA_ROOT);
        thread_ = GetWindowThreadProcessId(field, &pid_);
        require(root_ && thread_ && pid_ && pid_ != GetCurrentProcessId());
        title_ = caption(root_);
        hook_ = SetWinEventHook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_FOCUS, nullptr,
            onEvent, pid_, thread_, WINEVENT_OUTOFCONTEXT);
        require(hook_ != nullptr);
        current_ = this;
        verify();
    }

    void verify() const {
        DWORD rootPid = 0, fieldPid = 0;
        GUITHREADINFO info{};
        info.cbSize = sizeof(info);
        require(hook_ && !changed_ && GetForegroundWindow() == root_ &&
            GetWindowThreadProcessId(root_, &rootPid) == thread_ && rootPid == pid_ &&
            GetWindowThreadProcessId(field, &fieldPid) == thread_ && fieldPid == pid_ &&
            GetAncestor(field, GA_ROOT) == root_ && IsWindowEnabled(root_) &&
            IsWindowVisible(field) && !IsIconic(root_) && standardEdit(field) &&
            GetGUIThreadInfo(thread_, &info) && info.hwndActive == root_ &&
            info.hwndFocus == field && !info.hwndCapture &&
            !(info.flags & ~static_cast<DWORD>(GUI_CARETBLINKING)) && caption(root_) == title_);
    }

    HWND field = nullptr;

private:
    static void CALLBACK onEvent(HWINEVENTHOOK hook, DWORD event, HWND window,
        LONG object, LONG, DWORD, DWORD) noexcept {
        auto* target = current_;
        if (!target || hook != target->hook_) return;
        if (event == EVENT_OBJECT_FOCUS ||
            ((event == EVENT_OBJECT_DESTROY || event == EVENT_OBJECT_HIDE) && object == OBJID_WINDOW &&
             (window == target->field || window == target->root_))) target->changed_ = true;
    }

    inline static thread_local Target* current_ = nullptr;
    HWND root_ = nullptr;
    DWORD thread_ = 0, pid_ = 0;
    HWINEVENTHOOK hook_ = nullptr;
    std::wstring title_;
    bool changed_ = false;
};
}

struct Typing::State {
    explicit State(const std::wstring& draft) : session(draft, GetTickCount64()) {}

    Session session;
    Target target;
    const int primary = GetSystemMetrics(SM_SWAPBUTTON) ? VK_RBUTTON : VK_LBUTTON;
    bool ready = false;
    HWND pressed = nullptr;
    bool attempted = false;
    ULONGLONG confirmed = 0;
    ULONGLONG previous = 0;

    void waitForClick() {
        const bool down = held(primary);
        if (target.field) {
            require(!down);
            target.verify();
        } else if (!ready) {
            ready = !down; // Ignore any click already in progress when armed.
        } else if (down && !pressed) {
            pressed = hit();
            require(standardEdit(pressed));
        } else if (!down && pressed) {
            require(hit() == pressed);
            target.capture(pressed);
            require(session.bind(read(target.field)));
            target.verify();
        }
    }

    void verify() const {
        require(target.field && !held(primary));
        target.verify();
        require(session.matches(read(target.field)));
        target.verify();
    }

    bool insert() {
        target.verify();
        require(!held(VK_LBUTTON) && !held(VK_RBUTTON));
        const auto now = GetTickCount64();
        if (modified()) {
            require(!attempted && now - confirmed < 1500);
            return false;
        }
        if (now - previous < 45) return false;
        verify();
        const auto cluster = session.advance();
        require(!modified() && !held(VK_LBUTTON) && !held(VK_RBUTTON));
        target.verify();
        attempted = true;
        replace(target.field, cluster);
        verify();
        previous = GetTickCount64();
        return session.done();
    }
};

Typing::Typing() noexcept = default;
Typing::~Typing() = default;

TypeResult Typing::finish(TypeResult result) noexcept {
    active_.reset();
    return result_ = result;
}
void Typing::cancel() noexcept { finish(TypeResult::Idle); }

TypeResult Typing::begin(const std::wstring& draft) noexcept {
    cancel();
    try {
        active_ = std::make_unique<State>(draft);
        return result_ = TypeResult::Waiting;
    } catch (const std::invalid_argument&) {
        return finish(TypeResult::Invalid);
    } catch (...) {
        return finish(TypeResult::Refused);
    }
}

TypeResult Typing::confirm() noexcept {
    if (result_ != TypeResult::Waiting) return result_;
    try {
        if (active_->session.expired(GetTickCount64())) return finish(TypeResult::Timeout);
        active_->verify();
        const auto now = GetTickCount64();
        if (active_->session.expired(now)) return finish(TypeResult::Timeout);
        active_->confirmed = active_->previous = now;
        return result_ = TypeResult::Typing;
    } catch (...) {
        return finish(TypeResult::Refused);
    }
}

TypeResult Typing::tick() noexcept {
    if (!active_) return result_;
    try {
        if (result_ == TypeResult::Waiting) {
            if (active_->session.expired(GetTickCount64())) return finish(TypeResult::Timeout);
            active_->waitForClick();
        } else if (active_->insert()) {
            return finish(TypeResult::Done);
        }
        return result_;
    } catch (...) {
        return finish(active_->attempted ? TypeResult::Uncertain : TypeResult::Refused);
    }
}

bool testEdit(HWND edit) noexcept {
    try {
        DWORD owner = 0;
        require(edit && GetWindowThreadProcessId(edit, &owner) == GetCurrentThreadId() &&
            owner == GetCurrentProcessId());
        Session session(L"A试🧭", 0);
        const auto before = read(edit);
        require(before.text.empty() && session.bind(before));
        while (!session.done()) {
            require(session.matches(read(edit)));
            replace(edit, session.advance());
            require(session.matches(read(edit)));
        }
        return true;
    } catch (...) { return false; }
}
}
