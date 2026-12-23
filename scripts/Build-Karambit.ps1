#Requires -Version 7.2
[CmdletBinding()]
param(
    [string]$BuildDirectory,
    [string]$GameDir = $env:NUCLEAR_OPTION_DIR,
    [string]$UnityPath,
    [switch]$AuthorAssets,
    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $GameDir) { throw 'Pass -GameDir or set NUCLEAR_OPTION_DIR to the Nuclear Option install folder.' }
$GameDir = [IO.Path]::GetFullPath($GameDir, $PWD.Path)
$bundle = ''
if ($BuildDirectory) {
    $bundles = @(Get-ChildItem -LiteralPath ([IO.Path]::GetFullPath($BuildDirectory, $PWD.Path)) -Filter '*.nobp')
    if ($bundles.Count -ne 1) { throw "Expected one bundle in $BuildDirectory" }
    $bundle = $bundles[0].FullName
} elseif (-not $AuthorAssets) {
    throw 'Pass -BuildDirectory with the Build-Prototype.ps1 output whose bundle goes into the DLL.'
}
$workspace = Split-Path -Parent $PSScriptRoot
$project = Join-Path $workspace 'unity'
$output = Join-Path $workspace '.local/karambit-build'
$runtime = Join-Path $output 'runtime'
if (-not (Test-Path -LiteralPath (Join-Path $GameDir 'NuclearOption_Data/Managed/Assembly-CSharp.dll'))) {
    throw 'GameDir must contain the installed Nuclear Option game assemblies.'
}
if ($AuthorAssets) {
    $requiredVersion = '2022.3.62f2'
    $candidates = if ($UnityPath) {
        [IO.Path]::GetFullPath($UnityPath, $PWD.Path)
    } else {
        foreach ($registryRoot in @('HKLM:/SOFTWARE', 'HKLM:/SOFTWARE/WOW6432Node', 'HKCU:/SOFTWARE')) {
            $key = "$registryRoot/Microsoft/Windows/CurrentVersion/Uninstall/Unity $requiredVersion"
            $iconPath = Get-ItemPropertyValue -LiteralPath $key -Name DisplayIcon -ErrorAction SilentlyContinue
            if ($iconPath) { ($iconPath -replace ',\s*-?\d+\s*$', '').Trim().Trim('"') }
        }
        if ($env:ProgramFiles) { Join-Path $env:ProgramFiles "Unity/Hub/Editor/$requiredVersion/Editor/Unity.exe" }
        Get-Command Unity.exe -CommandType Application -All -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
    }
    $UnityPath = $candidates | Where-Object {
        (Test-Path -LiteralPath $_ -PathType Leaf) -and
        (((Get-Item -LiteralPath $_).VersionInfo.ProductVersion -split '_')[0] -eq $requiredVersion)
    } | Select-Object -First 1
    if (-not $UnityPath) { throw "Could not find Unity $requiredVersion. Pass its executable with -UnityPath." }
}
$lock = Join-Path $project 'Temp/UnityLockfile'
if ($AuthorAssets -and (Test-Path -LiteralPath $lock)) {
    try {
        $probe = [IO.File]::Open($lock, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $probe.Dispose()
    } catch [IO.IOException] { throw 'Close this Unity project before building.' }
}
$projects = @(Get-ChildItem -LiteralPath (Join-Path $workspace 'src/Karambit') -Filter '*.csproj')
if ($projects.Count -ne 1) { throw 'Expected one Karambit runtime project.' }
& dotnet build $projects[0].FullName -c Release "-p:GameDir=$GameDir" "-p:ArmoryBundle=$bundle" -o $runtime --nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Karambit runtime compilation failed.' }
# The Karambit's assets ship in the baanish-armory bundle: after authoring them, rebuild it with Build-Prototype.ps1, then this DLL.
# Its models and maps come from Build-Art.ps1, in .local/karambit-art.
if ($AuthorAssets) {
    $log = Join-Path $output ('unity-' + [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '.log')
    $arguments = @('-batchmode', '-quit', '-projectPath', ('"' + $project + '"'),
        '-executeMethod', 'BaanishArmory.Editor.KarambitAssetBuild.Author', '-logFile', ('"' + $log + '"'))
    $process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Write-Host "Karambit Unity authoring PID: $($process.Id)"
    Write-Host "Authoring log: $log"
    $process.WaitForExit()
    if ($process.ExitCode -ne 0) { throw "Unity exited with code $($process.ExitCode). Inspect $log" }
    if (-not (Select-String -LiteralPath $log -Pattern '^\[BaanishArmory\] Authored SAAM-18 Karambit prototype assets\.$' -Quiet)) {
        throw "Unity did not confirm the Karambit authoring. Inspect $log"
    }
}
$artifacts = @(Get-ChildItem -LiteralPath $runtime -Filter '*.dll' | Select-Object -ExpandProperty FullName)
if ($artifacts.Count -ne 1) { throw 'Expected one runtime DLL.' }
$hashes = foreach ($file in $artifacts) {
    (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' +
        [IO.Path]::GetRelativePath($output, $file).Replace('\', '/')
}
[IO.File]::WriteAllLines((Join-Path $output 'SHA256SUMS.txt'), $hashes, [Text.UTF8Encoding]::new($false))
Write-Host "Karambit artifacts: $output"
if ($PassThru) { $output }
