# Downloads the gas station map's source art (all CC0, public domain) into
# UnityProject/Assets/SanguineMaps/GasStation/Source (git-ignored: run this once on a new checkout).
#   materials: ambientCG (https://ambientcg.com), models: Poly Haven (https://polyhaven.com)
# Files are downloaded into a staging folder per asset first; only images and models are copied over.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\GasStation\Source'
$stage = Join-Path $env:TEMP 'sanguine-map-fetch'
$ua = 'Sanguine-map-fetch'
New-Item -ItemType Directory -Force $dest, $stage | Out-Null

# ambientCG materials: id, resolution
$materials = @(
    @('Asphalt031', '2K'), @('Asphalt033', '2K'), @('Concrete034', '2K'), @('Concrete046', '1K'),
    @('Tiles107', '1K'), @('Bricks105', '1K'), @('PaintedPlaster017', '1K'), @('Plaster004', '1K'),
    @('PaintedMetal014', '1K'), @('PaintedMetal004', '1K'), @('DiamondPlate008A', '1K'), @('CorrugatedSteel005', '1K'),
    @('Grass004', '2K'), @('Ground037', '1K'), @('Gravel043', '1K'), @('OfficeCeiling001', '1K'),
    @('Plastic010', '1K'), @('Plastic006', '1K')
)
# Poly Haven models (1k textures)
$models = @(
    'propane_tank', 'metal_trash_can', 'street_lamp_02', 'fire_hydrant', 'concrete_road_barrier', 'utility_box_01',
    'exterior_aircon_unit', 'WetFloorSign_01', 'CashRegister_01', 'metal_jerrycan', 'plastic_jerrycan', 'plastic_crate_01',
    'cardboard_box_01', 'covered_car', 'security_light', 'water_manhole_cover', 'old_tyre', 'plastic_monobloc_chair_01',
    'trashbag'
)

$credits = @("Sanguine gas station map: source art, all CC0 (public domain)", "")
foreach ($m in $materials) {
    $id = $m[0]; $res = $m[1]
    $out = Join-Path $dest "Textures\$id"
    $credits += "ambientCG $id ($res) https://ambientcg.com/view?id=$id"
    if ((Test-Path $out) -and -not $force) { continue }
    $s = Join-Path $stage $id
    if (Test-Path $s) { Remove-Item -Recurse -Force $s }
    New-Item -ItemType Directory -Force $s | Out-Null
    $zip = Join-Path $s "$id.zip"
    "ambientCG $id ($res)"
    Invoke-WebRequest -Uri "https://ambientcg.com/get?file=${id}_$res-JPG.zip" -OutFile $zip -UserAgent $ua -TimeoutSec 600
    Expand-Archive -Path $zip -DestinationPath (Join-Path $s 'x') -Force
    New-Item -ItemType Directory -Force $out | Out-Null
    Get-ChildItem (Join-Path $s 'x') -Recurse -File | Where-Object { $_.Extension -in '.jpg', '.png' -and $_.Name -match '_(Color|NormalGL|Roughness|AmbientOcclusion|Metalness|Opacity)\.' } |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $out ($_.Name -replace "_$res-JPG", '')) -Force }
}
foreach ($id in $models) {
    $out = Join-Path $dest "Models\$id"
    $credits += "Poly Haven $id (1k) https://polyhaven.com/a/$id"
    if ((Test-Path $out) -and -not $force) { continue }
    "Poly Haven $id"
    $f = (Invoke-RestMethod -Uri "https://api.polyhaven.com/files/$id" -UserAgent $ua -TimeoutSec 60).fbx.'1k'.fbx
    $s = Join-Path $stage $id
    if (Test-Path $s) { Remove-Item -Recurse -Force $s }
    New-Item -ItemType Directory -Force $s | Out-Null
    Invoke-WebRequest -Uri $f.url -OutFile (Join-Path $s "$id.fbx") -UserAgent $ua -TimeoutSec 600
    foreach ($p in $f.include.PSObject.Properties) {
        $t = Join-Path $s ($p.Name -replace '/', '\')
        New-Item -ItemType Directory -Force (Split-Path $t) | Out-Null
        Invoke-WebRequest -Uri $p.Value.url -OutFile $t -UserAgent $ua -TimeoutSec 600
    }
    New-Item -ItemType Directory -Force $out | Out-Null
    Get-ChildItem $s -Recurse -File | Where-Object { $_.Extension -in '.fbx', '.jpg', '.png', '.exr' } | ForEach-Object {
        $rel = $_.FullName.Substring($s.Length + 1)
        $t = Join-Path $out $rel
        New-Item -ItemType Directory -Force (Split-Path $t) | Out-Null
        Copy-Item $_.FullName $t -Force
    }
}
$credits | Set-Content -Encoding utf8 (Join-Path $root 'UnityProject\Assets\SanguineMaps\GasStation\CREDITS.txt')
& (Join-Path $PSScriptRoot 'gasstation-signs.ps1')
"done: $dest"
