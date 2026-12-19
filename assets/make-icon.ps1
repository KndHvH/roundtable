# Draws the table (three areas and the centre) and writes mesa.ico next to this script.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $plum = [Drawing.ColorTranslator]::FromHtml('#2a0b24'); $back = New-Object Drawing.SolidBrush $plum
    $g.FillEllipse($back, 0, 0, $s, $s)
    $rim = [Math]::Max(1, $s * 0.045); $d = $s - 2 * $rim
    foreach ($w in @(@('#ff8438', 150), @('#a8dcff', 270), @('#ffd447', 30))) {
        $brush = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($w[0])); $g.FillPie($brush, [single]$rim, [single]$rim, [single]$d, [single]$d, $w[1], 120)
    }
    $pen = New-Object Drawing.Pen $plum, ([single][Math]::Max(1.5, $s * 0.055)); $c = $s / 2
    foreach ($a in 30, 150, 270) { $r = $a * [Math]::PI / 180; $g.DrawLine($pen, [single]$c, [single]$c, [single]($c + [Math]::Cos($r) * $c), [single]($c + [Math]::Sin($r) * $c)) }
    $hub = $s * 0.25; $g.FillEllipse($back, [single]($c - $hub), [single]($c - $hub), [single](2 * $hub), [single](2 * $hub))
    $hub = $s * 0.18; $white = New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#fdeef7')); $g.FillEllipse($white, [single]($c - $hub), [single]($c - $hub), [single](2 * $hub), [single](2 * $hub))
    $g.Dispose(); $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $m.ToArray()
}
$file = [IO.File]::Create((Join-Path $PSScriptRoot 'mesa.ico')); $w = New-Object IO.BinaryWriter $file
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = [byte]($sizes[$i] % 256); $w.Write($n); $w.Write($n); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$at); $at += $images[$i].Length
}
foreach ($x in $images) { $w.Write([byte[]]$x) }
$w.Dispose()
if ($args[0]) { [IO.File]::WriteAllBytes($args[0], $images[-1]); [IO.File]::WriteAllBytes($args[0] + '.small.png', $images[3]) }
