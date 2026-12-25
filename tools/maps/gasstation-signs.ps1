# Draws the gas station's signs and labels (PNG) into UnityProject/Assets/SanguineMaps/GasStation/Source/Signs (git-ignored).
# The brand is made up: "LAST STOP". Run by fetch-gasstation.ps1, or on its own after changing a sign.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'UnityProject\Assets\SanguineMaps\GasStation\Source\Signs'
New-Item -ItemType Directory -Force $out | Out-Null
$rng = New-Object System.Random 1234

function C([int]$r, [int]$g, [int]$b, [int]$a = 255) { [System.Drawing.Color]::FromArgb($a, $r, $g, $b) }
function New-Canvas([int]$w, [int]$h, $bg) {
    $b = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear($bg)
    return , @($b, $g)
}
function Save($c, [string]$name) { $c[1].Dispose(); $c[0].Save((Join-Path $out $name), [System.Drawing.Imaging.ImageFormat]::Png); $c[0].Dispose() }
function Style([string]$s) {
    $st = [System.Drawing.FontStyle]::Regular
    if ($s -match 'b') { $st = $st -bor [System.Drawing.FontStyle]::Bold }
    if ($s -match 'i') { $st = $st -bor [System.Drawing.FontStyle]::Italic }
    return $st
}
# text filled and optionally outlined, fitted into a box (shrunk to fit its width)
function Text($g, [string]$s, [string]$font, [float]$size, [string]$style, $fill, [float]$x, [float]$y, [float]$w, [float]$h, $outline = $null, [float]$pen = 0, [string]$align = 'Center') {
    $fam = New-Object System.Drawing.FontFamily $font
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::$align
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $sf.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap
    $sf.Trimming = [System.Drawing.StringTrimming]::None
    $st = Style $style
    for ($k = 0; $k -lt 12; $k++) {
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $p.AddString($s, $fam, [int]$st, $size, (New-Object System.Drawing.RectangleF(-10000, $y, 30000, $h)), $sf)
        $bw = $p.GetBounds().Width
        if ($bw -le $w * 0.96 -or $bw -eq 0) { break }
        $p.Dispose(); $size *= 0.92
    }
    $p.Dispose()
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddString($s, $fam, [int]$st, $size, (New-Object System.Drawing.RectangleF($x, $y, $w, $h)), $sf)
    if ($outline -ne $null -and $pen -gt 0) {
        $pn = New-Object System.Drawing.Pen($outline, $pen)
        $pn.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
        $g.DrawPath($pn, $p); $pn.Dispose()
    }
    $br = New-Object System.Drawing.SolidBrush($fill)
    $g.FillPath($br, $p); $br.Dispose(); $p.Dispose(); $fam.Dispose(); $sf.Dispose()
}
function Rect($g, $col, [float]$x, [float]$y, [float]$w, [float]$h) { $br = New-Object System.Drawing.SolidBrush($col); $g.FillRectangle($br, $x, $y, $w, $h); $br.Dispose() }
function RRect($g, $col, [float]$x, [float]$y, [float]$w, [float]$h, [float]$r, $pen = $null, [float]$pw = 0) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure()
    if ($col -ne $null) { $br = New-Object System.Drawing.SolidBrush($col); $g.FillPath($br, $p); $br.Dispose() }
    if ($pen -ne $null) { $pn = New-Object System.Drawing.Pen($pen, $pw); $g.DrawPath($pn, $p); $pn.Dispose() }
    $p.Dispose()
}
# seven-segment digits ('.' a dot): lit segments `on`, unlit `off` (null = not drawn)
$segs = @{ '0' = 'abcdef'; '1' = 'bc'; '2' = 'abged'; '3' = 'abgcd'; '4' = 'fgbc'; '5' = 'afgcd'; '6' = 'afgedc'; '7' = 'abc'; '8' = 'abcdefg'; '9' = 'abcdfg'; ' ' = '' }
function Seg7($g, [string]$s, [float]$x, [float]$y, [float]$dw, [float]$dh, $on, $off) {
    $t = $dw * 0.17; $sk = $dw * 0.12
    foreach ($ch in $s.ToCharArray()) {
        if ($ch -eq '.') {
            $br = New-Object System.Drawing.SolidBrush($on); $g.FillEllipse($br, $x - $dw * 0.08, $y + $dh - $t * 1.1, $t * 1.2, $t * 1.2); $br.Dispose()
            $x += $dw * 0.25; continue
        }
        $lit = $segs["$ch"]
        $pts = @{
            'a' = @(@(0.12, 0), @(0.88, 0), @(0.76, 1), @(0.24, 1)); 'd' = @(@(0.24, 9), @(0.76, 9), @(0.88, 10), @(0.12, 10))
            'g' = @(@(0.2, 4.5), @(0.8, 4.5), @(0.88, 5), @(0.8, 5.5), @(0.2, 5.5), @(0.12, 5))
            'f' = @(@(0, 0.15), @(0.17, 1.05), @(0.17, 4.45), @(0, 4.9)); 'b' = @(@(1, 0.15), @(0.83, 1.05), @(0.83, 4.45), @(1, 4.9))
            'e' = @(@(0, 5.1), @(0.17, 5.55), @(0.17, 8.95), @(0, 9.85)); 'c' = @(@(1, 5.1), @(0.83, 5.55), @(0.83, 8.95), @(1, 9.85))
        }
        foreach ($k in 'a', 'b', 'c', 'd', 'e', 'f', 'g') {
            $isOn = $lit.Contains($k)
            if (-not $isOn -and $off -eq $null) { continue }
            $poly = foreach ($q in $pts[$k]) {
                $py = $y + $q[1] / 10 * $dh
                New-Object System.Drawing.PointF(($x + $q[0] * $dw * 0.8 + $sk * (1 - $q[1] / 10)), $py)
            }
            $br = New-Object System.Drawing.SolidBrush($(if ($isOn) { $on } else { $off }))
            $g.FillPolygon($br, [System.Drawing.PointF[]]$poly); $br.Dispose()
        }
        $x += $dw
    }
}

$red = C 206 22 28; $darkRed = C 110 8 12; $white = C 246 246 242; $navy = C 16 20 34

# 1. canopy logo panel (backlit)
$c = New-Canvas 1024 256 $white
Rect $c[1] $red 0 196 1024 60
Text $c[1] 'LAST STOP' 'Arial Black' 150 'bi' $red 20 6 984 190 $darkRed 6
Text $c[1] 'FUEL  *  FOOD  *  OPEN LATE' 'Arial' 44 'b' $white 20 198 984 56
Save $c 'logo.png'

# 2. store sign: channel letters (alpha), red and white
$c = New-Canvas 2048 256 (C 0 0 0 0)
Text $c[1] 'LAST STOP' 'Arial Black' 190 'bi' $red 0 10 1150 236 (C 255 255 255) 10
Text $c[1] 'FOOD MART' 'Arial Black' 170 'b' $white 1150 18 898 220 (C 60 60 70) 8
Save $c 'storesign.png'

# 3. price sign (pylon)
$c = New-Canvas 512 1024 $navy
$g = $c[1]
Rect $g $red 0 0 512 300
Rect $g $white 0 292 512 8
Text $g 'LAST' 'Arial Black' 140 'bi' $white 0 10 512 140 $darkRed 6
Text $g 'STOP' 'Arial Black' 140 'bi' $white 0 140 512 140 $darkRed 6
$rows = @(@('REGULAR', '87', '3.49', 'r'), @('PLUS', '89', '3.79', 'r'), @('DIESEL', '', '4.09', 'g'))
for ($i = 0; $i -lt 3; $i++) {
    $y0 = 316 + $i * 232
    Rect $g (C 6 8 14) 16 $y0 480 216
    Text $g $rows[$i][0] 'Arial' 40 'b' $white 26 ($y0 + 6) 300 50 $null 0 'Near'
    if ($rows[$i][1] -ne '') { RRect $g (C 230 190 40) 380 ($y0 + 10) 96 44 6; Text $g $rows[$i][1] 'Arial Black' 36 'b' (C 20 20 20) 380 ($y0 + 10) 96 44 }
    $on = if ($rows[$i][3] -eq 'g') { C 80 255 110 } else { C 255 46 34 }
    $off = if ($rows[$i][3] -eq 'g') { C 14 34 18 } else { C 40 10 9 }
    Seg7 $g $rows[$i][2] 40 ($y0 + 66) 108 138 $on $off
    Seg7 $g '9' 410 ($y0 + 66) 54 70 $on $off
    Rect $g $on 414 ($y0 + 148) 10 4; Rect $g $on 424 ($y0 + 138) 4 24; Rect $g $on 434 ($y0 + 150) 40 4
    Text $g '10' 'Arial' 28 'b' $on 430 ($y0 + 156) 50 36
}
Save $c 'pricesign.png'
# its glow: only the lit parts
$c = New-Canvas 512 1024 (C 0 0 0)
$g = $c[1]
Rect $g (C 120 18 18) 0 0 512 292
Text $g 'LAST' 'Arial Black' 140 'bi' (C 255 255 255) 0 10 512 140
Text $g 'STOP' 'Arial Black' 140 'bi' (C 255 255 255) 0 140 512 140
for ($i = 0; $i -lt 3; $i++) {
    $y0 = 316 + $i * 232
    $on = if ($rows[$i][3] -eq 'g') { C 80 255 110 } else { C 255 46 34 }
    Text $g $rows[$i][0] 'Arial' 40 'b' (C 150 150 150) 26 ($y0 + 6) 300 50 $null 0 'Near'
    Seg7 $g $rows[$i][2] 40 ($y0 + 66) 108 138 $on $null
    Seg7 $g '9' 410 ($y0 + 66) 54 70 $on $null
}
Save $c 'pricesign_glow.png'

# 4. pump face (and its glow)
foreach ($glow in $false, $true) {
    $c = New-Canvas 512 1024 $(if ($glow) { C 0 0 0 } else { C 214 216 218 })
    $g = $c[1]
    if (-not $glow) {
        Rect $g $red 0 0 512 130; Text $g 'LAST STOP' 'Arial Black' 80 'bi' $white 10 10 492 110 $darkRed 4
        Rect $g (C 30 32 36) 40 150 432 260
        Rect $g (C 150 168 138) 60 170 392 220
        Text $g 'SALE  $' 'Arial' 26 'b' (C 40 46 38) 70 176 200 30 $null 0 'Near'
        Seg7 $g '  0.00' 110 208 52 70 (C 30 36 28) (C 136 152 126)
        Text $g 'GALLONS' 'Arial' 26 'b' (C 40 46 38) 70 290 200 30 $null 0 'Near'
        Seg7 $g ' 0.000' 110 322 52 56 (C 30 36 28) (C 136 152 126)
        Rect $g (C 40 42 46) 40 430 432 140
        for ($k = 0; $k -lt 12; $k++) { RRect $g (C 150 152 156) (70 + ($k % 3) * 46) (448 + [math]::Floor($k / 3) * 28) 38 22 4 }
        Rect $g (C 10 10 12) 260 456 180 16; Text $g 'PAY AT PUMP' 'Arial' 26 'b' (C 230 230 230) 230 490 240 60
        $grades = @(@('87', 'REGULAR', (C 30 90 200)), @('89', 'PLUS', (C 30 150 70)), @('93', 'PREMIUM', (C 200 30 36)))
        for ($k = 0; $k -lt 3; $k++) {
            $x0 = 40 + $k * 148
            RRect $g $grades[$k][2] $x0 594 136 170 10 (C 20 20 20) 3
            Text $g $grades[$k][0] 'Arial Black' 70 'b' $white $x0 600 136 96
            Text $g $grades[$k][1] 'Arial' 26 'b' $white $x0 694 136 50
        }
        Rect $g (C 190 192 196) 0 790 512 234
        for ($k = 0; $k -lt 7; $k++) { Rect $g (C 150 152 156) 60 (820 + $k * 14) 392 5 }
        Rect $g (C 250 210 30) 120 930 272 70; Text $g 'NO SMOKING - STOP ENGINE' 'Arial' 26 'b' (C 20 20 20) 120 930 272 70
        Save $c 'pump.png'
    }
    else {
        Rect $g (C 90 14 14) 0 0 512 130; Text $g 'LAST STOP' 'Arial Black' 80 'bi' (C 255 255 255) 10 10 492 110
        Rect $g (C 70 92 64) 60 170 392 220
        Rect $g (C 60 60 60) 260 456 180 16
        $grades = @((C 30 90 200), (C 30 150 70), (C 200 30 36))
        for ($k = 0; $k -lt 3; $k++) { RRect $g $grades[$k] (40 + $k * 148) 594 136 170 10 }
        Save $c 'pump_glow.png'
    }
}

# 5. OPEN neon (alpha)
$c = New-Canvas 512 256 (C 0 0 0 0)
$g = $c[1]
$fam = New-Object System.Drawing.FontFamily 'Arial'
$p = New-Object System.Drawing.Drawing2D.GraphicsPath
$sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
$p.AddString('OPEN', $fam, [int](Style 'b'), 150, (New-Object System.Drawing.RectangleF(0, 20, 512, 216)), $sf)
foreach ($w in @(@(16, (C 255 40 50 120)), @(9, (C 255 70 70)), @(4, (C 255 210 200)))) { $pn = New-Object System.Drawing.Pen($w[1], $w[0]); $pn.LineJoin = 'Round'; $g.DrawPath($pn, $p); $pn.Dispose() }
foreach ($w in @(@(14, (C 40 90 255 120)), @(8, (C 70 120 255)), @(3, (C 200 220 255)))) { $pn = New-Object System.Drawing.Pen($w[1], $w[0]); RRect $g $null 14 14 484 228 30 $w[1] $w[0]; $pn.Dispose() }
$p.Dispose(); $fam.Dispose()
Save $c 'open.png'

# 6. ICE merchandiser front
$c = New-Canvas 512 256 (C 18 86 176)
Text $c[1] 'ICE' 'Arial Black' 190 'b' (C 240 250 255) 0 0 512 200 (C 120 200 255) 8
Text $c[1] 'BAGGED ICE  -  10 LB' 'Arial' 30 'b' (C 220 240 255) 0 196 512 56
Save $c 'ice.png'

# 7. propane cage sign
$c = New-Canvas 512 160 $white
Rect $c[1] $red 0 0 512 92
Text $c[1] 'PROPANE EXCHANGE' 'Arial Black' 56 'b' $white 6 4 500 86
Text $c[1] 'FLAMMABLE GAS - ASK INSIDE' 'Arial' 34 'b' (C 30 30 30) 6 96 500 60
Save $c 'propane.png'

# 8. posters for the windows
$c = New-Canvas 512 768 (C 20 110 190)
Text $c[1] 'ICE COLD' 'Arial Black' 110 'bi' $white 10 20 492 150 (C 10 50 100) 6
Text $c[1] 'DRINKS' 'Arial Black' 120 'bi' $white 10 160 492 150 (C 10 50 100) 6
RRect $c[1] (C 250 210 30) 60 360 392 300 30
Text $c[1] '2 FOR' 'Arial Black' 80 'b' (C 30 20 10) 60 370 392 110
Text $c[1] '$3' 'Arial Black' 170 'b' $red 60 470 392 180
Save $c 'poster1.png'
$c = New-Canvas 512 768 (C 250 200 40)
Text $c[1] 'HOT' 'Arial Black' 150 'bi' $red 10 20 492 170 $darkRed 4
Text $c[1] 'DOGS' 'Arial Black' 150 'bi' $red 10 180 492 170 $darkRed 4
RRect $c[1] (C 120 50 20) 70 400 372 90 45
RRect $c[1] (C 200 60 40) 90 410 332 70 35
Text $c[1] '99c' 'Arial Black' 150 'b' (C 30 20 10) 10 520 492 220
Save $c 'poster2.png'
$c = New-Canvas 512 512 $white
Text $c[1] 'WE CARD' 'Arial Black' 110 'b' $red 10 30 492 150
Text $c[1] 'UNDER 21?' 'Arial' 70 'b' (C 30 30 30) 10 190 492 110
Text $c[1] 'NO SALE.' 'Arial Black' 90 'b' (C 30 30 30) 10 310 492 150
Save $c 'poster3.png'
$c = New-Canvas 256 256 (C 200 26 30)
Text $c[1] 'OPEN' 'Arial Black' 80 'b' $white 0 10 256 100
Text $c[1] '24 HRS' 'Arial Black' 70 'b' $white 0 110 256 110
Save $c 'hours.png'

# 9. small signs
$c = New-Canvas 256 256 $white
$pn = New-Object System.Drawing.Pen($red, 18); $c[1].DrawEllipse($pn, 28, 18, 200, 200)
Rect $c[1] (C 40 40 40) 70 108 110 22; Rect $c[1] (C 220 120 40) 180 108 16 22
$c[1].DrawLine($pn, 60, 50, 196, 186); $pn.Dispose()
Text $c[1] 'NO SMOKING' 'Arial Black' 30 'b' (C 30 30 30) 0 214 256 42
Save $c 'nosmoking.png'
$c = New-Canvas 256 96 (C 10 10 10)
Text $c[1] 'EXIT' 'Arial Black' 70 'b' (C 255 40 30) 0 0 256 96
Save $c 'exit.png'

# 10. products: 8 x 8 fronts of boxes, bags, cans (made-up brands)
$words = 'CRUNCH', 'BOLT', 'SNAX', 'ZING', 'FROSTY', 'CHEWS', 'JERKY', 'MEGA', 'POP!', 'SPARK', 'BLAZE', 'CHIPZ', 'KRISP', 'GULP', 'TANGO', 'VOLT', 'RUSH', 'NUTZ', 'MINTS', 'GUMMY', 'CHOCO', 'SALTY', 'FIZZ', 'BRISK', 'HOWL', 'TORQ', 'DUNE', 'ROCKET'
$c = New-Canvas 1024 1024 $white
$g = $c[1]
for ($j = 0; $j -lt 8; $j++) {
    for ($i = 0; $i -lt 8; $i++) {
        $x0 = $i * 128; $y0 = $j * 128
        $hue = $rng.NextDouble()
        $r0 = [int](127 + 120 * [math]::Cos(6.283 * $hue)); $g0 = [int](127 + 120 * [math]::Cos(6.283 * ($hue - 0.333))); $b0 = [int](127 + 120 * [math]::Cos(6.283 * ($hue - 0.667)))
        $bg = C ([math]::Max(10, $r0)) ([math]::Max(10, $g0)) ([math]::Max(10, $b0))
        Rect $g $bg ($x0 + 2) ($y0 + 2) 124 124
        $k = $rng.Next(4)
        $acc = if ($rng.NextDouble() -lt 0.5) { $white } else { C 250 220 40 }
        if ($k -eq 0) { Rect $g $acc ($x0 + 2) ($y0 + 74) 124 18 }
        elseif ($k -eq 1) { $br = New-Object System.Drawing.SolidBrush($acc); $g.FillEllipse($br, $x0 + 30, $y0 + 56, 68, 68); $br.Dispose() }
        elseif ($k -eq 2) { $br = New-Object System.Drawing.SolidBrush((C 20 20 24)); $g.FillPolygon($br, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($x0 + 2), ($y0 + 126))), (New-Object System.Drawing.PointF(($x0 + 126), ($y0 + 60))), (New-Object System.Drawing.PointF(($x0 + 126), ($y0 + 126))))); $br.Dispose() }
        $word = $words[$rng.Next($words.Count)]
        Text $g $word 'Arial Black' 34 'bi' $(if ($k -eq 1) { C 20 20 20 } else { $white }) ($x0 + 4) ($y0 + 8) 120 56 (C 0 0 0) 2
    }
}
Save $c 'products.png'

# 10b. neon signs (alpha): a tube of light, its glow round it, fitted into the box
function Neon($g, [string]$s, [string]$font, [string]$style, $col, [float]$x, [float]$y, [float]$w, [float]$h, [float]$tube = 9) {
    $fam = New-Object System.Drawing.FontFamily $font
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Near'; $sf.LineAlignment = 'Near'
    $p.AddString($s, $fam, [int](Style $style), 200, (New-Object System.Drawing.PointF(0, 0)), $sf)
    $bd = $p.GetBounds()
    $k = [Math]::Min(($w - 4 * $tube) / $bd.Width, ($h - 4 * $tube) / $bd.Height)
    $m = New-Object System.Drawing.Drawing2D.Matrix
    $m.Translate($x + ($w - $bd.Width * $k) / 2, $y + ($h - $bd.Height * $k) / 2)
    $m.Scale($k, $k); $m.Translate(-$bd.X, -$bd.Y)
    $p.Transform($m)
    NeonPath $g $p $col $tube
    $p.Dispose(); $fam.Dispose(); $m.Dispose()
}
function NeonPath($g, $p, $col, [float]$tube) {
    $r = $col.R; $gg = $col.G; $b = $col.B
    $core = C ([Math]::Min(255, $r + 150)) ([Math]::Min(255, $gg + 150)) ([Math]::Min(255, $b + 150))
    foreach ($w in @(@(($tube * 2.6), (C $r $gg $b 70)), @(($tube * 1.7), (C $r $gg $b 140)), @($tube, (C $r $gg $b)), @(($tube * 0.4), $core))) {
        $pn = New-Object System.Drawing.Pen($w[1], $w[0]); $pn.LineJoin = 'Round'; $pn.StartCap = 'Round'; $pn.EndCap = 'Round'; $g.DrawPath($pn, $p); $pn.Dispose()
    }
}
$c = New-Canvas 512 256 (C 0 0 0 0); Neon $c[1] '24 HRS' 'Arial' 'b' (C 40 220 255) 10 30 492 196 9; Save $c 'neon_24hrs.png'
$c = New-Canvas 512 256 (C 0 0 0 0)
Neon $c[1] 'COLD' 'Arial' 'bi' (C 60 120 255) 20 6 472 110 8
Neon $c[1] 'BEER' 'Arial Black' 'b' (C 255 200 40) 20 116 472 130 9
Save $c 'neon_beer.png'
$c = New-Canvas 512 256 (C 0 0 0 0)
Neon $c[1] 'LOTTO' 'Arial Black' 'bi' (C 255 50 200) 14 30 484 160 9
$p = New-Object System.Drawing.Drawing2D.GraphicsPath; $p.AddLine(60, 214, 452, 214); NeonPath $c[1] $p (C 255 50 200) 7; $p.Dispose()
Save $c 'neon_lotto.png'
$c = New-Canvas 256 128 (C 0 0 0 0); Neon $c[1] 'ATM' 'Arial Black' 'b' (C 60 255 110) 8 8 240 112 7; Save $c 'neon_atm.png'
# vending machine fronts: lit panel, brand, a window of cans, buttons
foreach ($v in @(@('vend_pop.png', 'POP!', (C 200 20 30), (C 255 230 230)), @('vend_zing.png', 'ZING', (C 20 80 200), (C 220 240 255)))) {
    $c = New-Canvas 512 1024 $v[2]; $g = $c[1]
    $hi = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Point(0, 0)), (New-Object System.Drawing.Point(513, 0)), (C 255 255 255 60), (C 255 255 255 0))
    $g.FillRectangle($hi, 0, 0, 512, 1024); $hi.Dispose()
    Text $g $v[1] 'Arial Black' 150 'bi' $v[3] 20 40 340 260 (C 0 0 0 120) 6
    Text $g 'ICE COLD' 'Arial' 44 'b' $v[3] 20 300 340 70
    RRect $g (C 12 14 18) 30 400 320 520 12
    for ($row = 0; $row -lt 5; $row++) { for ($col = 0; $col -lt 4; $col++) {
        $cc = @((C 210 30 40), (C 30 90 210), (C 240 200 40), (C 40 170 70))[($row + $col) % 4]
        RRect $g $cc (46 + $col * 76) (418 + $row * 100) 56 86 10
        Rect $g (C 255 255 255 90) (50 + $col * 76) (424 + $row * 100) 10 74 } }
    RRect $g (C 25 25 28) 380 400 104 420 10
    for ($k = 0; $k -lt 8; $k++) { RRect $g (C 230 230 230) 396 (420 + $k * 48) 72 34 6 }
    RRect $g (C 10 10 10) 380 860 104 40 6
    RRect $g (C 10 10 10) 60 950 260 50 8
    Save $c $v[0]
}

# 11. glass smudges
$c = New-Canvas 512 512 (C 0 0 0)
for ($k = 0; $k -lt 220; $k++) {
    $a = $rng.Next(4, 22); $br = New-Object System.Drawing.SolidBrush((C 255 255 255 $a))
    $w = $rng.Next(10, 90); $h = $rng.Next(6, 60)
    $c[1].FillEllipse($br, $rng.Next(-40, 512), $rng.Next(-30, 512), $w, $h); $br.Dispose()
}
Save $c 'smudge.png'

# 12. (177) the shop: letters over its departments, menu boards, packs, magazines, chip bags, tickets, the cash machine, price tags
$teal = C 14 62 66; $cream = C 250 238 210; $orange = C 236 112 30; $gold = C 246 190 60
$c = New-Canvas 1024 1024 $teal; $g = $c[1]
$dept = 'COLD DRINKS', 'BEER', 'HOT COFFEE', 'SNACKS', 'CANDY', 'TOBACCO', 'CHECK OUT', 'MAGAZINES'
for ($i = 0; $i -lt 8; $i++) { $y0 = $i * 128; Rect $g $teal 0 $y0 1024 128; Rect $g $orange 0 ($y0 + 4) 1024 7; Rect $g $gold 0 ($y0 + 14) 1024 4; Rect $g $orange 0 ($y0 + 117) 1024 7; Rect $g $gold 0 ($y0 + 110) 1024 4; Text $g $dept[$i] 'Arial Black' 84 'bi' $cream 20 ($y0 + 14) 984 100 (C 6 30 32) 5 }
Save $c 'dept.png'
$c = New-Canvas 1536 512 (C 24 20 18); $g = $c[1]
$menus = @(@('COFFEE', @('SMALL', '.99', 'LARGE', '1.49', 'TRUCKER', '1.99', 'BOTTOMLESS', '2.49', 'YESTERDAY''S', '.25')), @('HOT FOOD', @('HOT DOG', '.99', 'CHILI DOG', '1.49', 'BIG BITE', '2.29', 'NACHOS', '1.99', 'MYSTERY ROLL', '.79')), @('SLUSH', @('CHERRY', '.99', 'BLUE', '.99', 'RED + BLUE', '1.29', 'BRAIN FREEZE', '1.79', 'REFILL', '.59')))
for ($k = 0; $k -lt 3; $k++) {
    $x0 = $k * 512; Rect $g (C 34 28 24) ($x0 + 8) 8 496 496; Rect $g $(@($orange, (C 190 34 28), (C 24 120 170))[$k]) ($x0 + 8) 8 496 104
    Text $g $menus[$k][0] 'Arial Black' 76 'bi' $cream ($x0 + 16) 10 480 100 (C 20 10 6) 4
    for ($r = 0; $r -lt 5; $r++) { $y0 = 128 + $r * 74; Text $g $menus[$k][1][$r * 2] 'Arial' 44 'b' $cream ($x0 + 28) $y0 330 64 $null 0 'Near'; Text $g $menus[$k][1][$r * 2 + 1] 'Arial Black' 46 'b' $gold ($x0 + 360) $y0 130 64 $null 0 'Far' }
}
Save $c 'menuboard.png'
$c = New-Canvas 1024 512 $white; $g = $c[1]
$names = 'LUNGERS', 'OLD TAR', 'MENTHO', 'ROYAL', 'NINE', 'NAILS', 'GOLDEN', 'BLACKJACK', 'PINE', 'DUSTY', 'HACK', 'VELVET', 'SMOG', 'KINGS', 'EMBER', 'ASHTON'
$cols = @((C 178 24 26), (C 30 32 38), (C 22 120 74), (C 24 48 128), (C 224 176 48), (C 120 74 38), (C 210 206 196), (C 92 30 96))
for ($i = 0; $i -lt 16; $i++) {
    $x0 = ($i % 8) * 128; $y0 = [math]::Floor($i / 8) * 256; $a = $cols[$i % 8]; $b2 = $cols[($i * 3 + 5) % 8]
    Rect $g (C 240 238 232) $x0 $y0 128 256; Rect $g $a $x0 $y0 128 $(if ($i % 3 -eq 0) { 110 } else { 256 })
    if ($i % 3 -eq 1) { $br = New-Object System.Drawing.SolidBrush((C 244 240 230)); $g.FillPolygon($br, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($x0, ($y0 + 256))), (New-Object System.Drawing.PointF(($x0 + 128), ($y0 + 256))), (New-Object System.Drawing.PointF(($x0 + 64), ($y0 + 90))))); $br.Dispose() }
    if ($i % 3 -eq 2) { $br = New-Object System.Drawing.SolidBrush($gold); $g.FillEllipse($br, ($x0 + 30), ($y0 + 120), 68, 68); $br.Dispose() }
    Text $g $names[$i] 'Arial Black' 26 'b' $(if ($i % 8 -eq 6 -and $i % 3 -ne 0) { C 30 30 30 } else { $white }) ($x0 + 4) ($y0 + 40) 120 50 (C 0 0 0 90) 2
    Rect $g (C 20 20 20) $x0 ($y0 + 226) 128 30; Text $g 'IT KILLS YOU' 'Arial' 14 'b' $white $x0 ($y0 + 226) 128 30
}
Save $c 'packs.png'
$c = New-Canvas 1024 1024 $white; $g = $c[1]
$mags = @(@('GORE WEEKLY', '10 STAINS YOU CAN KEEP'), @('CARL', 'HE IS FINE, REALLY'), @('TRUCKS', 'NOW WITH WHEELS'), @('ODD NEWS', 'MAN SURVIVES AGAIN'), @('FISH!', 'BIGGER THAN YOURS'), @('HOME', 'GROUT: A LOVE STORY'), @('MUSCLE', 'WHERE IS YOURS?'), @('PUZZLES', 'FIND THE LEFT ARM'))
for ($i = 0; $i -lt 8; $i++) {
    $x0 = ($i % 4) * 256; $y0 = [math]::Floor($i / 4) * 512; $a = @((C 150 20 24), (C 214 208 196), (C 226 160 30), (C 40 44 60), (C 24 104 150), (C 196 176 140), (C 34 34 36), (C 90 150 70))[$i]
    Rect $g $a $x0 $y0 256 512
    $hi = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Point(0, [int]($y0 + 90))), (New-Object System.Drawing.Point(0, [int]($y0 + 513))), (C 255 255 255 10), (C 0 0 0 120)); $g.FillRectangle($hi, $x0, $y0 + 92, 256, 420); $hi.Dispose()
    $br = New-Object System.Drawing.SolidBrush((C 224 210 184)); $g.FillEllipse($br, ($x0 + 74), ($y0 + 150), 108, 128); $g.FillPie($br, ($x0 + 28), ($y0 + 268), 200, 300, 180, 180); $br.Dispose()      # (a pale fellow)
    Rect $g (C 24 22 24) ($x0 + 96) ($y0 + 196) 64 9
    Text $g $mags[$i][0] 'Arial Black' 60 'b' $(if ($i -eq 1 -or $i -eq 5) { $red } else { $white }) ($x0 + 6) ($y0 + 8) 244 86 (C 0 0 0 110) 3
    Text $g $mags[$i][1] 'Arial' 26 'b' $gold ($x0 + 8) ($y0 + 440) 240 50 (C 0 0 0 160) 3
}
Save $c 'mags.png'
$c = New-Canvas 1024 512 $white; $g = $c[1]
$chips = @(@('CHIPZ', (C 206 30 30)), @('KRISP', (C 236 176 30)), @('DUNES', (C 200 110 40)), @('PUFFS', (C 90 40 140)), @('SALTY', (C 26 90 170)), @('BLAZE', (C 24 24 26)), @('CORNO', (C 36 130 70)), @('CRUNCH', (C 200 60 120)))
for ($i = 0; $i -lt 8; $i++) {
    $x0 = ($i % 4) * 256; $y0 = [math]::Floor($i / 4) * 256; Rect $g $chips[$i][1] $x0 $y0 256 256
    $br = New-Object System.Drawing.SolidBrush((C 255 255 255 40)); $g.FillPolygon($br, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($x0, ($y0 + 150))), (New-Object System.Drawing.PointF(($x0 + 256), ($y0 + 70))), (New-Object System.Drawing.PointF(($x0 + 256), ($y0 + 110))), (New-Object System.Drawing.PointF($x0, ($y0 + 200))))); $br.Dispose()
    Text $g $chips[$i][0] 'Arial Black' 62 'bi' $white ($x0 + 8) ($y0 + 34) 240 90 (C 0 0 0) 5
    $br = New-Object System.Drawing.SolidBrush((C 238 188 70)); $g.FillEllipse($br, ($x0 + 60), ($y0 + 140), 86, 60); $g.FillEllipse($br, ($x0 + 116), ($y0 + 158), 82, 56); $br.Dispose()
    Text $g 'NET WT 9 OZ' 'Arial' 18 'b' $white ($x0 + 8) ($y0 + 222) 240 26
}
Save $c 'chips.png'
$c = New-Canvas 1024 256 $white; $g = $c[1]
for ($i = 0; $i -lt 8; $i++) {
    $x0 = $i * 128; $a = @((C 30 150 90), (C 220 40 60), (C 40 90 200), (C 240 180 30), (C 130 50 170), (C 230 110 30), (C 20 160 180), (C 60 60 66))[$i]; Rect $g $a $x0 0 128 256
    Text $g @('LUCKY 7', 'CA$H', 'BONES', 'GOLD', 'JACKPOT', 'HOT $', 'FISHIN', 'NOPE')[$i] 'Arial Black' 30 'bi' $white ($x0 + 3) 14 122 60 (C 0 0 0) 3
    for ($k = 0; $k -lt 6; $k++) { RRect $g (C 200 200 204) ($x0 + 12 + ($k % 3) * 36) (92 + [math]::Floor($k / 3) * 44) 32 36 6 }
    Text $g '$2' 'Arial Black' 40 'b' $gold ($x0 + 3) 196 122 50 (C 0 0 0) 3
}
Save $c 'scratch.png'
foreach ($glow in $false, $true) {
    $c = New-Canvas 512 1024 $(if ($glow) { C 0 0 0 } else { C 60 64 70 }); $g = $c[1]
    Rect $g $(if ($glow) { C 20 90 60 } else { C 22 110 74 }) 0 0 512 190; Text $g 'CASH' 'Arial Black' 150 'b' $white 20 14 472 160
    RRect $g (C 10 12 16) 70 230 372 290 14; Rect $g (C 24 60 140) 86 246 340 258; Text $g 'INSERT CARD' 'Arial' 44 'b' $white 96 270 320 60; Text $g 'FEE $4.95' 'Arial' 40 'b' $gold 96 350 320 60; Text $g '(EVERY TIME)' 'Arial' 30 'b' (C 200 210 230) 96 420 320 50
    if (-not $glow) { RRect $g (C 34 36 40) 100 570 200 220 10; for ($k = 0; $k -lt 12; $k++) { RRect $g (C 190 192 196) (114 + ($k % 3) * 60) (584 + [math]::Floor($k / 3) * 50) 50 40 5 }; RRect $g (C 12 12 14) 330 590 110 24 6; RRect $g (C 12 12 14) 330 660 110 14 4; RRect $g (C 12 12 14) 110 840 292 50 8 }
    Save $c $(if ($glow) { 'atm_glow.png' } else { 'atm.png' })
}
$c = New-Canvas 1024 32 (C 236 234 226); $g = $c[1]
for ($i = 0; $i -lt 12; $i++) { $x0 = $i * 85 + 8; Rect $g $(if ($i % 4 -eq 2) { $gold } else { $white }) $x0 2 60 28; Text $g @('1.29', '.99', '2/$3', '1.79', '.89', '3.49', '1.09', '2.29', '.59', '1.99', '4.29', '.79')[$i] 'Arial' 20 'b' $(if ($i % 4 -eq 2) { $red } else { C 20 20 20 }) $x0 2 60 28 }
Save $c 'pricetags.png'
$c = New-Canvas 1024 512 $cream; $g = $c[1]
for ($k = 0; $k -lt 5; $k++) { $pn = New-Object System.Drawing.Pen(@((C 150 30 26), (C 206 66 28), $orange, $gold, $teal)[$k], 34); $g.DrawArc($pn, (212 + $k * 38), (150 + $k * 38), (600 - $k * 76), (600 - $k * 76), 180, 180); $pn.Dispose() }
Rect $g $cream 0 460 1024 52; Text $g 'LAST STOP' 'Arial Black' 130 'bi' (C 150 30 26) 20 6 984 140 (C 255 250 236) 6; Text $g 'FOR A WHILE' 'Arial Black' 54 'b' $teal 20 440 984 70
Save $c 'mural.png'
"signs drawn into $out"
