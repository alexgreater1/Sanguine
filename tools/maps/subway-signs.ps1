# Draws the subway station's ("Mind the Gap") signs, posters, maps and graffiti (PNG) into
# UnityProject/Assets/SanguineMaps/Subway/Source/Signs (git-ignored). The station "MARROW ST", its lines and every company on its posters are made up.
# Run by fetch-subway.ps1, or on its own after changing a sign. Its drawing functions are factory-signs.ps1's own.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$maps = Join-Path $root 'UnityProject\Assets\SanguineMaps'
$out = Join-Path $maps 'Subway\Source\Signs'
New-Item -ItemType Directory -Force $out | Out-Null
$rng = New-Object System.Random 8086
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'factory-signs.ps1'), [ref]$null, [ref]$null)
foreach ($f in $ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
function Line($g, $col, [float]$w, [float]$x0, [float]$y0, [float]$x1, [float]$y1) { $p = New-Object System.Drawing.Pen($col, $w); $p.StartCap = 'Round'; $p.EndCap = 'Round'; $g.DrawLine($p, $x0, $y0, $x1, $y1); $p.Dispose() }
function Path($g, $col, [float]$w, [float[]]$xy) {
    $pts = New-Object 'System.Drawing.PointF[]' ($xy.Length / 2)
    for ($i = 0; $i -lt $pts.Length; $i++) { $pts[$i] = New-Object System.Drawing.PointF($xy[2 * $i], $xy[2 * $i + 1]) }
    $p = New-Object System.Drawing.Pen($col, $w); $p.LineJoin = 'Round'; $p.StartCap = 'Round'; $p.EndCap = 'Round'; $g.DrawLines($p, $pts); $p.Dispose()
}
function Grad($g, $c0, $c1, [float]$x, [float]$y, [float]$w, [float]$h) {
    $r = New-Object System.Drawing.RectangleF($x, ($y - 1), $w, ($h + 2))
    $b = New-Object System.Drawing.Drawing2D.LinearGradientBrush($r, $c0, $c1, 90.0); $g.FillRectangle($b, $x, $y, $w, $h); $b.Dispose()
}
function Bullet($g, [string]$ch, $col, [float]$x, [float]$y, [float]$d) { Ell $g $col $x $y $d $d; Text $g $ch 'Arial' ($d * 0.72) 'b' (C 250 250 250) $x ($y + $d * 0.02) $d $d }

$blk = C 18 18 20; $wht = C 240 240 234; $red = C 196 30 34; $yel = C 240 190 30; $grn = C 0 110 70; $navy = C 16 34 78; $mcol = C 214 96 24; $rcol = C 200 34 40; $qcol = C 30 96 180

# ---- the station's name in mosaic: small stones, set one by one (the name drawn small, every pixel a stone)
function Mosaic([string]$file, [string]$text, [int]$nw, [int]$nh, [int]$px, $ground, $border, $letters, [float]$size) {
    $c = New-Canvas $nw $nh $ground; $g = $c[1]
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::SingleBitPerPixelGridFit
    Rect $g $border 0 0 $nw 3; Rect $g $border 0 ($nh - 3) $nw 3; Rect $g $border 0 0 3 $nh; Rect $g $border ($nw - 3) 0 3 $nh
    Rect $g (C 196 160 74) 4 4 ($nw - 8) 1; Rect $g (C 196 160 74) 4 ($nh - 5) ($nw - 8) 1; Rect $g (C 196 160 74) 4 4 1 ($nh - 8); Rect $g (C 196 160 74) ($nw - 5) 4 1 ($nh - 8)
    Text $g $text 'Georgia' $size 'b' $letters 6 6 ($nw - 12) ($nh - 10)
    $small = $c[0]; $g.Dispose()
    $b = New-Canvas ($nw * $px) ($nh * $px) (C 74 68 60); $h = $b[1]; $h.SmoothingMode = 'None'
    for ($y = 0; $y -lt $nh; $y++) { for ($x = 0; $x -lt $nw; $x++) {
        $p = $small.GetPixel($x, $y); $k = 0.80 + 0.32 * $rng.NextDouble(); if ($rng.NextDouble() -lt 0.012) { $k = 0.3 }
        Rect $h (C ([int]($p.R * $k)) ([int]($p.G * $k)) ([int]($p.B * $k))) ($x * $px + 1) ($y * $px + 1) ($px - 1) ($px - 1)
    } }
    $small.Dispose()
    $h.SmoothingMode = 'AntiAlias'; Grime $h ($nw * $px) ($nh * $px) 14 70
    Save $b $file
}
Mosaic 'name.png' 'MARROW ST' 144 36 9 (C 20 74 62) (C 150 60 34) (C 236 230 212) 24
Mosaic 'initial.png' 'M' 32 32 10 (C 20 74 62) (C 150 60 34) (C 236 230 212) 24

# ---- hanging and column signs
function Hang([string]$file, [string]$l1, [string]$l2, [string[]]$b, $cols, [int]$w = 1024) {
    $c = New-Canvas $w 256 $blk; $g = $c[1]
    Rect $g $wht 0 16 $w 5
    for ($i = 0; $i -lt $b.Length; $i++) { Bullet $g $b[$i] $cols[$i] (28 + $i * 172) 60 156 }
    $x = 40 + $b.Length * 172
    Text $g $l1 'Arial' 92 'b' $wht $x 34 ($w - $x - 20) 112 $null 0 'Near'
    Text $g $l2 'Arial' 60 'b' (C 206 206 200) $x 142 ($w - $x - 20) 84 $null 0 'Near'
    Grime $g $w 256 10 60
    Save $c $file
}
Hang 'hang_down.png' 'Downtown' '& Tannery Point' @('M', 'R') @($mcol, $rcol)
Hang 'hang_up.png' 'Uptown' '& Cleaver Heights' @('M', 'R') @($mcol, $rcol)
$c = New-Canvas 256 1024 $blk; $g = $c[1]
Rect $g $wht 14 0 4 1024
$st = $g.Save(); $g.TranslateTransform(0, 1024); $g.RotateTransform(-90)
Text $g 'Marrow St' 'Arial' 170 'b' $wht 30 20 964 216
$g.Restore($st); Grime $g 256 1024 10 60; Save $c 'column.png'
$c = New-Canvas 1024 192 $blk; $g = $c[1]; Rect $g $wht 0 10 1024 4
Text $g 'Tickets' 'Arial' 96 'b' $wht 40 24 500 150 $null 0 'Near'; Text $g 'Street exit' 'Arial' 84 'b' (C 250 210 60) 500 24 480 150 $null 0 'Far'
Grime $g 1024 192 8 60; Save $c 'hang_exit.png'

$c = New-Canvas 512 192 (C 120 12 12); $g = $c[1]; Text $g 'EXIT' 'Arial Black' 130 'b' (C 255 236 226) 20 6 472 180; Save $c 'exit.png'

# ---- warnings
Warn 'third.png' 'DANGER' $red $wht $wht @('LIVE THIRD RAIL', '750 VOLTS', 'IT WILL KILL YOU')
Warn 'tracks.png' 'STOP' $red $wht $wht @('DO NOT ENTER', 'OR CROSS TRACKS', '')
Warn 'noclear.png' 'WARNING' $yel $blk $wht @('NO CLEARANCE', 'WHEN TRAIN', 'IS PASSING')
Warn 'escal.png' 'CAUTION' $yel $blk $wht @('HOLD HANDRAIL', 'STAND CLEAR OF', 'STEPS AND TEETH')
$c = New-Canvas 1024 160 $yel; $g = $c[1]; Text $g 'MIND THE GAP' 'Arial Black' 120 'b' $blk 10 0 1004 156
for ($i = 0; $i -lt 420; $i++) { Ell $g (C 96 90 78 ($rng.Next(60, 210))) $rng.Next(0, 1024) $rng.Next(0, 160) $rng.Next(2, 20) $rng.Next(2, 12) }
Save $c 'gap.png'

# ---- glowing boards: next train, the parked train's front, line bullets
function Led([string]$file, [string[]]$lines, $col, [int]$w, [int]$h, [int]$dot = 4) {
    $sw = [int]($w / $dot); $sh = [int]($h / $dot); $c = New-Canvas $sw $sh (C 0 0 0); $g = $c[1]
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::SingleBitPerPixelGridFit
    $lh = $sh / $lines.Length
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $ab = $lines[$i] -split '\|'
        $fs = [float]($lh * 0.78); $all = $ab -join '  '
        while ($true) { $ff = New-Object System.Drawing.Font('Consolas', $fs, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)); if ($g.MeasureString($all, $ff).Width -lt $sw -or $fs -lt 6) { break }; $ff.Dispose(); $fs -= 1 }; $br = New-Object System.Drawing.SolidBrush $col
        $sf = New-Object System.Drawing.StringFormat; $sf.LineAlignment = 'Center'; $sf.FormatFlags = 'NoWrap'
        if ($ab.Length -eq 1) { $sf.Alignment = 'Center'; $g.DrawString($ab[0], $ff, $br, (New-Object System.Drawing.RectangleF(0, ($i * $lh), $sw, $lh)), $sf) }
        else { $sf.Alignment = 'Near'; $g.DrawString($ab[0], $ff, $br, (New-Object System.Drawing.RectangleF(2, ($i * $lh), $sw, $lh)), $sf); $sf.Alignment = 'Far'; $g.DrawString($ab[1], $ff, $br, (New-Object System.Drawing.RectangleF(0, ($i * $lh), ($sw - 2), $lh)), $sf) }
    }
    $g.Dispose(); $small = $c[0]
    $b = New-Canvas $w $h (C 6 6 7); $k = $b[1]
    for ($y = 0; $y -lt $sh; $y++) { for ($x = 0; $x -lt $sw; $x++) { $p = $small.GetPixel($x, $y); if ($p.R + $p.G + $p.B -gt 200) { Ell $k $col ($x * $dot) ($y * $dot) ($dot * 0.95) ($dot * 0.95) } } }
    $small.Dispose(); Save $b $file
}
$amber = C 255 150 30
Led 'led_next.png' @('M TANNERY PT|1 MIN', 'R TANNERY PT|DELAYED') $amber 1024 256
Led 'led_front.png' @('NOT IN SERVICE') $amber 640 128
Led 'led_arrive.png' @('EXPRESS|NOW', 'STAND BACK|') $amber 1024 256
Led 'led_express.png' @('EXPRESS') $amber 640 128
Led 'led_car.png' @('MARROW ST  -  MIND THE GAP') $amber 1024 96
$c = New-Canvas 256 256 (C 0 0 0); $g = $c[1]; Bullet $g 'M' $mcol 6 6 244; Save $c 'bullet.png'
$c = New-Canvas 512 128 (C 0 0 0); $g = $c[1]; Text $g '7714' 'Arial' 116 'b' (C 24 30 60) 4 2 504 124; Save $c 'number.png'

# ---- the map of the lines
$c = New-Canvas 1024 1280 (C 232 228 214); $g = $c[1]
Rect $g $navy 0 0 1024 120; Text $g 'CALDER CITY TRANSIT' 'Arial' 70 'b' $wht 24 8 976 104
Poly $g (C 176 206 222) @(0, 700, 180, 640, 330, 720, 420, 900, 380, 1100, 470, 1280, 0, 1280); Poly $g (C 196 212 176) @(560, 250, 820, 230, 860, 430, 600, 460)
Path $g $mcol 20 @(150, 180, 150, 420, 420, 640, 420, 760, 640, 960, 900, 1190)
Path $g $rcol 20 @(860, 170, 860, 420, 640, 600, 446, 646, 446, 770, 660, 940, 660, 1220)
Path $g $qcol 20 @(80, 560, 420, 560, 700, 780, 960, 780)
$stops = @(@(150, 200, 'Cleaver Heights', 0), @(150, 330, 'Shank Av', 0), @(250, 502, 'Tendon Sq', 0), @(433, 650, 'Marrow St', 1), @(530, 860, 'Gristle Yard', 0), @(640, 950, 'Rib Row', 0), @(770, 1076, 'Offal Mkt', 0), @(900, 1190, 'Tannery Pt', 4), @(860, 200, 'North Knuckle', 0), @(860, 400, 'Hock St', 0), @(660, 1200, 'Loin Beach', 2), @(700, 780, 'Suet Cross', 4), @(940, 780, 'Tripe End', 3), @(90, 560, 'Lard Dock', 3))
foreach ($q in $stops) { $big = $q[3] -eq 1; $d = if ($big) { 44 } else { 28 }; Ell $g $blk ($q[0] - $d / 2) ($q[1] - $d / 2) $d $d; Ell $g $wht ($q[0] - $d / 2 + 5) ($q[1] - $d / 2 + 5) ($d - 10) ($d - 10)
    $left = $q[0] -gt 780 -or $q[3] -eq 2; $tx = if ($left) { $q[0] - 268 } else { $q[0] + 28 }; $al = if ($left) { 'Far' } else { 'Near' }
    $ty = if ($q[3] -eq 3) { $q[1] - 66 } elseif ($q[3] -eq 4) { $q[1] + 14 } else { $q[1] - 28 }; if ($q[3] -ge 3) { $tx = if ($left) { $q[0] - 190 } else { $q[0] - 30 } }
    Text $g $q[2] 'Arial' $(if ($big) { 44 } else { 30 }) 'b' $(if ($big) { $red } else { $blk }) $tx $ty 240 44 $null 0 $al }
Text $g 'YOU ARE HERE' 'Arial' 26 'b' $red 462 682 220 36 $null 0 'Near'
Grime $g 1024 1280 14 60; Save $c 'map.png'

# ---- posters (portrait 768 x 1088)
function Poster([string]$file, [scriptblock]$draw, $bg) { $c = New-Canvas 768 1088 $bg; $g = $c[1]; & $draw $g; Grime $g 768 1088 10 60; for ($i = 0; $i -lt 3; $i++) { $x = $rng.Next(30, 700); $y = $rng.Next(30, 1000); Poly $g (C 214 208 196 230) @($x, $y, ($x + $rng.Next(20, 80)), ($y + $rng.Next(-20, 20)), ($x + $rng.Next(10, 60)), ($y + $rng.Next(20, 90))) }; Save $c $file }
Poster 'ad_law.png' { param($g)
    Rect $g $yel 0 0 768 210; Text $g 'INJURED?' 'Arial Black' 150 'b' $blk 10 10 748 190
    Text $g 'FELL ON THE TRACKS?' 'Arial Black' 60 'b' $wht 20 236 728 80; Text $g 'STILL MOSTLY ATTACHED?' 'Arial Black' 60 'b' $wht 20 316 728 80
    Ell $g (C 226 186 156) 264 440 240 280; Rect $g (C 40 44 60) 180 700 408 200; Poly $g $wht @(320, 700, 448, 700, 384, 850); Poly $g $red @(368, 706, 400, 706, 412, 840, 384, 880, 356, 840); Rect $g (C 60 40 26) 262 430 244 70
    Ell $g $blk 320 548 26 26; Ell $g $blk 422 548 26 26; Path $g $blk 8 @(326, 640, 384, 668, 442, 640)
    Text $g 'GRISTLE & SONS' 'Arial Black' 72 'b' $yel 20 900 728 90; Text $g 'CALL 555-0142' 'Arial Black' 72 'b' $wht 20 984 728 90 } (C 22 40 88)
Poster 'ad_meat.png' { param($g)
    Grad $g (C 120 16 20) (C 60 6 10) 0 0 768 1088; Text $g 'PLANT 4' 'Arial Black' 150 'b' $wht 20 40 728 180
    Ell $g (C 214 84 84) 150 300 470 400; Ell $g (C 240 214 200) 190 340 390 320; Ell $g (C 190 48 54) 222 366 326 268; Ell $g (C 240 226 206) 430 420 90 90; Ell $g (C 150 30 36) 452 442 46 46
    Text $g 'MEET YOUR MEAT.' 'Arial Black' 82 'b' $yel 20 760 728 110; Text $g 'Fresh every night. Do not ask.' 'Arial' 46 'i' $wht 20 880 728 80; Text $g 'PLANT 4 PACKING CO.' 'Arial' 40 'b' (C 230 190 180) 20 980 728 70 } (C 90 10 14)
Poster 'ad_flats.png' { param($g)
    Grad $g (C 88 160 216) (C 226 238 244) 0 0 768 700; Rect $g (C 96 136 76) 0 700 768 60
    foreach ($b in @(@(90, 300, 180, 400), @(300, 180, 210, 520), @(540, 340, 160, 360))) { Rect $g (C 238 234 226) $b[0] $b[1] $b[2] $b[3]; for ($y = $b[1] + 20; $y -lt $b[1] + $b[3] - 40; $y += 52) { for ($x = $b[0] + 16; $x -lt $b[0] + $b[2] - 36; $x += 50) { Rect $g (C 110 160 196) $x $y 32 34 } } }
    Rect $g $navy 0 760 768 328; Text $g 'LIVE ABOVE IT ALL' 'Arial Black' 80 'b' $wht 20 780 728 110; Text $g 'Luxury flats. Hard hat included.' 'Arial' 46 'b' (C 170 200 226) 20 890 728 70; Text $g 'TUNSTALL MEADE' 'Arial Black' 62 'b' $yel 20 974 728 90 } $navy
Poster 'ad_see.png' { param($g)
    Text $g 'IF YOU SEE' 'Arial Black' 110 'b' $blk 20 40 728 150; Text $g 'SOMETHING,' 'Arial Black' 110 'b' $blk 20 180 728 150
    Ell $g $blk 134 380 500 270; Ell $g $yel 164 404 440 222; Ell $g $blk 294 426 180 180; Ell $g $yel 340 470 40 40
    Text $g 'KEEP' 'Arial Black' 150 'b' $red 20 690 728 170; Text $g 'WALKING.' 'Arial Black' 150 'b' $red 20 840 728 170; Text $g 'Calder City Transit' 'Arial' 40 'b' $blk 20 1010 728 60 } $yel
Poster 'ad_film.png' { param($g)
    Grad $g (C 8 8 16) (C 60 8 10) 0 0 768 1088; Ell $g (C 232 226 206) 214 150 340 340
    Poly $g $blk @(60, 1088, 230, 520, 300, 470, 340, 360, 430, 360, 470, 470, 540, 520, 708, 1088); Ell $g $blk 320 250 130 160; Ell $g $red 350 316 20 14; Ell $g $red 402 316 20 14
    Text $g 'THE 3:15' 'Arial Black' 150 'b' $red 20 610 728 180; Text $g 'IT ONLY STOPS FOR YOU' 'Arial' 52 'b' $wht 20 800 728 80; Text $g 'IN CINEMAS THIS WINTER' 'Arial' 40 'b' (C 190 180 170) 20 990 728 60 } $blk

# ---- the strip of adverts over the car's windows
$c = New-Canvas 2048 192 $wht; $g = $c[1]
Rect $g $navy 0 0 508 192; Text $g 'GRISTLE & SONS' 'Arial Black' 60 'b' $yel 10 10 488 84; Text $g 'WE WILL FIND YOUR ARM' 'Arial' 40 'b' $wht 10 100 488 74
Rect $g (C 20 130 120) 512 0 508 192; Text $g 'BAD TEETH?' 'Arial Black' 76 'b' $wht 522 10 488 96; Text $g 'DR MOLARIS  555-0177' 'Arial' 40 'b' $wht 522 110 488 66
Rect $g $red 1024 0 508 192; Text $g 'PLANT 4 SAUSAGE' 'Arial Black' 60 'b' $wht 1034 10 488 84; Text $g 'IT WAS SOMEBODY' 'Arial' 44 'b' $yel 1034 100 488 74
Rect $g $yel 1536 0 512 192; Text $g 'DO NOT LEAN' 'Arial Black' 70 'b' $blk 1546 10 492 88; Text $g 'ON THE DOORS' 'Arial Black' 60 'b' $blk 1546 96 492 80
Grime $g 2048 192 10 50; Save $c 'adstrip.png'

# ---- the ticket machines' front, their screen, the booth's notice, a paper notice
$c = New-Canvas 512 1024 (C 176 180 184); $g = $c[1]
Rect $g $navy 0 0 512 130; Text $g 'TICKETS' 'Arial Black' 92 'b' $yel 10 6 492 118
RRect $g (C 30 32 36) 50 170 300 236 10; RRect $g (C 60 62 66) 384 180 90 200 8; Rect $g $blk 404 210 50 8; Rect $g $blk 404 330 50 14
for ($y = 0; $y -lt 4; $y++) { for ($x = 0; $x -lt 3; $x++) { RRect $g (C 220 222 224) (384 + $x * 32) (420 + $y * 32) 26 26 4 } }
RRect $g (C 200 160 40) 60 450 270 60 8; Text $g 'EXACT CHANGE' 'Arial Black' 34 'b' $blk 60 450 270 60
RRect $g (C 40 42 46) 110 600 292 130 12; RRect $g $blk 130 660 252 56 6; Text $g 'TAKE TICKET' 'Arial' 26 'b' $wht 110 606 292 44
Rect $g $red 0 940 512 84; Text $g 'NO REFUNDS' 'Arial Black' 54 'b' $wht 10 944 492 74
Grime $g 512 1024 14 90; Save $c 'ticket.png'
$c = New-Canvas 512 384 (C 6 28 84); $g = $c[1]; Text $g 'WELCOME TO' 'Arial' 50 'b' $wht 10 20 492 64; Text $g 'MARROW ST' 'Arial Black' 70 'b' $yel 10 84 492 90
RRect $g (C 30 120 60) 40 200 200 70 12; Text $g 'SINGLE' 'Arial' 38 'b' $wht 40 200 200 70; RRect $g (C 170 40 40) 272 200 200 70 12; Text $g 'ONE WAY' 'Arial' 38 'b' $wht 272 200 200 70; Text $g 'TOUCH TO START' 'Arial' 34 'b' (C 170 200 255) 10 300 492 60; Save $c 'ticket_screen.png'
$c = New-Canvas 512 256 $wht; $g = $c[1]; Rect $g $red 0 0 512 76; Text $g 'BOOTH CLOSED' 'Arial Black' 56 'b' $wht 8 2 496 72; Text $g 'AGENT ON BREAK' 'Arial' 50 'b' $blk 8 90 496 70; Text $g 'SINCE MARCH' 'Arial' 50 'b' $blk 8 164 496 70; Grime $g 512 256 6 70; Save $c 'booth.png'
$c = New-Canvas 384 512 $wht; $g = $c[1]; Rect $g $mcol 0 0 384 80; Text $g 'PLANNED WORK' 'Arial Black' 44 'b' $wht 6 4 372 72
$ls = @('M trains skip Marrow St', 'on nights and weekends', 'due to', '"an ongoing situation"', 'on the downtown track.', '', 'Please do not feed it.'); for ($i = 0; $i -lt $ls.Length; $i++) { Text $g $ls[$i] 'Arial' 30 'b' $blk 14 (100 + $i * 54) 356 48 }; Grime $g 384 512 6 70; Save $c 'notice.png'

# ---- graffiti (alpha = cut out): fat bubble letters with an outline and drips, thin tags
function Bubble([string]$file, [string]$t, $fill, $fill2, $edge, [int]$w = 1024, [int]$h = 448, [string]$font = 'Arial Black') {
    $c = New-Canvas $w $h (C 0 0 0 0); $g = $c[1]; $g.CompositingMode = 'SourceOver'
    $n = $t.Length; $step = ($w - 190) / $n; $i = 0
    $shapes = @()
    foreach ($ch in $t.ToCharArray()) { $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $fam = New-Object System.Drawing.FontFamily $font
        $p.AddString([string]$ch, $fam, 1, 300, (New-Object System.Drawing.PointF(0, 0)), (New-Object System.Drawing.StringFormat)); $b = $p.GetBounds()
        $m = New-Object System.Drawing.Drawing2D.Matrix; $m.Translate((95 + ($i + 0.5) * $step), ($h * 0.47 + $rng.Next(-16, 17))); $m.Rotate($rng.Next(-13, 14)); $m.Scale(($step * 1.12 / [Math]::Max($b.Width, 60)), (0.66 * $h / $b.Height)); $m.Translate((-$b.X - $b.Width / 2), (-$b.Y - $b.Height / 2)); $p.Transform($m); $shapes += , $p; $i++ }
    foreach ($pw in @(@(54, $edge), @(26, (C 240 240 236)))) { foreach ($p in $shapes) { $pn = New-Object System.Drawing.Pen($pw[1], $pw[0]); $pn.LineJoin = 'Round'; $g.DrawPath($pn, $p); $pn.Dispose() } }
    foreach ($p in $shapes) { $b = $p.GetBounds(); $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.RectangleF($b.X, ($b.Y - 2), $b.Width, ($b.Height + 4))), $fill, $fill2, 90.0); $pn = New-Object System.Drawing.Pen($edge, 9); $pn.LineJoin = 'Round'; $g.DrawPath($pn, $p); $g.FillPath($br, $p); $br.Dispose(); $pn.Dispose()
        Line $g (C 255 255 255 220) 9 ($b.X + $b.Width * 0.24) ($b.Y + $b.Height * 0.2) ($b.X + $b.Width * 0.38) ($b.Y + $b.Height * 0.14) }
    for ($k = 0; $k -lt 12; $k++) { $x = $rng.Next(80, $w - 80); $y = [int]($h * 0.8); Line $g $edge ($rng.Next(3, 7)) $x $y $x ($y + $rng.Next(10, [int]($h * 0.17))) }
    Save $c $file
}
Bubble 'graf_gore.png' 'GORE' (C 235 60 70) (C 120 10 40) (C 16 12 20)
Bubble 'graf_ribz.png' 'RIBZ' (C 90 220 240) (C 30 70 190) (C 14 14 30)
Bubble 'graf_carl.png' 'CARL?' (C 190 240 70) (C 30 140 60) (C 14 24 14)
function Tag([string]$file, [string[]]$lines, $col, [string]$font = 'Segoe Script') { $c = New-Canvas 768 384 (C 0 0 0 0); $g = $c[1]; $h = 340 / $lines.Length; for ($i = 0; $i -lt $lines.Length; $i++) { Text $g $lines[$i] $font ($h * 0.62) 'b' $col 14 (16 + $i * $h) 740 $h $col 7 }; for ($k = 0; $k -lt 7; $k++) { $x = $rng.Next(80, 690); Line $g $col 4 $x 250 $x ($rng.Next(280, 376)) }; Save $c $file }
Tag 'tag_red.png' @('it comes', 'at 3:15') (C 170 16 18)
Tag 'tag_black.png' @('do not', 'look down') (C 16 16 18)
Tag 'tag_white.png' @('vexx 86') (C 226 226 220)

# ---- (177) the ticket hall's and the crew's rooms made anew: lit headers, the departure board, the photo booth, the track diagram
$cream = C 244 232 204; $brass = C 206 164 84; $gdk = C 10 44 38
function Header([string]$file, [string]$t, $bg, $fg, [int]$w = 1024, [int]$h = 160, [string]$font = 'Georgia', [float]$size = 88) {
    $c = New-Canvas $w $h $bg; $g = $c[1]; $pn = New-Object System.Drawing.Pen($fg, 5); $g.DrawRectangle($pn, 10, 10, ($w - 20), ($h - 20)); $pn.Dispose()
    Text $g $t $font $size 'b' $fg 20 14 ($w - 40) ($h - 26); Save $c $file
}
Header 'hd_tokens.png' 'TOKENS  &  TICKETS' $gdk $cream
Header 'hd_trains.png' 'TO  ALL  TRAINS' $gdk $cream 2048 160
Header 'hd_news.png' 'MARROW  ST.  NEWS' (C 120 22 20) $cream
Header 'hd_phones.png' 'TELEPHONES' $gdk $cream 1024 160
Header 'hd_photo.png' 'PHOTOS  $3' (C 238 226 196) (C 170 26 30) 1024 256 'Arial Black' 104
Header 'hd_signal.png' 'SIGNAL ROOM  -  KEEP OUT' (C 30 32 34) (C 240 190 30) 1024 128 'Arial' 56
# four pictures in a strip: the same face, less and less of it
$c = New-Canvas 256 1024 (C 236 232 224); $g = $c[1]
for ($i = 0; $i -lt 4; $i++) { $y = 14 + $i * 252; Rect $g (C (70 + $i * 8) 74 82) 14 $y 228 238; Ell $g (C 206 180 156) 74 ($y + 46) 108 140; Rect $g (C 206 180 156) 108 ($y + 170) 40 40; Ell $g (C 96 40 44) 40 ($y + 196) 176 90; Rect $g (C 236 232 224) 14 ($y + 238) 228 14
    if ($i -lt 3) { Rect $g (C 28 26 28) 88 ($y + 96) 80 (14 + $i * 4) } ; if ($i -gt 0) { for ($k = 0; $k -lt $i * 9; $k++) { Ell $g (C 130 10 12) ($rng.Next(30, 216)) ($y + $rng.Next(20, 220)) ($rng.Next(4, 10 + $i * 9)) ($rng.Next(4, 10 + $i * 9)) } } }
Save $c 'photostrip.png'
# the departure board: rows of split flaps
$c = New-Canvas 2048 1024 (C 16 17 18); $g = $c[1]
Text $g 'DEPARTURES' 'Arial' 84 'b' $cream 40 18 900 110 $null 0 'Near'; Text $g '3:15' 'Consolas' 88 'b' (C 250 190 60) 1660 14 340 116
$rows = @(@('M', 'TANNERY POINT', 'A', '3:15', 'ON TIME'), @('R', 'CLEAVER HEIGHTS', 'B', '3:15', 'ON TIME'), @('M', 'SALTMARSH', 'A', '3:31', 'DELAYED'), @('Q', 'FERRY SLIP', 'B', '3:46', 'CANCELLED'), @('R', 'OLD ABATTOIR', 'B', '4:02', 'DELAYED'), @('M', 'NOWHERE', '-', '-:--', 'EXPRESS'))
for ($i = 0; $i -lt 6; $i++) { $y = 146 + $i * 144; $r = $rows[$i]; $col = @{ M = $mcol; R = $rcol; Q = $qcol }[$r[0]]; Bullet $g $r[0] $col 40 ($y + 6) 108
    $x = 180; foreach ($ch in $r[1].PadRight(16).ToCharArray()) { RRect $g (C 34 35 37) $x $y 62 118 8; if ($ch -ne ' ') { Text $g ([string]$ch) 'Arial' 78 'b' $cream ($x - 12) ($y + 4) 86 112 }; $x += 68 }
    $x += 14; RRect $g (C 34 35 37) $x $y 62 118 8; Text $g $r[2] 'Arial' 78 'b' $cream ($x - 12) ($y + 4) 86 112; $x += 82
    Text $g $r[3] 'Consolas' 74 'b' (C 250 190 60) $x ($y + 4) 230 112; Text $g $r[4] 'Arial' 40 'b' $(if ($r[4] -eq 'ON TIME') { C 110 220 130 } elseif ($r[4] -eq 'EXPRESS') { C 250 60 50 } else { C 250 190 60 }) ($x + 226) ($y + 6) 300 112
    Rect $g (C 6 6 7) 170 ($y + 58) 1190 4 }
Save $c 'departures.png'
# the track diagram over the signalman's desk (and what of it glows)
foreach ($glow in 0, 1) {
    $c = New-Canvas 2048 512 $(if ($glow) { C 0 0 0 } else { C 34 44 42 }); $g = $c[1]; $ln = if ($glow) { C 24 24 22 } else { C 196 196 184 }
    foreach ($y in 190, 330) { Line $g $ln 14 40 $y 2008 $y }
    foreach ($p in @(@(300, 420), @(1240, 1360))) { Line $g $ln 12 $p[0] 190 $p[1] 330 }; foreach ($p in @(@(820, 940), @(1660, 1780))) { Line $g $ln 12 $p[0] 330 $p[1] 190 }
    Path $g $ln 12 @(1460, 330, 1540, 430, 1960, 430); Path $g $ln 12 @(200, 190, 280, 96, 620, 96)
    if (-not $glow) { foreach ($s in @(@('TANNERY PT', 110), @('MARROW ST', 620), @('GRISTLE AVE', 1060), @('CLEAVER HTS', 1700))) { Rect $g (C 60 72 70) $s[1] 236 260 50; Text $g $s[0] 'Arial' 30 'b' $wht $s[1] 236 260 50 }
        Text $g 'CALDER CITY TRANSIT  -  MARROW ST INTERLOCKING' 'Arial' 30 'b' (C 210 206 186) 40 16 1000 50 $null 0 'Near'; Text $g 'DEPOT' 'Arial' 24 'b' $wht 1780 446 200 40; Text $g 'SIDING 2' 'Arial' 24 'b' $wht 380 48 200 40 }
    # lit stretches: where trains are, routes set
    foreach ($s in @(@(560, 330, 900, 330, 'r'), @(60, 190, 280, 190, 'y'), @(1380, 190, 1640, 190, 'g'), @(960, 330, 1220, 330, 'g'))) { $cl = switch ($s[4]) { 'r' { C 255 40 30 } 'y' { C 255 190 50 } default { C 60 240 110 } }; Line $g $cl 14 $s[0] $s[1] $s[2] $s[3] }
    $rg = New-Object System.Random 12; for ($i = 0; $i -lt 46; $i++) { $x = 60 + $i * 43; foreach ($y in 158, 362) { $q = $rg.NextDouble(); $cl = if ($q -lt 0.2) { C 255 40 30 } elseif ($q -lt 0.5) { C 60 240 110 } elseif ($q -lt 0.6) { C 255 190 50 } elseif ($glow) { $null } else { C 70 64 58 }; if ($cl) { Ell $g $cl $x $y 15 15 } } }
    if ($glow) { Save $c 'trackboard_glow.png' } else { Grime $g 2048 512 16 50; Save $c 'trackboard.png' }
}
foreach ($f in @(@('GasStation', 'mags.png'), @('GasStation', 'chips.png'), @('GasStation', 'packs.png'), @('Factory', 'hazard.png'), @('GasStation', 'smudge.png'), @('GasStation', 'vend_pop.png'), @('GasStation', 'vend_zing.png'), @('Factory', 'voltage.png'), @('Factory', 'screen1.png'))) { $p = Join-Path $maps "$($f[0])\Source\Signs\$($f[1])"; if (Test-Path $p) { Copy-Item $p (Join-Path $out $f[1]) -Force } }
"signs: $out"