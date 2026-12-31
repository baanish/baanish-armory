#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$BuildDirectory,
    [Parameter(Mandatory)][string]$KarambitBuildDirectory,
    [string]$GameDir = $env:NUCLEAR_OPTION_DIR,
    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$workspacePath = Split-Path -Parent $PSScriptRoot
$modPath = Join-Path $workspacePath 'unity/Assets/Blueprinter/Mods/baanish-armory'
$version = (Get-Content -LiteralPath (Join-Path $modPath 'modinfo.json') -Raw | ConvertFrom-Json).version
if ($version -ne '0.9.2') { throw 'Review the packaging contract before preparing a different version.' }
if (-not $GameDir) { throw 'Pass -GameDir or set NUCLEAR_OPTION_DIR to the Nuclear Option install folder.' }
# Unity stores Application.version, the game version players and the mod catalog see, in globalgamemanagers, as a
# length-prefixed string shaped like 0.x or 0.x.y (0.34.6, then 0.35). Its other version strings are Unity's own and platform
# bundle versions (1.0), and a 0.x inside other text is no version, so a match must fill its whole string.
$gameSettingsPath = Join-Path ([IO.Path]::GetFullPath($GameDir, $PWD.Path)) 'NuclearOption_Data/globalgamemanagers'
if (-not (Test-Path -LiteralPath $gameSettingsPath -PathType Leaf)) { throw "No installed game to read its version from: $gameSettingsPath not found" }
$gameVersions = @([regex]::Matches([IO.File]::ReadAllText($gameSettingsPath, [Text.Encoding]::Latin1), '(?<len>[\x03-\x0f])\x00\x00\x00(?<v>0\.\d+(?:\.\d+)?)(?![\d.])') |
    Where-Object { [int][char]$_.Groups['len'].Value -eq $_.Groups['v'].Length } | ForEach-Object { $_.Groups['v'].Value } | Select-Object -Unique)
if ($gameVersions.Count -ne 1) { throw "Expected one game version in $gameSettingsPath, found $($gameVersions -join ', ')" }
$gameVersion = $gameVersions[0]
Write-Host "Installed Nuclear Option version: $gameVersion"
foreach ($document in 'README.md', 'docs/INSTALL.md') {
    $requirements = [regex]::Matches((Get-Content -LiteralPath (Join-Path $workspacePath $document) -Raw), 'Nuclear Option (\d+\.\d+(?:\.\d+)?)')
    if ($requirements.Count -eq 0) { throw "$document must name the required game as Nuclear Option $gameVersion." }
    foreach ($match in $requirements) {
        if ($match.Groups[1].Value -cne $gameVersion) { throw "$document names Nuclear Option $($match.Groups[1].Value), but the installed game is $gameVersion." }
    }
}
$buildPath = [IO.Path]::GetFullPath($BuildDirectory, $PWD.Path)
$karambitBuildPath = [IO.Path]::GetFullPath($KarambitBuildDirectory, $PWD.Path)
$bundleName = "baanish-armory_$version.nobp"
$sourceName = "baanish-armory_$version.source.zip"
$nommName = "baanish-armory-v$version-nomm.zip"
$manualName = "baanish-armory_$version-manual-install.zip"
$listingTemplate = (Get-Content -LiteralPath (Join-Path $workspacePath 'packaging/NOMNOM-MANIFEST.template.json') -Raw) -replace '@GAME_VERSION@', $gameVersion
$listing = $listingTemplate -replace '@VERSION@', $version | ConvertFrom-Json
$listingArtifact = $listing.artifacts[0]
if ($listingArtifact.fileName -cne $nommName) { throw 'The catalog listing must name the NOMM archive.' }
$runtimeName = 'Baanish.Armory.dll'
$runtimeRelativePath = 'runtime/' + $runtimeName

function Get-ReleaseHash([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Assert-ReleaseFile([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Missing file: $Path" }
    for ($current = $Path; $current; $current = Split-Path -Parent $current) {
        if ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Redirected release input: $current"
        }
    }
}

function Read-BuildChecksums([string]$Directory, [string[]]$Names) {
    $checksumPath = Join-Path $Directory 'SHA256SUMS.txt'
    Assert-ReleaseFile $checksumPath
    $checksums = @{}
    foreach ($line in Get-Content -LiteralPath $checksumPath) {
        if ($line -notmatch '^([a-f0-9]{64})  ([A-Za-z0-9_./-]+)$' -or
            $Matches[2] -cnotin $Names -or $checksums.ContainsKey($Matches[2])) {
            throw 'Malformed, unexpected or duplicate build checksum.'
        }
        $checksums[$Matches[2]] = $Matches[1]
    }
    if ($checksums.Count -ne $Names.Count) { throw 'Build checksums do not cover the exact release inputs.' }
    foreach ($name in $Names) {
        $path = Join-Path $Directory $name
        Assert-ReleaseFile $path
        if ((Get-ReleaseHash $path) -cne $checksums[$name]) { throw "Build checksum mismatch: $name" }
    }
    $checksums
}

function Assert-BuildSource([string]$Directory, [string]$ModName, [string]$ModVersion, [string]$SourceName, [int]$AssetCount) {
    $manifestPath = Join-Path $Directory 'patch_manifest.json'
    Assert-ReleaseFile $manifestPath
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    # Blueprinter records the game version the Unity project imports its stock assets from, not the installed game.
    $projectGameVersion = (Get-Content -LiteralPath (Join-Path $workspacePath 'config/game-asset-references.json') -Raw | ConvertFrom-Json).gameVersion
    if ($manifest.modName -cne $ModName -or $manifest.modVersion -cne $ModVersion -or $manifest.gameVersion -cne $projectGameVersion) {
        throw "Build manifest does not match the release candidate: $ModName"
    }
    $assetDirectory = Join-Path $workspacePath "unity/Assets/Blueprinter/Mods/$ModName"
    $expectedAssets = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    # Blueprinter exports every asset and its meta under the mod folder, but not the folder metas of its subfolders.
    Get-ChildItem -LiteralPath $assetDirectory -File -Force -Recurse |
        Where-Object { $_.Name -notin @('modinfo.json', 'modinfo.json.meta', '.prototype-receipt.json') -and
            -not ($_.Extension -eq '.meta' -and (Test-Path -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 5) -PathType Container)) } | ForEach-Object {
            Assert-ReleaseFile $_.FullName
            $expectedAssets["Assets/Blueprinter/Mods/$ModName/" + [IO.Path]::GetRelativePath($assetDirectory, $_.FullName).Replace('\', '/')] = $_.FullName
        }
    $archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $Directory $SourceName))
    try {
        if ($expectedAssets.Count -ne $AssetCount -or $archive.Entries.Count -ne $AssetCount + 1) {
            throw "Unexpected authored asset or source entry count: $ModName"
        }
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($entry in $archive.Entries) {
            if (-not $seen.Add($entry.FullName)) { throw 'Duplicate Blueprinter source entry.' }
            $stream = $entry.Open()
            try {
                if ($entry.FullName -ceq 'source_manifest.json') {
                    $reader = [IO.StreamReader]::new($stream)
                    try { $sourceInfo = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
                    if ($sourceInfo.modName -cne $ModName -or $sourceInfo.displayName -cne $ModName -or $sourceInfo.version -cne $ModVersion) {
                        throw 'Blueprinter source identity differs from the candidate.'
                    }
                } else {
                    if (-not $expectedAssets.ContainsKey($entry.FullName)) { throw "Unexpected Blueprinter source entry: $($entry.FullName)" }
                    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()
                    if ($hash -cne (Get-ReleaseHash $expectedAssets[$entry.FullName])) { throw "Build source differs from the working copy: $($entry.FullName)" }
                }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
}

$checksums = Read-BuildChecksums $buildPath @($bundleName, $sourceName)
$runtimeFiles = @($runtimeRelativePath)
$karambitChecksums = Read-BuildChecksums $karambitBuildPath $runtimeFiles
$inputRecord = Join-Path $buildPath 'interloper-inputs.txt'
Assert-ReleaseFile $inputRecord
$inputs = & (Join-Path $PSScriptRoot 'Get-InterloperInputs.ps1') -Bundle (Join-Path $buildPath $bundleName)
if (Compare-Object $inputs (Get-Content -LiteralPath $inputRecord) -CaseSensitive) {
    throw 'Interloper assets differ from the build. Rebuild the bundles before packaging.'
}
Assert-BuildSource $buildPath 'baanish-armory' $version $sourceName 324
$runtimePath = Join-Path $karambitBuildPath $runtimeRelativePath
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($runtimePath))
$identity = $assembly.GetName()
if ($identity.Name -cne 'Baanish.Armory' -or $identity.Version -ne [Version]'0.9.2.0') {
    throw 'Armory runtime identity or compiled version differs from the release.'
}
$artResources = @('electronics.mesh', 'volley.mesh', 'windows.mesh', 'foil.mesh', 'foil.png', 'foil-normal.png', 'foil-metal.png', 'foil-trefoil.png',
    'sam.mesh', 'foil-sam.png', 'foil-sam-normal.png', 'foil-sam-metal.png',
    'array.png', 'array-normal.png', 'array-metal.png', 'chute.mesh', 'chute.png', 'chute-normal.png')
$expectedResources = @($bundleName) + $artResources + @(Get-ChildItem -LiteralPath (Join-Path $workspacePath 'Missions') -Filter '*.json' -File -Recurse | ForEach-Object { 'Missions/' + $_.BaseName })
if (Compare-Object $expectedResources $assembly.GetManifestResourceNames() -CaseSensitive) { throw "$runtimeName must embed exactly $bundleName, the drone and boat art, and every mission." }
$stream = $assembly.GetManifestResourceStream($bundleName)
try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() } finally { $stream.Dispose() }
if ($hash -cne $checksums[$bundleName]) { throw "$runtimeName embeds a different build of $bundleName. Rebuild it with Build-Karambit.ps1." }

# A release source archive follows the reviewed public tree, never the whole workspace.
& (Join-Path $PSScriptRoot 'Test-Source.ps1') | Out-Host
$sourceFiles = @(Get-Content -LiteralPath (Join-Path $workspacePath 'config/release-source-files.txt'))

$outputPath = Join-Path $workspacePath ('.local/releases/' + $version + '-' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'))
for ($current = Split-Path -Parent $outputPath; $current; $current = Split-Path -Parent $current) {
    if ((Test-Path -LiteralPath $current) -and ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Redirected release output: $current"
    }
}
if (Test-Path -LiteralPath $outputPath) { throw 'Release output already exists.' }
New-Item -ItemType Directory -Path $outputPath | Out-Null
$metadataPath = Join-Path $outputPath 'meta.json'
# NOMM matches the installed mod to its catalog listing by this id, so both come from the listing template.
[ordered]@{
    id = $listing.id
    artifact = [ordered]@{
        fileName = $runtimeName; version = $version; category = $listingArtifact.category; type = $listingArtifact.type
        gameVersion = $listingArtifact.gameVersion; downloadUrl = ''; hash = 'sha256:' + $karambitChecksums[$runtimeRelativePath]
        dependencies = @($listingArtifact.dependencies); incompatibilities = @()
    }
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $metadataPath -Encoding utf8NoBOM

# Every entry carries the commit's UTC time, so one commit always gives the same bytes. BepInEx keeps its saved version for a
# DLL whose date hasn't changed, so a date shared by every release would hide an update unzipped by hand.
$gitWorkspace = $workspacePath.Replace('\', '/')
$commitSeconds = git -c "safe.directory=$gitWorkspace" -C $workspacePath log -1 --format=%ct
if ($LASTEXITCODE -ne 0) { throw 'Could not read the date of the release commit.' }
$commitTime = [DateTimeOffset]::FromUnixTimeSeconds([long]$commitSeconds)

function Write-ReleaseArchive([string]$Name, [System.Collections.IDictionary]$Files) {
    $archivePath = Join-Path $outputPath $Name
    $archive = [IO.Compression.ZipFile]::Open($archivePath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entryName in @($Files.Keys | Sort-Object)) {
            $entry = $archive.CreateEntry($entryName, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $commitTime
            $inputStream = [IO.File]::OpenRead($Files[$entryName])
            try {
                $outputStream = $entry.Open()
                try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
        }
    } finally { $archive.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        if ($archive.Entries.Count -ne $Files.Count) { throw "Archive entry count differs: $Name" }
        foreach ($entry in $archive.Entries) {
            if (-not $Files.Contains($entry.FullName)) { throw "Unexpected archive entry: $($entry.FullName)" }
            $stream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() }
            finally { $stream.Dispose() }
            if ($hash -ne (Get-ReleaseHash $Files[$entry.FullName])) { throw "Archive bytes differ: $($entry.FullName)" }
        }
    } finally { $archive.Dispose() }
}

$payloadFiles = [ordered]@{
    $runtimeName = $runtimePath
    'meta.json' = $metadataPath
    'README.md' = Join-Path $workspacePath 'docs/INSTALL.md'
    'LICENSE' = Join-Path $workspacePath 'LICENSE'
    'THIRD-PARTY-NOTICES.md' = Join-Path $workspacePath 'THIRD-PARTY-NOTICES.md'
    'unity/LICENSE' = Join-Path $workspacePath 'unity/LICENSE'
}
$installArchives = [ordered]@{
    $nommName = ''
    "baanish-armory-v$version-plugin-only.zip" = 'BepInEx/plugins/baanish-armory/'
    $manualName = 'baanish-armory/'
}
foreach ($archiveName in $installArchives.Keys) {
    $archiveFiles = [ordered]@{}
    foreach ($name in $payloadFiles.Keys) { $archiveFiles[$installArchives[$archiveName] + $name] = $payloadFiles[$name] }
    Write-ReleaseArchive $archiveName $archiveFiles
}
$repositoryFiles = [ordered]@{}
foreach ($name in $sourceFiles) { $repositoryFiles["baanish-armory/$name"] = Join-Path $workspacePath $name }
Write-ReleaseArchive "baanish-armory_$version-repository-source.zip" $repositoryFiles
$listingTemplate -replace '@VERSION@', $version -replace '@SHA256@', (Get-ReleaseHash (Join-Path $outputPath $nommName)) |
    Set-Content -LiteralPath (Join-Path $outputPath "baanish-armory-v$version-nomnom.json") -Encoding utf8NoBOM -NoNewline
foreach ($name in @($bundleName, $sourceName)) {
    Copy-Item -LiteralPath (Join-Path $buildPath $name) -Destination (Join-Path $outputPath $name)
    if ((Get-ReleaseHash (Join-Path $outputPath $name)) -ne $checksums[$name]) { throw "Copy checksum mismatch: $name" }
}
foreach ($name in $runtimeFiles) {
    $destination = Join-Path $outputPath (Split-Path -Leaf $name)
    Copy-Item -LiteralPath (Join-Path $karambitBuildPath $name) -Destination $destination
    if ((Get-ReleaseHash $destination) -cne $karambitChecksums[$name]) { throw "Copy checksum mismatch: $name" }
}
$artifacts = @(Get-ChildItem -LiteralPath $outputPath -File | Sort-Object Name | ForEach-Object {
    [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = Get-ReleaseHash $_.FullName }
})
$sourceSnapshot = @($sourceFiles | ForEach-Object { [ordered]@{ path = $_; sha256 = Get-ReleaseHash (Join-Path $workspacePath $_) } })
[ordered]@{ mod = 'baanish-armory'; version = $version; published = $false; sourceFileCount = $sourceFiles.Count; sourceFiles = $sourceSnapshot; artifacts = $artifacts } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $outputPath 'release-manifest.json') -Encoding utf8NoBOM
@($nommName, $manualName) | ForEach-Object { (Get-ReleaseHash (Join-Path $outputPath $_)) + '  ' + $_ } |
    Set-Content -LiteralPath (Join-Path $outputPath 'SHA256SUMS.txt') -Encoding utf8NoBOM
if (@(Get-ChildItem -LiteralPath $outputPath -File).Count -ne 11) { throw 'Expected exactly eleven verified release files.' }
Write-Host "Verified local release package: $outputPath"
if ($PassThru) { $outputPath }
