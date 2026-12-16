#pragma once
#include <windows.h>
#include "ui.h"

namespace lefty::ui {
void tutorialHint(Action action, const std::wstring& key);
void trickHint(const std::wstring& key);
void tour(HWND owner, bool english, int theme);
void thanks(HWND owner, bool english, int theme);
}
