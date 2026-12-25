# The subway map's ("Mind the Gap") source art. No downloads of its own: its photo textures and models are the slaughterhouse's and the
# gas station's (their fetch scripts skip what is there already unless -force). Its signs, posters and graffiti are drawn by subway-signs.ps1;
# metro tile, mosaic, edge plates, ribbed steel, terrazzo and escalator treads are made in the editor (MapTexSubway.cs).
# Writes UnityProject/Assets/SanguineMaps/Subway/CREDITS.txt. Everything else is git-ignored: run this once on a new checkout.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Subway'
New-Item -ItemType Directory -Force (Join-Path $dest 'Source') | Out-Null
& (Join-Path $PSScriptRoot 'fetch-factory.ps1') -force:$force        # (the other maps' art, and the hazard stripes and glass smudge)
& (Join-Path $PSScriptRoot 'subway-signs.ps1')
& (Join-Path $PSScriptRoot 'control-signs.ps1')

# what Subway.cs and SubwayParts.cs use (K.Surface / K.Model ids)
$src = (Get-Content -Raw (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor\Subway.cs')) + (Get-Content -Raw (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor\SubwayParts.cs'))
$materials = [regex]::Matches($src, 'K\.Surface\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -notin 'MetroTile', 'Mosaic', 'Tactile', 'Ribs', 'Terrazzo', 'Treads' } | Sort-Object -Unique
$materials = @($materials)
$models = [regex]::Matches($src, 'K\.Model\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$credits = @('Sanguine subway station map (Mind the Gap): source art, all CC0 (public domain)', '', "Shared with the slaughterhouse and gas station maps (fetched by their scripts):")
$missing = @()
foreach ($id in $materials) { $credits += "ambientCG $id https://ambientcg.com/view?id=$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Textures\$id") })) { $missing += $id } }
foreach ($id in $models) { $credits += "Poly Haven $id https://polyhaven.com/a/$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Models\$id") })) { $missing += $id } }
$credits += @('', "Metro tile, mosaic, edge plates, ribbed steel, terrazzo, escalator treads: made in code (MapTexSubway.cs).",
    "Signs, posters, maps, graffiti: drawn by tools/maps/subway-signs.ps1 (Calder City Transit and everybody advertising there are made up).",
    "Token (Femtanyl's character): made of shapes in MapToken.cs.")
Set-Content -Path (Join-Path $dest 'CREDITS.txt') -Value $credits -Encoding utf8
if ($missing.Count -gt 0) { Write-Warning "not found in either map's Source: $($missing -join ', ')" }
"subway source ready ($($materials.Count) materials, $($models.Count) models shared; signs drawn)"
