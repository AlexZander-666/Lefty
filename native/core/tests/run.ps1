[CmdletBinding(DefaultParameterSetName='Full')]
param(
    [Parameter(ParameterSetName='Full')][switch]$Translation,
    [Parameter(Mandatory,ParameterSetName='Scrolling')][switch]$ScrollOnly
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Missing MSVC x64 tools' }
$work = "$root\artifacts\core"
New-Item -ItemType Directory -Force -Path $work,"$work\without-pack" | Out-Null
$cl = 'cl /nologo /std:c++20 /permissive- /W4 /WX /utf-8 /MT /EHsc /O2 /MP3 /DNDEBUG /DUNICODE /D_UNICODE /DWIN32_LEAN_AND_MEAN /DNOMINMAX '
$setup = @(
    '@echo off'
    ('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1')
    'set "src=..\..\native\core"'
)
$scrollChecks = @(
    'echo [Scroll] Exact joins, duplicates, hover, direction and limits'
    ($cl + '%src%\tests\stitching.cpp %src%\scroll.cpp /Fe:scroll.exe || exit /b 1')
    'scroll.exe || exit /b 1'
    'echo [Scroll] Fractional text, dynamic panes, texture, narrow 1080p document'
    ($cl + '%src%\tests\scroll_layout.cpp scroll.obj /Fe:scroll-layout.exe || exit /b 1')
    'scroll-layout.exe || exit /b 1'
)
$commands = $setup + @(
    ($cl + '%src%\tests\model.cpp %src%\core.cpp /Fe:model.exe || exit /b 1')
    'model.exe || exit /b 1'
    ($cl + '..\..\native\tests\pixels.cpp user32.lib gdi32.lib /Fe:pixels.exe || exit /b 1')
    'pixels.exe || exit /b 1'
) + $scrollChecks + @(
    ($cl + '%src%\tests\app_policy.cpp %src%\programs.cpp %src%\catalog.cpp %src%\residuals.cpp %src%\installer.cpp %src%\uninstall.cpp gdi32.lib user32.lib shell32.lib advapi32.lib ole32.lib uuid.lib /Fe:policy.exe || exit /b 1')
    'policy.exe || exit /b 1'
    ($cl + '%src%\tests\app_panel.cpp programs.obj gdi32.lib user32.lib shell32.lib ole32.lib uuid.lib /Fe:app-panel.exe || exit /b 1')
    'app-panel.exe || exit /b 1'
    ($cl + '%src%\tests\app_tree.cpp programs.obj shell32.lib user32.lib ole32.lib uuid.lib /Fe:app-tree.exe || exit /b 1')
    'dumpbin /imports app-tree.exe >app-tree.imports || exit /b 1'
    'findstr /I "RegDeleteKey RegOpenKey SetFileInformationByHandle CreateProcessW ShellExecute" app-tree.imports >nul && exit /b 1'
    'app-tree.exe || exit /b 1'
    ($cl + '%src%\tests\app_msi.cpp programs.obj shell32.lib user32.lib ole32.lib uuid.lib /Fe:app-msi.exe || exit /b 1')
    'app-msi.exe || exit /b 1'
    ($cl + '%src%\tests\delivery.cpp %src%\typing.cpp %src%\session.cpp /Fe:delivery.exe user32.lib || exit /b 1')
    'delivery.exe || exit /b 1'
    ($cl + '%src%\translation\checks.cpp /Fe:without-pack\checks.exe || exit /b 1')
    'without-pack\checks.exe --missing || exit /b 1'
)
if ($ScrollOnly) {
    $commands = $setup + $scrollChecks
} elseif ($Translation) {
    $commands += @(
        'copy /y without-pack\checks.exe translation-checks.exe >nul || exit /b 1'
        'translation-checks.exe || exit /b 1'
    )
}
$commands | Set-Content "$work\test-core.cmd" -Encoding ascii
Push-Location $work
try {
    & cmd.exe /d /c test-core.cmd
    if ($LASTEXITCODE) { throw "Core verification failed" }
} finally { Pop-Location }
