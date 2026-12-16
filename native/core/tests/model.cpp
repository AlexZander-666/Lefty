#include "../core.h"
#include <iostream>

using lefty::core::Model;
using lefty::core::Result;

#define CHECK(condition) do { if (!(condition)) { \
    std::cerr << "model test failed at line " << __LINE__ << '\n'; return 1; \
} ++checks; } while(false)

int main() {
    int checks = 0;
    Model m;
    std::wstring clipboard;
    int calls = 0;
    auto copy = [&](const std::wstring& value) {
        ++calls;
        clipboard = value;
        return true;
    };
    m.edit(false, L"工作台");
    m.edit(true, L" \r\n\t\u3000\u00a0\u0085");
    CHECK(m.save(true, copy) == Result::Empty);
    CHECK(!calls && !m.draft(true).empty() && m.history().empty());
    m.edit(true, std::wstring(32768, L'x'));
    CHECK(m.save(true, copy) == Result::TooLong && m.draft(true).size() == 32768);
    m.edit(true, std::wstring(L"x\0y", 3));
    CHECK(m.save(true, copy) == Result::Invalid);
    m.edit(true, std::wstring(1, static_cast<wchar_t>(0xd800)));
    CHECK(m.save(true, copy) == Result::Invalid && !calls);
    std::wstring exact = L"  🧭\r\n第二行 e\u0301  ";
    m.edit(true, exact);
    CHECK(m.save(true, {}) == Result::CopyFailed);
    CHECK(m.save(true, [](auto&) { return false; }) == Result::CopyFailed);
    CHECK(m.save(true, [](auto&) -> bool { throw 1; }) == Result::CopyFailed);
    CHECK(m.history().empty() && m.draft(true) == exact && m.draft(false) == L"工作台");
    CHECK(m.save(true, copy) == Result::Saved && m.draft(true).empty() && clipboard == exact);
    CHECK(m.history().size() == 1 && m.history().front() == exact);
    CHECK(m.save(false, copy) == Result::Saved && m.draft(false) == L"工作台");
    m.edit(true, L"未完成");
    CHECK(m.copyNote(1, copy) == Result::Saved && clipboard == exact && m.draft(true) == L"未完成");
    CHECK(m.copyNote(1, {}) == Result::CopyFailed && m.history().size() == 2);
    CHECK(m.copyNote(2, copy) == Result::Empty && calls == 3);
    CHECK(!m.restore(true, 2) && m.restore(false, 1) && m.draft(false) == exact);
    m.clearHistory();
    CHECK(m.draft(false) == exact && m.draft(true) == L"未完成" && m.history().empty());
    m.edit(true, std::wstring(32767, L'字'));
    CHECK(m.save(true, copy) == Result::Saved && clipboard.size() == 32767);
    for (int i = 0; i < 51; ++i) {
        m.edit(true, std::to_wstring(i));
        CHECK(m.save(true, copy) == Result::Saved);
    }
    CHECK(m.history().size() == 50 && m.history().front() == L"50" && m.history().back() == L"1");
    // Reading a preview must borrow the stored strings even at the history cap.
    const auto& firstRead=m.history();
    CHECK(firstRead.data()==m.history().data());
    m.clear();
    CHECK(m.history().empty() && m.draft(false).empty() && m.draft(true).empty());
    std::cout << "model checks: " << checks << " passed\n";
}
