#Requires -Version 7.2
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$workspacePath = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$fixturePath = Join-Path $workspacePath ('.local/tests/prepare-release-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixturePath | Out-Null

function Assert-ReleaseTest([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Get-TestHash([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

$gitWorkspace = $workspacePath.Replace('\', '/')
$publicFiles = @(git -c "safe.directory=$gitWorkspace" -C $workspacePath ls-files --cached --others --exclude-standard | Sort-Object -Unique)
if ($LASTEXITCODE -ne 0 -or $publicFiles.Count -eq 0) { throw 'Could not enumerate the packaging fixture source.' }
$publicFiles = @($publicFiles | Where-Object { Test-Path -LiteralPath (Join-Path $workspacePath $_) -PathType Leaf })
foreach ($name in $publicFiles) {
    $destination = Join-Path $fixturePath $name
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $workspacePath $name) -Destination $destination
}
git -C $fixturePath init --quiet
if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the packaging fixture repository.' }
$fixtureCommitTime = [DateTimeOffset]::new(2025, 3, 4, 5, 6, 8, [TimeSpan]::Zero)
$fixtureSeconds = $fixtureCommitTime.ToUnixTimeSeconds()
$fixtureCommitFile = Join-Path $fixturePath '.git/fixture-commit'
[IO.File]::WriteAllText($fixtureCommitFile, "tree 4b825dc642cb6eb9a060e54bf8d69288fbee4904`nauthor Fixture <fixture@example.invalid> $fixtureSeconds +0000`ncommitter Fixture <fixture@example.invalid> $fixtureSeconds +0000`n`nFixture`n")
$fixtureCommit = git -C $fixturePath hash-object -t commit -w --no-filters $fixtureCommitFile
if ($LASTEXITCODE -ne 0) { throw 'Could not write the packaging fixture commit.' }
git -C $fixturePath update-ref HEAD $fixtureCommit
if ($LASTEXITCODE -ne 0) { throw 'Could not set the packaging fixture commit.' }
[IO.File]::WriteAllLines((Join-Path $fixturePath 'config/release-source-files.txt'), [string[]]$publicFiles, [Text.UTF8Encoding]::new($false))

# The fixture game names the version the docs require, so the check follows the docs instead of a pinned number.
$gameVersion = [regex]::Match((Get-Content -LiteralPath (Join-Path $fixturePath 'README.md') -Raw), 'Nuclear Option (\d+\.\d+(?:\.\d+)?)').Groups[1].Value
Assert-ReleaseTest ($gameVersion -ne '') 'README.md names no Nuclear Option version.'
$gameDir = Join-Path $fixturePath '.local/game'
$gameSettings = Join-Path $gameDir 'NuclearOption_Data/globalgamemanagers'
New-Item -ItemType Directory -Path (Split-Path -Parent $gameSettings) | Out-Null
function Write-TestGameVersion([string]$Version) {
    [IO.File]::WriteAllText($gameSettings, "$([char]11)`0`0`06000.3.28f1$([char]3)`0`0`01.0$([char]$Version.Length)`0`0`0$Version$([char]3)`0`0`01.0")
}
Write-TestGameVersion $gameVersion

$mainBuild = Join-Path $fixturePath '.local/main-build'
$karambitBuild = Join-Path $fixturePath '.local/karambit-build'
New-Item -ItemType Directory -Path $mainBuild, (Join-Path $karambitBuild 'runtime') | Out-Null

function New-TestBuild([string]$Directory, [string]$ModName, [string]$Version) {
    $assetDirectory = Join-Path $fixturePath "unity/Assets/Blueprinter/Mods/$ModName"
    [IO.File]::WriteAllText((Join-Path $Directory "$($ModName)_$Version.nobp"), "fixture bundle $ModName $Version")
    $projectGameVersion = (Get-Content -LiteralPath (Join-Path $fixturePath 'config/game-asset-references.json') -Raw | ConvertFrom-Json).gameVersion
    @{ modName = $ModName; modVersion = $Version; gameVersion = $projectGameVersion } | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $Directory 'patch_manifest.json') -Encoding utf8NoBOM
    $archive = [IO.Compression.ZipFile]::Open((Join-Path $Directory "$($ModName)_$Version.source.zip"), [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $assetDirectory -File -Force -Recurse |
            Where-Object { $_.Name -notin @('modinfo.json', 'modinfo.json.meta', '.prototype-receipt.json') -and
                -not ($_.Extension -eq '.meta' -and (Test-Path -LiteralPath $_.FullName.Substring(0, $_.FullName.Length - 5) -PathType Container)) }) {
            $entryName = "Assets/Blueprinter/Mods/$ModName/" + [IO.Path]::GetRelativePath($assetDirectory, $file.FullName).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName)
        }
        $entry = $archive.CreateEntry('source_manifest.json')
        $writer = [IO.StreamWriter]::new($entry.Open())
        try { $writer.Write((@{ modName = $ModName; displayName = $ModName; version = $Version } | ConvertTo-Json)) }
        finally { $writer.Dispose() }
    } finally { $archive.Dispose() }
}

New-TestBuild $mainBuild 'baanish-armory' '0.9.2'
$runtimeProject = Join-Path $fixturePath '.local/runtime-project'
$offlineSource = Join-Path $runtimeProject 'offline-source'
New-Item -ItemType Directory -Path $offlineSource | Out-Null
$projectPath = Join-Path $runtimeProject 'Fixture.csproj'
[IO.File]::WriteAllText($projectPath, '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><AssemblyName>Baanish.Armory</AssemblyName><Version>0.9.2</Version></PropertyGroup><ItemGroup><EmbeddedResource Include="$(ArmoryBundle)" LogicalName="%(Filename)%(Extension)" /><EmbeddedResource Include="../../Missions/*/*.json" LogicalName="Missions/%(Filename)" /><EmbeddedResource Include="../../art/source/beacon/*.mesh;../../art/source/sobek/*.mesh;../../art/source/sobek/*.png" LogicalName="%(Filename)%(Extension)" /></ItemGroup></Project>')
dotnet build $projectPath -c Release --nologo "-p:RestoreSources=$offlineSource" "-p:ArmoryBundle=$(Join-Path $mainBuild 'baanish-armory_0.9.2.nobp')" -o (Join-Path $karambitBuild 'runtime') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Fixture DLL compilation failed; packaging checks did not run.' }
$runtimePath = Join-Path $karambitBuild 'runtime/Baanish.Armory.dll'

function Write-TestChecksums([string]$Directory, [string[]]$Names) {
    $lines = foreach ($name in $Names) { (Get-TestHash (Join-Path $Directory $name)) + '  ' + $name }
    [IO.File]::WriteAllLines((Join-Path $Directory 'SHA256SUMS.txt'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
}

$mainNames = @('baanish-armory_0.9.2.nobp', 'baanish-armory_0.9.2.source.zip')
$mainBundle = Join-Path $mainBuild $mainNames[0]
& (Join-Path $fixturePath 'scripts/Get-InterloperInputs.ps1') -Bundle $mainBundle |
    Set-Content -LiteralPath (Join-Path $mainBuild 'interloper-inputs.txt') -Encoding utf8NoBOM
$karambitNames = @('runtime/Baanish.Armory.dll')
Write-TestChecksums $mainBuild $mainNames
Write-TestChecksums $karambitBuild $karambitNames
# Extra build outputs must never become install payloads.
[IO.File]::WriteAllText((Join-Path $karambitBuild 'runtime/Assembly-CSharp.dll'), 'excluded game assembly')
[IO.File]::WriteAllText((Join-Path $karambitBuild 'runtime/TestHelper.dll'), 'excluded test helper')

$prepareScript = Join-Path $fixturePath 'scripts/Prepare-Release.ps1'
$releasePath = & $prepareScript -BuildDirectory $mainBuild -KarambitBuildDirectory $karambitBuild -GameDir $gameDir -PassThru
Assert-ReleaseTest ($releasePath -is [string] -and (Test-Path -LiteralPath $releasePath -PathType Container)) 'Packaging did not return one release directory.'
$expectedFiles = @(
    'baanish-armory-v0.9.2-nomm.zip', 'baanish-armory-v0.9.2-nomnom.json', 'baanish-armory-v0.9.2-plugin-only.zip',
    'baanish-armory_0.9.2-manual-install.zip', 'baanish-armory_0.9.2-repository-source.zip',
    'baanish-armory_0.9.2.nobp', 'baanish-armory_0.9.2.source.zip',
    'Baanish.Armory.dll', 'meta.json', 'release-manifest.json', 'SHA256SUMS.txt'
)
$actualFiles = @(Get-ChildItem -LiteralPath $releasePath -File | Select-Object -ExpandProperty Name)
Assert-ReleaseTest ($actualFiles.Count -eq 11 -and -not (Compare-Object $expectedFiles $actualFiles -CaseSensitive)) 'Release exports differ from the eleven-file contract.'
$publicZips = @('baanish-armory-v0.9.2-nomm.zip', 'baanish-armory_0.9.2-manual-install.zip')
$expectedSums = $publicZips | ForEach-Object { (Get-TestHash (Join-Path $releasePath $_)) + '  ' + $_ }
$sums = Get-Content -LiteralPath (Join-Path $releasePath 'SHA256SUMS.txt')
Assert-ReleaseTest (($sums -join "`n") -ceq ($expectedSums -join "`n")) 'Checksums must cover only the NOMM and manual-install ZIPs.'
$listing = Get-Content -LiteralPath (Join-Path $releasePath 'baanish-armory-v0.9.2-nomnom.json') -Raw | ConvertFrom-Json
$listed = $listing.artifacts[0]
Assert-ReleaseTest ($listing.id -ceq 'baanish-armory' -and $listing.autoUpdateArtifacts -ceq 'True' -and $listing.isAiAssisted -ceq 'True' -and @($listing.artifacts).Count -eq 1 -and
    $listed.fileName -ceq 'baanish-armory-v0.9.2-nomm.zip' -and $listed.version -ceq '0.9.2' -and
    $listed.gameVersion -ceq $gameVersion -and $listed.downloadUrl -ceq 'https://github.com/baanish/baanish-armory/releases/download/v0.9.2/baanish-armory-v0.9.2-nomm.zip' -and
    $listed.hash -ceq ('sha256:' + (Get-TestHash (Join-Path $releasePath 'baanish-armory-v0.9.2-nomm.zip'))) -and
    $listed.dependencies.Count -eq 1 -and $listed.dependencies[0].id -ceq 'com.nikkorap.blueprinter' -and
    $listed.dependencies[0].version -ceq '2.2.0') 'The catalog listing does not describe the NOMM archive.'
$metadata = Get-Content -LiteralPath (Join-Path $releasePath 'meta.json') -Raw | ConvertFrom-Json
$artifact = $metadata.artifact
Assert-ReleaseTest ($metadata.id -ceq 'baanish-armory' -and $artifact.fileName -ceq 'Baanish.Armory.dll' -and
    $artifact.version -ceq '0.9.2' -and $artifact.type -ceq 'plugin' -and $artifact.category -ceq 'preRelease' -and
    $artifact.gameVersion -ceq $gameVersion -and $artifact.hash -ceq ('sha256:' + (Get-TestHash $runtimePath))) 'NOMM metadata does not identify the coupled runtime.'
Assert-ReleaseTest ($artifact.dependencies.Count -eq 1 -and
    $artifact.dependencies[0].id -ceq 'com.nikkorap.blueprinter' -and $artifact.dependencies[0].version -ceq '2.2.0') 'NOMM metadata must depend on Blueprinter 2.2.0.'
$payloadEntries = @('Baanish.Armory.dll', 'meta.json',
    'README.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'unity/LICENSE')
$installArchives = [ordered]@{
    'baanish-armory-v0.9.2-nomm.zip' = ''
    'baanish-armory-v0.9.2-plugin-only.zip' = 'BepInEx/plugins/baanish-armory/'
    'baanish-armory_0.9.2-manual-install.zip' = 'baanish-armory/'
}
foreach ($archiveName in $installArchives.Keys) {
    $installArchive = [IO.Compression.ZipFile]::OpenRead((Join-Path $releasePath $archiveName))
    try {
        $expectedEntries = @($payloadEntries | ForEach-Object { $installArchives[$archiveName] + $_ })
        $actualEntries = @($installArchive.Entries | Select-Object -ExpandProperty FullName)
        Assert-ReleaseTest ($actualEntries.Count -eq 6 -and -not (Compare-Object $expectedEntries $actualEntries -CaseSensitive)) "$archiveName must contain exactly the coupled payload and notices."
        foreach ($entry in $installArchive.Entries | Where-Object FullName -Match '\.dll$') {
            $stream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant() }
            finally { $stream.Dispose() }
            Assert-ReleaseTest ($hash -ceq (Get-TestHash (Join-Path $releasePath (Split-Path -Leaf $entry.FullName)))) "$archiveName payload bytes differ from verified exports."
            Assert-ReleaseTest ($entry.LastWriteTime.DateTime -eq $fixtureCommitTime.DateTime) "$archiveName DLL must carry the commit date."
        }
    } finally { $installArchive.Dispose() }
}

function Assert-RejectedInput([string]$ExpectedError) {
    $before = @(Get-ChildItem -LiteralPath (Join-Path $fixturePath '.local/releases') -Directory).Count
    $failure = $null
    try { & $prepareScript -BuildDirectory $mainBuild -KarambitBuildDirectory $karambitBuild -GameDir $gameDir -PassThru | Out-Null }
    catch { $failure = $_.Exception.Message }
    Assert-ReleaseTest ($null -ne $failure -and $failure.Contains($ExpectedError, [StringComparison]::Ordinal)) "Expected rejection containing '$ExpectedError', got '$failure'."
    $after = @(Get-ChildItem -LiteralPath (Join-Path $fixturePath '.local/releases') -Directory).Count
    Assert-ReleaseTest ($before -eq $after) 'Invalid input created a release output directory.'
}

Write-TestGameVersion '0.0.1'
Assert-RejectedInput "README.md names Nuclear Option $gameVersion, but the installed game is 0.0.1."
Write-TestGameVersion $gameVersion
$savedRecord = [IO.File]::ReadAllBytes((Join-Path $mainBuild 'interloper-inputs.txt'))
Remove-Item -LiteralPath (Join-Path $mainBuild 'interloper-inputs.txt')
Assert-RejectedInput 'Missing file:'
[IO.File]::WriteAllBytes((Join-Path $mainBuild 'interloper-inputs.txt'), $savedRecord)
foreach ($asset in 'BaanishArmory/Lrmc2/Interloper.mat', 'Blueprinter/Mods/baanish-armory/lrmc/baanish_lrmc2.prefab') {
    $path = Join-Path $fixturePath "unity/Assets/$asset"
    $savedAsset = [IO.File]::ReadAllBytes($path)
    [IO.File]::AppendAllText($path, 'changed')
    Assert-RejectedInput 'Interloper assets differ from the build'
    [IO.File]::WriteAllBytes($path, $savedAsset)
}
$savedRuntime = [IO.File]::ReadAllBytes($runtimePath)
Remove-Item -LiteralPath $runtimePath
Assert-RejectedInput 'Missing file:'
[IO.File]::WriteAllBytes($runtimePath, $savedRuntime)
$savedBundle = [IO.File]::ReadAllBytes($mainBundle)
[IO.File]::AppendAllText($mainBundle, 'tampered')
Assert-RejectedInput 'Build checksum mismatch:'
[IO.File]::WriteAllText($mainBundle, 'another bundle')
& (Join-Path $fixturePath 'scripts/Get-InterloperInputs.ps1') -Bundle $mainBundle |
    Set-Content -LiteralPath (Join-Path $mainBuild 'interloper-inputs.txt') -Encoding utf8NoBOM
Write-TestChecksums $mainBuild $mainNames
Assert-RejectedInput 'Baanish.Armory.dll embeds a different build of baanish-armory_0.9.2.nobp.'
[IO.File]::WriteAllBytes($mainBundle, $savedBundle)
[IO.File]::WriteAllBytes((Join-Path $mainBuild 'interloper-inputs.txt'), $savedRecord)
Write-TestChecksums $mainBuild $mainNames
$mainSource = Join-Path $mainBuild $mainNames[1]
$savedSource = [IO.File]::ReadAllBytes($mainSource)
$archive = [IO.Compression.ZipFile]::Open($mainSource, [IO.Compression.ZipArchiveMode]::Update)
try {
    $entryName = 'Assets/Blueprinter/Mods/baanish-armory/karambit/baanish_karambit.prefab'
    $entry = $archive.GetEntry($entryName)
    Assert-ReleaseTest ($null -ne $entry) 'The source fixture has no Karambit flight prefab.'
    $entry.Delete()
    $writer = [IO.StreamWriter]::new($archive.CreateEntry($entryName).Open())
    try { $writer.Write('stale motor allocation') } finally { $writer.Dispose() }
} finally { $archive.Dispose() }
Write-TestChecksums $mainBuild $mainNames
Assert-RejectedInput 'Build source differs from the working copy:'
[IO.File]::WriteAllBytes($mainSource, $savedSource)
Write-TestChecksums $mainBuild $mainNames
Remove-Item -LiteralPath $fixturePath -Recurse -Force
Write-Host "PASS: coupled payload, NOMM dependency metadata, catalog listing, eleven exports, installed game version, three install ZIP layouts, missing runtime, tampered artifact and stale source checks."
