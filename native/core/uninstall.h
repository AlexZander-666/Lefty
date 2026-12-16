#pragma once
#include <windows.h>

namespace lefty::core {
// Modal, UI thread only. A successful return indicates that the dialog ran,
// not that any software was removed.
bool showUninstaller(HWND owner, bool english, int theme) noexcept;
}
