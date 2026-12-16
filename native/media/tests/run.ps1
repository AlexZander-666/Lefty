[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install the MSVC x64 toolset and Windows SDK first.' }
$out = Join-Path $root 'artifacts\media'
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location $out
try {
    $commands = @(
        '@echo off'
        ('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1')
        'cl /nologo /c /O2 /Gy /Gw /MT /std:c11 /utf-8 /W4 /WX /DNDEBUG ..\..\native\media\qr_decoder.c || exit /b 1'
        'cl /nologo /MP3 /O2 /Gy /Gw /std:c++20 /permissive- /MT /EHsc /utf-8 /W4 /WX /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /DNDEBUG /DLEFTY_MEDIA_TESTING ..\..\native\media\*.cpp ..\..\native\media\tests\check.cpp qr_decoder.obj /Fe:check.exe /link /delayload:mfplat.dll /delayload:mfreadwrite.dll delayimp.lib gdi32.lib user32.lib /OPT:REF,ICF || exit /b 1'
        'check.exe'
    )
    Set-Content -LiteralPath make.cmd -Value $commands -Encoding ascii
    & cmd.exe /d /c make.cmd
    if ($LASTEXITCODE) { throw "Native media checks failed ($LASTEXITCODE)" }
} finally { Pop-Location }
