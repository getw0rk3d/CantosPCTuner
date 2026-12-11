param([Parameter(Mandatory)] [string]$Path)
# Draws the app icon (a gauge on a blue rounded square) at several sizes and packs them into one .ico.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = New-Object System.Collections.ArrayList
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $rect = New-Object System.Drawing.RectangleF 0, 0, ($s - 1), ($s - 1)
    $d = [single]($s * 0.44)
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gp.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $gp.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $gp.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $gp.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $gp.CloseFigure()
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(70, 145, 255)), ([System.Drawing.Color]::FromArgb(24, 64, 170)), 45
    $g.FillPath($br, $gp)
    $pw = [single][Math]::Max(1.6, $s * 0.095)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), $pw
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $m = [single]($s * 0.22)
    $arc = New-Object System.Drawing.RectangleF $m, ([single]($m + $s * 0.05)), ([single]($s - 2 * $m)), ([single]($s - 2 * $m))
    $g.DrawArc($pen, $arc, 150, 240)
    $cx = [single]($s / 2); $cy = [single]($arc.Y + $arc.Height / 2)
    $ang = -40 * [Math]::PI / 180
    $len = ($s - 2 * $m) * 0.38
    $g.DrawLine($pen, $cx, $cy, [single]($cx + $len * [Math]::Cos($ang)), [single]($cy + $len * [Math]::Sin($ang)))
    $g.FillEllipse([System.Drawing.Brushes]::White, [single]($cx - $pw), [single]($cy - $pw), [single](2 * $pw), [single](2 * $pw))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [void]$pngs.Add(@{ Size = $s; Data = $ms.ToArray() })
}
New-Item -ItemType Directory -Force (Split-Path $Path) | Out-Null
$fs = [System.IO.File]::Create($Path)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
    $b = if ($p.Size -ge 256) { 0 } else { $p.Size }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$p.Data.Length); $bw.Write([UInt32]$offset)
    $offset += $p.Data.Length
}
foreach ($p in $pngs) { $bw.Write([byte[]]$p.Data) }
$bw.Close()
