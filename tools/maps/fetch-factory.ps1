# The factory map's ("Night Shift") source art. It has no downloads of its own: its textures and models are the
# slaughterhouse's and the gas station's (MapKit's alsoFrom), so this runs their fetch scripts (they skip what is there
# already unless -force), draws the factory's own signs (factory-signs.ps1: made here, nothing downloaded) and writes
# UnityProject/Assets/SanguineMaps/Factory/CREDITS.txt. All of it git-ignored but the credits: run this once on a new checkout.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Factory'
New-Item -ItemType Directory -Force (Join-Path $dest 'Source') | Out-Null

& (Join-Path $PSScriptRoot 'fetch-slaughterhouse.ps1') -force:$force
& (Join-Path $PSScriptRoot 'fetch-gasstation.ps1') -force:$force
& (Join-Path $PSScriptRoot 'factory-signs.ps1')
& (Join-Path $PSScriptRoot 'control-signs.ps1')

# what Factory.cs uses (K.Surface / K.Model ids), and where each comes from
$materials = @('Asphalt031', 'Asphalt033', 'Bricks105', 'Concrete034', 'Concrete036', 'Concrete046', 'CorrugatedSteel005', 'DiamondPlate008A',
    'Grass004', 'Gravel043', 'Ground037', 'Metal009', 'Metal049B', 'Metal053B', 'OfficeCeiling001', 'PaintedMetal004', 'PaintedMetal012', 'Rust004', 'Tiles107')
$models = @('Barrel_01', 'cardboard_box_01', 'concrete_road_barrier', 'covered_car', 'fire_hydrant', 'garden_hose_wall_mounted_01', 'industrial_storage_cart',
    'industrial_wall_lamp', 'korean_fire_extinguisher_01', 'metal_jerrycan', 'metal_stool_01', 'metal_tool_chest', 'metal_trash_can', 'old_tyre', 'plastic_broom',
    'plastic_crate_01', 'plastic_crate_02', 'plastic_monobloc_chair_01', 'security_light', 'Shelf_01', 'tool_cart', 'trashbag', 'utility_box_01', 'wall_clock',
    'water_manhole_cover', 'WetFloorSign_01')

$credits = @("Sanguine factory map (Night Shift): source art, all CC0 (public domain)", "",
    "Shared with the slaughterhouse and gas station maps (fetched by their scripts):")
$missing = @()
foreach ($id in $materials) {
    $credits += "ambientCG $id https://ambientcg.com/view?id=$id"
    $have = @('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Textures\$id") }
    if (-not $have) { $missing += $id }
}
foreach ($id in $models) {
    $credits += "Poly Haven $id https://polyhaven.com/a/$id"
    $have = @('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Models\$id") }
    if (-not $have) { $missing += $id }
}
$credits += ""
$credits += "Signs, screens, stencils and the molten metal: drawn by tools/maps/factory-signs.ps1 (the company 'Draymoor Steel Works' is made up)."
$credits += "Token (Femtanyl's character): made of shapes in MapToken.cs."
Set-Content -Path (Join-Path $dest 'CREDITS.txt') -Value $credits -Encoding utf8
if ($missing.Count -gt 0) { Write-Warning "not found in either map's Source: $($missing -join ', ')" }
"factory source ready ($($materials.Count) materials, $($models.Count) models shared; signs drawn)"
