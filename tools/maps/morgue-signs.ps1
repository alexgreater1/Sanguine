# Draws the hospital's ("Toe Tag") signs, charts, boards and screens (PNG) into UnityProject/Assets/SanguineMaps/Morgue/Source/Signs (git-ignored).
# "Harrow County" and everybody named here are made up. Run by fetch-morgue.ps1, or on its own after changing a sign. Drawing functions: factory-signs.ps1's.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$maps = Join-Path $root 'UnityProject\Assets\SanguineMaps'
$out = Join-Path $maps 'Morgue\Source\Signs'
New-Item -ItemType Directory -Force $out | Out-Null
$rng = New-Object System.Random 1313
foreach ($file in 'factory-signs.ps1', 'subway-signs.ps1') {
    $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $file), [ref]$null, [ref]$null)
    foreach ($f in $ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
}
function Grime { }          # (160) a clean hospital: nothing here is dirty
$blk = C 18 18 20; $wht = C 240 240 234; $red = C 176 26 30; $yel = C 240 190 30; $grn = C 34 92 78; $navy = C 20 38 72; $cream = C 232 226 206; $brass = C 176 140 70
$ink = C 30 40 96

# ---- the sign over the bay, plates beside the doors
$c = New-Canvas 2048 256 $grn; $g = $c[1]; Rect $g $cream 0 14 2048 6; Rect $g $cream 0 236 2048 6
Ell $g $cream 40 48 160 160; Ell $g $grn 52 60 136 136; Poly $g $cream @(112, 76, 128, 76, 128, 108, 160, 108, 160, 124, 128, 124, 128, 182, 112, 182, 112, 124, 80, 124, 80, 108, 112, 108)
Text $g 'HARROW COUNTY MORGUE' 'Georgia' 132 'b' $cream 230 24 1780 140; Text $g 'OFFICE OF THE MEDICAL EXAMINER' 'Arial' 50 'b' $cream 230 160 1780 66
Grime $g 2048 256 26 80; Save $c 'company.png'
function Door([string]$file, [string]$l1, [string]$l2) {
    $c = New-Canvas 512 192 $grn; $g = $c[1]; RRect $g $null 8 8 496 176 14 $cream 5
    Text $g $l1 'Arial' 74 'b' $cream 22 22 468 92; Text $g $l2 'Arial' 34 'b' (C 190 206 190) 22 116 468 52; Grime $g 512 192 4 50; Save $c $file
}
Door 'd_autopsy.png' 'AUTOPSY SUITE' 'gowns past this point'; Door 'd_cold.png' 'COLD STORAGE' 'keep this door shut'; Door 'd_crem.png' 'CREMATORIUM' 'hot'
Door 'd_prep.png' 'PREPARATION' 'embalmers only'; Door 'd_chapel.png' 'CHAPEL OF REST' 'quiet please'; Door 'd_office.png' 'OFFICE' 'knock first'; Door 'd_recv.png' 'RECEIVING' 'deliveries 24 hours'

# ---- notices
Warn 'bio.png' 'BIOHAZARD' $yel $blk $wht @('GLOVES, MASK', 'AND APRON', 'NO SANDWICHES') 8
Warn 'burn.png' 'DANGER' $red $wht $wht @('RETORT AT 900 C', 'STAND CLEAR OF', 'OPEN DOOR') 8
Warn 'fumes.png' 'FLAMMABLE' $red $wht $wht @('FORMALDEHYDE', 'NO FLAMES', 'NO SMOKING') 8
Warn 'check.png' 'NOTICE' $navy $wht $wht @('CHECK FOR', 'A PULSE.', 'THEN CHECK AGAIN.') 6
Warn 'tagnote.png' 'NO TAG' $grn $wht $wht @('NO DRAWER', 'ASK MARLENE', '') 6
$c = New-Canvas 512 512 (C 226 40 34); $g = $c[1]; Text $g 'FLAMMABLE' 'Arial Black' 78 'b' $wht 10 20 492 100; Poly $g $wht @(256, 130, 330, 250, 350, 340, 300, 420, 212, 420, 162, 340, 190, 270, 220, 300, 236, 210); Poly $g (C 226 40 34) @(256, 300, 290, 360, 280, 404, 232, 404, 222, 360); Text $g 'FORMALIN 37%' 'Arial Black' 54 'b' $wht 10 430 492 70; Grime $g 512 512 10 90; Save $c 'drum.png'

# ---- drawer numbers (6 x 6 plates in one picture), a toe tag
$c = New-Canvas 768 768 $cream; $g = $c[1]
for ($i = 0; $i -lt 36; $i++) { $x = ($i % 6) * 128; $y = [math]::Floor($i / 6) * 128; Rect $g (C 210 204 186) ($x + 4) ($y + 4) 120 120; RRect $g $wht ($x + 10) ($y + 16) 108 96 8 $blk 3; Text $g "$($i + 1)" 'Arial' 74 'b' $blk ($x + 12) ($y + 20) 104 88 }
Save $c 'numbers.png'
$c = New-Canvas 256 512 (C 214 190 140); $g = $c[1]; Ell $g $blk 108 24 40 40; Text $g 'NAME' 'Arial' 26 'b' $blk 16 90 224 36 $null 0 'Near'; Text $g 'CARL' 'Segoe Script' 70 'b' $ink 16 124 224 90
Text $g 'CAUSE' 'Arial' 26 'b' $blk 16 230 224 36 $null 0 'Near'; Text $g 'various' 'Segoe Script' 54 'b' $ink 16 262 224 80; Text $g 'No. 0042' 'Arial' 40 'b' $red 16 410 224 60; Rect $g $blk 16 214 224 3; Rect $g $blk 16 346 224 3; Save $c 'toetag.png'

# ---- the case board
$c = New-Canvas 1536 1024 (C 234 238 236); $g = $c[1]; Text $g 'TODAY' 'Segoe Script' 100 'b' $red 40 16 500 130 $null 0 'Near'; Text $g 'drawers free: 0' 'Segoe Script' 54 'b' $ink 900 30 600 100
$cols = @(40, 330, 640, 1090, 1496); foreach ($x in $cols) { Rect $g (C 90 96 100) $x 160 3 830 }
for ($r = 0; $r -lt 9; $r++) { Rect $g (C 90 96 100) 40 (160 + $r * 103) 1456 3 }
$rows = @(@('TABLE', 'NAME', 'CAUSE', 'NOTES'), @('1', 'Carl', 'shotgun', 'which half?'), @('2', 'Carl', 'train', 'more bags pls'), @('3', 'Carl', 'fell', 'from what??'), @('4', 'Carl', 'press', 'post thru door'), @('5', 'Carl', 'sledgehammer', 'again'), @('6', 'Carl', 'unknown', 'he was fine at lunch'), @('7', 'Carl', 'sausages', 'see Plant 4'))
for ($r = 0; $r -lt 8; $r++) { for ($k = 0; $k -lt 4; $k++) { Text $g $rows[$r][$k] $(if ($r) { 'Segoe Script' } else { 'Arial Black' }) $(if ($r) { 50 } else { 44 }) 'b' $(if ($r -eq 0) { $blk } elseif ($k -eq 3) { $red } else { $ink }) ($cols[$k] + 12) (166 + $r * 103) ($cols[$k + 1] - $cols[$k] - 20) 94 } }
Ell $g (C 180 186 196 70) 700 860 460 90; Save $c 'board.png'

# ---- X-rays (glow), an anatomy chart, a chart of organs' weights
function Xray([string]$file, [scriptblock]$d) { $c = New-Canvas 512 640 (C 6 10 14); $g = $c[1]; & $d $g; Text $g 'R' 'Arial' 40 'b' (C 210 226 236) 440 580 60 50; Save $c $file }
Xray 'xray_chest.png' { param($g)
    for ($i = 0; $i -lt 26; $i++) { Ell $g (C 90 116 134 9) (70 - $i) (70 - $i) (372 + 2 * $i) (520 + 2 * $i) }
    Ell $g (C 10 16 22 215) 104 120 132 360; Ell $g (C 10 16 22 215) 276 120 132 360
    for ($i = 0; $i -lt 9; $i++) { $y = 96 + $i * 44; Path $g (C 176 200 214 120) 13 @(248, $y, 170, ($y - 8), 104, ($y + 30), 84, ($y + 82)); Path $g (C 176 200 214 120) 13 @(264, $y, 342, ($y - 8), 408, ($y + 30), 428, ($y + 82)) }
    for ($i = 0; $i -lt 15; $i++) { RRect $g (C 206 224 234 170) 236 (40 + $i * 38) 40 30 8 }
    Ell $g (C 160 184 200 120) 220 300 150 170; Path $g (C 214 230 238 200) 16 @(250, 74, 160, 60, 80, 90); Path $g (C 214 230 238 200) 16 @(262, 74, 352, 60, 432, 90)
    Ell $g (C 250 252 255) 318 236 20 20; Ell $g (C 250 252 255) 150 330 16 16; Ell $g (C 250 252 255) 340 390 18 18; Ell $g (C 250 252 255) 200 210 14 14 }
Xray 'xray_skull.png' { param($g)
    for ($i = 0; $i -lt 18; $i++) { Ell $g (C 150 176 192 14) (92 + $i * 2) (80 + $i * 2) (328 - 4 * $i) (350 - 4 * $i) }
    Path $g (C 220 234 242 210) 12 @(110, 260, 100, 170, 150, 96, 256, 72, 362, 96, 412, 170, 402, 260, 372, 330, 352, 460, 256, 520, 160, 460, 140, 330, 110, 260)
    Ell $g (C 6 10 14 235) 152 250 84 78; Ell $g (C 6 10 14 235) 276 250 84 78; Poly $g (C 6 10 14 235) @(256, 330, 282, 384, 230, 384)
    for ($i = 0; $i -lt 8; $i++) { RRect $g (C 226 238 246 220) (178 + $i * 20) 420 16 26 5; RRect $g (C 226 238 246 220) (178 + $i * 20) 450 16 26 5 }
    RRect $g (C 252 254 255) 300 40 26 150 6; RRect $g (C 252 254 255) 276 24 74 40 8 }
$c = New-Canvas 768 1088 $cream; $g = $c[1]; Text $g 'THE HUMAN BODY' 'Georgia' 66 'b' $blk 20 16 728 90; Text $g '(COMPLETE)' 'Georgia' 36 'i' $blk 20 96 728 46
$sk = C 214 160 132; Ell $g $sk 324 150 120 150; Rect $g $sk 358 280 52 50; Poly $g $sk @(250, 330, 518, 330, 540, 380, 500, 650, 268, 650, 228, 380); Path $g $sk 50 @(262, 360, 200, 520, 176, 690); Path $g $sk 50 @(506, 360, 568, 520, 592, 690); Path $g $sk 74 @(318, 640, 306, 820, 300, 1010); Path $g $sk 74 @(450, 640, 462, 820, 468, 1010)
Ell $g (C 214 110 118) 282 360 88 150; Ell $g (C 214 110 118) 398 360 88 150; Ell $g (C 170 30 36) 366 420 62 74; Ell $g (C 122 40 30) 284 506 130 62; Ell $g (C 206 130 90) 402 510 78 60; Ell $g (C 220 140 130) 306 566 156 84; for ($i = 0; $i -lt 5; $i++) { Path $g (C 170 84 84) 5 @(322, (580 + $i * 14), 446, (580 + $i * 14)) }
$n = @(@('LUNG', 60, 420, 288, 430), @('HEART', 620, 440, 420, 452), @('LIVER', 60, 530, 292, 536), @('STOMACH', 610, 540, 470, 540), @('SAUSAGE', 60, 620, 320, 606)); foreach ($q in $n) { Text $g $q[0] 'Arial' 30 'b' $blk $q[1] ($q[2] - 20) 140 40; $x0 = if ($q[1] -lt 300) { $q[1] + 126 } else { $q[1] + 4 }; Line $g $blk 3 $x0 $q[2] $q[3] $q[4] }; Grime $g 768 1088 8 60; Save $c 'anatomy.png'
$c = New-Canvas 512 768 $wht; $g = $c[1]; Rect $g $grn 0 0 512 90; Text $g 'NORMAL WEIGHTS' 'Arial Black' 44 'b' $wht 10 6 492 78
$rows = @(@('Brain', '1400 g'), @('Heart', '300 g'), @('Lungs', '1100 g'), @('Liver', '1500 g'), @('Spleen', '170 g'), @('Kidney', '150 g'), @('Bucket', '900 g')); for ($i = 0; $i -lt 7; $i++) { Text $g $rows[$i][0] 'Arial' 50 'b' $blk 26 (108 + $i * 90) 250 80 $null 0 'Near'; Text $g $rows[$i][1] 'Arial' 50 'b' $red 270 (108 + $i * 90) 220 80 $null 0 'Far'; Rect $g (C 190 190 184) 20 (190 + $i * 90) 472 3 }; Grime $g 512 768 8 60; Save $c 'weights.png'

# ---- machines' faces
$c = New-Canvas 768 512 (C 150 156 152); $g = $c[1]; RRect $g $null 8 8 752 496 12 (C 60 64 62) 5; Text $g 'EVERLAST  No. 3' 'Georgia' 44 'b' $blk 20 14 728 60
for ($i = 0; $i -lt 3; $i++) { $x = 40 + $i * 180; Ell $g $blk $x 90 150 150; Ell $g $wht ($x + 8) 98 134 134; for ($k = 0; $k -le 8; $k++) { $a = 2.36 + $k * 0.589; Line $g $blk 4 ($x + 75 + 48 * [math]::Cos($a)) (165 + 48 * [math]::Sin($a)) ($x + 75 + 60 * [math]::Cos($a)) (165 + 60 * [math]::Sin($a)) }; $a = 2.36 + (3.6, 4.1, 1.6)[$i]; Line $g $red 6 ($x + 75) 165 ($x + 75 + 52 * [math]::Cos($a)) (165 + 52 * [math]::Sin($a)); Text $g ('CHAMBER', 'FLUE', 'GAS')[$i] 'Arial' 26 'b' $blk $x 244 150 36 }
RRect $g (C 10 14 10) 580 96 160 70 6; Text $g '904 C' 'Consolas' 54 'b' (C 255 120 30) 582 98 156 66; Text $g 'IGNITION' 'Arial' 26 'b' $blk 40 330 200 40; Ell $g $grn 100 380 80 80; Text $g 'EMERGENCY STOP' 'Arial' 26 'b' $blk 300 330 260 40; Ell $g $red 385 376 90 90; Text $g 'RAKE' 'Arial' 26 'b' $blk 590 330 140 40; RRect $g $blk 630 376 60 90 8; Grime $g 768 512 14 90; Save $c 'panel.png'
$c = New-Canvas 512 384 (C 190 196 194); $g = $c[1]; Text $g 'PERMA-FLOW II' 'Arial Black' 52 'b' $navy 10 10 492 70; for ($i = 0; $i -lt 2; $i++) { $x = 60 + $i * 210; Ell $g $blk $x 90 180 180; Ell $g $wht ($x + 9) 99 162 162; Line $g $red 7 ($x + 90) 180 ($x + 140) (130 + $i * 60); Text $g ('PRESSURE', 'FLOW')[$i] 'Arial' 28 'b' $blk $x 276 180 40 }; Text $g 'do not overfill' 'Arial' 40 'i' $red 10 324 492 50; Grime $g 512 384 8 70; Save $c 'pump.png'
$c = New-Canvas 512 320 (C 8 20 16); $g = $c[1]; Text $g 'STORE 1' 'Consolas' 44 'b' (C 120 220 180) 10 10 492 56; Text $g '-1.8 C' 'Consolas' 150 'b' (C 130 255 200) 10 70 492 170; Text $g 'DOOR OPEN' 'Consolas' 48 'b' (C 255 90 60) 10 244 492 60; Save $c 'coldled.png'

# ---- papers, a calendar, jar labels, a book's cover
$c = New-Canvas 512 704 (C 238 236 224); $g = $c[1]; Text $g 'INTAKE FORM' 'Arial Black' 46 'b' $blk 10 14 492 60; for ($i = 0; $i -lt 11; $i++) { Rect $g (C 130 130 126) 30 (130 + $i * 48) 452 3; if ($i -lt 8) { Text $g @('one (1) man', 'mostly complete', 'left arm: see box B', 'box B: missing', 'pockets: burger', 'time: yes', 'smell: strong', 'signed Marlene')[$i] 'Segoe Script' 32 'b' $ink 34 (92 + $i * 48) 440 44 $null 0 'Near' } }; Ell $g (C 120 70 30 60) 330 520 130 130; Ell $g (C 238 236 224) 342 532 106 106; Save $c 'form.png'
$c = New-Canvas 1024 256 $wht; $g = $c[1]; $jl = @('LUNG', 'BRAIN?', 'EYE x3', 'HAND L', 'KIDNEY', 'LUNCH', 'MISC.', 'CARL'); for ($i = 0; $i -lt 8; $i++) { $x = ($i % 4) * 256; $y = [math]::Floor($i / 4) * 128; RRect $g (C 240 232 206) ($x + 4) ($y + 4) 248 120 10 $red 4; Text $g $jl[$i] 'Segoe Script' 62 'b' $ink ($x + 10) ($y + 12) 236 100 }; Save $c 'jars.png'

# ---- windows that glow: stained glass for the chapel, wired frosted glass for the skylight
$c = New-Canvas 1024 1536 (C 10 10 12); $g = $c[1]
$pal = @((C 40 90 190), (C 30 60 140), (C 170 40 46), (C 220 160 40), (C 60 130 90), (C 100 60 150), (C 210 200 160))
$cx = 512; $cy = 560; $rr = @(70, 170, 280, 400, 520)
$g.SetClip((New-Object System.Drawing.Rectangle(24, 24, 976, 1488)))
for ($y = 0; $y -lt 16; $y++) { for ($x = 0; $x -lt 11; $x++) { $k = 0.55 + 0.6 * $rng.NextDouble(); $p = $pal[($x + $y * 2) % 2]; $ox = ($y % 2) * 46; Poly $g (C ([int]($p.R * $k)) ([int]($p.G * $k)) ([int]($p.B * $k))) @(($x * 100 + $ox - 46), ($y * 100 + 28), ($x * 100 + $ox + 48), ($y * 100 + 28), ($x * 100 + $ox + 48), ($y * 100 + 120), ($x * 100 + $ox - 46), ($y * 100 + 120)) } }
for ($q = 4; $q -ge 1; $q--) { $ns = 8 + $q * 4; Ell $g $blk ($cx - $rr[$q] - 6) ($cy - $rr[$q] - 6) (2 * $rr[$q] + 12) (2 * $rr[$q] + 12)
    for ($s = 0; $s -lt $ns; $s++) { $a0 = 360.0 * $s / $ns + 1.2; $sw = 360.0 / $ns - 2.4; $p = $pal[(($s + $q) % 2) * 1 + (2, 3, 0, 5)[$q - 1]]; if ($null -eq $p) { $p = $pal[6] }; $k = 0.75 + 0.45 * $rng.NextDouble(); $br = New-Object System.Drawing.SolidBrush (C ([int]($p.R * $k)) ([int]($p.G * $k)) ([int]($p.B * $k))); $g.FillPie($br, ($cx - $rr[$q]), ($cy - $rr[$q]), (2 * $rr[$q]), (2 * $rr[$q]), [float]$a0, [float]$sw); $br.Dispose() }
    Ell $g $blk ($cx - $rr[$q - 1] - 8) ($cy - $rr[$q - 1] - 8) (2 * $rr[$q - 1] + 16) (2 * $rr[$q - 1] + 16) }
Ell $g (C 250 226 150) ($cx - 66) ($cy - 66) 132 132; Path $g $blk 10 @(512, 500, 512, 620); Path $g $blk 10 @(470, 540, 554, 540)
# a lily under it
Path $g (C 50 130 70) 26 @(512, 1500, 505, 1340, 512, 1200); Poly $g (C 240 236 214) @(512, 1230, 440, 1130, 420, 1010, 486, 1080, 512, 980, 538, 1080, 604, 1010, 584, 1130); Path $g $blk 9 @(512, 1230, 440, 1130, 420, 1010, 486, 1080, 512, 980, 538, 1080, 604, 1010, 584, 1130, 512, 1230); Ell $g (C 230 170 40) 498 1110 28 60
$g.ResetClip(); foreach ($y in 24, 400, 780, 1150, 1500) { Rect $g $blk 0 ($y - 7) 1024 14 }; foreach ($x in 0, 338, 676, 1010) { Rect $g $blk $x 0 14 1536 }; Save $c 'stained.png'
$c = New-Canvas 512 512 (C 208 218 222); $g = $c[1]; for ($i = 0; $i -lt 700; $i++) { $k = $rng.Next(150, 240); Ell $g (C $k ($k + 6) ($k + 9) 26) $rng.Next(-20, 512) $rng.Next(-20, 512) $rng.Next(8, 70) $rng.Next(8, 60) }
for ($i = 0; $i -le 16; $i++) { Line $g (C 90 98 100 150) 2 ($i * 32) 0 ($i * 32) 512; Line $g (C 90 98 100 150) 2 0 ($i * 32) 512 ($i * 32) }; for ($i = 0; $i -lt 14; $i++) { Ell $g (C 70 76 62 34) $rng.Next(-30, 500) $rng.Next(-30, 500) $rng.Next(20, 130) $rng.Next(10, 50) }; Save $c 'frosted.png'

foreach ($f in @(@('Factory', 'hazard.png'), @('GasStation', 'smudge.png'), @('Factory', 'voltage.png'), @('Subway', 'exit.png'), @('Construction', 'facade_brick.png'), @('Construction', 'facade_flats.png'))) { $p = Join-Path $maps "$($f[0])\Source\Signs\$($f[1])"; if (Test-Path $p) { Copy-Item $p (Join-Path $out $f[1]) -Force } }

# ================================================================== (161) the hospital: clean, white, one teal
$teal = C 0 112 124; $tealD = C 0 66 76; $tealL = C 196 226 228; $pure = C 252 253 253; $grey = C 92 104 110; $em = C 214 22 30; $scr = C 6 16 22
function Cross($g, $col, [float]$x, [float]$y, [float]$s) { $a = $s * 0.33; Rect $g $col ($x + $a) $y ($s - 2 * $a) $s; Rect $g $col $x ($y + $a) $s ($s - 2 * $a) }
function Arrow($g, $col, [string]$d, [float]$x, [float]$y, [float]$s) {      # l r u d, in a box of side s
    $c = @{ l = @(0.02, 0.5, 0.45, 0.08, 0.45, 0.34, 0.98, 0.34, 0.98, 0.66, 0.45, 0.66, 0.45, 0.92); u = @(0.5, 0.02, 0.92, 0.45, 0.66, 0.45, 0.66, 0.98, 0.34, 0.98, 0.34, 0.45, 0.08, 0.45) }
    $q = switch ($d) { 'l' { $c.l } 'r' { $k = 0; $c.l | ForEach-Object { if ($k++ % 2 -eq 0) { 1 - $_ } else { $_ } } } 'u' { $c.u } 'd' { $k = 0; $c.u | ForEach-Object { if ($k++ % 2 -eq 1) { 1 - $_ } else { $_ } } } }
    $k = 0; Poly $g $col ([float[]]($q | ForEach-Object { if ($k++ % 2 -eq 0) { $x + $_ * $s } else { $y + $_ * $s } }))
}
# lit signs
$c = New-Canvas 2048 224 $tealD; $g = $c[1]; Cross $g $pure 40 36 152; Text $g 'HARROW COUNTY GENERAL' 'Segoe UI Semibold' 128 '' $pure 220 20 1790 180; Save $c 'front.png'
$c = New-Canvas 1536 256 $em; $g = $c[1]; Cross $g $pure 44 52 152; Text $g 'EMERGENCY' 'Segoe UI Black' 170 '' $pure 220 14 1290 228; Save $c 'emergency.png'
$c = New-Canvas 1024 512 $pure; $g = $c[1]; Cross $g $teal 60 130 220; Text $g 'Harrow County' 'Segoe UI Light' 92 '' $tealD 310 110 690 130; Text $g 'GENERAL' 'Segoe UI Black' 122 '' $teal 310 220 690 150; Text $g 'You are in good hands.' 'Segoe UI' 38 '' $grey 310 372 690 60; Save $c 'logo.png'
# plates beside doors: a number, a name
function Plate2([string]$file, [string]$no, [string]$name, [string]$sub = '') {
    $c = New-Canvas 512 320 $pure; $g = $c[1]; Rect $g $teal 0 0 512 96; Text $g $no 'Segoe UI Black' 66 '' $pure 20 6 472 84
    Text $g $name 'Segoe UI Semibold' 66 '' $tealD 14 114 484 104; if ($sub) { Text $g $sub 'Segoe UI' 34 '' $grey 14 226 484 62 }; Save $c $file
}
Plate2 'p_er.png' 'G 01' 'EMERGENCY'; Plate2 'p_wc.png' 'G 02' 'WC' 'all genders, all shapes'; Plate2 'p_pharm.png' 'G 03' 'PHARMACY' 'staff only'; Plate2 'p_ctrl.png' 'G 04' 'MRI CONTROL'; Plate2 'p_mri.png' 'G 05' 'MRI' 'no metal. really.'
Plate2 'p_supply.png' 'G 06' 'SUPPLIES'; Plate2 'p_morgue.png' 'G 07' 'MORTUARY' 'quiet please'; Plate2 'p_crem.png' 'G 08' 'CREMATORY' 'hot'; Plate2 'p_stairs.png' 'G 09' 'STAIRS'; Plate2 'p_lift.png' 'G 10' 'LIFT' 'max. 8 persons'; Plate2 'p_laundry.png' 'G 11' 'LAUNDRY'
Plate2 'p_ward.png' '1 01' 'WARD ONE' 'visitors 2 to 4'; Plate2 'p_lab.png' '1 02' 'LABORATORY'; Plate2 'p_dir.png' '1 03' 'DIRECTOR' 'knock first'; Plate2 'p_iso1.png' '1 04' 'ISOLATION A'; Plate2 'p_iso2.png' '1 05' 'ISOLATION B' 'do not feed'
Plate2 'p_or.png' '1 06' 'THEATRE' 'scrub in'; Plate2 'p_icu.png' '1 07' 'INTENSIVE CARE'; Plate2 'p_canteen.png' '1 08' 'CANTEEN' 'open always'; Plate2 'p_stairs2.png' '1 09' 'STAIRS'; Plate2 'p_lift2.png' '1 10' 'LIFT' 'max. 8 persons'
# boards hung across the corridors
function Way([string]$file, $rows) {
    $c = New-Canvas 1024 320 $teal; $g = $c[1]; $h = 320 / $rows.Length
    for ($i = 0; $i -lt $rows.Length; $i++) { $r = $rows[$i]; $y = $i * $h; if ($i) { Rect $g $tealL 24 ($y - 2) 976 4 }; $s = $h * 0.52; if ($r[0] -eq 'r') { Arrow $g $pure 'r' (1000 - $s) ($y + $h * 0.24) $s; Text $g $r[1] 'Segoe UI Semibold' ($h * 0.5) '' $pure 24 $y (940 - $s) $h $null 0 'Far' } else { Arrow $g $pure $r[0] 24 ($y + $h * 0.24) $s; Text $g $r[1] 'Segoe UI Semibold' ($h * 0.5) '' $pure (48 + $s) $y (940 - $s) $h $null 0 'Near' } }; Save $c $file
}
Way 'way_gw.png' @(@('l', 'Emergency'), @('r', 'Mortuary')); Way 'way_ge.png' @(@('u', 'MRI  Pharmacy'), @('u', 'Laundry')); Way 'way_g0.png' @(@('u', 'Reception  Exit'), @('u', 'Emergency  Mortuary'))
Way 'way_uw.png' @(@('u', 'Ward One  Theatre'), @('u', 'Intensive Care')); Way 'way_ue.png' @(@('u', 'Canteen  Lift'), @('u', 'Laboratory  Isolation'))
# the directory in the lobby
$c = New-Canvas 768 1152 $pure; $g = $c[1]; Rect $g $teal 0 0 768 150; Text $g 'Where to?' 'Segoe UI Black' 92 '' $pure 30 14 700 120 $null 0 'Near'
$y = 176; foreach ($b in @(@('1', @('Ward One', 'Theatre', 'Intensive Care', 'Laboratory', 'Isolation', 'Canteen')), @('G', @('Emergency', 'MRI', 'Pharmacy', 'Mortuary', 'Crematory', 'Laundry')))) { Rect $g $tealD 30 $y 110 440; Text $g $b[0] 'Segoe UI Black' 130 '' $pure 30 ($y + 120) 110 180; $k = 0; foreach ($n in $b[1]) { Text $g $n 'Segoe UI' 50 '' $tealD 170 ($y + 6 + $k * 72) 580 66 $null 0 'Near'; $k++ }; $y += 480 }; Save $c 'directory.png'
# posters
function Post([string]$file, $bg, [scriptblock]$d) { $c = New-Canvas 768 1088 $bg; $g = $c[1]; & $d $g; Save $c $file }
Post 'po_wash.png' $pure { param($g) Rect $g $teal 0 0 768 260; Text $g 'WASH YOUR' 'Segoe UI Black' 104 '' $pure 20 14 728 120; Text $g 'HANDS' 'Segoe UI Black' 128 '' $pure 20 122 728 130; $k = 1; foreach ($s in 'wet them', 'soap them', 'rub them', 'think about it', 'rinse', 'they are never clean') { Ell $g $teal 60 (270 + $k * 116 - 80) 84 84; Text $g "$k" 'Segoe UI Black' 58 '' $pure 60 (270 + $k * 116 - 80) 84 84; Text $g $s 'Segoe UI Semibold' 54 '' $tealD 170 (270 + $k * 116 - 84) 580 92 $null 0 'Near'; $k++ } }
Post 'po_pain.png' $pure { param($g) Text $g 'HOW MUCH DOES IT HURT?' 'Segoe UI Black' 60 '' $tealD 10 30 748 90; $cols = @((C 90 180 90), (C 160 190 70), (C 235 190 50), (C 235 130 40), (C 214 22 30), (C 60 10 14)); $names = 'fine', 'a bit', 'a lot', 'hospital', 'morgue', 'Carl'; for ($i = 0; $i -lt 6; $i++) { $x = 60 + ($i % 2) * 340; $y = 150 + [Math]::Floor($i / 2) * 300; Ell $g $cols[$i] $x $y 210 210; Ell $g $blk ($x + 52) ($y + 66) 26 34; Ell $g $blk ($x + 132) ($y + 66) 26 34; $m = 26 - $i * 13; Path $g $blk 12 @(($x + 58), ($y + 146 - $m * 0.3), ($x + 105), ($y + 146 + $m), ($x + 152), ($y + 146 - $m * 0.3)); Text $g $names[$i] 'Segoe UI Semibold' 46 '' $blk ($x - 40) ($y + 214) 290 60 } }
Post 'po_donor.png' $teal { param($g) Text $g 'BE AN' 'Segoe UI Light' 120 '' $pure 20 60 728 150; Text $g 'ORGAN DONOR' 'Segoe UI Black' 96 '' $pure 10 200 748 130; Path $g $pure 26 @(384, 800, 200, 620, 220, 480, 330, 470, 384, 560, 438, 470, 548, 480, 568, 620, 384, 800); Text $g 'You are not using' 'Segoe UI' 62 '' $pure 20 860 728 80; Text $g 'all of them.' 'Segoe UI' 62 '' $pure 20 940 728 80 }
Post 'po_quiet.png' $pure { param($g) Ell $g $tealL 164 150 440 440; Rect $g $teal 352 250 64 300; Ell $g $teal 334 210 100 100; Text $g 'QUIET' 'Segoe UI Black' 170 '' $tealD 10 640 748 200; Text $g 'people are dying here' 'Segoe UI' 56 '' $grey 10 850 748 80 }
Post 'po_robot.png' $scr { param($g) Text $g 'MEET YOUR SURGEON' 'Segoe UI Black' 66 '' $pure 10 50 748 100; Path $g $pure 60 @(200, 860, 200, 620, 420, 420, 590, 560); Ell $g $teal 150 570 100 100; Ell $g $teal 370 370 100 100; Rect $g $pure 110 860 180 60; Path $g $em 16 @(590, 560, 600, 700); Text $g '99 % steady hands' 'Segoe UI' 56 '' (C 120 220 220) 10 950 748 80 }
# screens
function Screen([string]$file, [int]$w, [int]$h, [scriptblock]$d) { $c = New-Canvas $w $h $scr; $g = $c[1]; & $d $g; Save $c $file }
$beat = @(0, 0, 0, 0, -8, 6, -70, 96, -26, 0, 0, -14, -20, -12, 0, 0)
Screen 'vitals.png' 768 512 { param($g) $rows = @(@((C 60 240 110), 90, 1.0, '72'), @((C 60 210 250), 230, 0.35, '98'), @((C 250 220 70), 350, 0.25, '16')); foreach ($r in $rows) { $xy = @(); for ($i = 0; $i -lt 48; $i++) { $xy += 14 + $i * 11.4; $v = if ($r[2] -eq 1.0) { $beat[$i % 16] } else { 46 * [Math]::Sin($i * 0.75 * (1 + (1 - $r[2]) * 0.2)) }; $xy += $r[1] - $v * $(if ($r[2] -eq 1.0) { 0.75 } else { $r[2] * 1.3 }) }; Path $g $r[0] 5 $xy; Text $g $r[3] 'Consolas' 110 'b' $r[0] 570 ($r[1] - 66) 190 120 }; Text $g '120/80' 'Consolas' 70 'b' (C 250 250 250) 420 420 330 80; Text $g 'BED 3   CARL' 'Consolas' 40 'b' (C 150 170 180) 16 440 330 60 $null 0 'Near' }
Screen 'flat.png' 768 512 { param($g) Path $g (C 60 240 110) 6 @(14, 110, 560, 110); Path $g (C 60 210 250) 6 @(14, 240, 560, 240); Path $g (C 250 220 70) 6 @(14, 360, 560, 360); $k = 0; foreach ($y in 44, 174, 294) { Text $g '0' 'Consolas' 110 'b' @((C 60 240 110), (C 60 210 250), (C 250 220 70))[$k++] 570 $y 190 120 }; Rect $g $em 14 420 740 76; Text $g 'ASYSTOLE' 'Consolas' 64 'b' $pure 14 420 740 76 }
Screen 'desk.png' 768 480 { param($g) Rect $g $teal 0 0 768 50; Text $g 'Harrow County General   Admissions' 'Segoe UI Semibold' 28 '' $pure 14 4 740 42 $null 0 'Near'; $n = 'Carl, C.', 'Carl, C.', 'Carl, C.', 'Karl, C.', 'Carl, C.', 'Carl, C.', 'Carl, C.'; $s = 'waiting', 'waiting', 'in parts', 'typo', 'theatre', 'mortuary', 'waiting'; for ($i = 0; $i -lt 7; $i++) { Rect $g (C $(if ($i % 2) { 14 } else { 22 }) 34 42) 10 (62 + $i * 57) 748 52; Text $g $n[$i] 'Segoe UI' 32 '' $pure 26 (62 + $i * 57) 300 52 $null 0 'Near'; Text $g $s[$i] 'Segoe UI' 32 '' $(if ($i -in 2, 5) { C 255 110 100 } else { C 130 220 200 }) 400 (62 + $i * 57) 340 52 $null 0 'Near' } }
Screen 'mriscan.png' 768 480 { param($g) for ($k = 0; $k -lt 3; $k++) { $x = 16 + $k * 250; Rect $g (C 0 0 0) $x 16 236 380; Ell $g (C 150 156 160) ($x + 28) 46 180 300; Ell $g (C 40 44 48) ($x + 40) 60 156 272; for ($i = 0; $i -lt 16; $i++) { $a = $i * 0.39; Path $g (C 128 134 138) 11 @(($x + 118), 196, ($x + 118 + [Math]::Cos($a) * 62), (196 + [Math]::Sin($a) * 120)) }; Ell $g (C 200 206 210) ($x + 92) 150 52 90 }; Text $g 'no metal found   (yet)' 'Consolas' 34 'b' (C 130 220 200) 16 412 736 50 }
Screen 'robot.png' 768 512 { param($g) Text $g 'SURGEON MK 2' 'Segoe UI Black' 58 '' $pure 16 10 736 76 $null 0 'Near'; Path $g (C 130 220 220) 14 @(120, 400, 120, 260, 260, 180, 390, 270); Ell $g $teal 96 236 48 48; Ell $g $teal 236 156 48 48; $k = 0; foreach ($s in 'SAW', 'DRILL', 'NEEDLE', 'SURPRISE') { Rect $g (C 18 44 52) 450 (110 + $k * 88) 300 76; Text $g $s 'Segoe UI Semibold' 44 '' $(if ($k -eq 0) { C 255 210 90 } else { C 160 220 224 }) 450 (110 + $k * 88) 300 76; $k++ }; Text $g 'consent: assumed' 'Consolas' 34 'b' (C 255 120 110) 16 440 420 50 $null 0 'Near' }
Screen 'liftind.png' 256 128 { param($g) Text $g 'G' 'Consolas' 100 'b' (C 255 150 40) 10 0 110 124; Arrow $g (C 255 150 40) 'u' 146 22 84 }
Screen 'washpanel.png' 512 128 { param($g) Rect $g (C 200 206 210) 0 0 512 128; Rect $g $scr 20 24 190 80; Text $g '90 C' 'Consolas' 60 'b' (C 130 230 230) 20 24 190 80; Ell $g $blk 250 24 80 80; Rect $g $pure 286 28 8 30; foreach ($i in 0, 1, 2) { Ell $g @($grn, $yel, $em)[$i] (360 + $i * 48) 44 36 36 } }
# warnings, labels, the ambulance, the canteen's board
Warn 'magnet.png' 'MAGNET ON' $em $pure $pure @('ALWAYS', 'NO METAL', 'NO IMPLANTS') 0; Warn 'oxygen.png' 'OXYGEN' $teal $pure $pure @('NO FLAMES', 'NO SPARKS', 'NO SHOOTING') 0
$c = New-Canvas 1024 512 $pure; $g = $c[1]; Text $g 'AMBULANCE' 'Segoe UI Black' 150 '' $em 0 40 1024 190; Rect $g $em 0 262 1024 70; Rect $g $teal 0 348 1024 34; Text $g '911' 'Segoe UI Black' 100 '' $teal 380 390 264 118; Save $c 'amb.png'
$c = New-Canvas 1024 512 $pure; $g = $c[1]; $nm = 'NOPAIN', 'SLEEPOL', 'CARLIUM', 'PLACEBO', 'WAKE-UP', 'OOPSIE', 'DOZE 500', 'FORGETIN'; $cl = @($teal, $navy, $em, $grey, $yel, (C 130 70 160), (C 40 130 80), (C 230 120 60)); for ($i = 0; $i -lt 8; $i++) { $x = ($i % 4) * 256; $y = [Math]::Floor($i / 4) * 256; Rect $g $pure $x $y 256 256; Rect $g $cl[$i] $x ($y + 150) 256 70; Text $g $nm[$i] 'Segoe UI Black' 48 '' $cl[$i] ($x + 4) ($y + 40) 248 80; Text $g '20 tablets' 'Segoe UI' 30 '' $pure ($x + 4) ($y + 158) 248 50 }; Save $c 'pills.png'
$c = New-Canvas 1024 640 $tealD; $g = $c[1]; Text $g 'TODAY' 'Segoe UI Black' 90 '' $pure 40 16 940 110 $null 0 'Near'; $k = 0; foreach ($r in @(@('Soup', '2.10'), @('Soup (red)', '2.10'), @('Mystery meat', '3.50'), @('Meat, no mystery', '9.00'), @('Coffee', '1.00'), @('Good coffee', 'no'))) { Text $g $r[0] 'Segoe UI' 56 '' $pure 40 (130 + $k * 80) 640 76 $null 0 'Near'; Text $g $r[1] 'Segoe UI' 56 '' (C 255 214 120) 700 (130 + $k * 80) 280 76 $null 0 'Far'; $k++ }; Save $c 'menu.png'
# the labels over the theatre's two switch boxes
foreach ($r in @(@('sw_straps.png', 'STRAPS'), @('sw_surgeon.png', 'SURGEON'), @('sw_lift.png', 'LIFT'), @('sw_magnet.png', 'MAGNET'), @('sw_cremator.png', 'CREMATOR'), @('sw_ironer.png', 'IRONER'))) { $c = New-Canvas 768 256 $teal; $g = $c[1]; Text $g $r[1] 'Segoe UI Black' 130 '' $pure 10 30 748 190; Save $c $r[0] }
# ================================================================== (162) what is pressed: the surgeon's touch screen, the lift's panels, the machines' own panels
# the screen, 1536 x 1024: its tiles lie where MorguePanels.cs puts what is touched (OpTile: the same numbers there)
Screen 'touch.png' 1536 1140 { param($g)
    $edge = C 0 150 162; $fill = C 10 44 54; $soft = C 120 190 196; $body = C 34 104 114; $line = C 60 200 208
    Rect $g $teal 0 0 1536 92; Text $g 'SURGEON MK 2' 'Segoe UI Black' 58 '' $pure 40 4 700 84 $null 0 'Near'; RRect $g $scr 680 11 840 70 10 (C 0 90 100) 3      # (the message window: the surgeon's words are laid on it, MorguePanels.cs)
    for ($i = 0; $i -lt 20; $i++) { Line $g (C 14 34 42) 1 (400 + $i * 38.7) 104 (400 + $i * 38.7) 630; if ($i -lt 15) { Line $g (C 14 34 42) 1 400 (104 + $i * 37.5) 1136 (104 + $i * 37.5) } }
    # him, lying: his right is on the left (drawn for a taller screen, then scaled)
    function At([float]$x, [float]$y) { return @((768 + ($x - 768) * 0.73), (108 + ($y - 126) * 0.73)) }
    $st = $g.Save(); $g.TranslateTransform(768, 108); $g.ScaleTransform(0.73, 0.73); $g.TranslateTransform(-768, -126)
    Ell $g $body 718 130 100 118; Rect $g $body 748 236 40 40
    Poly $g $body @(660, 268, 876, 268, 900, 300, 872, 520, 664, 520, 636, 300)
    Path $g $body 44 @(652, 292, 592, 400, 548, 520); Path $g $body 44 @(884, 292, 944, 400, 988, 520); Ell $g $body 520 508 50 60; Ell $g $body 966 508 50 60
    Path $g $body 66 @(706, 510, 694, 650, 690, 780); Path $g $body 66 @(830, 510, 842, 650, 846, 780); Ell $g $body 660 768 58 42; Ell $g $body 818 768 58 42
    $g.Restore($st)
    # where: rings, lines to the tiles
    $spots = @(@(748, 172, 0), @(618, 352, 1), @(740, 350, 2), @(692, 650, 3), @(700, 560, 4), @(768, 252, 5), @(918, 352, 6), @(780, 460, 7), @(844, 650, 8), @(836, 560, 9))
    foreach ($q in $spots) { $p = At $q[0] $q[1]; $tx = 400; if ($q[2] -ge 5) { $tx = 1136 }; $ty = 108 + ($q[2] % 5) * 106 + 47; Line $g (C 40 130 140) 3 $p[0] $p[1] $tx $ty; Ell $g $line ($p[0] - 12) ($p[1] - 12) 24 24; Ell $g $scr ($p[0] - 6) ($p[1] - 6) 12 12 }
    $l = @('DRILL HEAD', 'RIGHT ARM OFF', 'OPEN CHEST', 'DRILL KNEE (R)', 'RIGHT LEG OFF'); $r = @('HEAD OFF', 'LEFT ARM OFF', 'OPEN BELLY', 'DRILL KNEE (L)', 'LEFT LEG OFF')
    for ($i = 0; $i -lt 5; $i++) { $y = 108 + $i * 106; foreach ($s in @(@(40, $l[$i]), @(1136, $r[$i]))) { RRect $g $fill $s[0] $y 360 94 18 $edge 4; Text $g $s[1] 'Segoe UI Semibold' 40 '' $pure ($s[0] + 6) ($y + 10) 348 74 } }
    # (168) what the claw does: a part of him gripped and pulled off
    $rim = C 235 96 40; RRect $g (C 40 16 12) 40 636 1456 98 16 (C 120 44 24) 3; Text $g 'TEAR OFF' 'Segoe UI Black' 38 '' $rim 48 650 206 70; $t = @('HEAD', 'R ARM', 'L ARM', 'R LEG', 'L LEG', 'IN TWO'); for ($i = 0; $i -lt 6; $i++) { $x = 262 + $i * 207; RRect $g (C 74 24 16) $x 642 193 86 16 $rim 4; Text $g $t[$i] 'Segoe UI Semibold' 40 '' $pure ($x + 4) 649 185 74 }
    $m = @(@('LETHAL INJECTION', $fill, (C 220 80 70), 34), @('KEEP HIM ALIVE', (C 14 70 48), (C 70 220 130), 34), @('PEEL HIS SKIN', $fill, $edge, 34), @('RESTART HEART', (C 84 66 6), (C 255 214 40), 34)); for ($i = 0; $i -lt 4; $i++) { $x = 40 + $i * 369; RRect $g $m[$i][1] $x 744 349 100 18 $m[$i][2] 4; Text $g $m[$i][0] 'Segoe UI Semibold' $m[$i][3] '' $pure ($x + 4) 757 341 74 }
    $b = @(@('STRAP DOWN', $teal, $edge, 34), @('LET GO', $fill, $edge, 40), @('STOP', (C 176 20 28), (C 250 90 90), 46), @("DO IT`nYOURSELF", (C 190 110 10), (C 255 200 90), 34), @('LIGHTS', (C 20 24 40), (C 150 160 220), 40)); for ($i = 0; $i -lt 5; $i++) { $x = 40 + $i * 295; RRect $g $b[$i][1] $x 980 276 130 18 $b[$i][2] 4; Text $g $b[$i][0] 'Segoe UI Black' $b[$i][3] '' $pure ($x + 4) 1000 268 90 }
    # (172) the iron, the acid, the cold, the stapler, somebody's arm
    $n5 = @(@('STOP BLEEDING', (C 84 34 8), (C 255 140 40)), @('ACID', (C 34 62 10), (C 160 230 40)), @('FREEZE + SMASH', (C 14 52 88), (C 150 225 255)), @('STAPLE HIM SHUT', (C 44 54 60), (C 200 212 218)), @('SEW A PART ON', (C 44 54 60), (C 200 212 218))); for ($i = 0; $i -lt 5; $i++) { $x = 40 + $i * 295; RRect $g $n5[$i][1] $x 860 276 100 18 $n5[$i][2] 4; Text $g $n5[$i][0] 'Segoe UI Semibold' 33 '' $pure ($x + 4) 874 268 72 }
}
# (166) what the surgeon's displays are written with: 96 letters of 64 x 80 (16 a row, from the space on), under them pictures of 256 x 256: saw, scalpel, gripper, drill / the injection that
# keeps him alive, the lethal one, ready (a hand), a heart (the same places in FlowCore.Surgeon.Screen.cs and MorguePanels.cs)
$c = New-Canvas 1024 2048 $scr; $g = $c[1]; $lt = C 150 240 240      # (172: twice as tall, room for more tools)
for ($i = 1; $i -lt 95; $i++) { Text $g ([string][char](32 + $i)) 'Consolas' 74 'b' $lt (($i % 16) * 64 - 20) ([Math]::Floor($i / 16) * 80 - 2) 104 84 }
function At2([int]$i, [scriptblock]$d) { $st = $g.Save(); $g.TranslateTransform(($i % 4) * 256, 512 + [Math]::Floor($i / 4) * 256); $g.SetClip((New-Object System.Drawing.RectangleF 0, 0, 256, 256)); RRect $g (C 12 52 60) 10 10 236 236 26 (C 0 150 162) 5; & $d; $g.Restore($st) }
$am = C 255 190 60; $st2 = C 210 226 228; $dk = C 12 52 60
At2 0 { $xy = @(); for ($k = 0; $k -lt 56; $k++) { $a = $k * 0.1122; $r = @(92, 78)[$k % 2]; $xy += 128 + $r * [Math]::Cos($a); $xy += 128 + $r * [Math]::Sin($a + $(if ($k % 2) { 0.05 } else { 0 })) }; Poly $g $am $xy; Ell $g $dk 100 100 56 56; Ell $g $am 118 118 20 20 }
At2 1 { $g.TranslateTransform(128, 128); $g.RotateTransform(45); Rect $g $st2 -13 -104 26 106; Rect $g $dk -5 -90 10 60; Poly $g $am @(-13, 8, 13, 8, 17, 50, 4, 92, -13, 104) }
At2 2 { Path $g $am 20 @(128, 128, 70, 92, 76, 40, 112, 34); Path $g $am 20 @(128, 128, 186, 92, 180, 40, 144, 34); Rect $g $st2 112 128 32 92; Ell $g $st2 106 106 44 44; Ell $g $dk 119 119 18 18 }
At2 3 { Rect $g $st2 62 36 132 62; Rect $g $st2 104 98 48 26; Rect $g $am 116 124 24 78; Poly $g $am @(116, 202, 140, 202, 128, 230); for ($k = 0; $k -lt 4; $k++) { Line $g $dk 7 112 (146 + $k * 18) 144 (134 + $k * 18) } }
function Syringe($col) { $g.TranslateTransform(128, 128); $g.RotateTransform(45); Rect $g $st2 -26 -62 52 100; Rect $g $col -18 -24 36 56; Rect $g $st2 -5 -96 10 40; Rect $g $st2 -22 -106 44 12; Rect $g $st2 -10 38 20 14; Rect $g $st2 -2.5 52 5 56 }
At2 4 { $s0 = $g.Save(); Syringe (C 70 230 130); $g.Restore($s0); $e = C 70 230 130; Ell $g $e 164 30 30 30; Ell $g $e 188 30 30 30; Poly $g $e @(166, 52, 216, 52, 191, 84) }
At2 5 { $s0 = $g.Save(); Syringe (C 255 70 60); $g.Restore($s0); $e = C 255 90 80; Ell $g $e 160 26 58 50; Rect $g $e 174 64 30 24; Ell $g $dk 170 44 15 16; Ell $g $dk 193 44 15 16; Rect $g $dk 187 72 4 16 }
At2 6 { Ell $g $st2 72 104 112 112; foreach ($q in @(@(72, 60), @(101, 40), @(130, 44), @(159, 66))) { RRect $g $st2 $q[0] $q[1] 25 90 12 }; $s0 = $g.Save(); $g.TranslateTransform(78, 176); $g.RotateTransform(-48); RRect $g $st2 -12 -66 25 74 12; $g.Restore($s0) }
At2 7 { $e = C 255 70 70; Ell $g $e 46 56 92 92; Ell $g $e 118 56 92 92; Poly $g $e @(54, 124, 202, 124, 128, 216) }
# (172) a hot iron, acid, a snowflake, a staple, needle and thread
At2 8 { $h = C 255 110 30; Rect $g $st2 112 24 32 92; Rect $g $dk 112 52 32 8; Rect $g $dk 112 72 32 8; Poly $g $h @(100, 116, 156, 116, 164, 178, 92, 178); foreach ($q in 74, 118, 162) { Path $g $h 9 @($q, 232, ($q + 12), 220, ($q - 2), 206, ($q + 10), 192) } }
At2 9 { $a = C 170 235 50; Poly $g $a @(128, 26, 170, 104, 86, 104); Ell $g $a 80 74 96 96; Ell $g $dk 100 104 22 30; Path $g $a 14 @(34, 206, 70, 206, 84, 226, 100, 206, 150, 206, 162, 234, 176, 206, 222, 206) }
At2 10 { $a = C 160 230 255; $g.TranslateTransform(128, 128); for ($k = 0; $k -lt 6; $k++) { Rect $g $a -6 -98 12 98; $s0 = $g.Save(); $g.TranslateTransform(0, -62); $g.RotateTransform(48); Rect $g $a -5 -34 10 36; $g.RotateTransform(-96); Rect $g $a -5 -34 10 36; $g.Restore($s0); $g.RotateTransform(60) } }
At2 11 { Path $g $st2 20 @(64, 196, 64, 78, 192, 78, 192, 196); Poly $g $st2 @(54, 190, 74, 190, 64, 222); Poly $g $st2 @(182, 190, 202, 190, 192, 222); Line $g (C 220 60 50) 10 34 150 48 150; Line $g (C 220 60 50) 10 84 150 172 150; Line $g (C 220 60 50) 10 208 150 224 150 }
At2 12 { $s0 = $g.Save(); $g.TranslateTransform(128, 128); $g.RotateTransform(40); Poly $g $st2 @(-9, -98, 9, -98, 3, 104, -3, 104); Rect $g $dk -3 -88 6 26; $g.Restore($s0); Path $g $am 9 @(186, 58, 226, 90, 196, 140, 226, 176, 178, 214, 120, 200, 86, 226, 40, 206) }
# (173) a hammer, a heart with a bolt through it
At2 13 { $g.TranslateTransform(128, 128); $g.RotateTransform(38); Rect $g $st2 -10 -44 20 146; RRect $g $am -66 -92 132 54 8; Rect $g $dk -40 -92 6 54; Rect $g $dk 34 -92 6 54; Rect $g $dk -10 56 20 6; Rect $g $dk -10 70 20 6 }
At2 14 { $e = C 255 70 70; Ell $g $e 40 52 96 96; Ell $g $e 120 52 96 96; Poly $g $e @(50, 122, 206, 122, 128, 220); Poly $g $dk @(152, 30, 84, 138, 118, 138, 92, 226, 176, 112, 138, 112, 172, 30); Poly $g $am @(146, 44, 98, 130, 128, 130, 106, 200, 162, 120, 128, 120, 160, 44) }
Save $c 'mk2.png'
# the lift: beside its doors (320 x 896), in the car (384 x 1184), what floor it is on
$c = New-Canvas 320 896 (C 206 211 214); $g = $c[1]; RRect $g $null 6 6 308 884 16 (C 150 156 160) 4; Text $g 'LIFT' 'Segoe UI Black' 76 '' $tealD 10 14 300 100; Arrow $g $teal 'u' 88 118 56; Arrow $g $teal 'd' 176 118 56
Text $g 'CALL' 'Segoe UI Semibold' 44 '' $tealD 10 326 300 60; Rect $g (C 150 156 160) 30 398 260 3; Text $g 'DOORS' 'Segoe UI Semibold' 40 '' $tealD 10 540 300 54; Text $g 'staff key' 'Segoe UI' 28 '' $grey 10 588 300 40
RRect $g $em 18 640 284 240 14; Text $g 'CABLE RELEASE' 'Segoe UI Black' 31 '' $pure 18 646 284 48; Text $g 'do not press' 'Segoe UI Semibold' 32 '' $pure 18 828 284 46; Save $c 'lifthall.png'
$c = New-Canvas 384 1184 (C 206 211 214); $g = $c[1]; RRect $g $null 6 6 372 1172 16 (C 150 156 160) 4; RRect $g $blk 60 40 264 140 10; Text $g 'max. 8 persons' 'Segoe UI' 32 '' $grey 10 190 364 48; Text $g '(whole ones)' 'Segoe UI' 26 '' $grey 10 230 364 38
Text $g '1' 'Segoe UI Black' 96 '' $tealD 30 290 110 130; Text $g 'G' 'Segoe UI Black' 96 '' $tealD 30 460 110 130; Rect $g (C 150 156 160) 40 640 304 3; Text $g 'DOORS' 'Segoe UI Semibold' 40 '' $tealD 20 700 180 60; RRect $g $em 24 850 336 306 14; Text $g 'CABLE RELEASE' 'Segoe UI Black' 38 '' $pure 24 860 336 54; Text $g 'really, do not press' 'Segoe UI Semibold' 32 '' $pure 24 1098 336 46; Save $c 'liftcar.png'
foreach ($q in @(@('liftg.png', 'G', 'u'), @('lift1.png', '1', 'd'))) { $c = New-Canvas 256 128 $scr; $g = $c[1]; Text $g $q[1] 'Consolas' 100 'b' (C 255 150 40) 10 0 110 124; Arrow $g (C 255 150 40) $q[2] 146 22 84; Save $c $q[0] }
# the machines' panels (576 x 384): a title, a readout, what each button does
function Pan([string]$file, [string]$title, [string]$read, [string]$sub, [string]$go, [string]$stop) {
    $c = New-Canvas 576 384 (C 214 219 222); $g = $c[1]; RRect $g $null 5 5 566 374 14 (C 150 156 160) 4; Rect $g $teal 10 10 556 72; Text $g $title 'Segoe UI Black' 46 '' $pure 14 14 548 62
    RRect $g $scr 24 98 330 92 8; Text $g $read 'Consolas' 60 'b' (C 130 240 230) 26 100 326 88; Text $g $sub 'Segoe UI' 28 '' $grey 366 110 196 70
    Text $g $go 'Segoe UI Black' 34 '' $grn 40 330 210 44; Text $g $stop 'Segoe UI Black' 34 '' $em 326 330 210 44; Save $c $file
}
$c = New-Canvas 360 118 (C 9 14 17); $g = $c[1]; RRect $g $null 3 3 354 112 18 (C 52 62 66) 4; Text $g 'DONE' 'Segoe UI Semibold' 40 '' (C 92 104 108) 6 22 348 74; Save $c 'touchgone.png'
Pan 'pan_ironer.png' 'FLATWORK IRONER' '180 C' "keep hands`nout. both." 'START' 'STOP'
Pan 'pan_cremator.png' 'RETORT 1' '904 C' "one at`na time" 'CHARGE' 'OPEN'
Pan 'pan_magnet.png' 'MAGNET' '3.0 TESLA' "no metal`nin there" 'RAMP UP' 'QUENCH'
foreach ($f in 'vend_pop.png', 'vend_zing.png') { $p = Join-Path $maps "GasStation\Source\Signs\$f"; if (Test-Path $p) { Copy-Item $p (Join-Path $out $f) -Force } }
"signs: $((Get-ChildItem $out -Filter *.png).Count) in $out"
