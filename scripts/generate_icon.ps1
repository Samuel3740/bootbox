param(
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) "assets\bootbox.ico")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

function New-BootBoxBitmap {
    param([int]$Size)
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($Size * 0.06)
    $rectSize = [float]($Size - $pad * 2)
    $radius = [float]($Size * 0.22)
    $d = $radius * 2

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $d, $d, 180, 90)
    $path.AddArc($pad + $rectSize - $d, $pad, $d, $d, 270, 90)
    $path.AddArc($pad + $rectSize - $d, $pad + $rectSize - $d, $d, $d, 0, 90)
    $path.AddArc($pad, $pad + $rectSize - $d, $d, $d, 90, 90)
    $path.CloseFigure()

    # ORCA Matte Charcoal Gradient (#383838 -> #1F1F1F) with subtle #525252 border
    $rect = New-Object System.Drawing.RectangleF($pad, $pad, $rectSize, $rectSize)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 56, 56, 58),
        [System.Drawing.Color]::FromArgb(255, 28, 28, 30),
        45.0
    )
    $g.FillPath($grad, $path)

    $borderWidth = [Math]::Max(1.0, [float]($Size * 0.035))
    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 84, 84, 88), $borderWidth)
    $g.DrawPath($borderPen, $path)

    # Crisp Off-White (#EDEDED) Glyph
    $penWidth = [Math]::Max(1.6, [float]($Size * 0.075))
    $glyphPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 237, 237, 237), $penWidth)
    $glyphPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glyphPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    $cx = [float]($Size * 0.5)
    $topY = [float]($Size * 0.24)
    $midY = [float]($Size * 0.56)
    $wingX = [float]($Size * 0.16)
    $g.DrawLine($glyphPen, $cx, $topY, $cx, $midY)
    $g.DrawLine($glyphPen, $cx - $wingX, $midY - $wingX * 0.85, $cx, $midY)
    $g.DrawLine($glyphPen, $cx + $wingX, $midY - $wingX * 0.85, $cx, $midY)

    $trayLeft = [float]($Size * 0.25)
    $trayRight = [float]($Size * 0.75)
    $trayTop = [float]($Size * 0.58)
    $trayBot = [float]($Size * 0.74)
    $pts = @(
        (New-Object System.Drawing.PointF($trayLeft, $trayTop)),
        (New-Object System.Drawing.PointF($trayLeft, $trayBot)),
        (New-Object System.Drawing.PointF($trayRight, $trayBot)),
        (New-Object System.Drawing.PointF($trayRight, $trayTop))
    )
    $g.DrawLines($glyphPen, $pts)

    $glyphPen.Dispose()
    $borderPen.Dispose()
    $grad.Dispose()
    $path.Dispose()
    $g.Dispose()
    return $bmp
}

$outDir = Split-Path -Parent $OutputPath
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

$sizes = @(16, 32, 48, 64, 256)
$pngBuffers = New-Object System.Collections.Generic.List[byte[]]
foreach ($sz in $sizes) {
    $bmp = New-BootBoxBitmap -Size $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngBuffers.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($OutputPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $buf = $pngBuffers[$i]
    $wByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $bw.Write($wByte)
    $bw.Write($wByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$buf.Length)
    $bw.Write([uint32]$offset)
    $offset += $buf.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBuffers[$i])
}
$bw.Flush()
$bw.Close()
$fs.Close()

Write-Output "Generated icon: $OutputPath ($((Get-Item $OutputPath).Length) bytes)"
