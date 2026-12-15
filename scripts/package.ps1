param([switch]$Lite)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\dotnet.ps1"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-LuobiZip([string]$Directory, [string]$ZipPath) {
    # Fix order and timestamps so identical published files yield repeatable archives.
    $prefix = Split-Path -Parent $Directory
    $files = [IO.Directory]::GetFiles($Directory, '*', [IO.SearchOption]::AllDirectories)
    [Array]::Sort($files, [StringComparer]::Ordinal)
    $zip = [IO.Compression.ZipFile]::Open($ZipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            $relative = $file.Substring($prefix.Length + 1).Replace('\', '/')
            $entry = $zip.CreateEntry($relative, [IO.Compression.CompressionLevel]::Optimal)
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

function Find-LuobiDesktopRuntime([string]$Dotnet) {
    $roots = @((Split-Path -Parent $Dotnet), $env:DOTNET_ROOT_X64, "$env:ProgramW6432\dotnet")
    foreach ($candidate in ($roots | Where-Object { $_ } | Select-Object -Unique)) {
        $hostExe = Join-Path $candidate 'dotnet.exe'
        if (!(Test-Path -LiteralPath $hostExe -PathType Leaf)) { continue }
        $installed = & $hostExe --list-runtimes
        if ($LASTEXITCODE -eq 0 -and ($installed -match '^Microsoft\.WindowsDesktop\.App 8\.0\.\d+ ') -and
            ($installed -match '^Microsoft\.NETCore\.App 8\.0\.\d+ ')) { return $candidate }
    }
    throw 'Lite self-test requires .NET 8 Desktop Runtime (x64). See https://dotnet.microsoft.com/download/dotnet/8.0'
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
$name = 'ZBW-v1.1-win-x64'
$checksum = 'SHA256SUMS.txt'
if ($Lite) {
    $name += '-lite'
    $checksum = "$name.sha256"
}
$selfContained = (!$Lite).ToString().ToLowerInvariant()
$oldRoot = $env:DOTNET_ROOT_X64
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist ('.build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage $name
$archive = Join-Path $stage "$name.zip"
$check = Join-Path $stage 'unpacked'
$stageCreated = $false

Push-Location -LiteralPath $root
try {
    $dotnet = Find-LuobiDotnet
    if ($Lite) { $env:DOTNET_ROOT_X64 = Find-LuobiDesktopRuntime $dotnet }
    $guides = @('README.md', 'mac/README.md', 'src/Luobi/Lexicon/README.md')
    foreach ($guide in $guides) {
        if (!(Test-Path -LiteralPath $guide -PathType Leaf)) { throw "Missing $guide." }
    }
    if (!(Get-ChildItem -LiteralPath 'docs/licenses' -Recurse -File)) {
        throw 'Missing third-party notices in docs/licenses.'
    }
    New-Item -ItemType Directory -Path $stage | Out-Null
    $stageCreated = $true
    Invoke-LuobiDotnet $dotnet "1/3 Publish $name" @(
        'publish', 'src/Luobi/Luobi.csproj', '-c', 'Release', '-r', 'win-x64',
        '--self-contained', $selfContained, '-o', $publish, '-p:PublishSingleFile=false',
        '-p:DebugType=None', '-p:DebugSymbols=false', '-p:CopyOutputSymbolsToPublishDirectory=false'
    )
    foreach ($file in 'ZBW.exe', 'ZBW.dll', 'ZBW.runtimeconfig.json', 'ZBW.deps.json') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) {
            throw "Incomplete publish. Missing $file."
        }
    }
    $bundled = Test-Path -LiteralPath (Join-Path $publish 'coreclr.dll') -PathType Leaf
    if ($bundled -eq [bool]$Lite) { throw "Incorrect runtime packaging for $name." }
    if (Get-ChildItem -LiteralPath $publish -Filter '*.pdb' -Recurse -File) {
        throw 'Publish unexpectedly contains PDB symbols.'
    }
    foreach ($guide in $guides) {
        $target = Join-Path $publish $guide
        New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
        Copy-Item -LiteralPath $guide -Destination $target
    }
    if ($Lite) {
        # Explorer may not discover a private SDK under %USERPROFILE%. Keep
        # normal registered installs and explicit host settings in precedence.
        @(
            '@echo off'
            'setlocal EnableExtensions DisableDelayedExpansion'
            'if defined DOTNET_ROOT_X64 goto launch'
            'if defined DOTNET_ROOT goto launch'
            'for /d %%V in ("%ProgramW6432%\dotnet\shared\Microsoft.WindowsDesktop.App\8.0.*") do if exist "%%~fV\PresentationFramework.dll" goto launch'
            'set "runtime=%USERPROFILE%\.dotnet"'
            'if not exist "%runtime%\dotnet.exe" goto launch'
            'for /d %%V in ("%runtime%\shared\Microsoft.WindowsDesktop.App\8.0.*") do ('
            '    if exist "%%~fV\PresentationFramework.dll" if exist "%runtime%\shared\Microsoft.NETCore.App\%%~nxV\coreclr.dll" if exist "%runtime%\host\fxr\%%~nxV\hostfxr.dll" set "DOTNET_ROOT_X64=%runtime%"'
            ')'
            ':launch'
            'if /i "%~1"=="--self-test" goto check'
            'start "" "%~dp0ZBW.exe"'
            'exit /b %ERRORLEVEL%'
            ':check'
            '"%~dp0ZBW.exe" --self-test --startup-only'
            'exit /b %ERRORLEVEL%'
        ) | Set-Content -LiteralPath (Join-Path $publish 'Start-ZBW.cmd') -Encoding Ascii
        @(
            'Zephyr Lite - Windows x64'
            'Requires the Microsoft .NET 8 Desktop Runtime (x64).'
            'https://dotnet.microsoft.com/en-us/download/dotnet/8.0'
            'Extract the entire ZIP, keep all files together and double-click Start-ZBW.cmd.'
            'The launcher can also use a local .NET 8 Desktop runtime in %USERPROFILE%\.dotnet.'
            'With a system-wide Desktop Runtime installation, you can open ZBW.exe directly.'
            'For a portable edition with the runtime included, use ZBW-v1.1-win-x64.zip.'
        ) | Set-Content -LiteralPath (Join-Path $publish 'README-LITE.txt') -Encoding Ascii
    }
    $docs = New-Item -Path (Join-Path $publish 'docs') -ItemType Directory -Force
    Copy-Item -LiteralPath 'docs/licenses' -Destination $docs.FullName -Recurse
    Get-ChildItem -LiteralPath 'docs' -File -Filter '*.md' | Copy-Item -Destination $docs.FullName

    Write-Host '==> 2/3 Create ZIP, extract and run the packaged self-test'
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
        $options = (Get-Content -LiteralPath 'ZBW.runtimeconfig.json' -Raw -Encoding UTF8 | ConvertFrom-Json).runtimeOptions
        $deps = Get-Content -LiteralPath 'ZBW.deps.json' -Raw -Encoding UTF8 | ConvertFrom-Json
        $frameworks = if ($Lite) { $options.frameworks } else { $options.includedFrameworks }
        if (!($frameworks | Where-Object { $_.name -eq 'Microsoft.WindowsDesktop.App' -and $_.version -match '^8\.0\.' }) -or
            $deps.runtimeTarget.name -notmatch '/win-x64$') {
            throw 'Unexpected framework or architecture in the extracted application metadata.'
        }
        # Piping the GUI executable waits for it and forwards its test output.
        & '.\ZBW.exe' --self-test | Write-Output
        if ($LASTEXITCODE -ne 0) { throw "Packaged self-test failed (exit $LASTEXITCODE)." }
    }
    finally { Pop-Location }

    Write-Host "==> 3/3 Write $checksum and deliver verified files"
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $stage $checksum) -Encoding Ascii -Value "$hash  $name.zip"
    Install-LuobiBundle $stage $dist @($name, "$name.zip", $checksum)
    Write-Host "Verified dist/$name.zip  SHA256 $hash"
}
finally {
    if ($Lite) { $env:DOTNET_ROOT_X64 = $oldRoot }
    Pop-Location
    if ($stageCreated -and (Test-Path -LiteralPath $stage)) {
        $actual = (Resolve-Path -LiteralPath $stage).ProviderPath
        if ((Split-Path -Parent $actual) -eq $dist -and (Split-Path -Leaf $actual) -match '^\.build-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $actual -Recurse -Force
        }
    }
}
