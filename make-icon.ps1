# Generates a crisp multi-resolution (16, 32, 48, 256) PNG-encoded Windows .ico file
param(
    [string]$OutPath = (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'assets\MatrixWallpaper.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $OutPath
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }

function New-MatrixIconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.Clear([System.Drawing.Color]::Transparent)

        $pad = [math]::Max(1, [int]($size * 0.05))
        $rad = [math]::Max(2, [int]($size * 0.18))
        $w = [int]($size - $pad * 2)
        $rect = [System.Drawing.Rectangle]::new($pad, $pad, $w, $w)

        # Rounded obsidian tile
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $d = $rad * 2
        $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
        $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
        $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
        $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
        $path.CloseFigure()

        $bgBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            $rect,
            [System.Drawing.Color]::FromArgb(255, 6, 16, 12),
            [System.Drawing.Color]::FromArgb(255, 14, 4, 16),
            [single]45.0
        )
        $g.FillPath($bgBrush, $path)

        # Subtle neon green/magenta gradient border
        $borderBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
            $rect,
            [System.Drawing.Color]::FromArgb(255, 0, 240, 88),
            [System.Drawing.Color]::FromArgb(255, 255, 36, 218),
            [single]45.0
        )
        $penWidth = [single]([math]::Max(1.5, $size * 0.055))
        $borderPen = [System.Drawing.Pen]::new($borderBrush, $penWidth)
        $g.DrawPath($borderPen, $path)

        # Glowing green 'M' on left/center + falling magenta/green droplets on right
        $fontSize = [single]($size * 0.56)
        $font = New-Object System.Drawing.Font('Consolas', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $glowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(95, 0, 255, 95))
        $greenBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 25, 255, 105))
        $mx = [single]($size * 0.08)
        $my = [single]($size * 0.19)
        if ($size -ge 32) {
            $g.DrawString('M', $font, $glowBrush, $mx - 1, $my)
            $g.DrawString('M', $font, $glowBrush, $mx + 1, $my)
            $g.DrawString('M', $font, $glowBrush, $mx, $my - 1)
            $g.DrawString('M', $font, $glowBrush, $mx, $my + 1)
        }
        $g.DrawString('M', $font, $greenBrush, $mx, $my)

        # Vertical neon magenta/white rain trail on the right
        $dx = [single]($size * 0.70)
        $dw = [math]::Max(2.0, [single]($size * 0.13))
        $dh = [math]::Max(2.0, [single]($size * 0.11))
        $gap = [single]($size * 0.16)
        $y0 = [single]($size * 0.18)

        $drops = @(
            [System.Drawing.Color]::FromArgb(145, 210, 0, 175),
            [System.Drawing.Color]::FromArgb(220, 255, 26, 215),
            [System.Drawing.Color]::FromArgb(255, 255, 110, 238),
            [System.Drawing.Color]::FromArgb(255, 245, 255, 250)
        )
        for ($i = 0; $i -lt $drops.Length; $i++) {
            $br = New-Object System.Drawing.SolidBrush($drops[$i])
            $g.FillRectangle($br, $dx, $y0 + $i * $gap, $dw, $dh)
            $br.Dispose()
        }

        $font.Dispose(); $glowBrush.Dispose(); $greenBrush.Dispose()
        $borderPen.Dispose(); $borderBrush.Dispose(); $bgBrush.Dispose(); $path.Dispose()
    }
    finally {
        $g.Dispose()
    }
    return $bmp
}

$sizes = @(16, 32, 48, 256)
$pngDatas = New-Object System.Collections.Generic.List[byte[]]

foreach ($s in $sizes) {
    $bmp = New-MatrixIconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngDatas.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

# Write standard ICO container with PNG entries (supported on Windows Vista/7/10/11)
$fs = [System.IO.File]::Create($OutPath)
$bw = New-Object System.IO.BinaryWriter($fs)
try {
    $bw.Write([UInt16]0)                  # Reserved
    $bw.Write([UInt16]1)                  # Type = Icon
    $bw.Write([UInt16]$sizes.Length)      # Image count

    $offset = 6 + (16 * $sizes.Length)
    for ($i = 0; $i -lt $sizes.Length; $i++) {
        $s = $sizes[$i]
        $data = $pngDatas[$i]
        $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
        $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
        $bw.Write([byte]0)                # Color palette
        $bw.Write([byte]0)                # Reserved
        $bw.Write([UInt16]1)              # Color planes
        $bw.Write([UInt16]32)             # Bits per pixel
        $bw.Write([UInt32]$data.Length)   # Byte size
        $bw.Write([UInt32]$offset)        # File offset
        $offset += $data.Length
    }

    foreach ($data in $pngDatas) {
        $bw.Write($data)
    }
}
finally {
    $bw.Dispose()
    $fs.Dispose()
}

Write-Host "Icon generated: $OutPath ($((Get-Item $OutPath).Length) bytes)" -ForegroundColor Green
