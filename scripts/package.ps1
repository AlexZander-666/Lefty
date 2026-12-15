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

$root = Split-Path -Parent $PSScriptRoot
$name = 'Luobi-v1.0-win-x64'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist ('.build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage $name
$archive = Join-Path $stage "$name.zip"
$check = Join-Path $stage 'unpacked'
$stageCreated = $false

Push-Location -LiteralPath $root
try {
    $dotnet = Find-LuobiDotnet
    if (!(Test-Path -LiteralPath 'README.md' -PathType Leaf)) { throw 'Missing README.md.' }
    if (!(Get-ChildItem -LiteralPath 'docs/licenses' -Recurse -File)) {
        throw 'Missing third-party notices in docs/licenses.'
    }
    New-Item -ItemType Directory -Path $stage | Out-Null
    $stageCreated = $true
    Invoke-LuobiDotnet $dotnet '1/3 Publish self-contained win-x64' @(
        'publish', 'src/Luobi/Luobi.csproj', '-c', 'Release', '-r', 'win-x64',
        '--self-contained', 'true', '-o', $publish, '-p:PublishSingleFile=false',
        '-p:DebugType=None', '-p:DebugSymbols=false', '-p:CopyOutputSymbolsToPublishDirectory=false'
    )
    foreach ($file in 'Luobi.exe', 'Luobi.dll', 'coreclr.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) {
            throw "Incomplete self-contained publish. Missing $file."
        }
    }
    if (Get-ChildItem -LiteralPath $publish -Filter '*.pdb' -Recurse -File) {
        throw 'Publish unexpectedly contains PDB symbols.'
    }
    Copy-Item -LiteralPath 'README.md' -Destination $publish
    $docs = New-Item -Path (Join-Path $publish 'docs') -ItemType Directory -Force
    Copy-Item -LiteralPath 'docs/licenses' -Destination $docs.FullName -Recurse
    Get-ChildItem -LiteralPath 'docs' -File -Filter '*.md' | Copy-Item -Destination $docs.FullName

    Write-Host '==> 2/3 Create ZIP, extract and run the packaged self-test'
    New-LuobiZip $publish $archive
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $check)
    Push-Location -LiteralPath (Join-Path $check $name)
    try {
        if (!(Test-Path -LiteralPath 'README.md' -PathType Leaf) -or
            !(Get-ChildItem -LiteralPath 'docs/licenses' -Recurse -File)) {
            throw 'The extracted ZIP is missing the README or third-party notices.'
        }
        # Piping the GUI executable waits for it and forwards its test output.
        & '.\Luobi.exe' --self-test | Write-Output
        if ($LASTEXITCODE -ne 0) { throw "Packaged self-test failed (exit $LASTEXITCODE)." }
    }
    finally { Pop-Location }

    Write-Host '==> 3/3 Write SHA256SUMS.txt and deliver verified files'
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding Ascii -Value "$hash  $name.zip"
    # Preserve any previous outputs, including edits inside an unpacked copy.
    $items = @($name, "$name.zip", 'SHA256SUMS.txt')
    $backup = Join-Path $dist ('previous-' + [Guid]::NewGuid().ToString('N'))
    foreach ($item in $items) {
        $existing = Join-Path $dist $item
        if (Test-Path -LiteralPath $existing) {
            if (!(Test-Path -LiteralPath $backup)) {
                New-Item -Path $backup -ItemType Directory | Out-Null
                Write-Host "Previous files saved in $backup"
            }
            Move-Item -LiteralPath $existing -Destination $backup
        }
    }
    foreach ($item in $items) { Move-Item -LiteralPath (Join-Path $stage $item) -Destination $dist }
    Write-Host "Verified dist/$name.zip  SHA256 $hash"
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
