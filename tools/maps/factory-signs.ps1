# Draws the factory's signs and pictures (PNG) into UnityProject/Assets/SanguineMaps/Factory/Source/Signs (git-ignored).
# The company is made up: "DRAYMOOR STEEL WORKS". Run by fetch-factory.ps1, or on its own after changing a sign.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'UnityProject\Assets\SanguineMaps\Factory\Source\Signs'
New-Item -ItemType Directory -Force $out | Out-Null
$rng = New-Object System.Random 2468

function C([int]$r, [int]$g, [int]$b, [int]$a = 255) { [System.Drawing.Color]::FromArgb($a, [Math]::Max(0, [Math]::Min(255, $r)), [Math]::Max(0, [Math]::Min(255, $g)), [Math]::Max(0, [Math]::Min(255, $b))) }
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
function Ell($g, $col, [float]$x, [float]$y, [float]$w, [float]$h) { $br = New-Object System.Drawing.SolidBrush($col); $g.FillEllipse($br, $x, $y, $w, $h); $br.Dispose() }
function Poly($g, $col, [float[]]$xy) {
    $pts = New-Object 'System.Drawing.PointF[]' ($xy.Length / 2)
    for ($i = 0; $i -lt $pts.Length; $i++) { $pts[$i] = New-Object System.Drawing.PointF($xy[2 * $i], $xy[2 * $i + 1]) }
    $br = New-Object System.Drawing.SolidBrush($col); $g.FillPolygon($br, $pts); $br.Dispose()
}
# rust / grime runs down a sign, dirt spots
function Grime($g, [int]$w, [int]$h, [int]$n, [int]$a) {
    for ($i = 0; $i -lt $n; $i++) {
        $x = $rng.Next(0, $w); $y = $rng.Next(0, [int]($h * 0.6)); $len = $rng.Next([int]($h * 0.2), $h)
        $wd = 2 + $rng.Next(0, [int]($w / 60) + 2)
        for ($k = 0; $k -lt $len; $k += 2) { Rect $g (C 70 40 20 ([int]($a * (1 - $k / $len)))) ($x + [math]::Sin($k * 0.05) * 2) ($y + $k) $wd 2 }
    }
    for ($i = 0; $i -lt $n * 3; $i++) { $s = $rng.Next(4, [int]($w / 12) + 6); Ell $g (C 40 30 20 ([int]($a * 0.35))) $rng.Next(-10, $w) $rng.Next(-10, $h) $s ($s * 0.7) }
}
# a warning sign in the usual layout: a coloured header band with a word, then lines of black text on a light ground
function Warn([string]$file, [string]$word, $band, $wordCol, $ground, [string[]]$lines, [int]$grime = 14, [int]$w = 512, [int]$h = 384) {
    $c = New-Canvas $w $h $ground; $g = $c[1]
    Rect $g $band 0 0 $w ([int]($h * 0.29))
    Text $g $word 'Arial Black' 82 'b' $wordCol 10 4 ($w - 20) ([int]($h * 0.27))
    $top = [int]($h * 0.33); $lh = [int](($h - $top - 12) / $lines.Length)
    for ($i = 0; $i -lt $lines.Length; $i++) { Text $g $lines[$i] 'Arial Black' 54 'b' (C 22 22 22) 12 ($top + $i * $lh) ($w - 24) $lh }
    Grime $g $w $h $grime 120
    Save $c $file
}

# the company sign over the front: faded white on dark blue, rust running down
$c = New-Canvas 1024 256 (C 22 40 74); $g = $c[1]
Rect $g (C 205 205 196) 10 10 1004 6; Rect $g (C 205 205 196) 10 240 1004 6
Text $g 'DRAYMOOR STEEL WORKS' 'Arial Black' 92 'b' (C 218 216 206) 20 22 984 140
Text $g 'STAMPING  -  FORGING  -  PLANT 2' 'Arial' 40 'b' (C 186 190 196) 20 160 984 70
Grime $g 1024 256 28 160
Save $c 'company.png'

$yel = C 236 186 18; $blk = C 22 22 22; $red = C 200 28 24; $wht = C 236 234 226
Warn 'press.png' 'DANGER' $blk $red $yel @('HYDRAULIC PRESS', 'NEVER REACH', 'UNDER THE RAM')
Warn 'crusher.png' 'DANGER' $blk $red $yel @('CRUSHER ROLLERS', 'NO ENTRY WHILE', 'MACHINE RUNS')
Warn 'shredder.png' 'WARNING' $blk $yel $yel @('SHREDDER PIT', 'FALL AND', 'ENTANGLEMENT HAZARD')
Warn 'hot.png' 'DANGER' $red $wht $wht @('MOLTEN METAL', 'HEAT RESISTANT', 'PPE REQUIRED')
Warn 'fan.png' 'CAUTION' $yel $blk $wht @('EXHAUST FAN', 'GUARD REMOVED', 'KEEP CLEAR')

# high voltage: a lightning bolt beside the words
$c = New-Canvas 512 384 $yel; $g = $c[1]
Rect $g $blk 0 0 512 110
Text $g 'DANGER' 'Arial Black' 82 'b' $red 10 4 492 104
Poly $g $blk @(70, 135, 140, 135, 108, 230, 150, 230, 58, 360, 84, 255, 44, 255)
Text $g 'HIGH' 'Arial Black' 60 'b' $blk 170 128 330 80
Text $g 'VOLTAGE' 'Arial Black' 60 'b' $blk 170 205 330 80
Text $g 'AUTHORIZED ONLY' 'Arial Black' 36 'b' $blk 170 290 330 60
Grime $g 512 384 12 120
Save $c 'voltage.png'

# blue mandatory sign
$c = New-Canvas 512 384 $wht; $g = $c[1]
Rect $g (C 20 72 160) 0 0 512 110
Text $g 'MANDATORY' 'Arial Black' 70 'b' $wht 10 4 492 104
Text $g 'EAR AND EYE' 'Arial Black' 54 'b' (C 20 60 140) 12 125 488 80
Text $g 'PROTECTION' 'Arial Black' 54 'b' (C 20 60 140) 12 200 488 80
Text $g 'IN THIS AREA' 'Arial Black' 44 'b' $blk 12 285 488 70
Grime $g 512 384 10 110
Save $c 'ppe.png'

# the safety board: no days without an accident
$c = New-Canvas 768 512 (C 20 92 52); $g = $c[1]
Rect $g (C 230 230 220) 12 12 744 4; Rect $g (C 230 230 220) 12 496 744 4
Text $g 'THIS PLANT HAS WORKED' 'Arial Black' 60 'b' $wht 20 26 728 80
RRect $g $wht 274 116 220 200 14 (C 60 60 60) 6
Text $g '0' 'Arial Black' 190 'b' $red 274 110 220 210
Text $g 'DAYS WITHOUT A' 'Arial Black' 56 'b' $wht 20 330 728 70
Text $g 'LOST TIME ACCIDENT' 'Arial Black' 56 'b' $wht 20 395 728 70
Grime $g 768 512 16 130
Save $c 'days.png'

# lockout / tagout notice (paper on the wall)
$c = New-Canvas 384 512 (C 232 230 220); $g = $c[1]
Rect $g $red 0 0 384 70
Text $g 'LOCKOUT / TAGOUT' 'Arial Black' 40 'b' $wht 8 4 368 62
$steps = @('1  NOTIFY THE SHIFT LEAD', '2  STOP THE MACHINE', '3  ISOLATE ALL ENERGY', '4  LOCK AND TAG EACH POINT', '5  RELEASE STORED PRESSURE', '6  TRY TO START: NOTHING', '7  NOW WORK SAFELY')
for ($i = 0; $i -lt $steps.Length; $i++) { Text $g $steps[$i] 'Arial' 22 'b' $blk 18 (88 + $i * 50) 350 44 $null 0 'Near' }
Rect $g (C 160 160 150) 18 448 348 2
Text $g 'THE RAM CAN FALL WITH THE POWER OFF' 'Arial' 16 'b' $red 10 456 364 40
Grime $g 384 512 6 90
Save $c 'lockout.png'

# a red danger tag (hangs on the press controls)
$c = New-Canvas 256 448 (C 236 232 222); $g = $c[1]
Ell $g (C 120 120 120) 104 14 48 48; Ell $g (C 236 232 222) 116 26 24 24
Rect $g $red 0 74 256 120
Text $g 'DANGER' 'Arial Black' 60 'b' $wht 6 80 244 108
Text $g 'DO NOT' 'Arial Black' 48 'b' $blk 6 210 244 70
Text $g 'OPERATE' 'Arial Black' 48 'b' $blk 6 280 244 70
Rect $g (C 90 90 90) 30 380 196 2
Text $g 'SIGNED' 'Arial' 20 'i' (C 70 70 70) 6 390 244 40
Grime $g 256 448 4 80
Save $c 'tag.png'

# green exit sign (glows)
$c = New-Canvas 512 192 (C 18 140 60); $g = $c[1]
RRect $g $null 8 8 496 176 16 $wht 6
Text $g 'EXIT' 'Arial Black' 110 'b' $wht 40 20 300 150
Poly $g $wht @(360, 70, 420, 70, 420, 40, 480, 96, 420, 152, 420, 122, 360, 122)
Save $c 'exit.png'

# yellow / black hazard stripes, worn, tiling (45 degrees, period 256 px along x)
$c = New-Canvas 512 512 $yel; $g = $c[1]
for ($k = -4; $k -lt 8; $k++) {
    $x0 = $k * 128
    Poly $g $blk @($x0, 0, ($x0 + 64), 0, ($x0 + 64 + 512), 512, ($x0 + 512), 512)
}
for ($i = 0; $i -lt 260; $i++) {
    $x = $rng.Next(0, 512); $y = $rng.Next(0, 512); $l = $rng.Next(6, 60)
    $pn = New-Object System.Drawing.Pen((C 150 146 136 ($rng.Next(60, 200))), (1 + $rng.Next(0, 3)))
    $g.DrawLine($pn, $x, $y, $x + $l, $y + $rng.Next(-6, 7)); $pn.Dispose()
}
for ($i = 0; $i -lt 40; $i++) { $s = $rng.Next(10, 70); Ell $g (C 70 60 50 ($rng.Next(30, 110))) $rng.Next(-20, 512) $rng.Next(-20, 512) $s ($s * 0.6) }
Save $c 'hazard.png'

# molten metal (its colour and its glow): flowing hot liquid, white-yellow to orange, with dark cooling crust drifting on it in
# patches, broken into plates by glowing cracks. Noise worked out per pixel (C#), periodic so it tiles without seams.
Add-Type -TypeDefinition @'
using System;
public static class Lava {
    static float Hash(int x, int y, int seed) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return (h & 0xFFFFFF) / 16777215f; } }
    static float Smooth(float t) { return t * t * (3 - 2 * t); }
    static int Wrap(int v, int per) { return ((v % per) + per) % per; }
    static float Noise(float x, float y, int per, int seed) {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        float u = Smooth(x - x0), v = Smooth(y - y0);
        float a = Hash(Wrap(x0, per), Wrap(y0, per), seed), b = Hash(Wrap(x0 + 1, per), Wrap(y0, per), seed);
        float c = Hash(Wrap(x0, per), Wrap(y0 + 1, per), seed), d = Hash(Wrap(x0 + 1, per), Wrap(y0 + 1, per), seed);
        float ab = a + (b - a) * u, cd = c + (d - c) * u;
        return ab + (cd - ab) * v;
    }
    static float Fbm(float x, float y, int per, int seed, int oct) {
        float s = 0, amp = 0.5f, tot = 0;
        for (int i = 0; i < oct; i++) { s += amp * Noise(x, y, per, seed + i * 17); tot += amp; x *= 2; y *= 2; per *= 2; amp *= 0.5f; }
        return s / tot;
    }
    static void Worley(float x, float y, int n, int seed, out float f1, out float f2) {
        int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
        f1 = 9; f2 = 9;
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
            int gx = cx + i, gy = cy + j, wx = Wrap(gx, n), wy = Wrap(gy, n);
            float px = gx + 0.12f + 0.76f * Hash(wx, wy, seed), py = gy + 0.12f + 0.76f * Hash(wx, wy, seed + 99);
            float d = (float)Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
            if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
        }
    }
    static float SS(float a, float b, float x) { float t = Math.Max(0f, Math.Min(1f, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
    public static int[] Make(int size) {
        var px = new int[size * size];
        float[] tk = { 0f, 0.16f, 0.36f, 0.58f, 0.8f, 1f };
        int[,] rgb = { { 26, 9, 6 }, { 84, 20, 8 }, { 196, 52, 10 }, { 255, 122, 18 }, { 255, 198, 66 }, { 255, 244, 200 } };
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) {
            float u = x / (float)size, v = y / (float)size;
            float wx = Fbm(u * 4, v * 4, 4, 11, 3) - 0.5f, wy = Fbm(u * 4 + 5.2f, v * 4 + 1.3f, 4, 23, 3) - 0.5f;
            float uu = u + wx * 0.09f, vv = v + wy * 0.09f;
            float liquid = Fbm(uu * 6, vv * 6, 6, 3, 4);
            float f1, f2; Worley(uu * 7, vv * 7, 7, 41, out f1, out f2);
            float edge = f2 - f1;
            float crust = SS(0.44f, 0.6f, Fbm(uu * 3, vv * 3, 3, 57, 3));
            float crack = 1f - SS(0.015f, 0.08f, edge);
            float plate = 0.05f + 0.13f * Fbm(uu * 24, vv * 24, 24, 77, 2);
            float hot = 0.6f + 0.4f * liquid;
            float t = hot * (1 - crust) + crust * (plate * (1 - crack) + (0.5f + 0.3f * liquid) * crack);
            t = Math.Max(t, crust * 0.32f * (1f - SS(0.04f, 0.15f, edge)));
            t = Math.Max(0f, Math.Min(1f, t));
            int k = 0; while (k < tk.Length - 2 && t > tk[k + 1]) k++;
            float f = (t - tk[k]) / (tk[k + 1] - tk[k]);
            int r = (int)(rgb[k, 0] + (rgb[k + 1, 0] - rgb[k, 0]) * f), g = (int)(rgb[k, 1] + (rgb[k + 1, 1] - rgb[k, 1]) * f), b = (int)(rgb[k, 2] + (rgb[k + 1, 2] - rgb[k, 2]) * f);
            px[y * size + x] = (255 << 24) | (r << 16) | (g << 8) | b;
        }
        return px;
    }
}
'@
$px = [Lava]::Make(512)
$bmp = New-Object System.Drawing.Bitmap 512, 512, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$data = $bmp.LockBits((New-Object System.Drawing.Rectangle 0, 0, 512, 512), [System.Drawing.Imaging.ImageLockMode]::WriteOnly, $bmp.PixelFormat)
[System.Runtime.InteropServices.Marshal]::Copy($px, 0, $data.Scan0, $px.Length)
$bmp.UnlockBits($data)
$bmp.Save((Join-Path $out 'molten.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()

# the control room's screens: a terminal with the line's faults, and a schematic
$c = New-Canvas 512 320 (C 6 16 10); $g = $c[1]
$lines = @('LINE 3 CONTROL  v2.07', '', 'P-2 PRESS ........ FAULT', 'HYD PRESSURE ..... 3110 PSI', 'LIGHT CURTAIN .... BYPASSED', 'CONVEYOR C-1 ..... RUN', 'CRUSHER CR-1 ..... RUN', 'SHREDDER SH-1 .... JAM', 'FURNACE F-1 ...... 1480 C', '', '> ACK ALARMS? _')
for ($i = 0; $i -lt $lines.Length; $i++) {
    $col = if ($lines[$i] -match 'FAULT|JAM|BYPASS') { C 255 90 70 } else { C 90 255 120 }
    Text $g $lines[$i] 'Consolas' 22 'b' $col 14 (10 + $i * 27) 490 28 $null 0 'Near'
}
for ($y = 0; $y -lt 320; $y += 3) { Rect $g (C 0 0 0 40) 0 $y 512 1 }
Save $c 'screen1.png'
$c = New-Canvas 512 320 (C 8 12 24); $g = $c[1]
Text $g 'LINE 3' 'Consolas' 26 'b' (C 120 180 255) 12 6 300 34 $null 0 'Near'
$boxes = @(@(30, 140, 'C-1', 0), @(150, 140, 'P-2', 1), @(270, 140, 'CR-1', 0), @(390, 140, 'SH-1', 1))
foreach ($b in $boxes) {
    $col = if ($b[3] -eq 1) { C 220 40 30 } else { C 40 170 70 }
    RRect $g $col $b[0] $b[1] 92 60 8 (C 200 220 255) 2
    Text $g $b[2] 'Consolas' 24 'b' (C 240 240 240) $b[0] $b[1] 92 60
}
$pn = New-Object System.Drawing.Pen((C 120 180 255), 3)
$g.DrawLine($pn, 122, 170, 150, 170); $g.DrawLine($pn, 242, 170, 270, 170); $g.DrawLine($pn, 362, 170, 390, 170); $pn.Dispose()
Text $g 'E-STOP: NONE' 'Consolas' 22 'b' (C 255 200 60) 12 250 490 30 $null 0 'Near'
Text $g 'OPERATORS ON LINE: 0' 'Consolas' 22 'b' (C 120 180 255) 12 280 490 30 $null 0 'Near'
for ($y = 0; $y -lt 320; $y += 3) { Rect $g (C 0 0 0 40) 0 $y 512 1 }
Save $c 'screen2.png'

# floor stencils: yellow on black (black is cut out)
$c = New-Canvas 512 256 (C 0 0 0); $g = $c[1]
Text $g 'KEEP CLEAR' 'Arial Black' 90 'b' (C 240 200 30) 10 20 492 130
Text $g 'PRESS P-2' 'Arial Black' 60 'b' (C 240 200 30) 10 150 492 90
Save $c 'stencil.png'

# a glass smudge (MapGlass needs one): copied from the gas station's
$gs = Join-Path $root 'UnityProject\Assets\SanguineMaps\GasStation\Source\Signs\smudge.png'
if (Test-Path $gs) { Copy-Item $gs (Join-Path $out 'smudge.png') -Force }
"signs: $out"
