param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$bitmap=New-Object System.Drawing.Bitmap(256,256,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g=[System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode=[System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.CompositingQuality=[System.Drawing.Drawing2D.CompositingQuality]::HighQuality
$g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.Clear([System.Drawing.Color]::Transparent)
$p=New-Object System.Drawing.Drawing2D.GraphicsPath
$p.AddArc(8,8,96,96,180,90); $p.AddArc(152,8,96,96,270,90); $p.AddArc(152,152,96,96,0,90); $p.AddArc(8,152,96,96,90,90); $p.CloseFigure()
$rect=New-Object System.Drawing.Rectangle(8,8,240,240)
$bg=New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,[System.Drawing.Color]::FromArgb(255,7,18,39),[System.Drawing.Color]::FromArgb(255,13,35,67),135)
$g.FillPath($bg,$p)
$edge=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(230,0,150,255),3)
$g.DrawPath($edge,$p)
$blue=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,36,124,255),19)
$cyan=New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,0,221,207),19)
foreach($pen in @($blue,$cyan)){$pen.StartCap=[System.Drawing.Drawing2D.LineCap]::Round;$pen.EndCap=[System.Drawing.Drawing2D.LineCap]::Round;$pen.LineJoin=[System.Drawing.Drawing2D.LineJoin]::Round}
$g.DrawLines($blue,@((New-Object System.Drawing.PointF(48,91)),(New-Object System.Drawing.PointF(91,166)),(New-Object System.Drawing.PointF(126,111))))
$g.DrawLines($cyan,@((New-Object System.Drawing.PointF(104,111)),(New-Object System.Drawing.PointF(145,166)),(New-Object System.Drawing.PointF(208,76))))
$png=Join-Path $OutputDirectory 'app-icon-256.png'
$ico=Join-Path $OutputDirectory 'WinOptimizer.Brand.ico'
$bitmap.Save($png,[System.Drawing.Imaging.ImageFormat]::Png)
$bytes=[System.IO.File]::ReadAllBytes($png)
$ms=New-Object System.IO.MemoryStream; $w=New-Object System.IO.BinaryWriter($ms)
$w.Write([UInt16]0);$w.Write([UInt16]1);$w.Write([UInt16]1)
$w.Write([Byte]0);$w.Write([Byte]0);$w.Write([Byte]0);$w.Write([Byte]0)
$w.Write([UInt16]1);$w.Write([UInt16]32);$w.Write([UInt32]$bytes.Length);$w.Write([UInt32]22);$w.Write($bytes)
[System.IO.File]::WriteAllBytes($ico,$ms.ToArray())
$w.Dispose();$ms.Dispose();$blue.Dispose();$cyan.Dispose();$edge.Dispose();$bg.Dispose();$p.Dispose();$g.Dispose();$bitmap.Dispose()
