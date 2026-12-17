# Render the same monochrome pixel character for the website and desktop.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
$source = Join-Path $assets 'Mark.svg'
$svg = [xml](Get-Content -LiteralPath $source -Raw -Encoding UTF8)
$viewBox = [double[]]($svg.svg.viewBox -split '\s+')
$colors = @{}
$shapes = foreach ($path in $svg.svg.path) {
    $brush = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($path.fill))
    $brush.Freeze()
    $colors[$path.id] = $brush
    $geometry = [Windows.Media.Geometry]::Parse($path.d).GetFlattenedPathGeometry()
    $geometry.Freeze()
    [pscustomobject]@{ Brush = $brush; Geometry = $geometry; Paired = $path.id -in 'eyes','feet' }
}

# Optical sizes for small tray and taskbar icons. At these sizes the
# outline would disappear in places if the two SVG contours were rounded
# independently. Keep both pupils and both feet at least one pixel wide.
$tiny = @{
    16 = @(
        '.......######...'
        '......#WWWWWW#..'
        '.....#WWWWWWW#..'
        '.....#WWWWWW#...'
        '....#WWWWWW#....'
        '...#WWWWWW#####.'
        '..#WWWWWWWWWWWW#'
        '.#WWWXWWWXWWWWW#'
        '.#WWWXWWWXWWWW#.'
        '#WWWWWWWWWWWW#..'
        '#sssWWWWWWWW#...'
        '.###WWWWWWW#....'
        '...#ssssss#.....'
        '...########.....'
        '....#W#.#W#.....'
        '....###.###.....'
    )
    20 = @(
        '....................'
        '.........#######....'
        '........#WWWWWWW#...'
        '.......#WWWWWWWW#...'
        '......#WWWWWWWW#....'
        '.....#WWWWWWWW#.....'
        '.....#WWWWWWW#......'
        '....#WWWWWWW######..'
        '...#WWWWWWWWWWWWWW#.'
        '..#WWWWXWWWWXWWWWW#.'
        '..#WWWWXWWWWXWWWW#..'
        '.#WWWWWXWWWWXWWW#...'
        '#WWWWWWWWWWWWWW#....'
        '#ssssWWWWWWWWW#.....'
        '.####WWWWWWWW#......'
        '....#WWWWWWW#.......'
        '...#ssssssss#.......'
        '....########........'
        '.....#W#.#W#........'
        '.....###.###........'
    )
    24 = @(
        '........................'
        '..........#########.....'
        '.........#WWWWWWWWW#....'
        '.........#WWWWWWWWW#....'
        '........#WWWWWWWWW#.....'
        '.......#WWWWWWWWW#......'
        '.......#WWWWWWWW#.......'
        '......#WWWWWWWW#........'
        '.....#WWWWWWWW#.........'
        '.....#WWWWWWWW########..'
        '....#WWWWWWWWWWWWWWWWW#.'
        '...#WWWWXWWWWWXWWWWWWW#.'
        '...#WWWWXWWWWWXWWWWWW#..'
        '..#WWWWWXWWWWWXWWWWW#...'
        '..#WWWWWWWWWWWWWWWW#....'
        '.#WWWWWWWWWWWWWWWW#.....'
        '.#sssssWWWWWWWWWW#......'
        '..####WWWWWWWWWW#.......'
        '.....#WWWWWWWWW#........'
        '....#sssssssss#.........'
        '.....##########.........'
        '......#W#..#W#..........'
        '......###..###..........'
        '........................'
    )
}
$palette = @{
    '#' = $colors.outline
    'W' = $colors.body
    's' = $colors.shadow
    'X' = $colors.eyes
}

function Write-LeftyVector([Windows.Media.DrawingContext]$Context, [int]$Size) {
    $scale = $Size / $viewBox[2]
    function Get-LeftyGridPoint([Windows.Point]$Point) {
        return [Windows.Point]::new(
            [Math]::Round(($Point.X-$viewBox[0])*$scale),
            [Math]::Round(($Point.Y-$viewBox[1])*$scale))
    }
    foreach ($shape in $shapes) {
        $geometry = $shape.Geometry.Clone()
        foreach ($figure in $geometry.Figures) {
            if ($shape.Paired) {
                # Snap the centers and sizes of paired rectangles separately.
                $a = $figure.StartPoint
                $b = $figure.Segments[0].Points[1]
                $w = [Math]::Round(($b.X-$a.X)*$scale)
                $h = [Math]::Round(($b.Y-$a.Y)*$scale)
                $left = [Math]::Round((($a.X+$b.X)/2-$viewBox[0])*$scale - $w/2)
                $top = [Math]::Round((($a.Y+$b.Y)/2-$viewBox[1])*$scale - $h/2)
                $Context.DrawRectangle($shape.Brush,$null,[Windows.Rect]::new($left,$top,$w,$h))
                continue
            }
            $figure.StartPoint = Get-LeftyGridPoint $figure.StartPoint
            foreach ($segment in $figure.Segments) {
                for ($i = 0; $i -lt $segment.Points.Count; $i++) {
                    $segment.Points[$i] = Get-LeftyGridPoint $segment.Points[$i]
                }
            }
        }
        if (!$shape.Paired) { $Context.DrawGeometry($shape.Brush,$null,$geometry) }
    }
}

function ConvertTo-LeftyPng([int]$Size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    [Windows.Media.RenderOptions]::SetEdgeMode($visual,[Windows.Media.EdgeMode]::Aliased)
    $context = $visual.RenderOpen()
    try {
        if ($tiny.ContainsKey($Size)) {
            for ($y = 0; $y -lt $Size; $y++) {
                $row = $tiny[$Size][$y]
                if ($row.Length -ne $Size) { throw "Invalid icon row $y at $Size px." }
                for ($x = 0; $x -lt $Size; $x++) {
                    $key = [string]$row[$x]
                    if ($key -eq '.') { continue }
                    if (!$palette.ContainsKey($key)) { throw "Unknown pixel '$key' at $Size px." }
                    $context.DrawRectangle($palette[$key],$null,[Windows.Rect]::new($x,$y,1,1))
                }
            }
        }
        else { Write-LeftyVector $context $Size }
    }
    finally { $context.Close() }
    $target = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $target.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($target))
    $buffer = [IO.MemoryStream]::new()
    try { $encoder.Save($buffer); return ,$buffer.ToArray() } finally { $buffer.Dispose() }
}

$sizes = 16,20,24,28,32,40,48,64,96,128,256
$frames = foreach ($size in $sizes) { ,(ConvertTo-LeftyPng $size) }
[IO.File]::WriteAllBytes((Join-Path $assets 'Mark.png'), $frames[-1])
[IO.File]::WriteAllBytes((Join-Path $assets 'Lefty.png'), (ConvertTo-LeftyPng 1024))
[IO.File]::Copy($source,(Join-Path $root 'site/mark.svg'),$true)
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
