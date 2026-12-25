# Draws the building site's ("Hard Hat Area") signs and the fronts of the buildings round it (PNG) into
# UnityProject/Assets/SanguineMaps/Construction/Source/Signs (git-ignored). The company "TUNSTALL MEADE" and the flats are made up.
# Run by fetch-construction.ps1, or on its own after changing a sign. Its drawing functions are factory-signs.ps1's own.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$maps = Join-Path $root 'UnityProject\Assets\SanguineMaps'
$out = Join-Path $maps 'Construction\Source\Signs'
New-Item -ItemType Directory -Force $out | Out-Null
$rng = New-Object System.Random 1357
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'factory-signs.ps1'), [ref]$null, [ref]$null)
foreach ($f in $ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
function Line($g, $col, [float]$w, [float]$x0, [float]$y0, [float]$x1, [float]$y1) { $p = New-Object System.Drawing.Pen($col, $w); $g.DrawLine($p, $x0, $y0, $x1, $y1); $p.Dispose() }
function Grad($g, $c0, $c1, [float]$x, [float]$y, [float]$w, [float]$h) {
    $r = New-Object System.Drawing.RectangleF($x, ($y - 1), $w, ($h + 2))
    $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush($r, $c0, $c1, 90.0); $g.FillRectangle($b, $x, $y, $w, $h); $b.Dispose()
}

$yel = C 246 196 20; $blk = C 22 22 22; $red = C 204 28 24; $wht = C 242 241 235; $navy = C 20 44 88; $sky = C 40 128 190; $grn = C 20 120 66

# the company's board (hoarding, crane, the office)
$c = New-Canvas 1536 384 $navy; $g = $c[1]
Poly $g $sky @(0, 384, 0, 300, 420, 384)
RRect $g $yel 46 70 220 220 18
Poly $g $navy @(76, 262, 76, 120, 116, 120, 156, 186, 196, 120, 236, 120, 236, 262, 198, 262, 198, 182, 156, 246, 114, 182, 114, 262)
Text $g 'TUNSTALL MEADE' 'Arial Black' 150 'b' $wht 300 50 1200 190
Text $g 'BUILDING IT TWICE SINCE 1974' 'Arial' 62 'b' (C 170 200 226) 300 236 1200 90
Grime $g 1536 384 10 60
Save $c 'company.png'

# the board selling the flats, at the gate
$c = New-Canvas 1536 1024 (C 120 176 220); $g = $c[1]
Grad $g (C 70 140 206) (C 214 232 244) 0 0 1536 700
for ($i = 0; $i -lt 46; $i++) { $cx = $rng.Next(-60, 1500); $cy = $rng.Next(60, 330); Ell $g (C 255 255 255 70) $cx $cy $rng.Next(90, 300) $rng.Next(24, 80) }
Rect $g (C 104 142 82) 0 690 1536 60
foreach ($b in @(@(180, 250, 330, 450, 236, 232, 222), @(470, 130, 360, 570, 246, 244, 238), @(790, 300, 420, 400, 226, 218, 204))) {
    Rect $g (C $b[4] $b[5] $b[6]) $b[0] $b[1] $b[2] $b[3]
    for ($y = $b[1] + 24; $y -lt ($b[1] + $b[3] - 50); $y += 62) { for ($x = $b[0] + 22; $x -lt ($b[0] + $b[2] - 50); $x += 66) { Grad $g (C 96 150 190) (C 186 212 226) $x $y 44 40; Rect $g (C 150 150 146) ($x - 4) ($y + 41) 52 5 } }
}
for ($i = 0; $i -lt 26; $i++) { $x = $rng.Next(-20, 1500); $s = $rng.Next(60, 130); Ell $g (C 74 ($rng.Next(112, 146)) 58) $x (706 - $s * 0.72) $s $s }
Rect $g $navy 0 744 1536 280
Text $g 'COMING SOON*' 'Arial Black' 74 'b' $yel 60 752 700 96 $null 0 'Near'
Text $g 'MEADE HEIGHTS' 'Arial Black' 140 'b' $wht 50 820 930 150 $null 0 'Near'
Text $g '48 LUXURY FLATS' 'Arial' 62 'b' $wht 1010 800 500 80
Text $g 'FROM $1,295,000' 'Arial' 52 'b' (C 170 200 226) 1010 880 500 70
Text $g '*subject to there being any workers left' 'Arial' 26 'i' (C 170 200 226) 1010 962 500 40
Grime $g 1536 1024 8 50
Save $c 'flats.png'

Warn 'excavation.png' 'DANGER' $red $wht $yel @('DEEP EXCAVATION', 'EXPOSED REBAR', 'KEEP BACK') 6
Warn 'overhead.png' 'DANGER' $red $wht $yel @('CRANE OVERHEAD', 'DO NOT STAND', 'UNDER THE LOAD') 6
Warn 'edge.png' 'DANGER' $red $wht $yel @('UNPROTECTED', 'EDGE', 'RISK OF FALLING') 6
Warn 'shaft.png' 'DANGER' $red $wht $yel @('OPEN', 'LIFT SHAFT', '27 FT DROP') 6
Warn 'saw.png' 'WARNING' $yel $blk $wht @('TABLE SAW', 'GUARD MISSING', 'MIND YOUR HANDS') 6
Warn 'wet.png' 'CAUTION' $yel $blk $wht @('WET CONCRETE', 'YOU WILL SINK', 'NO, REALLY') 6
Warn 'scaffold.png' 'WARNING' $yel $blk $wht @('SCAFFOLD', 'INCOMPLETE', 'DO NOT USE') 6

# the safety board at the gate: rows of round and triangular symbols with a line each
$c = New-Canvas 768 1152 $wht; $g = $c[1]
Rect $g $navy 0 0 768 140
Text $g 'SITE SAFETY' 'Arial Black' 92 'b' $wht 20 8 728 124
$rows = @(@('b', 'HARD HATS MUST', 'BE WORN'), @('b', 'HIGH VISIBILITY', 'CLOTHING'), @('b', 'SAFETY BOOTS', 'BEYOND HERE'), @('y', 'DANGER', 'DEEP EXCAVATION'), @('y', 'DANGER', 'CRANE OVERHEAD'), @('r', 'NO CARLS BEYOND', 'THIS POINT'))
for ($i = 0; $i -lt $rows.Length; $i++) {
    $y = 160 + $i * 146
    $k = $rows[$i][0]
    if ($k -eq 'b') { Ell $g (C 16 84 170) 40 $y 124 124; }
    elseif ($k -eq 'y') { Poly $g $blk @(102, ($y - 2), 172, ($y + 124), 32, ($y + 124)); Poly $g $yel @(102, ($y + 18), 156, ($y + 114), 48, ($y + 114)) }
    else { Ell $g $red 40 $y 124 124; Ell $g $wht 56 ($y + 16) 92 92 }
    if ($i -eq 0) { Ell $g $wht 74 ($y + 34) 56 56; Rect $g (C 16 84 170) 70 ($y + 70) 66 30; Rect $g $wht 66 ($y + 64) 74 9 }
    if ($i -eq 1) { Poly $g $wht @(76, ($y + 34), 92, ($y + 26), 102, ($y + 40), 112, ($y + 26), 128, ($y + 34), 128, ($y + 98), 76, ($y + 98)); Rect $g (C 16 84 170) 76 ($y + 62) 52 7; Rect $g (C 16 84 170) 76 ($y + 78) 52 7 }
    if ($i -eq 2) { Poly $g $wht @(82, ($y + 28), 108, ($y + 28), 108, ($y + 66), 134, ($y + 78), 134, ($y + 94), 82, ($y + 94)) }
    if ($i -eq 3) { Ell $g $blk 88 ($y + 42) 18 18; Line $g $blk 12 98 ($y + 60) 110 ($y + 84); Line $g $blk 8 110 ($y + 84) 128 ($y + 108); Line $g $blk 8 98 ($y + 64) 76 ($y + 78) }
    if ($i -eq 4) { Line $g $blk 7 102 ($y + 36) 102 ($y + 62); Rect $g $blk 80 ($y + 62) 44 34 }
    if ($i -eq 5) { Ell $g $blk 90 ($y + 30) 24 24; Rect $g $blk 86 ($y + 56) 32 42; Line $g $red 13 60 ($y + 22) 146 ($y + 104) }
    Text $g $rows[$i][1] 'Arial Black' 46 'b' $blk 186 ($y + 4) 570 58 $null 0 'Near'
    Text $g $rows[$i][2] 'Arial Black' 46 'b' $blk 186 ($y + 60) 570 58 $null 0 'Near'
}
Rect $g $grn 0 1046 768 106
Text $g 'ALL VISITORS REPORT TO SITE OFFICE' 'Arial Black' 44 'b' $wht 14 1052 740 92
Grime $g 768 1152 8 70
Save $c 'safety.png'

# accident-free days (chalked over), the office's sign, the toilets'
$c = New-Canvas 768 512 $grn; $g = $c[1]
Rect $g $wht 12 12 744 4; Rect $g $wht 12 496 744 4
Text $g 'THIS SITE HAS WORKED' 'Arial Black' 60 'b' $wht 20 26 728 80
RRect $g $wht 274 116 220 200 14 (C 60 60 60) 6
Text $g '1' 'Arial Black' 190 'b' (C 170 170 164) 274 110 220 210
Text $g '0' 'Segoe Print' 170 'b' $red 290 96 200 220
Text $g 'DAYS WITHOUT' 'Arial Black' 56 'b' $wht 20 330 728 70
Text $g 'AN ACCIDENT' 'Arial Black' 56 'b' $wht 20 395 728 70
Grime $g 768 512 6 80
Save $c 'days.png'
$c = New-Canvas 768 224 $navy; $g = $c[1]
Text $g 'SITE OFFICE' 'Arial Black' 120 'b' $wht 20 6 728 140
Text $g 'KNOCK. THEN WAIT.' 'Arial' 44 'b' $yel 20 142 728 64
Grime $g 768 224 5 70
Save $c 'office.png'
$c = New-Canvas 512 256 $wht; $g = $c[1]
Text $g 'BOG STANDARD' 'Arial Black' 66 'b' (C 16 90 150) 8 14 496 96
Text $g 'PORTABLE TOILET HIRE' 'Arial' 34 'b' $blk 8 108 496 50
Text $g 'EMPTIED WEEKLY (ISH)' 'Arial' 30 'i' (C 90 90 90) 8 170 496 50
Save $c 'loo.png'

# a drawing for the office's table: a floor plan on blue
$c = New-Canvas 1024 724 (C 34 74 128); $g = $c[1]
$ln = C 206 222 240
for ($i = 0; $i -le 32; $i++) { Line $g (C 206 222 240 26) 1 ($i * 32) 0 ($i * 32) 724; Line $g (C 206 222 240 26) 1 0 ($i * 32) 1024 ($i * 32) }
foreach ($r in @(@(90, 80, 560, 560), @(90, 80, 200, 170), @(90, 250, 200, 220), @(290, 80, 180, 300), @(470, 80, 180, 220), @(470, 300, 180, 340))) { $p = New-Object System.Drawing.Pen($ln, 5); $g.DrawRectangle($p, $r[0], $r[1], $r[2], $r[3]); $p.Dispose() }
for ($i = 0; $i -lt 5; $i++) { for ($k = 0; $k -lt 5; $k++) { Rect $g $ln (82 + $i * 140) (72 + $k * 140) 18 18 } }
Line $g $ln 2 90 676 650 676; Text $g '20 000' 'Consolas' 26 'b' $ln 270 676 200 34
Text $g 'MEADE HEIGHTS' 'Consolas' 38 'b' $ln 690 90 310 50 $null 0 'Near'
Text $g 'LEVEL 1 - REV 14' 'Consolas' 26 'b' $ln 690 145 310 36 $null 0 'Near'
Text $g 'SHAFT: SOMEONE CHECK' 'Consolas' 22 'b' (C 255 120 100) 690 230 320 34 $null 0 'Near'
Text $g 'THIS IS THE RIGHT WAY UP' 'Consolas' 22 'b' (C 255 120 100) 690 262 320 34 $null 0 'Near'
Save $c 'plan.png'

# ---- the fronts of the buildings round the site: 4 bays by 4 floors each (12 x 12 m), tiling
$brick = [System.Drawing.Image]::FromFile((Join-Path $maps 'GasStation\Source\Textures\Bricks105\Bricks105_Color.jpg'))
function BrickWall($g, [int]$w, [int]$h, $tint) {
    $m = 170                                                   # one repeat of the brick photo = 2 m
    for ($y = 0; $y -lt $h; $y += $m) { for ($x = 0; $x -lt $w; $x += $m) { $g.DrawImage($brick, $x, $y, ($m + 1), ($m + 1)) } }
    Rect $g $tint 0 0 $w $h
}
function Window($g, [float]$x, [float]$y, [float]$w, [float]$h, $frame, [int]$cols, [int]$rows, [bool]$sill = $true) {
    Rect $g (C 20 20 24 120) ($x - 5) ($y - 5) ($w + 10) ($h + 10)
    Rect $g $frame ($x - 3) ($y - 3) ($w + 6) ($h + 6)
    $pw = $w / $cols; $ph = $h / $rows
    for ($i = 0; $i -lt $cols; $i++) { for ($k = 0; $k -lt $rows; $k++) {
        $d = $rng.Next(-14, 15)
        Grad $g (C (70 + $d) (98 + $d) (124 + $d)) (C (136 + $d) (160 + $d) (178 + $d)) ($x + $i * $pw + 3) ($y + $k * $ph + 3) ($pw - 6) ($ph - 6)
    } }
    $t = $rng.Next(0, 10)
    if ($t -lt 4) { Rect $g (C 214 208 194 200) ($x + 3) ($y + 3) ($w - 6) ($h * (0.2 + 0.09 * $rng.Next(0, 7))) }          # a blind part way down
    elseif ($t -lt 6) { Rect $g (C 190 172 150 170) ($x + 3) ($y + 3) ($w * 0.16) ($h - 6); Rect $g (C 190 172 150 170) ($x + $w * 0.84 - 3) ($y + 3) ($w * 0.16) ($h - 6) }
    Poly $g (C 255 255 255 26) @(($x + $w * 0.15), ($y + $h - 3), ($x + $w * 0.55), ($y + 3), ($x + $w * 0.78), ($y + 3), ($x + $w * 0.38), ($y + $h - 3))
    if ($sill) { Rect $g (C 206 200 188) ($x - 12) ($y + $h + 4) ($w + 24) 11; Rect $g (C 30 26 22 90) ($x - 10) ($y + $h + 15) ($w + 20) 8 }
}
# brick terrace: sash windows with stone lintels
foreach ($v in @(@('facade_brick', (C 116 48 34 120)), @('facade_yellow', (C 150 120 84 70)))) {
    $c = New-Canvas 1024 1024 (C 120 80 60); $g = $c[1]
    BrickWall $g 1024 1024 $v[1]
    for ($f = 0; $f -lt 4; $f++) { for ($b = 0; $b -lt 4; $b++) { Rect $g (C 210 204 192) ($b * 256 + 66) ($f * 256 + 32) 124 20; Window $g ($b * 256 + 78) ($f * 256 + 56) 100 144 (C 232 230 224) 2 2 } }
    Rect $g (C 200 194 180) 0 1014 1024 10
    Grime $g 1024 1024 12 40
    Save $c "$($v[0]).png"
}
# an office block: bands of concrete and glass
$c = New-Canvas 1024 1024 (C 188 184 174); $g = $c[1]
for ($f = 0; $f -lt 4; $f++) {
    Grad $g (C 198 194 184) (C 172 168 158) 0 ($f * 256) 1024 100
    for ($b = 0; $b -lt 8; $b++) { Window $g ($b * 128 + 5) ($f * 256 + 104) 118 142 (C 70 74 78) 1 1 $false }
    Rect $g (C 40 40 42 110) 0 ($f * 256 + 100) 1024 8
}
Grime $g 1024 1024 26 60
Save $c 'facade_office.png'
# flats: render and balconies
$c = New-Canvas 1024 1024 (C 214 206 190); $g = $c[1]
for ($f = 0; $f -lt 4; $f++) { for ($b = 0; $b -lt 4; $b++) {
    $x = $b * 256; $y = $f * 256
    if (($b % 2) -eq 0) { Rect $g (C 156 96 72) ($x + 14) $y 228 256 }
    Window $g ($x + 34) ($y + 44) 84 176 (C 236 236 232) 1 1 $false
    Window $g ($x + 142) ($y + 66) 80 96 (C 236 236 232) 2 1
    Rect $g (C 24 22 20 90) ($x + 8) ($y + 226) 240 20
    Rect $g (C 176 174 168) ($x + 8) ($y + 214) 240 14
    for ($k = 0; $k -lt 17; $k++) { Rect $g (C 66 70 74) ($x + 10 + $k * 14.4) ($y + 152) 3 62 }
    Rect $g (C 66 70 74) ($x + 8) ($y + 148) 240 6
} }
Grime $g 1024 1024 18 50
Save $c 'facade_flats.png'
$brick.Dispose()

foreach ($n in 'hazard.png', 'smudge.png') { Copy-Item (Join-Path $maps "Factory\Source\Signs\$n") (Join-Path $out $n) -Force }
"signs: $out"
