$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$size, [string]$variant) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($size * 0.045)
    $radius = [float]($size * 0.24)
    $rect = New-RoundedPath $pad $pad ($size - $pad * 2) ($size - $pad * 2) $radius

    if ($variant -eq 'app') {
        $c1 = [System.Drawing.Color]::FromArgb(255, 109, 94, 248)
        $c2 = [System.Drawing.Color]::FromArgb(255, 34, 211, 238)
        $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.PointF(0, 0)),
            (New-Object System.Drawing.PointF($size, $size)), $c1, $c2)
        $g.FillPath($brush, $rect)
        $brush.Dispose()
        $glyphColor = [System.Drawing.Color]::White
    } else {
        $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 13, 18, 30))
        $g.FillPath($bg, $rect)
        $bg.Dispose()
        $penW = [float][Math]::Max(1.0, $size * 0.045)
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 34, 211, 238), $penW)
        $g.DrawPath($pen, $rect)
        $pen.Dispose()
        $glyphColor = [System.Drawing.Color]::FromArgb(255, 124, 232, 255)
    }

    if ($size -ge 48) {
        $inner = [float]($size * 0.14)
        $innerRect = New-RoundedPath $inner $inner ($size - $inner * 2) ($size - $inner * 2) ([float]($size * 0.19))
        $overlay = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(38, 0, 0, 0))
        $g.FillPath($overlay, $innerRect)
        $overlay.Dispose()
        $innerRect.Dispose()
    }

    $fontSize = [float]($size * 0.38)
    $font = New-Object System.Drawing.Font('Consolas', $fontSize, ([System.Drawing.FontStyle]::Bold), [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $fmt.LineAlignment = [System.Drawing.StringAlignment]::Center

    $shadow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(70, 0, 0, 0))
    $shadowRect = New-Object System.Drawing.RectangleF(0, [float]($size * 0.035), $size, $size)
    $g.DrawString('>_', $font, $shadow, $shadowRect, $fmt)
    $shadow.Dispose()

    $textBrush = New-Object System.Drawing.SolidBrush($glyphColor)
    $textRect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $g.DrawString('>_', $font, $textBrush, $textRect, $fmt)
    $textBrush.Dispose()

    $font.Dispose()
    $fmt.Dispose()
    $rect.Dispose()
    $g.Dispose()
    return $bmp
}

function Save-Ico([string]$path, [string]$variant) {
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $images = @()
    foreach ($s in $sizes) {
        $bmp = New-IconBitmap $s $variant
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        $images += [pscustomobject]@{ Size = $s; Data = $ms.ToArray() }
        $ms.Dispose()
    }

    $fs = [System.IO.File]::Create($path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$images.Count)
    $offset = 6 + (16 * $images.Count)
    foreach ($img in $images) {
        $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
        $bw.Write([Byte]$dim)
        $bw.Write([Byte]$dim)
        $bw.Write([Byte]0)
        $bw.Write([Byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$img.Data.Length)
        $bw.Write([UInt32]$offset)
        $offset += $img.Data.Length
    }
    foreach ($img in $images) { $bw.Write($img.Data) }
    $bw.Dispose()
    $fs.Dispose()
}

Save-Ico (Join-Path $assets 'app.ico') 'app'
Save-Ico (Join-Path $assets 'script.ico') 'script'
Write-Host "Icons written to $assets"
