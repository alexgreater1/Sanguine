# The morgue map's ("Toe Tag") source art. No downloads of its own: its photo textures and models are the slaughterhouse's and the
# gas station's (their fetch scripts skip what is there already unless -force). Its signs, charts and windows are drawn by morgue-signs.ps1;
# wall tile, floor hexagons, glass blocks, veneer, carpet, linen and lino are made in the editor (MapTexMorgue.cs).
# Writes UnityProject/Assets/SanguineMaps/Morgue/CREDITS.txt. Everything else is git-ignored: run this once on a new checkout.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Morgue'
New-Item -ItemType Directory -Force (Join-Path $dest 'Source') | Out-Null
& (Join-Path $PSScriptRoot 'fetch-construction.ps1') -force:$force        # (the other maps' art, the glass smudge, the neighbours' fronts)
& (Join-Path $PSScriptRoot 'subway-signs.ps1')
& (Join-Path $PSScriptRoot 'morgue-signs.ps1')

# what Morgue.cs and MorgueParts.cs use (K.Surface / K.Model ids)
$src = (Get-Content -Raw (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor\Morgue.cs')) + (Get-Content -Raw (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor\MorgueParts.cs'))
$materials = [regex]::Matches($src, 'K\.Surface\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -notin 'SquareTile', 'HexFloor', 'GlassBlock', 'Veneer', 'Wood', 'Carpet', 'Linen', 'Lino' } | Sort-Object -Unique
$materials = @($materials)
$models = [regex]::Matches($src, 'K\.Model\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$credits = @('Sanguine morgue map (Toe Tag): source art, all CC0 (public domain)', '', "Shared with the slaughterhouse and gas station maps (fetched by their scripts):")
$missing = @()
foreach ($id in $materials) { $credits += "ambientCG $id https://ambientcg.com/view?id=$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Textures\$id") })) { $missing += $id } }
foreach ($id in $models) { $credits += "Poly Haven $id https://polyhaven.com/a/$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Models\$id") })) { $missing += $id } }
$credits += @('', "Wall tile, floor hexagons, glass blocks, veneer, wood, carpet, linen, lino: made in code (MapTexMorgue.cs).",
    "Signs, charts, boards, X-rays, stained glass: drawn by tools/maps/morgue-signs.ps1 (Harrow County and everybody named there are made up).",
    "Token (Femtanyl's character): made of shapes in MapToken.cs.")
Set-Content -Path (Join-Path $dest 'CREDITS.txt') -Value $credits -Encoding utf8
if ($missing.Count -gt 0) { Write-Warning "not found in either map's Source: $($missing -join ', ')" }
"morgue source ready ($($materials.Count) materials, $($models.Count) models shared; signs drawn)"
