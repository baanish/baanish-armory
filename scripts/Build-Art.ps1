#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BlenderPath,
    [string]$PythonPath = 'python'
)

# Generates every Armory model and its baked maps from art/source into .local, where the Unity authoring steps
# (LanceAssetBuild.Author, EyeballVisualImport.Author, KarambitAssetBuild.Author, Lrmc2ModelImport.Import) read them. Needs Blender 4.2 or
# later with a GPU Cycles device, and Python with Pillow, NumPy and SciPy.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$workspace = Split-Path -Parent $PSScriptRoot
$source = Join-Path $workspace 'art/source'
$local = Join-Path $workspace '.local'
$work = Join-Path $local 'art'
$stencils = Join-Path $work 'stencils'
$lanceExport = Join-Path $local 'lance-export'
$eyeballArt = Join-Path $local 'eyeball-art'
$karambitArt = Join-Path $local 'karambit-art'
$razorExport = Join-Path $local 'razor-export'

function Invoke-Step([string]$name, [string]$file, [string[]]$arguments) {
    Write-Host "== $name"
    & $file @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$name failed with exit code $LASTEXITCODE." }
}

function Invoke-Blender([string]$name, [string]$script, [string[]]$arguments, [string]$blend) {
    $prefix = @('--background', '--factory-startup')
    if ($blend) { $prefix += $blend }
    Invoke-Step $name $BlenderPath ($prefix + @('--python-exit-code', '1', '--python', (Join-Path $source $script), '--') + $arguments)
}

foreach ($folder in @($stencils, $lanceExport, $eyeballArt, $karambitArt, $razorExport)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
Invoke-Step 'stencils' $PythonPath @((Join-Path $source 'stencils.py'), $stencils)

$lanceModel = Join-Path $work 'lance-model'
Invoke-Blender 'Lance model' 'lance/build_lance.py' @($lanceModel)
Invoke-Blender 'Lance atlas mesh' 'lance/export_lance_meshes.py' @($lanceModel) (Join-Path $lanceModel 'lance.blend')
Invoke-Step 'Lance atlas' $PythonPath @((Join-Path $source 'lance/lance_paint.py'), (Join-Path $lanceModel 'lance.png'), (Join-Path $lanceModel 'lance.json'))
Invoke-Blender 'Lance bake' 'lance/bake_lance.py' @($lanceExport, (Join-Path $lanceModel 'lance.png')) (Join-Path $lanceModel 'lance.blend')
Invoke-Blender 'Lance pod' 'lance/model_pod.py' @($lanceExport, $stencils)

Invoke-Blender 'Eyeball-XL' 'eyeball/model_eyeball.py' @($eyeballArt, $stencils)
Invoke-Step 'Eyeball-XL icon' $PythonPath @((Join-Path $source 'eyeball/eyeball_icon.py'), (Join-Path $eyeballArt 'eyeball_xl.json'), (Join-Path $eyeballArt 'eyeball_xl_icon.png'))

$karambitMesh = Join-Path $work 'karambit-mesh'
Invoke-Step 'Karambit mesh' $PythonPath @((Join-Path $source 'karambit/build_karambit.py'), '--output', $karambitMesh,
    '--assets', (Join-Path $workspace 'unity/Assets/Blueprinter/_donotship'))
Invoke-Blender 'Karambit' 'karambit/model_karambit.py' @($karambitMesh, $karambitArt, $stencils)
Copy-Item -LiteralPath (Join-Path $karambitMesh 'karambit-icon.png') -Destination $karambitArt -Force
Invoke-Blender 'Karambit lane rail' 'karambit/model_rail.py' @($karambitArt, $stencils)

Invoke-Blender 'Razor airframe' 'razor/export_razor.py' @($razorExport)
Invoke-Step 'Razor paint' $PythonPath @((Join-Path $source 'razor/paint_razor.py'), $razorExport)
Invoke-Step 'LRMC icon' $PythonPath @((Join-Path $source 'razor/razor_icon.py'))
Write-Host "Armory art written to $lanceExport, $eyeballArt, $karambitArt and $razorExport"
