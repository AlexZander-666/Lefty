# No live search providers or visible dialogs. Reuse the host's real RC template.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot\..\..\..").Path
$vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) {throw 'Missing MSVC x64 tools'}
Push-Location $root
try {
    New-Item -ItemType Directory -Force artifacts\core | Out-Null
    @(
        '@echo off'
        ('call "'+$vs+'\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1')
        'rc /nologo /fo artifacts\core\file-fixture.res native\app\Lefty.rc || exit /b 1'
        'cd artifacts\core || exit /b 1'
        'cl /nologo /std:c++20 /permissive- /W4 /WX /MT /O2 /EHsc /utf-8 /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /DNDEBUG ..\..\native\core\tests\file_panel.cpp file-fixture.res user32.lib gdi32.lib comctl32.lib shell32.lib ole32.lib oleaut32.lib uuid.lib /Fe:file-panel.exe /link /manifest:no || exit /b 1'
        'file-panel.exe || exit /b 1'
    ) | Set-Content -Encoding ascii artifacts\core\file-panel.cmd
    & cmd.exe /d /c artifacts\core\file-panel.cmd
    if ($LASTEXITCODE) { throw 'File search dialog fixture failed' }
} finally { Pop-Location }
