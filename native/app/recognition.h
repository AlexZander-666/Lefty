#pragma once
#include <windows.h>
#include <string>

namespace lefty {
void showRecognition(HWND owner,bool english,DWORD theme,bool voice,const std::wstring& text);
bool checkRecognition(HWND owner,bool(*render)(HWND,int)=nullptr);
}
