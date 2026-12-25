# Downloads the slaughterhouse map's source art (all CC0, public domain) into
# UnityProject/Assets/SanguineMaps/GasStation/Source (git-ignored: run this once on a new checkout).
#   materials: ambientCG (https://ambientcg.com), models: Poly Haven (https://polyhaven.com)
# Files are downloaded into a staging folder per asset first; only images and models are copied over.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Slaughterhouse\Source'
$stage = Join-Path $env:TEMP 'sanguine-map-fetch'
$ua = 'Sanguine-map-fetch'
New-Item -ItemType Directory -Force $dest, $stage | Out-Null

# ambientCG materials: id, resolution
$materials = @(
    @('Tiles133B', '1K'), @('Tiles140', '1K'), @('Metal049B', '1K'), @('Metal009', '1K'), @('Metal053B', '1K'),
    @('Rust004', '1K'), @('Grate002', '1K'), @('Concrete036', '1K'), @('Concrete047B', '1K'), @('PaintedMetal012', '1K'),
    @('Bricks105', '1K'), @('CorrugatedSteel005', '1K'), @('Asphalt031', '2K'), @('Concrete046', '1K'), @('Gravel043', '1K'), @('Ground037', '1K'), @('DiamondPlate008A', '1K'), @('OfficeCeiling001', '1K'), @('Grass004', '2K')
)
# Poly Haven models (1k textures)
$models = @(
    'Barrel_01', 'mounted_fluorescent_lights', 'hanging_industrial_lamp', 'industrial_wall_lamp', 'rollershutter_door',
    'modular_industrial_pipes_01', 'garden_hose_wall_mounted_01', 'metal_office_desk', 'metal_stool_01', 'industrial_storage_cart',
    'plastic_crate_02', 'plastic_broom', 'korean_fire_extinguisher_01', 'wall_clock', 'Shelf_01', 'metal_tool_chest', 'rusted_hacksaw', 'tool_cart',
    'trashbag', 'metal_trash_can', 'security_light', 'WetFloorSign_01', 'plastic_crate_01', 'cardboard_box_01', 'utility_box_01', 'exterior_aircon_unit', 'old_tyre'
)

$credits = @("Sanguine slaughterhouse map: source art, all CC0 (public domain)", "")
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
$credits | Set-Content -Encoding utf8 (Join-Path $root 'UnityProject\Assets\SanguineMaps\Slaughterhouse\CREDITS.txt')
& (Join-Path $PSScriptRoot 'slaughterhouse-signs.ps1')
"done: $dest"
