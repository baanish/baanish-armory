#Requires -Version 7.2
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$workspacePath = Split-Path -Parent $PSScriptRoot
$gitWorkspace = $workspacePath.Replace('\', '/')
$sourceFiles = @(git -c "safe.directory=$gitWorkspace" -C $workspacePath ls-files --cached --others --exclude-standard | Sort-Object -Unique)
if ($LASTEXITCODE -ne 0 -or $sourceFiles.Count -eq 0) { throw 'Could not enumerate public source files.' }
$reviewedFiles = @(Get-Content -LiteralPath (Join-Path $workspacePath 'config/release-source-files.txt'))
if ((Compare-Object $reviewedFiles $sourceFiles -CaseSensitive) -or $reviewedFiles.Count -ne $sourceFiles.Count) {
    throw 'The public source file list changed. Review config/release-source-files.txt.'
}
foreach ($name in $sourceFiles) {
    if ($name -match '(^|/)(\.local|\.git|_donotship|Library|Temp|UserSettings|Logs|BlueprinterCache|Generated|nuclearoption|TextMesh Pro|155mmrailgun|Example)(/|$)' -or
        $name -match '(?i)\.(dll|pdb|nobp|zip|blend\d*)$|\.prototype-receipt\.json$' -or
        $name -match '(^|/)\.\.?(/|$)|\\|:|^/|//|/$' -or
$name -notmatch '^(\.gitattributes|\.gitignore|\.github/workflows/ci\.yml|README\.md|LICENSE|CONTRIBUTING\.md|THIRD-PARTY-NOTICES\.md|docs/[^/]+\.md|packaging/NOMNOM-MANIFEST\.template\.json|docs/images/ifrit-(scythe|karambit)\.webp|config/(prototype-baseline-0.7.0.json|game-asset-references\.json|release-source-files\.txt)|scripts/(Build-Art|Build-Prototype|Prepare-Release|Publish-Release|Test-Source|Build-Karambit|Get-InterloperInputs|New-KarambitMission|New-KarambitStockMission|New-Lrmc2Mission)\.ps1|src/Karambit/[^/]+\.(cs|csproj)|tests/Karambit/[^/]+\.(cs|csproj)|tests/Release/(PrepareRelease\.Tests\.ps1|check_bundle_assets\.py)|art/references/(eyeball-xl-lineart-clean-reference|karambit-angled-rack-sketch|karambit-upward-radar-sketch)\.png|art/source/[^/]+\.py|art/source/(eyeball|karambit|lance|lrmc2)/[^/]+\.(py|png|json)|unity/.+)$') {
        throw "Unexpected public source file: $name"
    }
    $path = Join-Path $workspacePath $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing public source file: $name" }
    for ($current = $path; $current; $current = Split-Path -Parent $current) {
        if ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Redirected source input: $current"
        }
    }
    if ($name.EndsWith('.ps1', [StringComparison]::OrdinalIgnoreCase)) {
        $parseErrors = $null
        [void][Management.Automation.Language.Parser]::ParseFile($path, [ref]$null, [ref]$parseErrors)
        if ($parseErrors.Count) { throw "PowerShell syntax error in ${name}: $($parseErrors.Message -join '; ')" }
    }
}
foreach ($required in @('LICENSE', 'README.md', 'THIRD-PARTY-NOTICES.md', 'docs/INSTALL.md', 'docs/BUILD.md', 'unity/LICENSE', 'config/prototype-baseline-0.7.0.json', '.github/workflows/ci.yml', 'scripts/Test-Source.ps1')) {
    if ($required -cnotin $sourceFiles) { throw "Required public source is excluded: $required" }
}

$baseline = Get-Content -LiteralPath (Join-Path $workspacePath 'config/prototype-baseline-0.7.0.json') -Raw | ConvertFrom-Json
if ($baseline.schemaVersion -ne 1 -or $baseline.modVersion -cne '0.7.0' -or
    $baseline.unityVersion -cne '2022.3.62f2' -or $baseline.hashPolicy -cne 'png-bytes;other-files-utf8-lf-no-bom' -or
    @($baseline.files).Count -ne 71) {
    throw 'Expected the reviewed 0.7.0 baseline schema, versions, hash policy and 71 authored files.'
}
$modFolder = 'unity/Assets/Blueprinter/Mods/baanish-armory'
$expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($file in $baseline.files) {
    if ($file.path -isnot [string] -or $file.path -notmatch ('^' + [regex]::Escape($modFolder) + '(\.meta|/[^/]+)$') -or
        $file.path -match '(^|/)\.\.?(/|$)|\\|:|\.prototype-receipt\.json$' -or
        $file.path -cnotin $sourceFiles -or -not $expected.Add($file.path) -or $file.sha256 -cnotmatch '^[a-f0-9]{64}$') {
        throw 'Invalid, repeated or out-of-scope baseline path or SHA256.'
    }
    $path = Join-Path $workspacePath $file.path
    # Match PrototypeBuild.HashBaselineFile: PNG bytes, otherwise UTF-8 without BOM and CRLF converted to LF.
    $bytes = if ($path.EndsWith('.png', [StringComparison]::OrdinalIgnoreCase)) {
        [IO.File]::ReadAllBytes($path)
    } else {
        [Text.Encoding]::UTF8.GetBytes([IO.File]::ReadAllText($path).Replace("`r`n", "`n"))
    }
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]$bytes)).ToLowerInvariant()
    if ($hash -cne $file.sha256) { throw "Authored source differs from the checked-in baseline: $($file.path)" }
}
$modPath = Join-Path $workspacePath $modFolder
$actual = @($modFolder + '.meta') + @(Get-ChildItem -LiteralPath $modPath -File -Force | Where-Object Name -NE '.prototype-receipt.json' | ForEach-Object { "$modFolder/$($_.Name)" })
# The Karambit and the LRMC carriers are generated into these subfolders of the one baanish-armory mod.
$subfolders = @(Get-ChildItem -LiteralPath $modPath -Directory -Force | ForEach-Object Name | Sort-Object)
if (($subfolders -join ',') -cne 'karambit,lrmc' -or -not $expected.SetEquals([string[]]$actual)) {
    throw 'Unexpected authored files or missing asset metas; review the source baseline.'
}
$modInfo = Get-Content -LiteralPath (Join-Path $modPath 'modinfo.json') -Raw | ConvertFrom-Json
$editorVersion = @(Select-String -LiteralPath (Join-Path $workspacePath 'unity/ProjectSettings/ProjectVersion.txt') -Pattern '^m_EditorVersion: (\S+)$')
if ($modInfo.version -cne $baseline.modVersion -or $editorVersion.Count -ne 1 -or
    $editorVersion[0].Matches[0].Groups[1].Value -cne $baseline.unityVersion) {
    throw 'Mod or Unity project version differs from the reviewed baseline.'
}

# Missions, saved loadouts and other mods that offer these weapons as optional extras refer to them by these keys, so a
# published key never changes. A new weapon or mount adds its key here. Each key also names its asset (a weapon's asset adds
# _definition), so a key cannot move to another weapon or mount.
$publishedWeaponKeys = @('baanish_agk4_lance', 'baanish_eyeball_xl', 'baanish_karambit', 'baanish_lrmc2', 'baanish_lrmc2b', 'baanish_lrmc4g', 'baanish_lrmc4s')
$publishedMountKeys = @(
    'baanish_agk4_lance_4pod', 'baanish_eyeball_xl_single',
    'baanish_karambit_1_internal', 'baanish_karambit_2_external', 'baanish_karambit_2_internal', 'baanish_karambit_4_external',
    'baanish_karambit_4_internal', 'baanish_karambit_6_external', 'baanish_karambit_6_internal',
    'baanish_lrmc2_bay', 'baanish_lrmc2_bayaft', 'baanish_lrmc2_bayouter', 'baanish_lrmc2_chimera', 'baanish_lrmc2_single',
    'baanish_lrmc2b_bay', 'baanish_lrmc2b_bayaft', 'baanish_lrmc2b_bayouter', 'baanish_lrmc2b_chimera', 'baanish_lrmc2b_single',
    'baanish_lrmc4g_bay', 'baanish_lrmc4g_bayaft', 'baanish_lrmc4g_bayouter', 'baanish_lrmc4g_chimera', 'baanish_lrmc4g_single',
    'baanish_lrmc4s_bay', 'baanish_lrmc4s_bayaft', 'baanish_lrmc4s_bayouter', 'baanish_lrmc4s_chimera', 'baanish_lrmc4s_single',
    'baanish_ucav1_karambit6')
$weaponKeys = [Collections.Generic.List[string]]::new()
$mountKeys = [Collections.Generic.List[string]]::new()
$offeredKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($name in $sourceFiles -cmatch '^unity/Assets/Blueprinter/Mods/.+\.asset$') {
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $workspacePath $name))) {
        if ($line -cmatch '^  jsonKey: (\S+)$') {
            if ($Matches[1] -cne ([IO.Path]::GetFileNameWithoutExtension($name) -creplace '_definition$', '')) {
                throw "Key $($Matches[1]) does not name its asset: $name"
            }
            if ($name.EndsWith('_definition.asset', [StringComparison]::Ordinal)) { $weaponKeys.Add($Matches[1]) } else { $mountKeys.Add($Matches[1]) }
        } elseif ($line -cmatch '^  weaponJsonKey: (\S+)$') {
            [void]$offeredKeys.Add($Matches[1])
        }
    }
}
if (Compare-Object ($weaponKeys | Sort-Object) $publishedWeaponKeys -CaseSensitive -SyncWindow 0) {
    throw "Weapon keys differ from the published keys: $($weaponKeys -join ', ')"
}
if (Compare-Object ($mountKeys | Sort-Object) $publishedMountKeys -CaseSensitive -SyncWindow 0) {
    throw "Mount keys differ from the published keys: $($mountKeys -join ', ')"
}
if (-not $offeredKeys.SetEquals([string[]]$publishedMountKeys)) {
    throw 'Every published mount must be offered on a hardpoint, and only published mounts.'
}
"Verified $($sourceFiles.Count) public source files, $($expected.Count) baseline hashes and $($publishedWeaponKeys.Count + $publishedMountKeys.Count) published keys."
