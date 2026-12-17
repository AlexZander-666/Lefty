[CmdletBinding()]
param([switch]$Existing,[switch]$Translation)
$ErrorActionPreference='Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    if (!$Existing) { & ./native/build.ps1 -Rebuild -Test }
    $stamp=Get-Date -Format yyyyMMdd-HHmmss-fff
    $out="dist/native-$stamp"
    # Version the download, not the extracted folder. Explorer associates
    # notification preferences with the path to the portable executable.
    $base='Lefty'
    $root="$out/$base"
    $zip="$out/Lefty-native-v0.3.0-win-x64.zip"
    $verify="artifacts/recheck-$stamp"
    New-Item -ItemType Directory "$root/licenses" | Out-Null
    Copy-Item -LiteralPath artifacts/native/Lefty.exe,native/README.md -Destination $root
    Copy-Item -LiteralPath assets/Lefty-looks-v1.json -Destination $root
    Copy-Item -LiteralPath assets/Lefty-pet.lzms -Destination $root
    Copy-Item -LiteralPath docs/licenses/CppWinRT.txt,docs/licenses/Lertaro.txt,docs/licenses/Voice.md -Destination "$root/licenses"
    if (Test-Path native/media/quirc/LICENSE.txt) { Copy-Item -LiteralPath native/media/quirc/LICENSE.txt -Destination "$root/licenses/quirc.txt" }
    Copy-Item -LiteralPath docs/licenses/BCU.md,docs/licenses/BCU-NOTICE.txt,docs/licenses/Apache-2.0.txt -Destination "$root/licenses"
    foreach ($name in 'BCU.md','Voice.md') {
        $guide = Get-Content -LiteralPath "docs/licenses/$name" -Encoding utf8 -Raw
        if ($name -eq 'Voice.md') {
            $guide = $guide.Replace('Windows 使用系统 WinMM','Windows 原生版使用系统 WASAPI')
            $guide = $guide.Replace('左助 1.3 可选语音组件','左助可选语音组件')
        } else {
            $guide = "# 左助原生版改动说明" + [Environment]::NewLine +
                "本目录随附上游公告和 Apache 2.0 许可。下文为原 C# 版来源说明。原生版在 native/core 中改写为 C++，增加 MSI 接口、卸载后复扫、逐项确认、子树变更拒绝及共享目录保护。" +
                [Environment]::NewLine + [Environment]::NewLine + $guide
        }
        Set-Content -LiteralPath "$root/licenses/$name" -Encoding utf8 -Value $guide
    }
    if (Test-Path artifacts/media/WebP/LeftyWebP.dll) { Copy-Item -LiteralPath artifacts/media/WebP -Destination "$root/WebP" -Recurse }
    Copy-Item -LiteralPath artifacts/native/imports.txt -Destination $out
    function Get-LeftyTreeDigest([string]$Folder) {
        $dir=(Resolve-Path $Folder).Path
        Get-ChildItem -LiteralPath $dir -File -Recurse | Sort-Object FullName | ForEach-Object {
            $file=$_.FullName.Substring($dir.Length+1).Replace('\','/')
            "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash) $($_.Length) $file"
        }
    }
    $tree=Get-LeftyTreeDigest $root
    $tree | Set-Content "$out/files.sha256" -Encoding ascii
    Compress-Archive -LiteralPath $root -DestinationPath $zip -CompressionLevel Optimal
    Expand-Archive -LiteralPath $zip -DestinationPath $verify
    $readback=Get-LeftyTreeDigest "$verify/$base"
    if (Compare-Object $tree $readback) {throw 'Package content mismatch'}
    & ".\$verify\$base\Lefty.exe" --self-test | Write-Output
    if ($LASTEXITCODE) {throw 'Unpacked self-test failed'}
    $meta=[ordered]@{
        folder=$out
        zipBytes=(Get-Item $zip).Length
        bytes=(Get-ChildItem $root -File -Recurse | Measure-Object Length -Sum).Sum
        sha256=(Get-FileHash $zip -Algorithm SHA256).Hash
        exeSha256=(Get-FileHash "$root/Lefty.exe" -Algorithm SHA256).Hash
        treeSha256=(Get-FileHash "$out/files.sha256" -Algorithm SHA256).Hash
        unpackedSelfTest='passed'
    }
    $meta | ConvertTo-Json | Set-Content "$out/package.json" -Encoding ascii
    $meta | ConvertTo-Json
    if ($Translation) {
        $pack="artifacts/core/Translation"
        Copy-Item -LiteralPath native/core/translation/README.md -Destination "$pack/README.md"
        $packZip="$out/Lefty-Translation-win-x64.zip"
        $packTree=Get-LeftyTreeDigest $pack
        $packTree | Set-Content "$out/translation-files.sha256" -Encoding ascii
        Compress-Archive -LiteralPath $pack -DestinationPath $packZip -CompressionLevel Optimal
        Expand-Archive -LiteralPath $packZip -DestinationPath "$verify/$base"
        if (Compare-Object $packTree (Get-LeftyTreeDigest "$verify/$base/Translation")) {throw 'Component content mismatch'}
        & ".\$verify\$base\Lefty.exe" --translation-test | Write-Output
        if ($LASTEXITCODE) {throw 'Unpacked translation test failed'}
        $component=[ordered]@{
            zipBytes=(Get-Item $packZip).Length
            bytes=(Get-ChildItem $pack -File -Recurse | Measure-Object Length -Sum).Sum
            sha256=(Get-FileHash $packZip).Hash
            treeSha256=(Get-FileHash "$out/translation-files.sha256").Hash
            unpackedTranslationTest='passed'
        }
        $component | ConvertTo-Json | Set-Content "$out/translation.json" -Encoding ascii
        $component | ConvertTo-Json
        # Materialize the verified pair beside the two individual downloads.
        $full="$out/Lefty-with-translation"
        Copy-Item -LiteralPath "$verify/$base" -Destination $full -Recurse
        if (Compare-Object (Get-LeftyTreeDigest "$verify/$base") (Get-LeftyTreeDigest $full)) {throw 'Local full copy mismatch'}
        Get-LeftyTreeDigest $full | Set-Content "$out/full-files.sha256" -Encoding ascii
        & ".\$full\Lefty.exe" --self-test | Write-Output
        if ($LASTEXITCODE) {throw 'Full copy self-test failed'}
        $fullZip="$out/Lefty-native-v0.3.0-win-x64-full.zip"
        Compress-Archive -LiteralPath $full -DestinationPath $fullZip -CompressionLevel Optimal
        Expand-Archive -LiteralPath $fullZip -DestinationPath "$verify/full"
        $check="$verify/full/Lefty-with-translation"
        if (Compare-Object (Get-LeftyTreeDigest $full) (Get-LeftyTreeDigest $check)) {throw 'Full zip mismatch'}
        & ".\$check\Lefty.exe" --self-test | Write-Output
        if ($LASTEXITCODE) {throw 'Full zip self-test failed'}
        $combined=[ordered]@{
            zipBytes=(Get-Item $fullZip).Length
            bytes=(Get-ChildItem $check -Recurse -File|Measure-Object Length -Sum).Sum
            sha256=(Get-FileHash $fullZip).Hash
            exeSha256=(Get-FileHash "$check/Lefty.exe").Hash
            unpackedSelfTest='passed'
        }
        $combined|ConvertTo-Json|Set-Content "$out/full.json" -Encoding ascii
        $combined|ConvertTo-Json
    }
} finally {Pop-Location}
