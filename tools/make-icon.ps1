# Generates DiskPilot.ico (256/128/64/48/32/24/16) - gradient tile with a disk-usage gauge.
param([string]$Out = "$PSScriptRoot\..\DiskPilot.ico", [string]$Preview = "")
Add-Type -AssemblyName System.Drawing

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)

    # rounded gradient tile
    $m = [single]($s * 0.04); $w = [single]($s - 2 * $m); $r = [single]($s * 0.23)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($m, $m, $d, $d, 180, 90); $path.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90); $path.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF $m, $m, $w, $w
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(255, 84, 120, 255)), ([System.Drawing.Color]::FromArgb(255, 168, 104, 255)), 45
    $g.FillPath($grad, $path)

    # gauge: faint full ring + bright 270-degree arc + centre hub
    $c = [single]($s / 2); $rad = [single]($s * 0.27); $pw = [single]([Math]::Max(1.6, $s * 0.105))
    $ring = New-Object System.Drawing.RectangleF ($c - $rad), ($c - $rad), (2 * $rad), (2 * $rad)
    $faint = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(80, 255, 255, 255)), $pw
    $g.DrawEllipse($faint, $ring)
    $white = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $pw
    $white.StartCap = 'Round'; $white.EndCap = 'Round'
    $g.DrawArc($white, $ring, -90, 250)
    $hub = [single]($s * 0.085)
    $g.FillEllipse([System.Drawing.Brushes]::White, ($c - $hub), ($c - $hub), (2 * $hub), (2 * $hub))
    $g.Dispose()
    return $bmp
}

$sizes = 256, 128, 64, 48, 32, 24, 16
$pngs = foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256 -and $Preview) { $b.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
    , $ms.ToArray()
}

# ICO container with PNG-compressed frames
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
"icon written: $Out"
