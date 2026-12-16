[CmdletBinding()]
param([switch]$Test,[switch]$Rebuild)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (!$vs) { throw 'Install Visual Studio x64 C++ Build Tools with Windows SDK' }
    $out = 'artifacts\native'
    New-Item -ItemType Directory -Force $out | Out-Null
    $sources = Get-ChildItem native\app\*.cpp,native\ui\*.cpp,native\core\*.cpp,native\media\*.cpp
    $headers = Get-ChildItem native\*\*.h,native\core\translation\*.h,native\*\*.hpp,native\media\winrt\*.cpp,native\build.ps1 | Sort-Object LastWriteTimeUtc -Descending
    $objects = @()
    $commands = @('@echo off',('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1'),
       "rc /nologo /fo $out\Lefty.res native\app\Lefty.rc || exit /b 1")
    $compile = @()
    $compact = @()
    foreach ($source in $sources) {
        $obj = "$out\$($source.BaseName).obj"
        if ($objects -contains $obj) { throw "Duplicate object $obj" }
        $objects += $obj
        if (!$Rebuild -and (Test-Path $obj)) {
            $stamp = (Get-Item $obj).LastWriteTimeUtc
            if ($stamp -gt $source.LastWriteTimeUtc -and $stamp -gt $headers[0].LastWriteTimeUtc) { continue }
        }
        # Prefer smaller code for infrequent dialogs, maintenance and test fixtures.
        # Keep /O2 on the input, rendering, search, capture and encoding paths.
        if ($source.BaseName -in 'catalog','installer','programs','residuals','uninstall','settings','devices','tour','scroll_fixture','region_fixture') {
            $compact += (Resolve-Path -Relative $source.FullName)
        } else {
            $compile += (Resolve-Path -Relative $source.FullName)
        }
    }
    $flags = "/Gy /Gw /MT /std:c++20 /EHsc /utf-8 /W4 /WX /permissive- /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /DNDEBUG /Fo$out\"
    if ($compile) {
        $commands += "cl /nologo /MP4 /c /O2 $flags $compile || exit /b 1"
    }
    if ($compact) {
        $commands += "cl /nologo /MP4 /c /O1 $flags $compact || exit /b 1"
    }
    if (Test-Path native\media\qr_decoder.c) {
        $commands += "cl /nologo /c /O2 /Gy /Gw /MT /std:c11 /utf-8 /W4 /WX /DNDEBUG /Fo$out\qr_decoder.obj native\media\qr_decoder.c || exit /b 1"
        $objects += "$out\qr_decoder.obj"
    }
    $lazy = 'mfplat','mfreadwrite','d3d11','dxgi','winhttp','bcrypt','dcomp','WindowsCodecs','dwrite','d2d1',
        'cabinet','wintrust','crypt32','version','shlwapi' | ForEach-Object { "/delayload:$_.dll" }
    $commands += "link /nologo /wx /subsystem:windows /machine:x64 /manifest:no /opt:ref /opt:icf /incremental:no /out:$out\Lefty.exe $objects $out\Lefty.res kernel32.lib user32.lib gdi32.lib shell32.lib advapi32.lib ole32.lib oleaut32.lib uuid.lib comctl32.lib windowsapp.lib delayimp.lib $lazy || exit /b 1"
    $commands += "dumpbin /dependents $out\Lefty.exe > $out\imports.txt || exit /b 1"
    Set-Content "$out\make.cmd" -Encoding ascii -Value $commands
    & cmd.exe /d /c "$out\make.cmd"
    if ($LASTEXITCODE) { throw 'Native build failed' }
    if (Select-String "$out\imports.txt" -Pattern '(?i)mscoree|coreclr|hostfxr|vcruntime|msvcp\d|webview|chromium|electron|Qt\d') { throw 'Forbidden dependency' }
    if ($Test) {
        & ".\$out\Lefty.exe" --self-test | Write-Output
        if ($LASTEXITCODE) { throw "Native tests failed $LASTEXITCODE" }
    }
} finally { Pop-Location }
