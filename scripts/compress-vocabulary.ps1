# Build-time only. Run against a fresh publish directory after model verification.
param([Parameter(Mandatory)][string]$ModelRoot)
$ErrorActionPreference = 'Stop'
# Windows PowerShell lacks BrotliStream. Keep the uncompressed files there.
if (-not ('System.IO.Compression.BrotliStream' -as [type])) { return }
$level = if ([Enum]::IsDefined([IO.Compression.CompressionLevel], 'SmallestSize')) {
    [IO.Compression.CompressionLevel]::SmallestSize
} else { [IO.Compression.CompressionLevel]::Optimal }

foreach ($direction in 'zh-en', 'en-zh') {
    $folder = Join-Path $ModelRoot $direction
    if (!(Test-Path -LiteralPath (Join-Path $folder 'vocab.txt') -PathType Leaf)) { continue }
    foreach ($name in 'source.spm', 'vocab.txt') {
        $path = Join-Path $folder $name
        $output = [IO.File]::Open("$path.br", [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try {
            $writer = [IO.Compression.BrotliStream]::new($output, $level)
            try {
                $source = [IO.File]::OpenRead($path)
                try { $source.CopyTo($writer) } finally { $source.Dispose() }
            } finally { $writer.Dispose() }
        } finally { $output.Dispose() }
        $inputFile = [IO.File]::OpenRead("$path.br")
        try {
            $reader = [IO.Compression.BrotliStream]::new($inputFile, [IO.Compression.CompressionMode]::Decompress)
            try {
                if ((Get-FileHash -InputStream $reader).Hash -ne (Get-FileHash -LiteralPath $path).Hash) {
                    throw "Translation data mismatch: $direction/$name"
                }
            } finally { $reader.Dispose() }
        } finally { $inputFile.Dispose() }
        Remove-Item -LiteralPath $path
    }
}
