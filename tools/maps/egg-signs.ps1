# (184) Draws the one picture the easter eggs need (the board game in the hospital) into UnityProject/Assets/SanguineMaps/Eggs/Source/Signs (git-ignored).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'UnityProject\Assets\SanguineMaps\Eggs\Source\Signs'; New-Item -ItemType Directory -Force $out | Out-Null
$b = New-Object System.Drawing.Bitmap 1024, 640; $g = [System.Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAlias'
function C($r, $gg, $bb) { [System.Drawing.Color]::FromArgb($r, $gg, $bb) }
function Br($c) { New-Object System.Drawing.SolidBrush $c }
$ink = C 40 22 20
function Blob($c, $x, $y, $w, $h) { $g.FillEllipse((Br $c), [single]$x, [single]$y, [single]$w, [single]$h); $p = New-Object System.Drawing.Pen $ink, 5; $g.DrawEllipse($p, [single]$x, [single]$y, [single]$w, [single]$h) }
function Limb($pts, $w) { $q = [System.Drawing.PointF[]]($pts | % { New-Object System.Drawing.PointF $_[0], $_[1] }); foreach ($k in @(@(($w + 10), $ink), @($w, (C 236 190 158)))) { $p = New-Object System.Drawing.Pen $k[1], $k[0]; $p.StartCap = $p.EndCap = 'Round'; $p.LineJoin = 'Round'; $g.DrawLines($p, $q) } }
$g.Clear((C 244 196 52)); $g.FillRectangle((Br (C 196 34 28)), 0, 0, 1024, 92); $g.FillRectangle((Br (C 226 230 226)), 40, 330, 944, 210)
$f = New-Object System.Drawing.Font 'Arial Black', 46, ([System.Drawing.FontStyle]::Italic), ([System.Drawing.GraphicsUnit]::Pixel); $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
$g.DrawString('CUT-UP CARL', $f, (Br (C 255 244 214)), (New-Object System.Drawing.RectangleF 0, 4, 1024, 88), $sf)
$f2 = New-Object System.Drawing.Font 'Arial', 24, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString('THE GAME OF STEADY HANDS   -   AGES 8 AND UP', $f2, (Br $ink), (New-Object System.Drawing.RectangleF 0, 578, 1024, 50), $sf)
# him, lying down: head on the left, feet on the right
Limb @(@(600, 400), @(740, 392), @(890, 372)) 62; Limb @(@(600, 470), @(740, 478), @(890, 500)) 62
Limb @(@(350, 370), @(420, 300), @(530, 262)) 44; Limb @(@(350, 500), @(430, 556), @(540, 560)) 44
Blob (C 236 190 158) 290 350 350 172; Blob (C 236 190 158) 118 344 190 178
$g.FillRectangle((Br $ink), 192, 352, 26, 160)
# the holes and what is in them
foreach ($h in @(@(372, 392, 62, 46), @(470, 408, 84, 40), @(560, 400, 46, 66), @(730, 372, 70, 30), @(402, 462, 46, 30), @(470, 286, 40, 26), @(840, 484, 44, 26))) { Blob (C 150 18 16) $h[0] $h[1] $h[2] $h[3]; $g.FillEllipse((Br (C 70 6 8)), [single]($h[0] + 6), [single]($h[1] + 5), [single]($h[2] - 14), [single]($h[3] - 14)) }
foreach ($t in @(@('BROKEN HEART', 372, 236), @('BUTTERFLIES', 640, 300), @('FUNNY BONE', 480, 224), @('BAD KNEE', 760, 318), @('ATHLETE''S FOOT', 850, 548))) { $g.DrawString($t[0], (New-Object System.Drawing.Font 'Arial', 17, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)), (Br $ink), [single]($t[1] - 40), [single]$t[2]) }
$g.Dispose(); $b.Save((Join-Path $out 'cutup.png')); $b.Dispose()
