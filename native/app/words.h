#pragma once
#include "capture.h"

namespace lefty {
// IDOK inserts the selection. Other actions keep the draft untouched.
int pickWords(HWND owner, bool english, const Settings& settings, const media::Frame& image,
              const std::wstring& text, std::wstring& selection);
bool testWords(bool(*render)(HWND,int)=nullptr);
}
