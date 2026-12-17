param([switch]$Lite, [switch]$LocalTrial, [switch]$SideBySide, [switch]$CaptureFixture, [string]$BundleFolder)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\dotnet.ps1"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-LuobiZip([string]$Directory, [string]$ZipPath) {
    # Fix order and timestamps so identical published files yield repeatable archives.
    $prefix = Split-Path -Parent $Directory
    $files = [IO.Directory]::GetFiles($Directory, '*', [IO.SearchOption]::AllDirectories)
    [Array]::Sort($files, [StringComparer]::Ordinal)
    $compression = if ([Enum]::IsDefined([IO.Compression.CompressionLevel], 'SmallestSize')) {
        [IO.Compression.CompressionLevel]::SmallestSize
    } else { [IO.Compression.CompressionLevel]::Optimal }
    $zip = [IO.Compression.ZipFile]::Open($ZipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            $relative = $file.Substring($prefix.Length + 1).Replace('\', '/')
            $entry = $zip.CreateEntry($relative, $compression)
            $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $source = [IO.File]::OpenRead($file)
            try {
                $target = $entry.Open()
                try { $source.CopyTo($target) } finally { $target.Dispose() }
            }
            finally { $source.Dispose() }
        }
    }
    finally { $zip.Dispose() }
}

function Convert-LeftyVocabulary([string]$Folder, [string]$Expected) {
    # Windows PowerShell lacks System.Text.Json. Keep the original JSON there.
    if (-not ('System.Text.Json.JsonDocument' -as [type])) { return }
    $source = Join-Path $Folder 'vocab.json'
    $target = Join-Path $Folder 'vocab.txt'
    $json = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($source))
    try {
        $pieces = [string[]]::new(65001)
        foreach ($item in $json.RootElement.EnumerateObject()) {
            $id = $item.Value.GetInt32()
            if ($id -lt 0 -or $id -ge $pieces.Length -or $null -ne $pieces[$id] -or
                $item.Name -match '[\r\n]' -or !$item.Name) { throw 'Invalid vocabulary entry.' }
            $pieces[$id] = $item.Name
        }
        [IO.File]::WriteAllText($target, ($pieces -join "`n") + "`n", [Text.UTF8Encoding]::new($false, $true))
        if ((Get-FileHash -LiteralPath $target).Hash -ne $Expected) { throw 'Vocabulary ID mismatch.' }
        # Only the new staging directory is changed. The source cache stays intact.
        Remove-Item -LiteralPath $source
    } finally { $json.Dispose() }
}

function Assert-LeftyLitePublish([string]$Folder) {
    # Reject both stale payloads and dependencies before running any staged executable.
    $unexpected = Get-ChildItem -LiteralPath $Folder -Recurse -Force | Where-Object {
        $_.Name -match '^(Translation|Translation\.dll|Microsoft\.ML\.(OnnxRuntime|Tokenizers).*\.dll|onnxruntime.*\.dll|System\.Numerics\.Tensors\.dll|vocab\.(json|txt))$|\.(onnx|spm)$|\.spm\.br$|vocab\.txt\.br$'
    } | Select-Object -First 1
    if ($unexpected) { throw "Unexpected translation asset in Lite: $($unexpected.Name)" }
    $manifest = Get-Content -LiteralPath (Join-Path $Folder 'Lefty.deps.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $libraries = $manifest.libraries.PSObject.Properties.Name
    if (!$libraries -or ($libraries -match '^(Translation|Microsoft\.ML\.(OnnxRuntime|Tokenizers)[^/]*|System\.Numerics\.Tensors)/')) {
        throw 'Invalid Lite dependency manifest or unexpected translation dependency.'
    }
}

function Assert-LeftyDesktopRuntime([string]$Folder) {
    # Reject a framework-dependent publish before a developer's installed runtime can mask it.
    foreach ($file in 'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'System.Private.CoreLib.dll',
        'WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll', 'wpfgfx_cor3.dll',
        'System.Windows.Forms.dll', 'docs/licenses/NETCore-LICENSE.txt',
        'docs/licenses/NETCore-THIRD-PARTY-NOTICES.txt', 'docs/licenses/WindowsDesktop-LICENSE.txt') {
        if (!(Test-Path -LiteralPath (Join-Path $Folder $file) -PathType Leaf)) {
            throw "Missing bundled desktop runtime component or notice: $file"
        }
    }
    $options = (Get-Content -LiteralPath (Join-Path $Folder 'Lefty.runtimeconfig.json') -Raw -Encoding UTF8 | ConvertFrom-Json).runtimeOptions
    $deps = Get-Content -LiteralPath (Join-Path $Folder 'Lefty.deps.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($options.framework -or $options.frameworks -or $deps.runtimeTarget.name -notmatch '/win-x64$') {
        throw 'Expected a self-contained Windows x64 application.'
    }
    foreach ($name in 'Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App') {
        $framework = $options.includedFrameworks | Where-Object { $_.name -eq $name }
        if ($framework.version -notmatch '^8\.0\.\d+$' -or
            $deps.libraries.PSObject.Properties.Name -notcontains "runtimepack.$name.Runtime.win-x64/$($framework.version)") {
            throw "Missing or mismatched bundled .NET 8 runtime: $name"
        }
    }
}

function Test-LuobiExtractedFiles([string]$Published, [string]$Extracted) {
    $files = [IO.Directory]::GetFiles($Published, '*', [IO.SearchOption]::AllDirectories)
    $copies = [IO.Directory]::GetFiles($Extracted, '*', [IO.SearchOption]::AllDirectories)
    if ($files.Length -ne $copies.Length) { throw 'ZIP extraction file count mismatch.' }
    foreach ($file in $files) {
        $relative = $file.Substring($Published.Length + 1)
        $copy = Join-Path $Extracted $relative
        if (!(Test-Path -LiteralPath $copy -PathType Leaf) -or
            (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash) {
            throw "ZIP verification failed for $relative."
        }
    }
    Write-Host "Verified SHA256 for $($files.Length) extracted files."
}

function Install-LuobiBundle([string]$Stage, [string]$Dist, [string[]]$Items) {
    # Backups stay outside the temporary tree even if a rollback fails.
    $backup = Join-Path $Dist ('previous-' + [Guid]::NewGuid().ToString('N'))
    $moves = [Collections.Generic.Stack[object]]::new()
    function Move-LuobiOutput([string]$Source, [string]$Target) {
        if (Test-Path -LiteralPath $Target) { throw "Destination already exists: $Target" }
        Move-Item -LiteralPath $Source -Destination $Target
        $moves.Push([pscustomobject]@{ Source = $Source; Target = $Target })
    }
    try {
        foreach ($item in $Items) {
            $existing = Join-Path $Dist $item
            if (!(Test-Path -LiteralPath $existing)) { continue }
            if (!(Test-Path -LiteralPath $backup)) {
                New-Item -Path $backup -ItemType Directory | Out-Null
                Write-Host "Previous files saved in $backup"
            }
            Move-LuobiOutput $existing (Join-Path $backup $item)
        }
        foreach ($item in $Items) { Move-LuobiOutput (Join-Path $Stage $item) (Join-Path $Dist $item) }
    }
    catch {
        foreach ($move in $moves) {
            try {
                if (Test-Path -LiteralPath $move.Source) { throw "Path already exists: $($move.Source)" }
                Move-Item -LiteralPath $move.Target -Destination $move.Source
            }
            catch { Write-Warning "Could not roll back $($move.Target). Check $backup. $_" }
        }
        throw
    }
}

$root = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'src/Luobi/Luobi.csproj') -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid Lefty version.' }
$name = "Lefty-v$version-win-x64"
$checksum = "$name.sha256"
if ($Lite) {
    $name += '-lite'
    $checksum = "$name.sha256"
}
$dist = Join-Path $root 'dist'
if ($SideBySide -or $PSBoundParameters.ContainsKey('BundleFolder')) {
    if ($LocalTrial) { throw 'LocalTrial already publishes to a separate directory.' }
    # Both editions can share one timestamped output folder without accepting a path.
    if (!$PSBoundParameters.ContainsKey('BundleFolder')) { $BundleFolder = 'build-' + (Get-Date -Format 'yyyyMMdd-HHmmss') }
    $stamp = [datetime]::MinValue
    if (![datetime]::TryParseExact($BundleFolder, "'build-'yyyyMMdd-HHmmss", [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::None, [ref]$stamp)) { throw 'BundleFolder must be build-yyyyMMdd-HHmmss.' }
    $dist = Join-Path $dist $BundleFolder
    if ((Test-Path -LiteralPath $dist) -and ((Get-Item -LiteralPath $dist -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'The bundle folder must not be a link or junction.'
    }
}
$stage = Join-Path $dist ('.build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage $name
$archive = Join-Path $stage "$name.zip"
$check = Join-Path $stage 'unpacked'
$stageCreated = $false
if ($LocalTrial) {
    if ($Lite) { throw 'LocalTrial requires the full edition.' }
    $name = 'Lefty-Capture-Windows-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
    $publish = Join-Path $root "artifacts\$name"
}

Push-Location -LiteralPath $root
try {
    $dotnet = Find-LuobiDotnet
    if (!$Lite) { & "$PSScriptRoot/prepare-translation.ps1" }
    $guides = @('README.md', 'LICENSE.md', 'mac/README.md')
    foreach ($guide in $guides) {
        if (!(Test-Path -LiteralPath $guide -PathType Leaf)) { throw "Missing $guide." }
    }
    if (!(Get-ChildItem -LiteralPath 'docs/licenses' -Recurse -File)) {
        throw 'Missing third-party notices in docs/licenses.'
    }
    if ($LocalTrial) {
        # Use a fresh local directory. Never compact an existing installation,
        # the workspace, or the operating system.
        New-Item -ItemType Directory -Path $publish | Out-Null
    } else {
        New-Item -ItemType Directory -Path $stage | Out-Null
        $stageCreated = $true
    }
    Invoke-LuobiDotnet $dotnet "1/3 Publish $name" @(
        'publish', 'src/Luobi/Luobi.csproj', '-c', 'Release', '-r', 'win-x64',
        '--self-contained', 'true', '-o', $publish, '-p:PublishSingleFile=false',
        "-p:LeftyLite=$($Lite.ToString().ToLowerInvariant())",
        '-p:DebugType=None', '-p:DebugSymbols=false', '-p:CopyOutputSymbolsToPublishDirectory=false'
    )
    foreach ($file in 'Lefty.exe', 'Lefty.dll', 'Lefty.runtimeconfig.json', 'Lefty.deps.json', 'Lefty.Windows.dll', 'Lefty-pet.lzms') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) {
            throw "Incomplete publish. Missing $file."
        }
    }
    if ($Lite) {
        Assert-LeftyLitePublish $publish
    } else {
        # A stale decoder can still translate correctly but doubles the embedding storage.
        foreach ($direction in 'zh-en', 'en-zh') {
            foreach ($part in 'encoder_model_quantized.onnx', 'decoder_model_merged_quantized.onnx', 'config.json', 'source.spm', 'vocab.json') {
                $cache = if ($part.StartsWith('decoder')) { 'translation-check/shared' } else { 'translation-check' }
                $expected = Join-Path $root "artifacts/$cache/$direction/$part"
                $actual = Join-Path $publish "Translation/$direction/$part"
                if ((Get-FileHash -LiteralPath $expected -Algorithm SHA256).Hash -ne
                    (Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash) {
                    throw "Unexpected translation model: $direction/$part"
                }
            }
        }
        Convert-LeftyVocabulary "$publish/Translation/zh-en" '5c7d016544b58d2a0db6311ca665157b3ea167c8b2644c527e2093f48e997390'
        Convert-LeftyVocabulary "$publish/Translation/en-zh" 'a71cfb46798e3d8350b183b16018ab276216583eebb07bc625de78cbb1afebab'
        & (Join-Path $PSScriptRoot 'compress-vocabulary.ps1') -ModelRoot (Join-Path $publish 'Translation')
    }
    foreach ($projection in 'Lefty.Windows.dll', 'NAudio.Core.dll', 'NAudio.Wasapi.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $projection))) { throw "Missing Windows MP4 runtime: $projection" }
    }
    foreach ($unused in 'Microsoft.Windows.SDK.NET.dll', 'WinRT.Runtime.dll') {
        if (Test-Path -LiteralPath (Join-Path $publish $unused)) { throw "Unexpected SDK projection: $unused" }
    }
    if (Get-ChildItem -LiteralPath $publish -Filter '*.pdb' -Recurse -File) {
        throw 'Publish unexpectedly contains PDB symbols.'
    }
    foreach ($guide in $guides) {
        $target = Join-Path $publish $guide
        New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
        Copy-Item -LiteralPath $guide -Destination $target
    }
    if ($Lite) {
        @(
            'Lefty Lite - Windows x64'
            'Extract the entire ZIP, keep all files together and double-click Lefty.exe.'
            'The .NET 8 Desktop Runtime is included. No separate runtime installation is needed.'
            'This edition does not include translation, translation models or the ONNX runtime.'
            "For offline translation, use Lefty-v$version-win-x64.zip."
        ) | Set-Content -LiteralPath (Join-Path $publish 'README-LITE.txt') -Encoding Ascii
    }
    $docs = New-Item -Path (Join-Path $publish 'docs') -ItemType Directory -Force
    Copy-Item -LiteralPath 'docs/licenses' -Destination $docs.FullName -Recurse
    Get-ChildItem -LiteralPath 'docs' -File -Filter '*.md' | Copy-Item -Destination $docs.FullName
    Assert-LeftyDesktopRuntime $publish
    $embeddedPacks = Get-ChildItem -LiteralPath $publish -File -Recurse | Where-Object {
        $_.Name -match '(?i)\.gguf$|^crispasr[.-]|^pinyin(\.gz)?$|^PinyinIME-NOTICE\.txt$'
    }
    if ($embeddedPacks) { throw 'Optional voice files or the retired input dictionary entered the application package.' }
    if (!(Test-Path -LiteralPath (Join-Path $publish 'docs/licenses/Voice.md'))) { throw 'Missing optional voice guide.' }
    if (!(Test-Path -LiteralPath (Join-Path $publish 'docs/licenses/CppWinRT.txt'))) { throw 'Missing C++/WinRT notice.' }
    if (!(Test-Path -LiteralPath (Join-Path $publish 'docs/licenses/Lertaro.txt'))) { throw 'Missing Lertaro MIT notice.' }

    if ($LocalTrial) {
        $ocr = Join-Path $root 'artifacts\lefty-ocr'
        if (!(Test-Path -LiteralPath "$ocr\lefty-ocr.exe" -PathType Leaf)) {
            throw 'Build the optional local OCR reader with scripts/build-paddle.ps1 first.'
        }
        $target = New-Item -ItemType Directory -Path "$publish\LeftyOCR"
        foreach ($part in 'lefty-ocr.exe','models','LICENSE','NOTICE','licenses') {
            Copy-Item -LiteralPath (Join-Path $ocr $part) -Destination $target.FullName -Recurse
        }
        Write-Host '==> 2/3 Compact local binaries and verify their contents'
        $files = Get-ChildItem -LiteralPath $publish -Recurse -File
        $sums = foreach ($file in $files) { Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256 }
        Push-Location -LiteralPath $publish
        try {
            & "$env:SystemRoot\System32\compact.exe" /C /EXE:XPRESS8K /Q /S '*.dll' '*.exe'
            if ($LASTEXITCODE -ne 0) { throw 'Local compression failed. Use an NTFS volume.' }
            $sums | ForEach-Object {
                if ((Get-FileHash -LiteralPath $_.Path -Algorithm SHA256).Hash -ne $_.Hash) {
                    throw 'The compacted file failed verification.'
                }
                $_.Hash + '  ' + $_.Path.Substring($publish.Length + 1)
            } | Set-Content -LiteralPath "$publish.sha256" -Encoding UTF8
            Write-Host '==> 3/3 Run local integration and startup tests'
            & '.\Lefty.exe' --self-test | Write-Output
            if ($LASTEXITCODE -ne 0) { throw "Local self-test failed (exit $LASTEXITCODE)." }
            & '.\Lefty.exe' --self-test --startup-only | Write-Output
            if ($LASTEXITCODE -ne 0) { throw "Local startup failed (exit $LASTEXITCODE)." }
            Write-Host "Verified $publish\Lefty.exe"
        }
        finally { Pop-Location }
        return
    }
    # Exercise the exact staged build before creating any archive. This includes
    # first-use MP4 encoding, the capture selector and scroll stitching.
    Write-Host '==> 2/3 Run integration checks before ZIP, then verify extraction and startup'
    Push-Location -LiteralPath $publish
    try {
        $checks = @('--self-test')
        if ($CaptureFixture) { $checks += '--capture-fixture' }
        & '.\Lefty.exe' @checks | Write-Output
        if ($LASTEXITCODE -ne 0) { throw "Pre-ZIP integration check failed (exit $LASTEXITCODE)." }
    }
    finally { Pop-Location }
    New-LuobiZip $publish $archive
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $check)
    $extracted = Join-Path $check $name
    Test-LuobiExtractedFiles $publish $extracted
    Push-Location -LiteralPath $extracted
    try {
        if (!(Test-Path -LiteralPath 'README.md' -PathType Leaf) -or
            !(Get-ChildItem -LiteralPath 'docs/licenses' -Recurse -File)) {
            throw 'The extracted ZIP is missing the README or third-party notices.'
        }
        Assert-LeftyDesktopRuntime $extracted
        # Never point the startup test at the SDK used for publishing. The
        # test also checks the paths of the loaded CoreCLR and WPF binaries.
        $oldRoot = $env:DOTNET_ROOT
        $oldRoot64 = $env:DOTNET_ROOT_X64
        try {
            $empty = New-Item -ItemType Directory -Path (Join-Path $stage 'empty-runtime')
            $env:DOTNET_ROOT = $env:DOTNET_ROOT_X64 = $empty.FullName
            Write-Host 'Startup check with both DOTNET_ROOT and DOTNET_ROOT_X64 pointing to an empty directory.'
            & '.\Lefty.exe' --self-test --startup-only | Write-Output
            if ($LASTEXITCODE -ne 0) { throw "Packaged startup check failed (exit $LASTEXITCODE)." }
        }
        finally {
            $env:DOTNET_ROOT = $oldRoot
            $env:DOTNET_ROOT_X64 = $oldRoot64
        }
    }
    finally { Pop-Location }

    Write-Host "==> 3/3 Write $checksum and deliver verified files"
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $stage $checksum) -Encoding Ascii -Value "$hash  $name.zip"
    Install-LuobiBundle $stage $dist @($name, "$name.zip", $checksum)
    Write-Host "Verified $dist/$name.zip  SHA256 $hash"
}
finally {
    Pop-Location
    if ($stageCreated -and (Test-Path -LiteralPath $stage)) {
        $actual = (Resolve-Path -LiteralPath $stage).ProviderPath
        if ((Split-Path -Parent $actual) -eq $dist -and (Split-Path -Leaf $actual) -match '^\.build-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $actual -Recurse -Force
        }
    }
}
