# In-game test record

This file records the in-game checks that prove each weapon's behaviour, the latest result of each, and how to repeat each check by hand. Offline checks (source, unit tests, packaging) are in [BUILD.md](BUILD.md#tests-and-checks).

- **Status** is Observed when the latest run showed the behaviour, and Not yet tested when no run has.
- **Build** is the commit on `main` whose change the run tested, with the SHA-256 prefix of `Baanish.Karambit.dll` where it was recorded.
- **By hand** says whether a person has flown the check. A check marked no was run in game but not flown by a person.
- The game version was not recorded for any result below. All runs were single player.

| Weapon | Check | Status | Build | By hand |
| --- | --- | --- | --- | --- |
| SAAM-18 Karambit | [Rack rounds fire before bay rounds](#rack-rounds-fire-before-bay-rounds) | Observed | 7da402e | no |
| SAAM-18 Karambit | [Peak speed by launch condition](#peak-speed-by-launch-condition) | Observed | 999750a | no |
| SAAM-18 Karambit | [20-round salvo](#20-round-salvo) | Observed | ed2224f, DLL 514a340a | no |
| SAAM-18 Karambit | [Stock guidance after a seeker fault](#stock-guidance-after-a-seeker-fault) | Observed | ac378a3 | no |
| SAAM-18 Karambit | [Stock guidance when a game field is missing](#stock-guidance-when-a-game-field-is-missing) | Observed | ed2224f | no |
| AGK-4 Lance | [Aimed shots by range](#aimed-shots-by-range) | Observed at 1, 4, 6 and 8 km. Not yet tested at 10 and 12 km | 99cd872 | yes |
| Eyeball-XL | None | Not yet tested | none | no |

## SAAM-18 Karambit

### Rack rounds fire before bay rounds

Proves that every Karambit on an external rack fires before the weapon bay opens.

Latest result, Observed:

- FS-12 Revoker, 20 rounds: 12 single shots left 8 rounds and the bay doors stayed shut. The bay opened on round 13.
- KR-67 Ifrit, 28 rounds: the loaded station orders all 16 rack rounds before the 12 bay rounds. Not fired.
- FS-20 Vortex, 20 rounds: the loaded station orders all 12 rack rounds before the 8 bay rounds. Not fired.

Repeat it by hand:

1. Start any mission with a target you can lock, in the aircraft you are checking.
2. Fit the full Karambit load. Revoker: `SAAM-18 Karambit x4` in both bays and `SAAM-18 Karambit x6` on both wing pylons. Ifrit: `SAAM-18 Karambit x6` in both bays and `SAAM-18 Karambit x4` on all four wing pylons. Vortex: `SAAM-18 Karambit x2` in both bays, `SAAM-18 Karambit x4` on the inner wing pylons and `SAAM-18 Karambit x2` on the wingtips.
3. Lock the target, select SAAM-18 and fire one round at a time.
4. Look for: the bay doors stay shut until every rack round is gone (12 on the Revoker and Vortex, 16 on the Ifrit), then open for the next shot.

### Peak speed by launch condition

Proves how fast a Karambit gets with no motor speed cap. A low, subsonic launch peaks near Mach 2.5, and faster or higher launches go faster.

Latest result, Observed. An Ifrit fired one Karambit at an enemy CI-22 Cricket flying at 150 m/s, 12 km ahead.

| Launch | Peak | Speed at 2, 8 and 12 s |
| --- | --- | --- |
| 226 m/s (Mach 0.67) at 609 m | 850.5 m/s, Mach 2.52, at 8.07 s | 516, 847 and 786 m/s |
| 305 m/s (Mach 0.90) at 295 m | 912.9 m/s, Mach 2.70, at 8.07 s | 590, 909 and 839 m/s |
| 262 m/s (Mach 0.91) at 9,991 m | 926.1 m/s, Mach 3.19, at 8.07 s | 560, 922 and 892 m/s |

The listed top speed the game uses for range and top speed readouts was 700 m/s on every shot.

Repeat it by hand:

1. Start a mission with an Ifrit carrying Karambits and an enemy CI-22 Cricket about 12 km ahead.
2. Fly one of the launch conditions above, lock the Cricket and fire one round.
3. Look for: the peak about 8 s after launch, at the end of the sustainer burn. The game has no missile speed readout, so reading the speed needs a plugin that logs the missile's speed each physics tick, starting from its second tick.

### 20-round salvo

Proves that a full salvo guides each round to its own inbound cruise missile.

Latest result, Observed. An Ifrit at 609.6 m fired 20 Karambits at 20 inbound AShM1 cruise missiles, one shot per selected track:

- 20 launched and 20 hit: 5 by impact and 15 by proximity fuse, with closest approach 3.1 to 20.6 m.
- No missile self-destructed, none was still in flight 47 s into the mission, and `BepInEx/LogOutput.log` held no Karambit warning or guidance error.

Repeat it by hand:

1. Build the `SAAM-18 Karambit - Ignus Interception` mission with `scripts/New-KarambitMission.ps1` ([BUILD.md](BUILD.md#local-development-mission-and-install-scripts)) and start it. The Ifrit starts at 609.6 m heading north with 20 Karambits.
2. Hold altitude and heading. The 20 inbound missiles spawn 2 s after the start and show as tracks at 3 s.
3. Select all 20 tracks. Once all 20 are inside 12 nautical miles, select SAAM-18 and use burst fire to send all 20.
4. Look for: 20 launches, 20 inbound missiles destroyed, no Karambit flying on after the salvo, and no Karambit warning or error in `BepInEx/LogOutput.log`.

### Stock guidance after a seeker fault

Proves that a Karambit whose seeker throws an error mid-flight keeps flying on the stock radar seeker instead of falling out of the sky.

Latest result, Observed, in the same salvo as above with a build that throws once in the seeker on the first round past 5 s of flight:

- `BepInEx/LogOutput.log` held exactly one error, for that round, 12.2 s into the mission, and no later Karambit line for it.
- Stock guidance was searching by 17.3 s and locked at 21.3 s. The round hit by impact after 20.35 s of flight and did not self-destruct or tumble.
- The other 19 rounds hit, and none was left in flight.

Repeat it by hand:

1. Build a copy of `Baanish.Karambit.dll` that throws once in `KarambitSeeker` guidance after 5 s of flight, and install it in place of the release DLL.
2. Fly the salvo check above.
3. Look for: one error line naming the round, that round still flying to its target and hitting, and no self-destruct.

### Stock guidance when a game field is missing

Proves that when a game update renames a field Karambit reads, every Karambit flies on the stock radar seeker and the log names the field.

Latest result, Observed, in the same salvo as above with a build that looks up `ARHSeeker.maxLead` under a wrong name:

- At load, `BepInEx/LogOutput.log` held one Karambit warning: `game fields not found: ARHSeeker.maxLeadRenamed`.
- No round started Karambit guidance, so all 20 flew on the stock seeker. All 20 hit, 15 by impact and 5 by proximity fuse, with flights of 17.63 to 20.32 s.

Repeat it by hand:

1. Build a copy of `Baanish.Karambit.dll` that looks up one of the fields `KarambitPlugin` resolves in `Awake` under a name the game does not have, and install it in place of the release DLL.
2. Fly the salvo check above.
3. Look for: one warning at load naming the field, and every round still guiding to a target and hitting.

## AGK-4 Lance

### Aimed shots by range

Proves the Lance locks a lased tank at launch and kills it at range when the nose is on the tank.

Latest result. A SAH-46 Chicane at 500 m above ground fired one Lance at a time with the nose within 2 degrees of the tank. Blueprinter was 2.1.2.

| Tank | Range at launch | Result | Status |
| --- | --- | --- | --- |
| 1 km | 984 m | Locked at launch, hit the ground 120 m short. Tank lived | Observed |
| 4 km | 4,013 m | Locked at launch, hit the ground 66 m short. Tank lived | Observed |
| 6 km | 5,972 m | Locked at launch, hit after 5.58 s. Tank killed | Observed |
| 8 km | 7,969 m | Locked at launch, hit after 6.8 s. Tank killed | Observed |
| 10 km | none | No shot. The tank was never spotted | Not yet tested |
| 12 km | none | No shot. The tank was never spotted | Not yet tested |

No Lance self-destructed. The cause of the ground hits at 1 and 4 km is not known. The 4 km tank sits lower than its neighbours. The full range mission was then flown by hand, with every tank revealed at the start, and the Lance's behaviour was accepted. That flight recorded no per-range results.

Repeat it by hand:

1. In the mission editor, place an SAH-46 Chicane in the air at 1,000 m heading north, and enemy MBT tanks due north at 1, 4, 6, 8, 10 and 12 km that hold position. Add a Reveal Unit outcome 1 s after the start that reveals all six tanks to your side, so each has a HUD marker.
2. Fit `AGK-4 Lance x4` on both stub tip pylons.
3. Hover about 500 m above the ground, target one tank, turn until the nose is within 2 degrees of it, and fire one Lance. The seeker only takes a target within 5 degrees of the nose at launch.
4. Look for: a lock at launch, and a hit on the tank. Note any Lance that hits the ground short, and its range.

## Eyeball-XL

Eyeball-XL has no recorded in-game check.
