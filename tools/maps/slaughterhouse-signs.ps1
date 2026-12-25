# Draws the slaughterhouse's signs and pictures (PNG) into UnityProject/Assets/SanguineMaps/GasStation/Source/Signs (git-ignored).
# The company is made up: "MERIDIAN PACKING CO.". Run by fetch-slaughterhouse.ps1, or on its own after changing a sign.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'UnityProject\Assets\SanguineMaps\Slaughterhouse\Source\Signs'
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
function Ell($g, $col, [float]$x, [float]$y, [float]$w, [float]$h) { $br = New-Object System.Drawing.SolidBrush($col); $g.FillEllipse($br, $x, $y, $w, $h); $br.Dispose() }
# rust / grime runs down a sign
function Grime($g, [int]$w, [int]$h, [int]$n, [int]$a) {
    for ($i = 0; $i -lt $n; $i++) {
        $x = $rng.Next(0, $w); $y = $rng.Next(0, [int]($h * 0.6)); $len = $rng.Next([int]($h * 0.2), $h)
        $wd = 2 + $rng.Next(0, [int]($w / 60) + 2)
        for ($k = 0; $k -lt $len; $k += 2) { Rect $g (C 70 40 20 ([int]($a * (1 - $k / $len)))) ($x + [math]::Sin($k * 0.05) * 2) ($y + $k) $wd 2 }
    }
    for ($i = 0; $i -lt $n * 3; $i++) { $s = $rng.Next(4, [int]($w / 12) + 6); Ell $g (C 40 30 20 ([int]($a * 0.35))) $rng.Next(-10, $w) $rng.Next(-10, $h) $s ($s * 0.7) }
}

# the company sign over the loading dock: faded white letters on old green, rust running down
$c = New-Canvas 1024 256 (C 26 58 44); $g = $c[1]
Rect $g (C 210 205 190) 10 10 1004 6; Rect $g (C 210 205 190) 10 240 1004 6
Text $g 'MERIDIAN PACKING CO.' 'Arial Black' 92 'b' (C 214 210 196) 20 22 984 140
Text $g 'MEAT PROCESSING  -  PLANT 4  -  RECEIVING' 'Arial' 40 'b' (C 190 186 170) 20 160 984 70
Grime $g 1024 256 26 150
Save $c 'company.png'

# cold room: blue on white
$c = New-Canvas 512 320 (C 228 230 228); $g = $c[1]
Rect $g (C 20 70 150) 0 0 512 92
Text $g 'COLD ROOM 2' 'Arial Black' 60 'b' (C 240 244 250) 10 6 492 80
Text $g '+2 °C' 'Arial Black' 70 'b' (C 20 70 150) 10 100 492 100
Text $g 'KEEP DOOR CLOSED' 'Arial' 40 'b' (C 30 30 30) 10 210 492 80
Grime $g 512 320 10 110
Save $c 'coldroom.png'

# wash your hands
$c = New-Canvas 512 384 (C 236 236 230); $g = $c[1]
Rect $g (C 30 110 60) 0 0 512 80
Text $g 'NOTICE' 'Arial Black' 58 'b' (C 245 245 240) 10 6 492 70
Text $g 'EMPLOYEES MUST' 'Arial Black' 46 'b' (C 25 25 25) 10 100 492 70
Text $g 'WASH HANDS' 'Arial Black' 60 'b' (C 25 25 25) 10 170 492 90
Text $g 'BEFORE RETURNING TO WORK' 'Arial' 34 'b' (C 25 25 25) 10 270 492 70
Grime $g 512 384 12 120
Save $c 'wash.png'

# danger: band saw
$c = New-Canvas 512 384 (C 240 200 20); $g = $c[1]
Rect $g (C 20 20 20) 0 0 512 110
Text $g 'DANGER' 'Arial Black' 82 'b' (C 230 30 30) 10 6 492 100
Text $g 'BAND SAW' 'Arial Black' 64 'b' (C 20 20 20) 10 130 492 90
Text $g 'KEEP HANDS CLEAR' 'Arial Black' 44 'b' (C 20 20 20) 10 235 492 60
Text $g 'OF THE BLADE' 'Arial Black' 44 'b' (C 20 20 20) 10 295 492 60
Grime $g 512 384 14 130
Save $c 'danger.png'

# kill floor: authorized only
$c = New-Canvas 768 256 (C 236 232 224); $g = $c[1]
Rect $g (C 170 20 20) 0 0 768 100
Text $g 'KILL FLOOR' 'Arial Black' 78 'b' (C 250 245 240) 10 6 748 90
Text $g 'AUTHORIZED PERSONNEL ONLY' 'Arial Black' 48 'b' (C 25 25 25) 10 120 748 110
Grime $g 768 256 16 130
Save $c 'killfloor.png'

# a carcass's cut face (a half split along its back): u across (0 = back, 1 = belly), v along it (0 = the hind legs at the hook, 1 = the neck)
function Face([string]$name, $meat, $dark, $fat, $bone, [float]$ribs0, [float]$ribs1) {
    $w = 512; $h = 1024
    $c = New-Canvas $w $h $meat; $g = $c[1]
    # muscle in big rounded masses, seams of fat between
    for ($i = 0; $i -lt 70; $i++) {
        $s = $rng.Next(60, 200); $x = $rng.Next(-40, $w); $y = $rng.Next(-40, $h)
        $k = $rng.NextDouble()
        $col = C ([int]($meat.R * (0.8 + 0.35 * $k))) ([int]($meat.G * (0.75 + 0.4 * $k))) ([int]($meat.B * (0.8 + 0.3 * $k)))
        Ell $g (C $fat.R $fat.G $fat.B 70) ($x - 4) ($y - 4) ($s + 8) ($s * 0.8 + 8)
        Ell $g $col $x $y $s ($s * 0.8)
    }
    # the body cavity (organs out): darker, wet, behind the ribs
    Ell $g $dark ($w * 0.25) ($h * $ribs0) ($w * 0.85) ($h * ($ribs1 - $ribs0))
    # ribs: pale bars from the backbone across the cavity, a little curved, meat between
    $n = 13
    for ($i = 0; $i -lt $n; $i++) {
        $y = $h * ($ribs0 + ($ribs1 - $ribs0) * ($i + 0.5) / $n)
        $pn = New-Object System.Drawing.Pen((C $bone.R $bone.G $bone.B), (10 + $rng.Next(0, 5)))
        $pn.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $pn.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawBezier($pn, [float]($w * 0.12), [float]$y, [float]($w * 0.4), [float]($y - 18), [float]($w * 0.65), [float]($y + 6), [float]($w * (0.82 + 0.1 * $rng.NextDouble())), [float]($y + 30)); $pn.Dispose()
        $pn = New-Object System.Drawing.Pen((C 255 255 255 60), 3)
        $g.DrawBezier($pn, [float]($w * 0.12), [float]($y - 3), [float]($w * 0.4), [float]($y - 21), [float]($w * 0.65), [float]($y + 3), [float]($w * 0.82), [float]($y + 26)); $pn.Dispose()
    }
    # the backbone split down its middle: a column of half vertebrae with marrow, along the back (u ~0.05-0.13)
    for ($y = 0; $y -lt $h; $y += 38) {
        RRect $g (C $bone.R $bone.G $bone.B) ($w * 0.04) ($y + 2) ($w * 0.1) 32 8
        Ell $g (C 150 40 45) ($w * 0.065) ($y + 10) ($w * 0.05) 16
        Rect $g (C 225 200 170) ($w * 0.04) ($y + 34) ($w * 0.1) 4
    }
    # back fat along the back, a thinner layer round the belly edge, the hide's rim
    Rect $g $fat 0 0 ($w * 0.04) $h
    Rect $g (C $fat.R $fat.G $fat.B 200) ($w * 0.96) 0 ($w * 0.04) $h
    # the ham: a round bone section high up
    Ell $g (C $fat.R $fat.G $fat.B) ($w * 0.38) ($h * 0.12) 70 62
    Ell $g (C $bone.R $bone.G $bone.B) ($w * 0.4) ($h * 0.125) 56 50
    Ell $g (C 140 40 40) ($w * 0.43) ($h * 0.14) 26 22
    # blood here and there
    for ($i = 0; $i -lt 40; $i++) { $s = $rng.Next(6, 40); Ell $g (C 90 8 12 120) $rng.Next(0, $w) $rng.Next(0, $h) $s ($s * 1.6) }
    Save $c $name
}
Face 'pig_face.png' (C 186 70 72) (C 92 22 26) (C 238 224 210) (C 236 226 208) 0.34 0.72
Face 'beef_face.png' (C 150 34 36) (C 70 12 16) (C 232 214 176) (C 232 220 200) 0.30 0.74

# a glass smudge (MapGlass needs one): copied from the gas station's
$gs = Join-Path $root 'UnityProject\Assets\SanguineMaps\GasStation\Source\Signs\smudge.png'
if (Test-Path $gs) { Copy-Item $gs (Join-Path $out 'smudge.png') -Force }
"signs: $out"