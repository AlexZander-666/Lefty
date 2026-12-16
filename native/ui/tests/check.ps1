[CmdletBinding()]
param([switch]$Render)
$ErrorActionPreference = 'Stop'
Push-Location (Resolve-Path "$PSScriptRoot\..\..\..")
try {
    $where = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $where -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Visual Studio x64 C++ Build Tools required' }
    New-Item -ItemType Directory -Force artifacts/ui | Out-Null
    $commands = @(
        '@echo off',
        ('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1'),
        'rc /nologo /fo artifacts\ui\test.res native\app\Lefty.rc || exit /b 1',
        'cl /nologo /permissive- /std:c++20 /MT /EHsc /utf-8 /W4 /WX /O2 /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /Inative\ui /Foartifacts\ui\ /Feartifacts\ui\pet_checks.exe native\ui\tests\pet_checks.cpp || exit /b 1',
        'artifacts\ui\pet_checks.exe || exit /b 1',
        'cl /nologo /MP /permissive- /std:c++20 /MT /EHsc /utf-8 /W4 /WX /O2 /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /DLEFTY_UI_TESTS /Foartifacts\ui\ /Feartifacts\ui\ui_tests.exe native\ui\tests\ui_tests.cpp native\ui\*.cpp user32.lib gdi32.lib artifacts\ui\test.res /link /manifest:no || exit /b 1'
    )
    Set-Content -LiteralPath artifacts\ui\check.cmd -Encoding ascii -Value $commands
    & cmd.exe /d /c artifacts\ui\check.cmd
    if ($LASTEXITCODE) { throw 'Failed to build UI tests' }
    if ($Render) { & .\artifacts\ui\ui_tests.exe --render }
    else { & .\artifacts\ui\ui_tests.exe }
    if ($LASTEXITCODE) { throw 'UI tests failed' }
} finally { Pop-Location }
