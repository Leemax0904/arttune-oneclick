[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
# The SVG uses filled paths, so the same geometry can be rendered with WPF
# without an external graphics tool or a downloaded bitmap.
Add-Type -AssemblyName PresentationCore, WindowsBase
$resourceDir = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\src\ArtTuneOneClick\Resources'))
[xml]$svg = Get-Content -LiteralPath (Join-Path $resourceDir 'ArtTune.svg') -Raw
$paths = $svg.SelectNodes('//*[local-name()="path"]')
function Render-ArtTunePng([int]$size) {
    $visual = New-Object Windows.Media.DrawingVisual
    $drawing = $visual.RenderOpen()
    try {
        $scale = $size * 4 / 512.0
        $drawing.PushTransform((New-Object Windows.Media.ScaleTransform($scale, $scale)))
        foreach ($path in $paths) {
            $brush = New-Object Windows.Media.SolidColorBrush([Windows.Media.ColorConverter]::ConvertFromString($path.GetAttribute('fill')))
            $drawing.DrawGeometry($brush, $null, [Windows.Media.Geometry]::Parse($path.GetAttribute('d')))
        }
        $drawing.Pop()
    } finally { $drawing.Close() }
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap(($size * 4), ($size * 4), 96, 96, ([Windows.Media.PixelFormats]::Pbgra32))
    $bitmap.Render($visual)
    $resized = New-Object Windows.Media.Imaging.TransformedBitmap($bitmap, (New-Object Windows.Media.ScaleTransform(0.25, 0.25)))
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($resized))
    $stream = New-Object IO.MemoryStream
    try { $encoder.Save($stream); return ,$stream.ToArray() }
    finally { $stream.Dispose() }
}
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @($sizes | ForEach-Object { Render-ArtTunePng $_ })
$iconFile = [IO.File]::Create((Join-Path $resourceDir 'ArtTune.ico'))
$writer = New-Object IO.BinaryWriter($iconFile)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + $sizes.Count * 16
    for ($index = 0; $index -lt $sizes.Count; $index++) {
        $dimension = if ($sizes[$index] -eq 256) { 0 } else { $sizes[$index] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$index].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$index].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
} finally { $writer.Dispose(); $iconFile.Dispose() }
[IO.File]::WriteAllBytes((Join-Path $resourceDir 'ArtTune.png'), [byte[]]$frames[-1])
[IO.File]::WriteAllBytes((Join-Path $resourceDir 'ArtTune-preview.png'), (Render-ArtTunePng 512))
Write-Output 'Generated ArtTune.ico (16-256 px), ArtTune.png and ArtTune-preview.png.'
