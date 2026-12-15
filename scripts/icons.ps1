# Render the shared pen mark directly from its SVG path. No design tools required.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
$svg = [xml](Get-Content -LiteralPath (Join-Path $assets 'Mark.svg') -Raw -Encoding UTF8)
$mark = [Windows.Media.Geometry]::Parse($svg.svg.path.d)
function ConvertTo-LuobiPng([int]$Size, [bool]$Tile) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $ink = [Windows.Media.Brushes]::Black
    $margin = 0
    if ($Tile) {
        $brush = [Windows.Media.SolidColorBrush]::new([Windows.Media.Color]::FromRgb(30,30,30))
        $context.DrawRoundedRectangle($brush, $null, [Windows.Rect]::new(0,0,$Size,$Size), $Size*.225, $Size*.225)
        $ink = [Windows.Media.Brushes]::White
        $margin = $Size * .155
    }
    $scale = ($Size - 2*$margin) / 64
    $context.PushTransform([Windows.Media.MatrixTransform]::new($scale,0,0,$scale,$margin,$margin))
    $context.DrawGeometry($ink, $null, $mark)
    $context.Pop()
    $context.Close()
    $target = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $target.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($target))
    $buffer = [IO.MemoryStream]::new()
    try { $encoder.Save($buffer); return ,$buffer.ToArray() } finally { $buffer.Dispose() }
}
[IO.File]::WriteAllBytes((Join-Path $assets 'Mark.png'), (ConvertTo-LuobiPng 256 $false))
[IO.File]::WriteAllBytes((Join-Path $assets 'Luobi.png'), (ConvertTo-LuobiPng 1024 $true))
$sizes = 16,24,32,48,64,128,256
$frames = foreach ($size in $sizes) { ,(ConvertTo-LuobiPng $size $true) }
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16*$sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $n = [byte]($sizes[$i] % 256)
        $writer.Write([byte[]]@($n,$n,0,0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    [IO.File]::WriteAllBytes((Join-Path $root 'src/Luobi/Luobi.ico'), $stream.ToArray())
}
finally { $writer.Dispose() }
