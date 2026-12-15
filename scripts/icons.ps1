# Render the folded planes from their shared SVG geometry.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
$svg = [xml](Get-Content -LiteralPath (Join-Path $assets 'Mark.svg') -Raw -Encoding UTF8)
$planes = foreach ($path in $svg.svg.path) {
    $id = $path.fill.Substring(5, $path.fill.Length - 6)
    $gradient = $svg.svg.defs.linearGradient | Where-Object { $_.id -eq $id }
    $fold = [Windows.Media.LinearGradientBrush]::new()
    $fold.StartPoint = [Windows.Point]::new([double]$gradient.x1, [double]$gradient.y1)
    $fold.EndPoint = [Windows.Point]::new([double]$gradient.x2, [double]$gradient.y2)
    foreach ($stop in $gradient.stop) {
        $color = [Windows.Media.ColorConverter]::ConvertFromString($stop.'stop-color')
        $fold.GradientStops.Add([Windows.Media.GradientStop]::new($color, [double]$stop.offset))
    }
    [pscustomobject]@{ Brush = $fold; Geometry = [Windows.Media.Geometry]::Parse($path.d) }
}
function ConvertTo-LeftyPng([int]$Size, [bool]$Tile) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $ink = [Windows.Media.Brushes]::Black
    $margin = 0
    if ($Tile) {
        $brush = [Windows.Media.LinearGradientBrush]::new([Windows.Media.Color]::FromRgb(48,49,51), [Windows.Media.Color]::FromRgb(11,11,12), 90)
        $context.DrawRoundedRectangle($brush, $null, [Windows.Rect]::new(0,0,$Size,$Size), $Size*.225, $Size*.225)
        $ink = [Windows.Media.Brushes]::White
        $margin = $Size * .085
    }
    $scale = ($Size - 2*$margin) / 1280
    $context.PushTransform([Windows.Media.MatrixTransform]::new($scale,0,0,$scale,$margin,$margin))
    foreach ($plane in $planes) {
        $fill = if ($Tile -and $Size -ge 32) { $plane.Brush } else { $ink }
        $context.DrawGeometry($fill, $null, $plane.Geometry)
    }
    $context.Pop()
    $context.Close()
    $target = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $target.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($target))
    $buffer = [IO.MemoryStream]::new()
    try { $encoder.Save($buffer); return ,$buffer.ToArray() } finally { $buffer.Dispose() }
}
[IO.File]::WriteAllBytes((Join-Path $assets 'Mark.png'), (ConvertTo-LeftyPng 256 $false))
[IO.File]::WriteAllBytes((Join-Path $assets 'Lefty.png'), (ConvertTo-LeftyPng 1024 $true))
$sizes = 16,24,32,48,64,128,256
$frames = foreach ($size in $sizes) { ,(ConvertTo-LeftyPng $size $true) }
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
