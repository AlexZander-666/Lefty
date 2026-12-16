#include "../typing.h"
#include "../session.h"
#include <iostream>

using namespace lefty::core;
using namespace lefty::core::detail;

#define CHECK(condition) do { if (!(condition)) { \
    std::cerr << "delivery test failed at line " << __LINE__ << '\n'; return 1; \
} ++checks; } while(false)

struct Fixture {
    HWND parent = CreateWindowExW(0, L"Static", L"Fixture", WS_POPUP,
        0, 0, 160, 80, nullptr, nullptr, nullptr, nullptr);
    HWND edit = CreateWindowExW(0, L"Edit", L"", WS_CHILD | ES_AUTOHSCROLL,
        0, 0, 120, 20, parent, nullptr, nullptr, nullptr);
    ~Fixture() { if (parent) DestroyWindow(parent); }
};

int main() {
    int checks = 0;
    Typing typing;
    CHECK(typing.state() == TypeResult::Idle);
    CHECK(typing.begin(L"") == TypeResult::Invalid);
    CHECK(typing.begin(L"X\tY") == TypeResult::Invalid);
    CHECK(typing.begin(L"X\u0080") == TypeResult::Invalid);
    CHECK(typing.begin(std::wstring(1, static_cast<wchar_t>(0xdc00))) == TypeResult::Invalid);
    CHECK(typing.begin(std::wstring(4097, L'x')) == TypeResult::Invalid);
    CHECK(typing.begin(std::wstring(4096, L'x')) == TypeResult::Waiting);
    typing.cancel();
    CHECK(typing.tick() == TypeResult::Idle && typing.confirm() == TypeResult::Idle);
    CHECK(typing.begin(L"abc") == TypeResult::Waiting);
    CHECK(typing.confirm() == TypeResult::Refused);
    CHECK(typing.confirm() == TypeResult::Refused && typing.tick() == TypeResult::Refused);

    Session session(L"🧭e\u0301👩‍🚀\u2028\r\nB", 100);
    CHECK(!session.expired(30099) && session.expired(30100));
    const Snapshot original{ L"123", 1, 2, 64, ES_MULTILINE };
    auto changed = original;
    CHECK(!session.matches(original));
    CHECK(session.bind(original));
    CHECK(session.matches(original));
    changed.text[0] = L'x';
    CHECK(!session.matches(changed));
    changed = original;
    ++changed.start;
    CHECK(!session.matches(changed));
    changed = original;
    ++changed.limit;
    CHECK(!session.matches(changed));
    changed = original;
    changed.style |= ES_READONLY;
    CHECK(!session.matches(changed));
    CHECK(session.advance() == L"🧭");
    CHECK(!session.matches(original));
    CHECK(session.matches({L"1🧭3", 3, 3, 64, ES_MULTILINE}));
    CHECK(session.advance() == L"e\u0301");
    CHECK(session.advance() == L"👩‍🚀");
    CHECK(session.advance() == L"\r\n");
    CHECK(session.advance() == L"\r\n");
    CHECK(session.advance() == L"B" && session.done());
    CHECK(session.matches({L"1🧭e\u0301👩‍🚀\r\n\r\nB3", 15, 15, 64, ES_MULTILINE}));

    CHECK(!Session(L"A\nB", 0).bind({L"", 0, 0, 10, 0}));
    CHECK(!Session(L"A\rB", 0).bind({L"", 0, 0, 3, ES_MULTILINE}));
    CHECK(!Session(L"a", 0).bind({L"🧭", 1, 1, 10, 0}));
    CHECK(!Session(L"a", 0).bind({L"\r\n", 1, 1, 10, ES_MULTILINE}));
    CHECK(!Session(L"a", 0).bind({L"abc", 2, 1, 10, 0}));
    CHECK(!Session(L"a", 0).bind({L"abc", 0, 4, 10, 0}));
    CHECK(!Session(L"a", 0).bind({L"abc", 0, 0, 3, 0}));
    CHECK(!Session(L"a", 0).bind({std::wstring(32767, L'x'), 0, 0, 40000, 0}));
    CHECK(Session(L"a", 0).bind({L"abc", 0, 1, 3, 0}));

    Fixture fixture;
    CHECK(fixture.parent && fixture.edit);
    CHECK(!testEdit(nullptr) && !testEdit(fixture.parent));
    auto edit = fixture.edit;
    EnableWindow(edit, FALSE);
    CHECK(!testEdit(edit) && GetWindowTextLengthW(edit) == 0);
    EnableWindow(edit, TRUE);
    const auto originalStyle = GetWindowLongW(edit, GWL_STYLE);
    for (const auto flag : { ES_PASSWORD, ES_READONLY, ES_NUMBER, ES_UPPERCASE, ES_LOWERCASE, ES_OEMCONVERT }) {
        SetWindowLongW(edit, GWL_STYLE, originalStyle | flag);
        CHECK(!testEdit(edit) && GetWindowTextLengthW(edit) == 0);
    }
    SetWindowLongW(edit, GWL_STYLE, originalStyle);
    SendMessageW(edit, EM_SETREADONLY, TRUE, 0);
    CHECK(!testEdit(edit) && GetWindowTextLengthW(edit) == 0);
    SendMessageW(edit, EM_SETREADONLY, FALSE, 0);
    SendMessageW(edit, EM_SETPASSWORDCHAR, L'*', 0);
    CHECK(!testEdit(edit) && GetWindowTextLengthW(edit) == 0);
    SendMessageW(edit, EM_SETPASSWORDCHAR, 0, 0);
    SendMessageW(edit, EM_SETLIMITTEXT, 1, 0);
    CHECK(!testEdit(edit) && GetWindowTextLengthW(edit) == 0);
    SendMessageW(edit, EM_SETLIMITTEXT, 32767, 0);
    CHECK(testEdit(edit) && GetWindowTextLengthW(edit) > 0);
    CHECK(!testEdit(edit));
    wchar_t result[32]{};
    CHECK(GetWindowTextW(edit, result, 32) == 4 && std::wstring_view(result) == L"A试🧭");
    CHECK(DestroyWindow(edit) && !testEdit(edit));
    std::cout << "delivery checks: " << checks << " passed\n";
}
