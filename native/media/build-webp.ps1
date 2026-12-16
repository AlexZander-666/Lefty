[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Install the MSVC x64 toolset and Windows SDK first.' }
$out = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path 'artifacts\media'
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location $out
try {
    $tar = 'webp-1.6.0.tar.gz'
    if (!(Test-Path -LiteralPath $tar)) {
        & curl.exe -fsSL --max-time 120 https://codeload.github.com/webmproject/libwebp/tar.gz/refs/tags/v1.6.0 -o $tar
        if ($LASTEXITCODE) { throw 'libwebp download failed' }
    }
    $hash = '93A852C2B3EFAFEE3723EFD4636DE855B46F9FE1EFDDD607E1F42F60FC8F2136'
    if ((Get-FileHash -LiteralPath $tar -Algorithm SHA256).Hash -ne $hash) { throw 'Unexpected libwebp archive' }
    & tar.exe -xf $tar
    if ($LASTEXITCODE) { throw 'libwebp extraction failed' }
    New-Item -ItemType Directory -Force WebP | Out-Null
    $commands = @(
        '@echo off'
        ('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1')
        'cmake -S libwebp-1.6.0 -B codec -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded -DCMAKE_C_FLAGS_RELEASE="/O2 /Gy /Gw /DNDEBUG" -DBUILD_SHARED_LIBS=OFF -DWEBP_BUILD_ANIM_UTILS=OFF -DWEBP_BUILD_CWEBP=OFF -DWEBP_BUILD_DWEBP=OFF -DWEBP_BUILD_GIF2WEBP=OFF -DWEBP_BUILD_IMG2WEBP=OFF -DWEBP_BUILD_VWEBP=OFF -DWEBP_BUILD_WEBPINFO=OFF -DWEBP_BUILD_LIBWEBPMUX=OFF -DWEBP_BUILD_WEBPMUX=OFF -DWEBP_BUILD_EXTRAS=OFF || exit /b 1'
        'cmake --build codec --target webp --parallel 3 || exit /b 1'
        'link /nologo /dll /Brepro /incremental:no /opt:ref,icf /out:WebP\LeftyWebP.dll /implib:codec\LeftyWebP.lib /export:WebPEncodeBGR /export:WebPFree codec\libwebp.lib codec\libsharpyuv.lib || exit /b 1'
        'dumpbin /dependents WebP\LeftyWebP.dll > webp-imports.txt'
    )
    Set-Content -LiteralPath webp-build.cmd -Value $commands -Encoding ascii
    & cmd.exe /d /c webp-build.cmd
    if ($LASTEXITCODE) { throw 'WebP build failed' }
    if (Select-String webp-imports.txt -Pattern '(?i)mscoree|coreclr|vcruntime|msvcp\d') { throw 'Unexpected WebP runtime dependency' }
    Copy-Item -LiteralPath libwebp-1.6.0/COPYING,libwebp-1.6.0/PATENTS,libwebp-1.6.0/AUTHORS -Destination WebP
    Get-FileHash WebP/LeftyWebP.dll -Algorithm SHA256 | Format-List Hash
} finally { Pop-Location }
