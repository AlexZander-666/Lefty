@echo off
setlocal EnableExtensions DisableDelayedExpansion
set "vswhere=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%vswhere%" goto missing
for /f "usebackq delims=" %%V in (`"%vswhere%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vsroot=%%V"
if not defined vsroot goto missing
call "%vsroot%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
pushd "%~1" || exit /b 1
cl /nologo /std:c++17 /permissive- /EHsc /utf-8 /W4 /WX /MT /O1 /Gy /guard:cf /LD "%~dp0Ocr.cpp" "%~dp0Mp4.cpp" windowsapp.lib oleaut32.lib shlwapi.lib shcore.lib /link /OUT:Lefty.Windows.dll /OPT:REF,ICF /GUARD:CF /Brepro
set "result=%errorlevel%"
popd
exit /b %result%
:missing
echo Install Visual Studio Build Tools with MSVC x64 and the Windows SDK including C++/WinRT.
exit /b 1
