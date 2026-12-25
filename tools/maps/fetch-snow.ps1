# The snow map's ("Slay Bells", the town of Hollowpine) source art. No downloads of its own: its photo textures and models are the slaughterhouse's and the
# gas station's (their fetch scripts skip what is there already unless -force). Its signs, wrapping papers and pictures are drawn by snow-signs.ps1;
# snow, logs, boards, ice, knitting, bark and the like are made in the editor (MapTexSnow.cs).
# Writes UnityProject/Assets/SanguineMaps/Snow/CREDITS.txt. Everything else is git-ignored: run this once on a new checkout.
param([switch]$force)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dest = Join-Path $root 'UnityProject\Assets\SanguineMaps\Snow'
New-Item -ItemType Directory -Force (Join-Path $dest 'Source') | Out-Null
& (Join-Path $PSScriptRoot 'fetch-construction.ps1') -force:$force        # (the other maps' art)
& (Join-Path $PSScriptRoot 'snow-signs.ps1')

# what Snow*.cs use (K.Surface / K.Model ids); those not from the other maps' Source are made in code
$src = (Get-ChildItem (Join-Path $root 'UnityProject\Assets\SanguineMaps\Editor') -Filter 'Snow*.cs' | ForEach-Object { Get-Content -Raw $_.FullName }) -join "`n"
$ids = [regex]::Matches($src, 'K\.Surface\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$materials = @($ids | Where-Object { $id = $_; $id -match '^[A-Z][A-Za-z]+\d{3}' })
$made = @($ids | Where-Object { $_ -notin $materials })
$models = @([regex]::Matches($src, 'K\.Model\("(\w+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
$credits = @('Sanguine snow map (Slay Bells): source art, all CC0 (public domain)', '', 'Shared with the slaughterhouse and gas station maps (fetched by their scripts):')
$missing = @()
foreach ($id in $materials) { $credits += "ambientCG $id https://ambientcg.com/view?id=$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Textures\$id") })) { $missing += $id } }
foreach ($id in $models) { $credits += "Poly Haven $id https://polyhaven.com/a/$id"; if (-not (@('Slaughterhouse', 'GasStation') | Where-Object { Test-Path (Join-Path $root "UnityProject\Assets\SanguineMaps\$_\Source\Models\$id") })) { $missing += $id } }
$credits += @('', "Made in code (MapTexSnow.cs): $($made -join ', ').",
    'Signs, wrapping papers, pictures: drawn by tools/maps/snow-signs.ps1 (Hollowpine and everybody named there are made up).',
    "Token (Femtanyl's character): made of shapes in MapToken.cs.")
Set-Content -Path (Join-Path $dest 'CREDITS.txt') -Value $credits -Encoding utf8
if ($missing.Count -gt 0) { Write-Warning "not found in either map's Source: $($missing -join ', ')" }
"snow source ready ($($materials.Count) materials, $($models.Count) models shared; made in code $($made.Count); signs drawn)"
