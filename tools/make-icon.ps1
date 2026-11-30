# Generates app.ico (16/24/32/48/64/256 px) with the same connector glyph the tray uses.
# Run:  pwsh -File tools/make-icon.ps1
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot '..\app.ico'
$sizes = 16, 24, 32, 48, 64, 256

function Draw-Glyph([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $size / 32.0

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(
        (New-Object System.Drawing.PointF (2.5 * $k), (7.5 * $k)),
        (New-Object System.Drawing.PointF (29.5 * $k), (7.5 * $k)),
        (New-Object System.Drawing.PointF (25.0 * $k), (23.5 * $k)),
        (New-Object System.Drawing.PointF (7.0 * $k), (23.5 * $k))
    )
    $path.AddPolygon([System.Drawing.PointF[]]$pts)
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0x1F, 0x7A, 0xE0))
    $g.FillPath($brush, $path)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), (1.6 * $k)
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawPath($pen, $path)

    $white = [System.Drawing.Brushes]::White
    for ($i = 0; $i -lt 5; $i++) { $g.FillEllipse($white, (7.4 + $i * 4.3) * $k, 11.0 * $k, 2.6 * $k, 2.6 * $k) }
    for ($i = 0; $i -lt 4; $i++) { $g.FillEllipse($white, (9.6 + $i * 4.3) * $k, 16.6 * $k, 2.6 * $k, 2.6 * $k) }

    $g.Dispose(); $pen.Dispose(); $brush.Dispose(); $path.Dispose()
    return $bmp
}

function Get-DibBytes([System.Drawing.Bitmap]$bmp) {
    # 32bpp BGRA bottom-up pixel data + 1bpp AND mask, preceded by BITMAPINFOHEADER (height doubled).
    $w = $bmp.Width; $h = $bmp.Height
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    $bw.Write([int32]40); $bw.Write([int32]$w); $bw.Write([int32]($h * 2))
    $bw.Write([int16]1); $bw.Write([int16]32); $bw.Write([int32]0)
    $bw.Write([int32]($w * $h * 4)); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([int32]0)
    for ($y = $h - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $w; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $bw.Write([byte]$c.B); $bw.Write([byte]$c.G); $bw.Write([byte]$c.R); $bw.Write([byte]$c.A)
        }
    }
    $maskStride = [int][math]::Ceiling($w / 32.0) * 4
    $mask = New-Object byte[] ($maskStride * $h)   # all zero: fully opaque via alpha channel
    $bw.Write($mask)
    $bw.Flush()
    return ,[byte[]]$ms.ToArray()
}

$images = @(foreach ($s in $sizes) {
    $b = Draw-Glyph $s
    $data = [byte[]](Get-DibBytes $b)
    $b.Dispose()
    [pscustomobject]@{ Size = $s; Data = $data }
    Write-Host "  $s px: $($data.Length) bytes"
})

$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([int16]0); $bw.Write([int16]1); $bw.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([int16]1); $bw.Write([int16]32)
    $bw.Write([int32]$img.Data.Length); $bw.Write([int32]$offset)
    $offset += $img.Data.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img.Data) }
$bw.Flush(); $fs.Close()
Write-Host "Wrote $out ($((Get-Item $out).Length) bytes)"
