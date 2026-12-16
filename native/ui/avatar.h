#pragma once
#include <memory>
#include <string>
#include <windows.h>

namespace lefty::ui {
class LaunchLight final {
public:
    LaunchLight()=default;
    ~LaunchLight();
    LaunchLight(const LaunchLight&)=delete;
    LaunchLight& operator=(const LaunchLight&)=delete;
    bool frame(HWND owner,int dpi,double seconds);
    void stop();
private:
    HWND sprite_{};
};
class Avatar final {
public:
    Avatar();
    ~Avatar();
    Avatar(const Avatar&) = delete;
    Avatar& operator=(const Avatar&) = delete;
    void show(bool english);
    void showOptions(bool english);
    void hide();
    bool visible() const;
    void pulse(); // Animation signal only. Never pass draft text or key codes.
    void language(bool english);
    void preferences(bool persist);
    bool preferredVisible() const;
    void keyPress(); // Count only, no key values, no event log.
    void randomTrick(bool english);
    void trickShortcut(const std::wstring& value);
    void host(HWND router);
    void reloadLooks();
#ifdef LEFTY_UI_TESTS
    friend bool testSprite(bool render);
#endif
private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};
}
