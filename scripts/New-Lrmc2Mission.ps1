#Requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Template,
    [string]$MissionRoot = (Join-Path $env:USERPROFILE 'AppData/LocalLow/Shockfront/NuclearOption/Missions'),
    [switch]$Install
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$workspace = Split-Path -Parent $PSScriptRoot
$templateMission = [IO.File]::ReadAllText($Template) | ConvertFrom-Json
$players = @($templateMission.aircraft | Where-Object playerControlled)
if ($templateMission.JsonVersion -ne 6 -or $players.Count -ne 1 -or $players[0].type -cne 'Multirole1') {
    throw 'Expected the native JsonVersion 6 airborne Ifrit template.'
}

$name = 'Interloper Range Test'
$playerPos = [ordered]@{ x = -60000.0; y = 6000.0; z = 0.0 }
# Every Boscali aircraft flies to this one point and then orbits it, so where each starts sets its aspect to the player.
$targetWaypoint = [ordered]@{ x = -60000.0; y = 5000.0; z = 45000.0 }

function New-Rotation([double]$dx, [double]$dz) {
    $yaw = [Math]::Atan2($dx, $dz)
    [ordered]@{ x = 0.0; y = [Math]::Round([Math]::Sin($yaw / 2), 8); z = 0.0; w = [Math]::Round([Math]::Cos($yaw / 2), 8) }
}

$player = $players[0]
# The Medusa and the Darkreach are cloned from the player, so a Boscali template would put them on the targets' side.
$player.faction = 'Primeva'
$player.UniqueName = 'Interloper_Ifrit'
$player.globalPosition = $playerPos
$player.rotation = New-Rotation 0 1
$player.startingSpeed = 250.0
$player.savedLoadout = [ordered]@{ Selected = @('autocannon_27mm_internal', 'AAM2_triple_internal', 'AAM2_triple_internal', 'AAM3_single_internal', 'baanish_lrmc2_single', 'AAM1_double', 'TailHook_Multirole1' | ForEach-Object { [ordered]@{ Key = $_ } }) }

$awacs = ($player | ConvertTo-Json -Depth 30) | ConvertFrom-Json
$awacs.type = 'EW1'
$awacs.UniqueName = 'Interloper_Medusa'
$awacs.playerControlled = $false
$awacs.playerControlledPriority = 1
$awacs.globalPosition = [ordered]@{ x = -65000.0; y = 7000.0; z = -10000.0 }
$awacs.bravery = 0.0
$awacs.savedLoadout = [ordered]@{ Selected = @('', 'AAM3_triple_internal_flat', 'Radome1', '', '' | ForEach-Object { [ordered]@{ Key = $_ } }) }

# A friendly Darkreach with six Interlopers, two in each of its inner rear, inner front and outer bays, flies the same
# patrol as the Medusa and engages the targets on its own 50 km radar for a player who spectates.
$bomber = ($awacs | ConvertTo-Json -Depth 30) | ConvertFrom-Json
$bomber.type = 'Darkreach'
$bomber.UniqueName = 'Interloper_Darkreach'
$bomber.playerControlledPriority = 2
$bomber.globalPosition = [ordered]@{ x = -70000.0; y = 8000.0; z = -5000.0 }
$bomber.bravery = 1.0
$bomber.savedLoadout = [ordered]@{ Selected = @('', 'baanish_lrmc2_internalx2', 'baanish_lrmc2_internalx2', 'baanish_lrmc2_internalx2' | ForEach-Object { [ordered]@{ Key = $_ } }) }

# An AI flies its mission waypoint while it has ammunition and no enemy contact, and while it has a target; otherwise
# it heads for its side's nearest runway it can land on after 15 s and ejects when there is none. Each side gets a
# carrier, so the targets are carrier jets with a tail hook and only a gun.
function New-Carrier([string]$faction, [string]$uniqueName, [double]$x, [double]$z) {
    [ordered]@{ type = 'FleetCarrier1'; faction = $faction; UniqueName = $uniqueName; globalPosition = [ordered]@{ x = $x; y = 5.775; z = $z }; rotation = New-Rotation 0 1; CaptureStrength = [ordered]@{ IsOverride = $false; Value = 50.0 }; CaptureDefense = [ordered]@{ IsOverride = $false; Value = 0.0 }; inventory = [ordered]@{ StoredList = @() }; holdPosition = $true; skill = 0.7; waypoints = @() }
}
$carriers = @(
    New-Carrier 'Primeva' 'Interloper_Carrier' -62000.0 -15000.0
    New-Carrier 'Boscali' 'Interloper_Target_Carrier' -60000.0 250000.0
)

$targets = @(
    @{ km = 20; type = 'Multirole1'; x = -58000.0; z = 20000.0; aspect = 'flying away' }
    @{ km = 30; type = 'Multirole1'; x = -39000.0; z = 21000.0; aspect = 'crossing east to west' }
    @{ km = 40; type = 'Multirole1'; x = -85000.0; z = 31000.0; aspect = 'crossing west to east' }
    @{ km = 50; type = 'Multirole1'; x = -35000.0; z = 43000.0; aspect = 'crossing east to west' }
    @{ km = 60; type = 'Multirole1'; x = -55000.0; z = 60000.0; aspect = 'head-on' }
    @{ km = 81; type = 'Multirole1'; x = -65000.0; z = 81000.0; aspect = 'head-on' }
)
$hostiles = @($targets | ForEach-Object {
    $plane = ($player | ConvertTo-Json -Depth 30) | ConvertFrom-Json
    $plane.type = $_.type
    $plane.faction = 'Boscali'
    $plane.UniqueName = 'Target {0} km' -f $_.km
    $plane.playerControlled = $false
    $plane.playerControlledPriority = 0
    $plane.globalPosition = [ordered]@{ x = $_.x; y = 5000.0; z = $_.z }
    $plane.rotation = New-Rotation ($targetWaypoint.x - $_.x) ($targetWaypoint.z - $_.z)
    $plane.startingSpeed = 180.0
    $plane.skill = 0.0
    $plane.bravery = 0.0
    # The gun, the tail hook and eight GPO-500 bombs on the wing pylons, which raise the stealthy Ifrit's radar cross section.
    # A key on every hardpoint set, since a shorter list gets the type's default loadout.
    $plane.savedLoadout = [ordered]@{ Selected = @('autocannon_27mm_internal', '', '', '', 'bomb_500_double', 'bomb_500_double', 'TailHook_Multirole1' | ForEach-Object { [ordered]@{ Key = $_ } }) }
    $plane
})

$factions = @($templateMission.factions | Where-Object factionName -in 'Primeva', 'Boscali')
if ($factions.Count -ne 2) { throw 'Expected Primeva and Boscali factions.' }
foreach ($faction in $factions) {
    $faction.AIAircraftLimit = 0
    $faction.startingWarheads = 0
    $faction.preventJoin = $faction.factionName -eq 'Boscali'
}

$settings = $templateMission.missionSettings
$settings.playerMode = 'Singleplayer'
$settings.description = 'LRMC-2 Interloper range test over the Ignus sea. Your KR-67 Ifrit starts at 6,000 m heading north at 250 m/s with two Interlopers on the inner wing pylons. A friendly Medusa with a radome flies behind you to track the targets, a friendly Darkreach with six Interlopers in its bays fires at the targets on its own, and a friendly carrier holds 15 km south of your start. Six Boscali Ifrits carrying eight GPO-500 bombs each and armed only with their 27 mm gun fly at 5,000 m about 20, 30, 40, 50, 60 and 81 km (50 mi) out: the 20 km one flies away, the 30, 40 and 50 km ones cross and the 60 and 81 km ones come head-on, then all of them orbit 45 km north of your start. All six are revealed to your side one second after the start and every five seconds for 30 minutes. Lock one and fire an Interloper. Restart the mission to try again.'

$names = @($hostiles.UniqueName)
# A reveal is a one-time track update and an objective never restarts, so a chain of timers re-reveals the targets every few seconds for the whole sortie.
$revealCount = 360
$revealNames = @(1..$revealCount | ForEach-Object { 'Interloper Reveal {0:D3}' -f $_ })
$revealTimers = @(0..($revealCount - 1) | ForEach-Object {
    $outcomes = @('Interloper Reveal Targets')
    if ($_ -lt $revealCount - 1) { $outcomes += 'Interloper Start {0:D3}' -f ($_ + 2) }
    [ordered]@{ Type = 'WaitSeconds'; UniqueName = $revealNames[$_]; Faction = 'Primeva'; DisplayName = ''; Hidden = $true; seconds = $(if ($_ -eq 0) { 1.0 } else { 5.0 }); Outcomes = $outcomes }
})
$revealStarts = @(2..$revealCount | ForEach-Object {
    [ordered]@{ Type = 'StartObjective'; UniqueName = 'Interloper Start {0:D3}' -f $_; objectivesToStart = @($revealNames[$_ - 1]) }
})
$mission = [ordered]@{
    JsonVersion = 6
    MapKey = [ordered]@{ Type = 'GameWorldPrefab'; Path = 'Terrain_naval' }
    missionSettings = $settings
    environment = $templateMission.environment
    aircraft = @(@($player, $awacs, $bomber) + $hostiles)
    vehicles = @(); ships = $carriers; buildings = @(); scenery = @(); containers = @(); missiles = @(); pilots = @()
    factions = $factions
    airbases = @()
    objectives = @(
        [ordered]@{ Type = 'None'; UniqueName = 'Mission Start'; Faction = ''; DisplayName = 'Mission Start'; Hidden = $true; Outcomes = @('Interloper Start', 'Interloper Friendly Base') }
        # Zero range keeps each AI destination active, so the aircraft keep flying to it.
        [ordered]@{ Type = 'ReachWaypoints'; UniqueName = 'Interloper Medusa Patrol'; Faction = 'Primeva'; DisplayName = ''; Hidden = $true; Outcomes = @(); completeOrder = 'InOrder'; completeSomePercent = 0.5; completeOnEnterRange = $true; waypoints = @(
            [ordered]@{ Position = [ordered]@{ x = -65000.0; y = 7000.0; z = 5000.0 }; Range = 0.0 }) }
        [ordered]@{ Type = 'ReachWaypoints'; UniqueName = 'Interloper Target Route'; Faction = 'Boscali'; DisplayName = ''; Hidden = $true; Outcomes = @(); completeOrder = 'InOrder'; completeSomePercent = 0.5; completeOnEnterRange = $true; waypoints = @(
            [ordered]@{ Position = $targetWaypoint; Range = 0.0 }) }
    )
    outcomes = @(
        [ordered]@{ Type = 'StartObjective'; UniqueName = 'Interloper Start'; objectivesToStart = @($revealNames[0], 'Interloper Medusa Patrol', 'Interloper Target Route') }
        [ordered]@{ Type = 'RevealUnit'; UniqueName = 'Interloper Reveal Targets'; UnitsToReveal = $names }
        # The Darkreach has no tail hook, so it needs a runway of its own side to return to once its bays are empty.
        [ordered]@{ Type = 'ModifyAirbase'; UniqueName = 'Interloper Friendly Base'; airbase = 'City Airport'; faction = [ordered]@{ IsOverride = $true; Value = 'Primeva' }; disabled = [ordered]@{ IsOverride = $false; Value = $false }; capturable = [ordered]@{ IsOverride = $true; Value = $false }; captureDefense = [ordered]@{ IsOverride = $false; Value = 0.0 } }
    )
}
$mission.objectives += $revealTimers
$mission.outcomes += $revealStarts
$missionJson = ($mission | ConvertTo-Json -Depth 100).Replace("`r`n", "`n") + "`n"

$folder = Join-Path $workspace ".local/$name"
if ($Install) { $folder = Join-Path $MissionRoot $name }
$null = [IO.Directory]::CreateDirectory($folder)
[IO.File]::WriteAllText((Join-Path $folder "$name.json"), $missionJson, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $folder 'meta.json'), (([ordered]@{ FileName = $name } | ConvertTo-Json -Compress) + "`n"), [Text.UTF8Encoding]::new($false))
$targets | ForEach-Object {
    $dx = $_.x - $playerPos.x; $dz = $_.z - $playerPos.z
    '{0}: {1:N0} m from the player, {2}' -f ('Target {0} km' -f $_.km), [Math]::Sqrt($dx * $dx + $dz * $dz), $_.aspect
}
"Wrote $folder"
