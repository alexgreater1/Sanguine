# The building site map's ("Hard Hat Area") source art. Like the factory it has no downloads of its own: its photo textures and models are
# the slaughterhouse's and the gas station's (their fetch scripts skip what is there already unless -force). Its signs and the neighbours'
# fronts are drawn by construction-signs.ps1; dirt, plywood, boards, leaves, barrier mesh and the day sky are made in the editor (MapTex.cs).
# Writes UnityProject/Assets/SanguineMaps/Construction/CREDITS.txt. Everything else is git-ignored: run this once on a new checkout.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Construction'
New-Item -ItemType Directory -Force (Join-Path $dest 'Source') | Out-Null
& (Join-Path $PSScriptRoot 'fetch-factory.ps1') -force:$force        # (the other maps' art, and the hazard stripes and glass smudge)
& (Join-Path $PSScriptRoot 'construction-signs.ps1')
& (Join-Path $PSScriptRoot 'control-signs.ps1')

# what Construction.cs uses (K.Surface / K.Model ids)
$src = Get-Content -Raw (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor\Construction.cs')
$materials = [regex]::Matches($src, 'K\.Surface\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -notin 'Dirt', 'Plywood', 'Boards', 'Leaves', 'BarrierMesh', 'Netting' } | Sort-Object -Unique
$materials = @($materials) + 'Ground037' | Sort-Object -Unique
$models = [regex]::Matches($src, 'K\.Model\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$credits = @('Sanguine building site map (Hard Hat Area): source art, all CC0 (public domain)', '', "Shared with the slaughterhouse and gas station maps (fetched by their scripts):")
$missing = @()
foreach ($id in $materials) { $credits += "ambientCG $id https://ambientcg.com/view?id=$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Textures\$id") })) { $missing += $id } }
foreach ($id in $models) { $credits += "Poly Haven $id https://polyhaven.com/a/$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Models\$id") })) { $missing += $id } }
$credits += @('', "Dirt: made from ambientCG Ground037. Plywood, boards, leaves, barrier mesh, netting, the sky: made in code (MapTex.cs, SkyPaint.shader).",
    "Signs and the neighbours' fronts (their bricks: ambientCG Bricks105): drawn by tools/maps/construction-signs.ps1 (the company 'Tunstall Meade' is made up).",
    "Token (Femtanyl's character): made of shapes in MapToken.cs.")
Set-Content -Path (Join-Path $dest 'CREDITS.txt') -Value $credits -Encoding utf8
if ($missing.Count -gt 0) { Write-Warning "not found in either map's Source: $($missing -join ', ')" }
"building site source ready ($($materials.Count) materials, $($models.Count) models shared; signs drawn)"
