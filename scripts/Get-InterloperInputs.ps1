#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Bundle)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
(Get-FileHash -LiteralPath $Bundle).Hash + '  ' + (Split-Path -Leaf $Bundle)
foreach ($name in Get-Content -LiteralPath (Join-Path $workspace 'config/release-source-files.txt')) {
    if ($name -cmatch '^unity/Assets/(BaanishArmory/Lrmc2|Blueprinter/Mods/baanish-armory/lrmc)/') {
        (Get-FileHash -LiteralPath (Join-Path $workspace $name)).Hash + '  ' + $name
    }
}
