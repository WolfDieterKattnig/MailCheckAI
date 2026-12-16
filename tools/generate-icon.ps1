# Generiert Assets/app.ico (Schild + Brief + Warn Dreieck) per GDI+
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$bmps = @()

foreach ($size in $sizes) {
    $s = [double]$size
    $bmp = [System.Drawing.Bitmap]::new([int]$s, [int]$s)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    # Hintergrund: dunkelblaues abgerundetes Quadrat
    $r = [float]($s * 0.22)
    $bgPath = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = [float]($r * 2)
    $bgPath.AddArc(0, 0, $d, $d, 180, 90)
    $bgPath.AddArc([float]($s - $d), 0, $d, $d, 270, 90)
    $bgPath.AddArc([float]($s - $d), [float]($s - $d), $d, $d, 0, 90)
    $bgPath.AddArc(0, [float]($s - $d), $d, $d, 90, 90)
    $bgPath.CloseFigure()
    $bgBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.Rectangle]::new(0, 0, [int]$s, [int]$s),
        [System.Drawing.Color]::FromArgb(255, 30, 30, 60),
        [System.Drawing.Color]::FromArgb(255, 18, 18, 36), 90)
    $g.FillPath($bgBrush, $bgPath)
    $bgBrush.Dispose(); $bgPath.Dispose()

    # Schild
    $cx = [float]($s / 2)
    $w = [float]($s * 0.52)
    $left = [float]($cx - $w / 2); $right = [float]($cx + $w / 2)
    $top = [float]($s * 0.16); $bottom = [float]($s * 0.86); $mid = [float]($s * 0.52)
    $shield = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $shield.AddLine($left, $top, $right, $top)
    $shield.AddLine($right, $top, $right, $mid)
    $shield.AddBezier($right, $mid, $right, [float]($s*0.68), [float]($cx + $w*0.28), [float]($s*0.76), $cx, $bottom)
    $shield.AddBezier($cx, $bottom, [float]($cx - $w*0.28), [float]($s*0.76), $left, [float]($s*0.68), $left, $mid)
    $shield.CloseFigure()
    $shieldBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.Rectangle]::new(0, 0, [int]$s, [int]$s),
        [System.Drawing.Color]::FromArgb(255, 92, 107, 192),
        [System.Drawing.Color]::FromArgb(255, 63, 81, 181), 45)
    $g.FillPath($shieldBrush, $shield)
    $whitePen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [float][Math]::Max(1, $s/64))
    $g.DrawPath($whitePen, $shield)
    $shieldBrush.Dispose(); $shield.Dispose()

    # Briefumschlag
    $envW = [float]($s * 0.30); $envH = [float]($s * 0.20)
    $envX = [float]($cx - $envW / 2); $envY = [float]($s * 0.36)
    $g.FillRectangle([System.Drawing.Brushes]::White, [System.Drawing.RectangleF]::new($envX, $envY, $envW, $envH))
    $bluePen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 63, 81, 181), [float][Math]::Max(1, $s/48))
    $g.DrawRectangle($bluePen, [float]$envX, [float]$envY, [float]$envW, [float]$envH)
    $g.DrawLines($bluePen, @(
        [System.Drawing.PointF]::new($envX, $envY),
        [System.Drawing.PointF]::new($cx, [float]($envY + $envH * 0.62)),
        [System.Drawing.PointF]::new($envX + $envW, $envY)
    ))
    $bluePen.Dispose()

    # Warn-Dreieck unten rechts
    $t = [float]($s * 0.30)
    $tx = [float]($s - $t - $s * 0.04); $ty = [float]($s - $t - $s * 0.04)
    $tri = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $tri.AddPolygon(@(
        [System.Drawing.PointF]::new([float]($tx + $t / 2), $ty),
        [System.Drawing.PointF]::new([float]($tx + $t), [float]($ty + $t)),
        [System.Drawing.PointF]::new($tx, [float]($ty + $t))
    ))
    $redBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 229, 57, 53))
    $g.FillPath($redBrush, $tri)
    $g.DrawPath($whitePen, $tri)
    $redBrush.Dispose(); $tri.Dispose()

    # Ausrufezeichen
    $font = [System.Drawing.Font]::new("Segoe UI", [float][Math]::Max(6, $t * 0.55), [System.Drawing.FontStyle]::Bold)
    $fmt = [System.Drawing.StringFormat]::new([System.Drawing.StringAlignment]::Center, [System.Drawing.StringAlignment]::Center)
    $g.DrawString("!", $font, [System.Drawing.Brushes]::White,
        [System.Drawing.RectangleF]::new($tx, [float]($ty + $t * 0.08), [float]$t, [float]($t * 0.9)), $fmt)
    $font.Dispose(); $fmt.Dispose()

    $whitePen.Dispose()
    $g.Dispose()
    $bmps += ,$bmp
}

# ICO-Datei aus PNG-Daten bauen
$outDir = Join-Path (Split-Path $PSScriptRoot -Parent) "src\MailCheckAI\Assets"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outFile = Join-Path $outDir "app.ico"

$pngList = @()
foreach ($img in $bmps) {
    $ms = [System.IO.MemoryStream]::new()
    $img.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngList += ,$ms.ToArray()
    $ms.Dispose()
    $img.Dispose()
}

$bw = [System.IO.BinaryWriter]::new([System.IO.MemoryStream]::new())
$bw.Write([UInt16]0)          # reserved
$bw.Write([UInt16]1)          # Typ: Icon
$bw.Write([UInt16]$pngList.Count)

$offset = 6 + 16 * $pngList.Count
for ($i = 0; $i -lt $pngList.Count; $i++) {
    $dim = $bmps.Count  # Platzhalter, wird gleich korrekt gesetzt
    $w = if ($sizes[$i] -ge 256) { [Byte]0 } else { [Byte]$sizes[$i] }
    $h = if ($sizes[$i] -ge 256) { [Byte]0 } else { [Byte]$sizes[$i] }
    $bw.Write($w)
    $bw.Write($h)
    $bw.Write([Byte]0)        # Farben
    $bw.Write([Byte]0)        # reserved
    $bw.Write([UInt16]1)      # Planes
    $bw.Write([UInt16]32)     # BPP
    $bw.Write([UInt32]$pngList[$i].Length)
    $bw.Write([UInt32]$offset)
    $offset += $pngList[$i].Length
}
foreach ($p in $pngList) { $bw.Write($p) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($outFile, $bw.BaseStream.ToArray())
$bw.Close()

Write-Host "Icon geschrieben: $outFile ($((Get-Item $outFile).Length) Bytes)"