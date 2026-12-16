# Build-time only. The desktop application uses the local files without a network request.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$cache = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/translation-check'

function Get-LeftyTranslationFile([string]$Base, [string]$Name, [string]$Sha256) {
    $target = Join-Path $folder $Name
    if ((Test-Path -LiteralPath $target -PathType Leaf) -and
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $Sha256) { return }

    $temporary = Join-Path $cache ([guid]::NewGuid().ToString('N') + '.part')
    try {
        $mirror = $Base.Replace('https://huggingface.co/', 'https://hf-mirror.com/')
        foreach ($source in $mirror, $Base, $Base) {
            try {
                Invoke-WebRequest -UseBasicParsing -Uri "$source/$Name" -OutFile $temporary -TimeoutSec 180
                if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -eq $Sha256) {
                    Move-Item -LiteralPath $temporary -Destination $target -Force
                    return
                }
            }
            catch {
                # A redirect can contain a signed storage URL. Report only the public model path.
                Start-Sleep -Seconds 1
            }
        }
        throw "Download or SHA256 verification failed for $Base/$Name"
    }
    finally {
        if (Test-Path -LiteralPath $temporary -PathType Leaf) { Remove-Item -LiteralPath $temporary }
    }
}

$null = New-Item -ItemType Directory -Force -Path (Join-Path $cache 'zh-en'), (Join-Path $cache 'en-zh')
$folder = Join-Path $cache 'zh-en'
$original = 'https://huggingface.co/Helsinki-NLP/opus-mt-zh-en/resolve/cf109095479db38d6df799875e34039d4938aaa6'
$onnx = 'https://huggingface.co/Xenova/opus-mt-zh-en/resolve/39d480d52a9ea3065a1f117adfe4dbc55de10e6f/onnx'
Get-LeftyTranslationFile $original 'config.json' 'D84104DA12FA90DA59ACF5F0ED30428E43CC92574AD4B9DFA88F29EEEB2B0EB0'
Get-LeftyTranslationFile $original 'vocab.json' 'C0F79EE4C413CCB24CD808A0C727EEC85B2130F23C82802CC1CAEB07B5F0D458'
Get-LeftyTranslationFile $original 'source.spm' 'E27A3A1B539F4959EC72EA60E453F49156289F95D4E6000B29332EFC45616203'
Get-LeftyTranslationFile $onnx 'encoder_model_quantized.onnx' '84D5E171B626BC8B6B220D022AC58696E9528C25DEEACCA62B5CBF4364547A99'
Get-LeftyTranslationFile $onnx 'decoder_model_merged_quantized.onnx' 'C6B7F04FF1BA0FBD1BF6852599B4C0CAD6FE512D57CD887F44EF36CF705424CB'

$folder = Join-Path $cache 'en-zh'
$original = 'https://huggingface.co/Helsinki-NLP/opus-mt-en-zh/resolve/408d9bc410a388e1d9aef112a2daba955b945255'
$onnx = 'https://huggingface.co/Xenova/opus-mt-en-zh/resolve/046f55aec303cdee3e0318604406d4df20f1e8ea/onnx'
Get-LeftyTranslationFile $original 'config.json' 'BCAE8ED74FED77FB51C58462B62397FEE6B1A1A34AECE79183A0DD02AD329E71'
Get-LeftyTranslationFile $original 'vocab.json' 'F1832CA38F7AA158B9A944FF583E4901E6B37D9D4AD9241F03838E636E9CFB03'
Get-LeftyTranslationFile $original 'source.spm' '5775DDC9E3FF2FAE91554DA56468AD35FF56EDABA870FEA74447BC7234BFDAA8'
Get-LeftyTranslationFile $onnx 'encoder_model_quantized.onnx' 'D3B7912BF6A9BD27E4C074C2DF91D4FF3D5B4BC5F7F6C8D7CC9C805C98FBAFEE'
Get-LeftyTranslationFile $onnx 'decoder_model_merged_quantized.onnx' '023BE4F841F4C47CD65FFFCBAA81C0D99D7F7E0138F7BA0E03FA220A4E688AFF'
Write-Host 'Verified 10 offline translation files (zh-en, en-zh).'

# Reproduce the ONNX 1.17 reference transformation in docs/licenses/Translation.md.
# Offsets below are identical for both SHA-pinned exports. Keep the build offline
# and Python-free, and never publish the result unless its full hash matches.
function Write-SharedProjection([IO.BinaryWriter]$Writer, [byte[]]$Header) {
    # The two If branches end in identical Transpose, DequantizeLinear, MatMul
    # and Add nodes. Return the 512-wide hidden state from each branch and run
    # one copy of the projection after If. No weight or cache output changes.
    $hidden = [Text.Encoding]::ASCII.GetBytes('hidden')
    # Updated protobuf lengths for graph, If, else/then AttributeProto and GraphProto.
    ([byte[]](0xa5,0xe2,0xeb,0x0c)).CopyTo($Header, 25)
    ([byte[]](0xc6,0x94,0x30)).CopyTo($Header, 213)
    $hidden.CopyTo($Header, 236)
    ([byte[]](0xc0,0x95,0x1a)).CopyTo($Header, 836)
    ([byte[]](0xac,0x95,0x1a)).CopyTo($Header, 853)
    ([byte[]](0x93,0xfa,0x15)).CopyTo($Header, 430230)
    ([byte[]](0xff,0xf9,0x15)).CopyTo($Header, 430247)

    $from = 0
    # Each tuple locates the projection, first output and obsolete value_info.
    foreach ($branch in @(@(336797,337356,430074), @(712028,713657,790431))) {
        $projection, $output, $info = $branch
        $Writer.Write($Header, $from, $projection - $from)
        $Writer.Write($Header, $projection + 550, $output - ($projection + 550))
        $Writer.Write([byte[]](0x62,0x6f,0x0a,0x37))
        $Writer.Write($Header, 337134, 55) # final layer norm output name
        $Writer.Write([byte[]](0x12,0x34,0x0a,0x32,0x08,0x01,0x12,0x2e))
        $Writer.Write($Header, $output + 18, 41) # dynamic batch and sequence dimensions
        $Writer.Write([byte[]](0x0a,0x03,0x08,0x80,0x04)) # hidden size 512
        $Writer.Write($Header, $output + 65, $info - ($output + 65))
        $from = $info + 152
    }
    $Writer.Write($Header, $from, 790586 - $from)
    $Writer.Write($Header, 336797, 332) # Transpose and DequantizeLinear
    $Writer.Write([byte[]](0x0a,0x5b,0x0a,0x06))
    $Writer.Write($hidden) # MatMul now consumes the first If output
    $Writer.Write($Header, 337189, 158) # rest of MatMul and Add
    $Writer.Write($Header, 790586, 1290654 - 790586)
}

# The decoder's model.shared.weight_merged_0_quantized is identical to the
# encoder's embed_tokens.weight_quantized. See docs/licenses/Translation.md.
function New-SharedDecoder([string]$Direction, [string]$Expected) {
    $name = 'decoder_model_merged_quantized.onnx'
    $output = Join-Path $cache "shared/$Direction"
    $null = New-Item -ItemType Directory -Force -Path $output
    $target = Join-Path $output $name
    if ((Test-Path -LiteralPath $target -PathType Leaf) -and
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $Expected) { return }

    $temporary = Join-Path $output ([guid]::NewGuid().ToString('N') + '.part')
    try {
        $source = [IO.File]::OpenRead((Join-Path $cache "$Direction/$name"))
        try {
            $stream = [IO.File]::Create($temporary)
            try {
                $writer = [IO.BinaryWriter]::new($stream)
                $header = [byte[]]::new(1290707)
                if ($source.Read($header, 0, $header.Length) -ne $header.Length) { throw 'Incomplete ONNX header.' }
                Write-SharedProjection $writer $header
                $writer.Write([byte[]](0x83,0x01))
                $writer.Write($header, 1290658, 49)
                # TensorProto.external_data (field 13) and data_location (14).
                foreach ($pair in @(@('location','encoder_model_quantized.onnx'), @('offset','302190'), @('length','33280512'))) {
                    $writer.Write([byte]106)
                    $writer.Write([byte](4 + $pair[0].Length + $pair[1].Length))
                    $writer.Write([byte]10)
                    $writer.Write([string]$pair[0])
                    $writer.Write([byte]18)
                    $writer.Write([string]$pair[1])
                }
                $writer.Write([byte[]](112,1))
                $source.Position = 1290712 + 33280512
                $source.CopyTo($stream)
            } finally { $stream.Dispose() }
        } finally { $source.Dispose() }
        if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $Expected) {
            throw "Shared decoder mismatch for $Direction"
        }
        Move-Item -LiteralPath $temporary -Destination $target -Force
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
    }
}
New-SharedDecoder 'zh-en' 'c9c587d6afbbe5cb244879319fe0aa3596fcfdd27de42564c6911e971f2fdd8d'
New-SharedDecoder 'en-zh' 'f3d2b01d93251331d3485de29393a3dad10fbd38936009e7480e7e8c5412b4c4'
