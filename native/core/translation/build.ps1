# Requires PowerShell 7, x64 MSVC, Windows SDK, CMake and Ninja from VS Build Tools.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Cache,
    [string]$Ort = "$env:USERPROFILE\.nuget\packages\microsoft.ml.onnxruntime\1.32.0",
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$Cache = (Resolve-Path $Cache).Path
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$work = "$root\artifacts\core"
$out = "$work\Translation"
$license = "$out\licenses"
$source = "$work\sentencepiece-0.2.1"
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw "Missing VS C++ tools" }
$runtime = "$vs\VC\Redist\MSVC\14.44.35112\x64\Microsoft.VC143.CRT"
New-Item -ItemType Directory -Force $work,$out,$license | Out-Null

function Assert-TranslationFile([string]$Path, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $Path).Hash -ne $Expected) { throw "Digest mismatch in $Path" }
}
function Invoke-TranslationBuild([string]$Command) {
    $batch = "$work\compile-translation.cmd"
    @("@echo off", ('call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1'), $Command) |
        Set-Content -LiteralPath $batch -Encoding ascii
    & cmd.exe /d /c compile-translation.cmd
    if ($LASTEXITCODE) { throw "Native translation build failed" }
}
Push-Location $work
try {
    if (!(Test-Path sp.zip)) {
        Invoke-WebRequest 'https://codeload.github.com/google/sentencepiece/zip/refs/tags/v0.2.1' -OutFile sp.zip
    }
    Assert-TranslationFile sp.zip 'C26E1D516A0D52EE1F66BD8A64831B2F1BA74F183FA0010B4A728AEDC1DFA854'
    if (!(Test-Path "$source\CMakeLists.txt")) { Expand-Archive sp.zip -DestinationPath $work }
    Invoke-TranslationBuild 'cmake -G Ninja -S sentencepiece-0.2.1 -B spbuild -DCMAKE_BUILD_TYPE=Release -DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded -DCMAKE_POLICY_DEFAULT_CMP0091=NEW -DSPM_ENABLE_SHARED=OFF -DSPM_ENABLE_MSVC_MT_BUILD=ON -DSPM_DISABLE_EMBEDDED_DATA=ON -DSPM_ENABLE_TCMALLOC=OFF && cmake --build spbuild --target sentencepiece-static --parallel 4'
    if (!(Select-String -Path spbuild/build.ninja -Pattern 'FLAGS = .*[-/]MT ' -Quiet)) { throw "Expected static runtime" }
    $files = [ordered]@{
        'vcruntime140.dll' = 'D5E4D9A3E835FA679450145D6A7D94E36573A509317111904D9B3712C30D9066'
        'vcruntime140_1.dll' = '1F2D41C4AA5DB0BC33EBF7B66D72943A817D7CE6CBE880502A9403823633093F'
        'msvcp140.dll' = '0F885B509A685D2BBFA652FED26B5FB31D88FBDAB0A978C641D1C7B8AA460AA9'
        'msvcp140_1.dll' = 'BFAD5AEF4C63A669E3C140655CDFDF395B6C979B400A447BD5DCB65ED8826C3D'
        'onnxruntime.dll' = '348C3D29D6995EEE37E3451825EADDB7EA7400BE3AFDA6CA2286B12BC775F042'
    }
    foreach ($name in $files.Keys) {
        $dir = if ($name -eq 'onnxruntime.dll') { "$Ort\runtimes\win-x64\native" } else { $runtime }
        Assert-TranslationFile "$dir\$name" $files[$name]
        Copy-Item -LiteralPath "$dir\$name" -Destination $out
    }
    $models = @{
        'zh-en' = @('84D5E171B626BC8B6B220D022AC58696E9528C25DEEACCA62B5CBF4364547A99',
            'C9C587D6AFBBE5CB244879319FE0AA3596FCFDD27DE42564C6911E971F2FDD8D',
            'E27A3A1B539F4959EC72EA60E453F49156289F95D4E6000B29332EFC45616203',
            'C0F79EE4C413CCB24CD808A0C727EEC85B2130F23C82802CC1CAEB07B5F0D458',
            '5C7D016544B58D2A0DB6311CA665157B3EA167C8B2644C527E2093F48E997390')
        'en-zh' = @('D3B7912BF6A9BD27E4C074C2DF91D4FF3D5B4BC5F7F6C8D7CC9C805C98FBAFEE',
            'F3D2B01D93251331D3485DE29393A3DAD10FBD38936009E7480E7E8C5412B4C4',
            '5775DDC9E3FF2FAE91554DA56468AD35FF56EDABA870FEA74447BC7234BFDAA8',
            'F1832CA38F7AA158B9A944FF583E4901E6B37D9D4AD9241F03838E636E9CFB03',
            'A71CFB46798E3D8350B183B16018AB276216583EEBB07BC625DE78CBB1AFEBAB')
    }
    foreach ($lang in 'zh-en','en-zh') {
        $dest = "$out\$lang"
        New-Item -ItemType Directory -Force $dest | Out-Null
        $index = 0
        foreach ($name in 'encoder_model_quantized.onnx','decoder_model_merged_quantized.onnx','source.spm') {
            $dir = if ($name.StartsWith('decoder')) { "$Cache\shared\$lang" } else { "$Cache\$lang" }
            Assert-TranslationFile "$dir\$name" $models[$lang][$index]
            Copy-Item -LiteralPath "$dir\$name" -Destination $dest
            $files["$lang\$name"] = $models[$lang][$index++]
        }
        $vocab = "$Cache\$lang\vocab.json"
        Assert-TranslationFile $vocab $models[$lang][3]
        $json = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($vocab))
        try {
            $ordered = [string[]]::new(65001)
            foreach ($item in $json.RootElement.EnumerateObject()) {
                $ordered[$item.Value.GetInt32()] = $item.Name
            }
            [IO.File]::WriteAllText("$dest\vocab.txt",($ordered -join [char]10) + [char]10,[Text.UTF8Encoding]::new($false,$true))
        } finally { $json.Dispose() }
        $files["$lang\vocab.txt"] = $models[$lang][4]
        Assert-TranslationFile "$dest\vocab.txt" $files["$lang\vocab.txt"]
    }
    Copy-Item "$root\docs\licenses\OnnxRuntime*.txt","$root\docs\licenses\Apache-2.0.txt" -Destination $license
    # The native plugin does not bundle the managed runtime described in the WPF guide.
    $guide = [IO.File]::ReadAllText("$root\docs\licenses\Translation.md")
    $start = $guide.IndexOf('## 模型来源与许可')
    $end = $guide.IndexOf('## 构建时准备模型')
    if ($start -lt 0 -or $end -le $start) { throw 'Model attribution missing' }
    [IO.File]::WriteAllText("$license\Translation.md", $guide.Substring($start,$end-$start).TrimEnd() + [char]10)
    Copy-Item "$source\LICENSE" "$license\SentencePiece-LICENSE.txt"
    foreach ($name in 'absl','darts_clone','esaxx','protobuf-lite') {
        Copy-Item "$source\third_party\$name\LICENSE" "$license\$name-LICENSE.txt"
    }
    if ($PrepareOnly) { return }
    Copy-Item "$PSScriptRoot\README.md" "$out\README.md"
    $flags = 'cl /nologo /std:c++20 /utf-8 /MT /EHsc /W4 /WX /O2 /DNDEBUG /DUNICODE /D_UNICODE /DNOMINMAX /DWIN32_LEAN_AND_MEAN /permissive-'
    $plugin = $flags + ' /LD /external:W0 /external:I"sentencepiece-0.2.1\src" /external:I"' + $Ort + '\build\native\include" ..\..\native\core\translation\plugin.cpp spbuild\src\sentencepiece.lib "' + $Ort + '\runtimes\win-x64\native\onnxruntime.lib" /link /Brepro /incremental:no /opt:ref /implib:LeftyTranslation.lib /out:Translation\LeftyTranslation.dll'
    Invoke-TranslationBuild $plugin
    $files['LeftyTranslation.dll'] = (Get-FileHash "$out\LeftyTranslation.dll").Hash
    $lines = @('#pragma once','namespace lefty::core::translation {',
        'struct Entry { int direction; const wchar_t* name; const char* digest; };',
        'inline constexpr Entry manifest[] = {')
    foreach ($name in $files.Keys) {
        Assert-TranslationFile "$out\$name" $files[$name]
        $direction = if ($name.StartsWith('zh-en')) {0} elseif ($name.StartsWith('en-zh')) {1} else {-1}
        $lines += ('    {' + $direction + ', L"' + $name.Replace('\','\\') + '", "' + $files[$name] + '"},')
    }
    $lines += @('};','}')
    [IO.File]::WriteAllText("$PSScriptRoot\manifest.h", ($lines -join [char]10) + [char]10)
    Invoke-TranslationBuild ($flags + ' ..\..\native\core\translation\checks.cpp /Fe:translation-checks.exe && translation-checks.exe')
} finally { Pop-Location }
