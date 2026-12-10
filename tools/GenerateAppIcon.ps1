param(
    [Parameter(Mandatory = $true)]
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

# Render at 4x and downsample once per target size. This avoids jagged curves
# and prevents Windows from having to scale one 256px image for every icon slot.
$renderScale = 4
$masterSize = 256 * $renderScale
$master = New-Object System.Drawing.Bitmap(
    $masterSize,
    $masterSize,
    [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
)
$graphics = [System.Drawing.Graphics]::FromImage($master)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
$graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$graphics.Clear([System.Drawing.Color]::Transparent)
$graphics.ScaleTransform([single]$renderScale, [single]$renderScale)

$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$path.AddArc(8, 8, 96, 96, 180, 90)
$path.AddArc(152, 8, 96, 96, 270, 90)
$path.AddArc(152, 152, 96, 96, 0, 90)
$path.AddArc(8, 152, 96, 96, 90, 90)
$path.CloseFigure()

$backgroundRect = New-Object System.Drawing.Rectangle(8, 8, 240, 240)
$background = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $backgroundRect,
    [System.Drawing.Color]::FromArgb(255, 7, 18, 39),
    [System.Drawing.Color]::FromArgb(255, 13, 35, 67),
    135
)
$graphics.FillPath($background, $path)

# Keep the outline safely inside the canvas so antialiased edge pixels are
# never clipped by the image boundary.
$outline = New-Object System.Drawing.Pen(
    [System.Drawing.Color]::FromArgb(235, 0, 150, 255),
    2.5
)
$outline.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
$graphics.DrawPath($outline, $path)

$blue = New-Object System.Drawing.Pen(
    [System.Drawing.Color]::FromArgb(255, 36, 124, 255),
    19
)
$cyan = New-Object System.Drawing.Pen(
    [System.Drawing.Color]::FromArgb(255, 0, 221, 207),
    19
)
foreach ($pen in @($blue, $cyan)) {
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
}

$bluePoints = [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF(48, 91)),
    (New-Object System.Drawing.PointF(91, 166)),
    (New-Object System.Drawing.PointF(126, 111))
)
$cyanPoints = [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF(104, 111)),
    (New-Object System.Drawing.PointF(145, 166)),
    (New-Object System.Drawing.PointF(208, 76))
)
$graphics.DrawLines($blue, $bluePoints)
$graphics.DrawLines($cyan, $cyanPoints)
$graphics.ResetTransform()

function Convert-BitmapToPngBytes {
    param([Parameter(Mandatory = $true)][System.Drawing.Bitmap]$Bitmap)

    $stream = New-Object System.IO.MemoryStream
    try {
        $Bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return ,$stream.ToArray()
    }
    finally {
        $stream.Dispose()
    }
}

$iconSizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$iconImages = New-Object System.Collections.Generic.List[object]

try {
    foreach ($size in $iconSizes) {
        $frame = New-Object System.Drawing.Bitmap(
            $size,
            $size,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
        )
        $frameGraphics = [System.Drawing.Graphics]::FromImage($frame)
        try {
            $frameGraphics.Clear([System.Drawing.Color]::Transparent)
            $frameGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $frameGraphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            $frameGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $frameGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $frameGraphics.DrawImage(
                $master,
                (New-Object System.Drawing.Rectangle(0, 0, $size, $size)),
                (New-Object System.Drawing.Rectangle(0, 0, $masterSize, $masterSize)),
                [System.Drawing.GraphicsUnit]::Pixel
            )
            $iconImages.Add([pscustomobject]@{
                Size = $size
                Bytes = (Convert-BitmapToPngBytes -Bitmap $frame)
            })
        }
        finally {
            $frameGraphics.Dispose()
            $frame.Dispose()
        }
    }

    $pngPath = Join-Path $OutputDirectory 'app-icon-256.png'
    [System.IO.File]::WriteAllBytes(
        $pngPath,
        [byte[]]($iconImages | Where-Object Size -eq 256 | Select-Object -ExpandProperty Bytes)
    )

    # ICO directory: one PNG-compressed frame for each common Windows size.
    $icoStream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter($icoStream)
    try {
        $writer.Write([UInt16]0) # reserved
        $writer.Write([UInt16]1) # ICO
        $writer.Write([UInt16]$iconImages.Count)

        $imageOffset = 6 + (16 * $iconImages.Count)
        foreach ($image in $iconImages) {
            $dimension = if ($image.Size -eq 256) { [byte]0 } else { [byte]$image.Size }
            $writer.Write($dimension)
            $writer.Write($dimension)
            $writer.Write([byte]0) # palette
            $writer.Write([byte]0) # reserved
            $writer.Write([UInt16]1) # color planes
            $writer.Write([UInt16]32) # bits per pixel
            $writer.Write([UInt32]$image.Bytes.Length)
            $writer.Write([UInt32]$imageOffset)
            $imageOffset += $image.Bytes.Length
        }

        foreach ($image in $iconImages) {
            $writer.Write([byte[]]$image.Bytes)
        }

        [System.IO.File]::WriteAllBytes(
            (Join-Path $OutputDirectory 'WinOptimizer.Brand.ico'),
            $icoStream.ToArray()
        )
    }
    finally {
        $writer.Dispose()
        $icoStream.Dispose()
    }
}
finally {
    $blue.Dispose()
    $cyan.Dispose()
    $outline.Dispose()
    $background.Dispose()
    $path.Dispose()
    $graphics.Dispose()
    $master.Dispose()
}

Write-Host "Generated antialiased PNG and multi-resolution ICO ($($iconSizes -join ', ') px)."
