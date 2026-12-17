#pragma once
#include <windows.h>
#include <cstddef>
#include <functional>
#include <initializer_list>
#include <utility>
#include <memory>
#include <string>
#include <vector>

namespace lefty::ui {
enum class Page { Desk, Quick, History };
enum class Action { Changed, Save, Restore, Back, Hide, Quick, Desk, History, Language, Theme, Menu, Exit,
                    FileSearch, Pin, Capture, ClearRecent, Translate, StartTyping, Voice, Thanks,
                    Scroll, Record, Favorites, Hotkeys, Tutorial, Character, Search,
                    CopyTranslation, ReverseTranslation, Apps, VoiceSettings, Confirm, Updates, Reset };
inline constexpr size_t actionCount=static_cast<size_t>(Action::Reset)+1;

// Owns all child windows on the creating UI thread. The host owns application state.
class View final {
public:
    View();
    ~View();
    View(const View&) = delete;
    View& operator=(const View&) = delete;
    bool create(std::function<void(Action)> callback);
    void prepare(Page); // Select, measure and lay out without changing foreground ownership.
    void reveal(); // Show the prepared page after synchronizing its editor.
    void show(Page);
    void hide();
    HWND window() const;
    HWND editor() const;
    HWND editor(Page target) const;
    bool composing() const;
    Page page() const;
    std::wstring text() const;
    void text(const std::wstring&); // Programmatic changes do not call Action::Changed.
    void history(const std::vector<std::wstring>& newestFirst);
    size_t selection() const; // size_t(-1) if no item selected.
    void status(const std::wstring&);
    void appearance(bool english, int theme);
    void pinned(bool);
    void favorites(unsigned mask); // 1 = files, 2 = appearance, 4 = pin, 8 = capture.
    void shortcuts(const std::wstring& quickKey, const std::wstring& recentKey);
    void searchShortcut(UINT modifiers, UINT key);
    void captureShortcuts(const std::wstring& snap, const std::wstring& record, const std::wstring& scroll);
    void customization(bool persist);
    void resetLayout();
    void resetAppearance();
    void requestClear();
    UINT menu(HMENU commands, HWND router, POINT anchor, bool homeMenu=false);
    bool onHome(Action) const;
    void place(Action, bool home, bool top=false);
    void caption(Action, const std::wstring&);
    void menuIcons(std::initializer_list<std::pair<UINT,Action>> mapping);
    void hint(Action, const std::wstring&);
    void favorite(Action, bool);
    bool appearanceDialog(bool& english, int& theme);
    void translation(const std::wstring& text, bool active, bool toChinese, bool busy);
    bool translate(MSG&);
#ifdef LEFTY_UI_TESTS
    bool checkLayout();
#endif

private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};
}
