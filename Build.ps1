$ErrorActionPreference = 'Stop'
$base = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $base 'WPF'
$compiler = Join-Path $base 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows .NET Framework C# compiler is unavailable.' }
$src = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
$exe = Join-Path $PSScriptRoot 'MANTELLO.exe'
# 样式表内嵌，分发时只需要 MANTELLO.exe。
$resource = @("/resource:$PSScriptRoot\Theme.xaml,Mantello.Theme.xaml")
foreach ($name in @('Studio.png','Dial.png')) {
    $asset = Join-Path $PSScriptRoot "media\$name"
    $resource += "/resource:$asset,Mantello.$name"
}
$images = @(Get-ChildItem (Join-Path $PSScriptRoot 'art\*.png'))
if ($images.Count -ne 17) { throw 'Incomplete R2 artwork' }
foreach ($image in $images) { $resource += "/resource:$($image.FullName),$($image.Name)" }
$sponsor = Join-Path $PSScriptRoot 'sponsor.jpg'
if (-not (Test-Path -LiteralPath $sponsor -PathType Leaf)) { throw 'Sponsor image missing.' }
$resource += "/resource:$sponsor,AuroraLite.Sponsor"
$gallery = Join-Path $PSScriptRoot 'DARKMAMIA.png'
if (-not (Test-Path -LiteralPath $gallery -PathType Leaf)) { throw 'DARKMAMIA image missing.' }
$resource += "/resource:$gallery,AuroraLite.DARKMAMIA"
# Build a multi-resolution icon for Explorer, the taskbar and the WPF shell.
Add-Type -AssemblyName System.Drawing
$iconPath = Join-Path $PSScriptRoot 'Cape.ico'
# Source of the M is the monogram used in the film.
$cape = [Drawing.Bitmap]::new(512,512)
$canvas = [Drawing.Graphics]::FromImage($cape)
$face = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,87),[Drawing.Point]::new(0,414),[Drawing.Color]::White,[Drawing.Color]::FromArgb(163,171,183))
try {
    $canvas.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $poly=[Drawing.PointF[]]@(
        @(0,100),@(32,0),@(54,0),@(80,51),@(106,0),@(128,0),@(160,100),@(134,100),@(114,39),@(86,94),@(74,94),@(46,39),@(26,100) |
            ForEach-Object { [Drawing.PointF]::new(16+3*$_[0],94+3*$_[1]) }
    )
    $canvas.TranslateTransform(0,23)
    $canvas.FillPolygon([Drawing.Brushes]::Crimson,$poly)
    $canvas.ResetTransform()
    $canvas.FillPolygon($face,$poly)
} finally { $canvas.Dispose(); $face.Dispose() }
$output = [IO.BinaryWriter]::new([IO.File]::Create($iconPath))
try {
    $sizes = @(16,20,24,32,40,48,64,96,128,256)
    $output.Write([uint16]0)
    $output.Write([uint16]1)
    $output.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $bitmap = [Drawing.Bitmap]::new($size,$size)
        $g = [Drawing.Graphics]::FromImage($bitmap)
        $stream = [IO.MemoryStream]::new()
        try {
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
            $g.DrawImage($cape,0,0,$size,$size)
            $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
            $output.Write([byte]($size % 256))
            $output.Write([byte]($size % 256))
            $output.Write([uint16]0)
            $output.Write([uint16]1)
            $output.Write([uint16]32)
            $output.Write([int]$stream.Length)
            $output.Write([int]$offset)
            $next = $output.BaseStream.Position
            $output.BaseStream.Position = $offset
            $output.Write($stream.ToArray())
            $offset = $output.BaseStream.Position
            $output.BaseStream.Position = $next
        } finally { $stream.Dispose(); $g.Dispose(); $bitmap.Dispose() }
    }
} finally { $output.Dispose(); $cape.Dispose() }
$resource += "/win32icon:$iconPath"
$resource += "/resource:$iconPath,AuroraLite.Cape"
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$exe" "/reference:$wpf\WindowsBase.dll" "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\PresentationFramework.dll" "/reference:$base\System.Xaml.dll" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll $resource $src
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$result = Start-Process -FilePath $exe -ArgumentList '--self-test' -PassThru -Wait -WindowStyle Hidden
if ($result.ExitCode -ne 0) { throw 'Self-test failed.' }
Write-Output "Built and checked: $exe"

