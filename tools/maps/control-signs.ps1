# (163) Draws the faces of the machines' controls (PNG) into the Source/Signs of the factory, the building site and the subway (git-ignored).
# The places of buttons, levers and dials on them, in pixels, are the same numbers as in UnityProject/Assets/SanguineMaps/Editor/Controls.cs.
# Run by fetch-factory.ps1, fetch-construction.ps1 and fetch-subway.ps1, or on its own after changing one.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$maps = Join-Path $root 'UnityProject\Assets\SanguineMaps'
$rng = New-Object System.Random 1631
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'factory-signs.ps1'), [ref]$null, [ref]$null)
foreach ($f in $ast.FindAll({ param($a) $a -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
function Line($g, $col, [float]$w, [float]$x0, [float]$y0, [float]$x1, [float]$y1) { $p = New-Object System.Drawing.Pen($col, $w); $g.DrawLine($p, $x0, $y0, $x1, $y1); $p.Dispose() }
function Ring($g, $col, [float]$w, [float]$cx, [float]$cy, [float]$r) { $p = New-Object System.Drawing.Pen($col, $w); $g.DrawEllipse($p, $cx - $r, $cy - $r, 2 * $r, 2 * $r); $p.Dispose() }
function Folder([string]$m) { $d = Join-Path $maps "$m\Source\Signs"; New-Item -ItemType Directory -Force $d | Out-Null; Set-Variable -Name out -Value $d -Scope Script }
# brushed or painted plate: fine streaks, screws in the corners, wear at the edges
function Plate0($g, [int]$w, [int]$h, $base, [int]$streak = 5, [bool]$screws = $true) {
    $g.Clear($base)
    for ($y = 0; $y -lt $h; $y += 2) { $k = $rng.Next(-$streak, $streak + 1); Rect $g (C ($base.R + $k) ($base.G + $k) ($base.B + $k)) 0 $y $w 2 }
    if ($screws) { foreach ($x in 20, ($w - 20)) { foreach ($y in 20, ($h - 20)) { Ell $g (C 40 42 44) ($x - 9) ($y - 9) 18 18; Ell $g (C 168 170 170) ($x - 7) ($y - 7) 14 14; $a = $rng.NextDouble() * 3.1; Line $g (C 40 42 44) 3 ($x - 6 * [Math]::Cos($a)) ($y - 6 * [Math]::Sin($a)) ($x + 6 * [Math]::Cos($a)) ($y + 6 * [Math]::Sin($a)) } } }
}
# engraved label: a dark strip with pale letters
function Lab($g, [string]$s, [float]$cx, [float]$cy, [float]$w, [float]$h, $bg, $fg, [float]$size = 0) { if ($size -le 0) { $size = $h * 0.74 }; RRect $g $bg ($cx - $w / 2) ($cy - $h / 2) $w $h 6; Text $g $s 'Arial' $size 'b' $fg ($cx - $w / 2 + 4) ($cy - $h / 2) ($w - 8) $h }
# a strip of tape somebody wrote on
function Tape($g, [string]$s, [float]$x, [float]$y, [float]$w, [float]$h, [float]$turn) {
    $st = $g.Save(); $g.TranslateTransform($x, $y); $g.RotateTransform($turn); Rect $g (C 226 218 186) 0 0 $w $h; for ($i = 0; $i -lt $h; $i += 5) { Rect $g (C 214 204 170) ($rng.Next(0, 5)) $i 4 5; Rect $g (C 214 204 170) ($w - 4 - $rng.Next(0, 4)) $i 4 5 }
    Text $g $s 'Segoe Print' ($h * 0.62) '' (C 30 34 60) 6 -2 ($w - 12) $h; $g.Restore($st)
}
$blk = C 20 21 22; $wht = C 238 237 230; $red = C 186 22 20; $yel = C 240 190 24; $grn = C 24 118 58

# ================================================================ Night Shift
Folder 'Factory'
# the line's desk (864 x 576): an ammeter at (196, 214) r 128, the lamp (430, 118), START (432, 318), STOP (676, 300)
$c = New-Canvas 864 576 (C 118 126 122); $g = $c[1]; Plate0 $g 864 576 (C 118 126 122) 3
Lab $g 'LINE 1' 610 66 300 62 $blk $wht; Text $g 'CONVEYOR + PRESS' 'Arial' 32 'b' $blk 484 100 350 44
Ell $g $blk 56 74 280 280; Ell $g (C 236 232 214) 68 86 256 256
for ($i = 0; $i -le 20; $i++) { $a = (-50 + $i * 5) * [Math]::PI / 180; $l = $(if ($i % 5 -eq 0) { 30 } elseif ($i % 2 -eq 0) { 20 } else { 12 }); $col = $(if ($i -ge 17) { $red } else { $blk }); Line $g $col $(if ($i % 5 -eq 0) { 6 } else { 3 }) (196 + 112 * [Math]::Sin($a)) (232 - 112 * [Math]::Cos($a)) (196 + (112 - $l) * [Math]::Sin($a)) (232 - (112 - $l) * [Math]::Cos($a)) }
Text $g '0' 'Arial' 30 'b' $blk 96 178 50 34; Text $g '200' 'Arial' 30 'b' $red 238 178 70 34; Text $g 'AMPERES' 'Arial' 24 'b' $blk 120 268 152 30; Lab $g 'DRIVE LOAD' 196 384 230 38 $blk $wht
Lab $g 'RUNNING' 430 182 150 34 $blk $wht; Lab $g 'START' 432 432 170 46 $grn $wht; Lab $g 'STOP' 676 446 200 54 $red $wht; Ell $g $yel 584 208 184 184; Ring $g $blk 3 676 300 91
Tape $g "don't ride it. AGAIN." 62 446 262 54 -3; Grime $g 864 576 14 40; Save $c 'ctl_line.png'
# the crusher's lever (480 x 320)
$c = New-Canvas 480 320 (C 28 30 32); $g = $c[1]; Plate0 $g 480 320 (C 28 30 32) 2; Text $g 'CRUSHER CR-1' 'Arial' 60 'b' $wht 30 28 420 70; Rect $g $yel 40 104 400 5
Text $g 'PUSH' 'Arial Black' 58 'b' (C 90 214 120) 34 120 200 74; Text $g 'RUN' 'Arial Black' 58 'b' $wht 250 120 190 74; Text $g 'PULL' 'Arial Black' 58 'b' (C 238 76 60) 34 194 200 74; Text $g 'STOP' 'Arial Black' 58 'b' $wht 250 194 190 74
Text $g 'look down first' 'Arial' 26 'i' (C 176 176 170) 40 268 400 34; Grime $g 480 320 8 40; Save $c 'ctl_crusher.png'
# the shredder's cabinet door (512 x 768): the handle (256, 318), its 0 at the left and I on top; the stop button (256, 604)
$c = New-Canvas 512 768 (C 150 154 152); $g = $c[1]; Plate0 $g 512 768 (C 150 154 152) 3
Rect $g $blk 40 40 432 104; Text $g 'SHREDDER SH-1' 'Arial' 54 'b' $yel 48 42 416 62; Text $g 'MAIN ISOLATOR' 'Arial' 30 'b' $wht 48 98 416 40
RRect $g (C 40 42 44) 126 188 260 260 26; Text $g 'I' 'Arial Black' 52 'b' $wht 216 188 80 66; Text $g '0' 'Arial Black' 52 'b' $wht 126 284 66 70; Text $g 'ON' 'Arial' 30 'b' (C 40 130 66) 296 170 100 40; Text $g 'OFF' 'Arial' 30 'b' $red 40 300 84 40
Ell $g $yel 158 506 196 196; Ring $g $blk 3 256 604 97; Text $g 'EMERGENCY STOP' 'Arial' 30 'b' $blk 60 456 392 40; Tape $g 'NOT a bin' 296 706 176 42 -4; Grime $g 512 768 14 46; Save $c 'ctl_shredder.png'
# the fan's switch (384 x 576): its lever is on the viewer's right side; the lamp (192, 470)
$c = New-Canvas 384 576 (C 104 110 114); $g = $c[1]; Plate0 $g 384 576 (C 104 110 114) 3
Text $g 'EXHAUST FAN' 'Arial' 48 'b' $wht 30 40 324 56; Text $g 'EF-1' 'Arial Black' 60 'b' $yel 30 92 324 74; RRect $g $red 34 184 200 86 8; Text $g '600 VOLTS' 'Arial' 36 'b' $wht 36 186 196 80
Text $g 'ON' 'Arial Black' 50 'b' (C 96 220 124) 240 176 110 60; Poly $g (C 96 220 124) @(296, 246, 330, 292, 262, 292); Text $g 'OFF' 'Arial Black' 50 'b' (C 244 84 66) 236 352 120 60; Poly $g (C 244 84 66) @(296, 344, 330, 300, 262, 300)
Text $g 'it pulls' 'Arial' 34 'i' $wht 34 290 190 44; Text $g 'harder than' 'Arial' 34 'i' $wht 34 326 190 44; Text $g 'it looks' 'Arial' 34 'i' $wht 34 362 190 44; Lab $g 'RUNNING' 192 528 180 34 $blk $wht; Grime $g 384 576 12 50; Save $c 'ctl_fan.png'

# ================================================================ Hard Hat Area
Folder 'Construction'
# the crane's radio remote (768 x 384): sticks (150, 196) and (618, 196), its screen, the red button (384, 296), the lamp (384, 176)
$c = New-Canvas 768 384 (C 34 36 38); $g = $c[1]; Plate0 $g 768 384 (C 34 36 38) 2 $false
Text $g 'TC-1  TOWER CRANE' 'Arial' 32 'b' (C 244 150 40) 214 8 340 42; RRect $g (C 14 22 18) 262 54 244 92 8 (C 90 94 96) 3; Text $g 'LOAD 2.3 t' 'Consolas' 36 'b' (C 130 230 150) 268 58 232 44; Text $g 'WIND 4 m/s' 'Consolas' 26 '' (C 130 230 150) 268 100 232 40
foreach ($x in 150, 618) { Ring $g (C 120 124 126) 4 $x 196 92; Poly $g $wht @($x, 82, ($x - 16), 100, ($x + 16), 100); Poly $g $wht @($x, 310, ($x - 16), 292, ($x + 16), 292) }
Text $g 'SLEW/REACH' 'Arial' 26 'b' $wht 44 38 212 38; Text $g 'DRIVE IT' 'Arial' 32 'b' (C 110 226 140) 50 330 200 40; Text $g 'HOIST' 'Arial' 30 'b' $wht 538 38 160 38; Text $g 'NEXT LOAD' 'Arial' 32 'b' (C 110 226 140) 520 330 200 40
Ell $g $yel 324 236 120 120; Text $g 'LET GO' 'Arial' 28 'b' (C 250 90 70) 324 200 120 36; Text $g 'READY' 'Arial' 22 'b' $wht 404 163 84 28; Save $c 'ctl_crane.png'
# the table saw's plate (384 x 128) and the mixer's (256 x 320: its handle (128, 176), 0 at the left, I on top)
$c = New-Canvas 384 128 (C 236 234 226); $g = $c[1]; Plate0 $g 384 128 (C 236 234 226) 2 $false; Rect $g (C 24 74 140) 0 0 384 62; Text $g 'TABLE SAW' 'Arial Black' 44 'b' $wht 10 2 364 58; Text $g 'red paddle stops it' 'Arial' 30 'b' $blk 10 66 364 54; Save $c 'ctl_saw.png'
$c = New-Canvas 256 320 (C 40 42 44); $g = $c[1]; Plate0 $g 256 320 (C 40 42 44) 2; Text $g 'MIXER' 'Arial Black' 44 'b' (C 244 140 30) 30 20 196 56; Text $g 'I' 'Arial Black' 40 'b' (C 96 220 124) 98 72 60 50; Text $g '0' 'Arial Black' 40 'b' (C 244 84 66) 18 150 52 54; Text $g 'arms OUT' 'Arial' 28 'b' $wht 30 266 196 36; Save $c 'ctl_mixer.png'

# ================================================================ Mind the Gap
Folder 'Subway'
# the dispatcher's key (512 x 512): the lock (256, 292), the lamp (414, 304)
$c = New-Canvas 512 512 (C 176 180 180); $g = $c[1]; Plate0 $g 512 512 (C 176 180 180) 6
RRect $g (C 20 60 44) 44 44 424 92 8; Text $g 'DISPATCHER' 'Arial' 58 'b' $wht 50 46 412 88; Text $g 'TURN TO SEND THE EXPRESS' 'Arial' 27 'b' $blk 40 150 432 40; Ring $g (C 60 64 66) 4 256 292 74
Text $g 'HOLD' 'Arial' 26 'b' $blk 140 196 90 34; Text $g 'SEND' 'Arial' 26 'b' (C 20 110 60) 330 200 100 34; Text $g 'TRAIN' 'Arial' 26 'b' $blk 344 340 140 32; Text $g 'CALLED' 'Arial' 26 'b' $blk 344 368 140 32; Save $c 'ctl_train.png'
# the emergency train stop (512 x 640): the button (256, 366)
$c = New-Canvas 512 640 (C 176 20 20); $g = $c[1]; Plate0 $g 512 640 (C 176 20 20) 3; Rect $g $wht 36 40 440 150; Text $g 'EMERGENCY' 'Arial Black' 66 'b' $red 42 40 428 78; Text $g 'TRAIN STOP' 'Arial Black' 62 'b' $blk 42 110 428 78
Ell $g $wht 126 236 260 260; Ring $g $blk 4 256 366 129; Text $g 'PUSH IN' 'Arial' 40 'b' $wht 40 506 432 50; Text $g 'penalty for improper use: paperwork' 'Arial' 24 '' $wht 30 560 452 40; Grime $g 512 640 6 30; Save $c 'ctl_tstop.png'
# the third rails' switch (512 x 704): its lever is on the viewer's right side; the lamp (150, 560)
$c = New-Canvas 512 704 (C 30 74 58); $g = $c[1]; Plate0 $g 512 704 (C 30 74 58) 3; Rect $g $wht 36 44 440 150; Text $g 'TRACTION' 'Arial Black' 70 'b' $blk 42 42 428 80; Text $g 'CURRENT' 'Arial Black' 66 'b' $blk 42 112 428 80
RRect $g $red 40 226 250 170 10; Text $g 'DANGER' 'Arial Black' 52 'b' $wht 44 230 242 70; Text $g '750 V DC' 'Arial' 46 'b' $wht 44 300 242 80
Text $g 'ON' 'Arial Black' 60 'b' (C 120 232 150) 310 226 170 74; Poly $g (C 120 232 150) @(396, 306, 436, 356, 356, 356); Text $g 'OFF' 'Arial Black' 60 'b' (C 252 110 90) 310 440 170 74; Poly $g (C 252 110 90) @(396, 430, 436, 380, 356, 380)
Text $g 'RAILS LIVE' 'Arial' 36 'b' $wht 196 536 280 50; Tape $g 'ask Ray. (Ray is dead)' 60 620 390 46 -1.5; Grime $g 512 704 10 40; Save $c 'ctl_rail.png'
# the escalator's panel, one at each end (512 x 640): STOP (256, 214), the key (140, 470), the turn-round button (372, 470), the lamp (256, 548)
$c = New-Canvas 512 640 (C 184 187 187); $g = $c[1]; Plate0 $g 512 640 (C 184 187 187) 6; Rect $g $red 36 40 440 66; Text $g 'EMERGENCY STOP' 'Arial' 50 'b' $wht 42 40 428 66; Ell $g $yel 158 116 196 196; Ring $g $blk 3 256 214 97
Rect $g (C 90 94 96) 40 336 432 4; Ring $g (C 60 64 66) 4 140 470 58; Text $g 'RUN' 'Arial' 36 'b' $blk 60 350 160 40; Text $g 'again: faster' 'Arial' 24 'b' $blk 50 384 180 30; Text $g 'UP / DOWN' 'Arial' 36 'b' $blk 282 350 190 40; Text $g 'turns it round' 'Arial' 24 'b' $blk 282 384 190 30
Text $g 'hold children, laces and ties' 'Arial' 25 '' $blk 40 586 432 34; Save $c 'ctl_escal.png'
"control faces drawn: $((Get-ChildItem (Join-Path $maps '*\Source\Signs\ctl_*.png')).Count)"