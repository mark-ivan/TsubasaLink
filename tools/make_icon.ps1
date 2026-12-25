# make_icon.ps1 — generate app.ico (blue circle + white wing strokes,
# same design as the tray icon) with 256/48/32/16 PNG-compressed entries.
param(
    [Parameter(Mandatory = $true)][string]$Out
)

Add-Type -AssemblyName System.Drawing

function Draw-Wing([int]$size) {
    $k = $size / 32.0
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $bg = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 29, 78, 216))
    $g.FillEllipse($bg, [float](1 * $k), [float](1 * $k), [float](30 * $k), [float](30 * $k))
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [float](3.2 * $k))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($pen, 7*$k, 21*$k, 11*$k, 11*$k, 18*$k, 8*$k, 26*$k, 8*$k)
    $pen2 = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [float](2.6 * $k))
    $pen2.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen2.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($pen2, 9*$k, 25*$k, 13*$k, 17*$k, 19*$k, 14*$k, 25*$k, 14*$k)
    $g.DrawBezier($pen2, 12*$k, 27*$k, 15*$k, 22*$k, 19*$k, 20*$k, 24*$k, 20*$k)
    $g.Dispose()
    return $bmp
}

$sizes = @(256, 48, 32, 16)
$pngs = @()
foreach ($s in $sizes) {
    $bmp = Draw-Wing $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngs += , ([byte[]]$ms.ToArray())
    $ms.Dispose()
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $b = $pngs[$i]
    $w = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$w); $bw.Write([byte]$w)
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$b.Length); $bw.Write([uint32]$offset)
    $offset += $b.Length
}
foreach ($b in $pngs) { $bw.Write($b) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($Out, $out.ToArray())
Write-Output ("app.ico written: " + (Get-Item $Out).Length + " bytes")
