# Optional development build. No setup or downloads in the desktop application.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$sha = '3a9d9215c132d5a9f9a0232e7f8fec659e7dd5a3'
$base = 'https://raw.githubusercontent.com/mg-chao/SimdPaddleOCR/33ff8a81672452041d110e8ba52dcd2639e54228/models'
$cache = Join-Path $root 'artifacts\paddle-cache'
$output = Join-Path $root 'artifacts\zephyr-ocr'
$null = New-Item -ItemType Directory -Force -Path $cache, "$output\models"
function Get-VerifiedAsset([string]$Url, [string]$Target, [string]$Digest) {
    if ((Test-Path -LiteralPath $Target) -and (Get-FileHash -LiteralPath $Target).Hash -eq $Digest) { return }
    Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile "$Target.tmp" -TimeoutSec 120
    if ((Get-FileHash -LiteralPath "$Target.tmp").Hash -ne $Digest) { throw "SHA256 mismatch: $Target" }
    Move-Item -LiteralPath "$Target.tmp" -Destination $Target -Force
}
$archive = Join-Path $cache "$sha.zip"
Get-VerifiedAsset "https://codeload.github.com/mg-chao/simd-paddle-ocr-rs/zip/$sha" $archive '45216526645BC551EE20642DEB7446FE86EA04D2CCA1F1F8CDA96DBB835D14A6'
$work = Join-Path $cache ([guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $archive -DestinationPath $work
Push-Location "$work\simd-paddle-ocr-rs-$sha"
try {
    $null = New-Item -ItemType Directory -Path 'src\bin' -Force
    Copy-Item -LiteralPath "$root\src\Screen\paddle-reader.rs" -Destination 'src\bin\zephyr-ocr.rs'
    cargo build --release --locked --bin zephyr-ocr --target-dir "$cache\target"
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the optional CPU reader.' }
    Get-VerifiedAsset "$base/det.onnx" "$output\models\det.onnx" '193BAB7A04FCA699A6C82E6ABB5B81BDB28177F0ABD4062552B04908DAFB19F8'
    Get-VerifiedAsset "$base/rec.onnx" "$output\models\rec.onnx" '9EF676D6ED3C88256A2D92C640C44F25B0C40947E111B14B8BE8F594091563E6'
    Get-VerifiedAsset "$base/cls.onnx" "$output\models\cls.onnx" 'DD8B2B61983D76AB230A58DA9E0E0E84956B71C3877F2CE6E438FE22D74D2CF2'
    Get-VerifiedAsset "$base/ppocr_keys.txt" "$output\models\ppocr_keys.txt" '46E1B34EF45684CB46D75AC76D355341FE7F0A2C38D6EE02E63AE6B3878019FC'
    Copy-Item -LiteralPath 'LICENSE','NOTICE','licenses' -Destination $output -Force -Recurse
    Copy-Item -LiteralPath "$cache\target\release\zephyr-ocr.exe" -Destination $output -Force
    Write-Output "Optional reader ready for the next local Windows build: $output"
}
finally { Pop-Location }
