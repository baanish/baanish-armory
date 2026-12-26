# In-game test record

This file records the in-game checks that prove each weapon's behaviour, the latest result of each, and how to repeat each check by hand. Offline checks (source, unit tests, packaging) are in [BUILD.md](BUILD.md#tests-and-checks).

- **Status** is Observed when the latest run showed the behaviour, and Not yet tested when no run has.
- **Build** is the commit on `main` whose change the run tested, with the SHA-256 prefix of the plugin DLL where it was recorded (`Baanish.Karambit.dll` through 0.6.1, with the bundle beside it).
- **By hand** says whether a person has flown the check. A check marked no was run in game but not flown by a person.
- The game version was not recorded for the Karambit, Lance and Eyeball-XL results, except the peak speed, 20-round salvo, AB-4 salvo, reach, and Saboteur and Q-4D release checks. The LRMC carrier runs used game build 26327221 and are single player except the multiplayer check. Their builds are commits from the carrier pull request, before its squash onto `main`.

| Weapon | Check | Status | Build | By hand |
| --- | --- | --- | --- | --- |
| SAAM-18 Karambit | [Rack rounds fire before bay rounds](#rack-rounds-fire-before-bay-rounds) | Observed | 7da402e | no |
| SAAM-18 Karambit | [Peak speed by launch condition](#peak-speed-by-launch-condition) | Observed | #53, `Baanish.Armory.dll` 0aaae638 | no |
| SAAM-18 Karambit | [20-round salvo](#20-round-salvo) | Observed | #53, `Baanish.Armory.dll` 0aaae638 | no |
| SAAM-18 Karambit | [AB-4 salvo](#ab-4-salvo) | Observed | `Baanish.Armory.dll` 0b61cd30 | no |
| SAAM-18 Karambit | [Reach against sea-skimming cruise missiles](#reach-against-sea-skimming-cruise-missiles) | Observed | #53, `Baanish.Armory.dll` 0aaae638; earlier test build, DLL 6cd9246b | no |
| SAAM-18 Karambit | [Rounds released by the Saboteur and the Q-4D](#rounds-released-by-the-saboteur-and-the-q-4d) | Observed | #53, `Baanish.Armory.dll` 0aaae638 | no |
| SAAM-18 Karambit | [Jammed off an aircraft](#jammed-off-an-aircraft) | Observed | `Baanish.Armory.dll` 48133bfc | no |
| SAAM-18 Karambit | [Stock guidance after a seeker fault](#stock-guidance-after-a-seeker-fault) | Observed | ac378a3 | no |
| SAAM-18 Karambit | [Stock guidance when a game field is missing](#stock-guidance-when-a-game-field-is-missing) | Observed | ed2224f | no |
| AGK-4 Lance | [Aimed shots by range](#aimed-shots-by-range) | Observed | 99cd872 | yes |
| Eyeball-XL | None | Not yet tested | none | no |
| LRMC carriers | [Pylon carriage and release](#pylon-carriage-and-release) | Observed | 34fb1f4, DLL 344008e8; 707f14d, DLL 46f5faf6 | no |
| LRMC carriers | [Upside-down carriage and flip](#upside-down-carriage-and-flip) | Observed | `Baanish.Armory.dll` 9b9cc883, 621b41bc, 961ea0de | no |
| LRMC carriers | [Low flight over hills](#low-flight-over-hills) | Observed | `Baanish.Armory.dll` 0f72eaaa | no |
| LRMC carriers | [Bay carriage and a full bay load](#bay-carriage-and-a-full-bay-load) | Observed | a0b4c5e, DLL 1b895aca | no |
| LRMC carriers | [Radar warning pings](#radar-warning-pings) | Observed | a0b4c5e, DLL 1b895aca | no |
| LRMC carriers | [AI pilots carry and launch them](#ai-pilots-carry-and-launch-them) | Observed | a0b4c5e, DLL 1b895aca | no |
| LRMC carriers | [A jammed carrier releases untracked](#a-jammed-carrier-releases-untracked) | Observed | a0b4c5e, DLL 1b895aca | no |
| LRMC carriers | [Multiplayer](#multiplayer) | Observed | f407db2, DLL b585df7e | no |
| AI loadouts | [Preset airframes carry and fire Armory weapons](#preset-airframes-carry-and-fire-armory-weapons) | Observed | #33, DLL 7597ec32 | no |
| All weapons | [Mounts on other mods' aircraft](#mounts-on-other-mods-aircraft) | Observed | DLL 3289daed; with #53 and #54, DLL 941f654f | no |
| Install | [Old Karambit prototype left installed](#old-karambit-prototype-left-installed) | Observed | 7cc1b24, DLL 4bf006c8 | no |
| All weapons | [Original models in game](#original-models-in-game) | Observed | #37, DLL 7194cc77 | no |
| All weapons | [Nuclear Option 0.35](#nuclear-option-035) | Observed | #39, DLL 5b1d001f | no |
| Install | [No stock asset reload at startup](#no-stock-asset-reload-at-startup) | Observed | #41, DLL 6f54fe47 | no |
| Install | [One-file install and 0.6.1 files left behind](#one-file-install-and-061-files-left-behind) | Observed | DLL 2d873128 | no |
| Install | [No weapons when Armory cannot start](#no-weapons-when-armory-cannot-start) | Observed | DLL 66181671 | no |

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

Proves how fast a Karambit gets with no motor speed cap. A low, subsonic launch peaks near Mach 2.1, and faster or higher launches go faster.

Latest result, Observed on game build 27560655. An Ifrit fired one Karambit at an enemy CI-22 Cricket 12 km ahead.

| Launch | Peak | Speed at 2, 8, 12 and 16 s |
| --- | --- | --- |
| 230 m/s (Mach 0.68) at 609 m | 702 m/s, Mach 2.08, at 12.9 s | 417, 581, 681 and 620 m/s |
| 307 m/s (Mach 0.91) at 295 m | 737 m/s, Mach 2.18, at 12.9 s | 484, 631, 719 and 646 m/s |
| 267 m/s (Mach 0.92) at 9,991 m | 829 m/s, Mach 2.86, at 12.9 s | 458, 657, 797 and 779 m/s |

The listed top speed the game uses for range and top speed readouts was 700 m/s on every shot.

Repeat it by hand:

1. Start a mission with an Ifrit carrying Karambits and an enemy CI-22 Cricket about 12 km ahead.
2. Fly one of the launch conditions above, lock the Cricket and fire one round.
3. Look for: the peak about 13 s after launch, at the end of the sustainer burn. The game has no missile speed readout, so reading the speed needs a plugin that logs the missile's speed each physics tick, starting from its second tick.

### 20-round salvo

Proves that a full salvo guides each round to its own inbound cruise missile.

Latest result, Observed on game build 27560655. An Ifrit at 609.6 m fired 20 Karambits at 20 inbound AShM1 cruise missiles 19.4 to 21.8 km away, one shot per selected track:

- 20 launched and 20 cruise missiles destroyed: 8 by impact and 12 by proximity fuse, with closest approach 3.9 to 16.2 m.
- The rounds arrived at 397 to 472 m/s.
- No missile self-destructed or hit the ground, none was still in flight 16 s after the last hit, and `BepInEx/LogOutput.log` held no Karambit warning or error.

Repeat it by hand:

1. Build the `SAAM-18 Karambit - Ignus Interception` mission with `scripts/New-KarambitMission.ps1` ([BUILD.md](BUILD.md#local-development-mission-scripts)) and start it. The Ifrit starts at 609.6 m heading north with 20 Karambits.
2. Hold altitude and heading. The 20 inbound missiles spawn 2 s after the start and show as tracks at 3 s.
3. Select all 20 tracks, select SAAM-18 and use burst fire at once to send all 20, while the missiles are 20 to 22 km away.
4. Look for: 20 launches, 20 inbound missiles destroyed, no Karambit flying on after the salvo, and no Karambit warning or error in `BepInEx/LogOutput.log`.

### AB-4 salvo

Latest result, Observed on game 0.35.4, build 27635720, with Blueprinter 2.2.2 and `Baanish.Armory.dll` SHA-256 `0b61cd30776b0bec9b0b35fb6ee1495c9ee915dc754ffd55fbe9acba0c966eab`. An AB-4 fired 16 Karambits from each bay at two CI-22s. Both doors of the firing bay opened to 90 degrees before each release. All 32 rounds cleared the aircraft without contact. All 35 aircraft parts stayed at full health.

Repeat it by hand:

1. Fit `SAAM-18 Karambit x16` in both AB-4 weapon bays.
2. Fly level at 3,000 m with two hostile aircraft 13 km ahead. Select both tracks and hold fire until the station reads zero.
3. Watch each drum fire the front and rear rounds of a lane before turning to the next lane. Check that both bays empty and the aircraft takes no damage.

### Reach against sea-skimming cruise missiles

Proves how far out a Karambit still kills a cruise missile that flies toward the launcher.

Latest result, Observed on game build 27560655. An Ifrit at 609.6 m fired single Karambits at AShM1 cruise missiles flying toward it at sea-skimming height, 54 shots in three runs. 36 were flown on `Baanish.Armory.dll` 0aaae638. The other 18 were flown on an earlier test build, DLL 6cd9246b, with the same Karambit numbers except the listed range, which was still 12 nautical miles and does not limit guidance:

| Range at launch | All 54 shots destroyed | The 36 on 0aaae638 |
| --- | --- | --- |
| 24.0 to 44.1 km | 26 of 26 | 12 of 12 |
| 44.2 to 46.0 km | 6 of 11 | 4 of 9 |
| 46.1 to 49.6 km | 0 of 17 | 0 of 15 |

All 22 misses ran out of speed and self-destructed at 196 to 200 m/s, 54.5 to 60.5 s after launch.

Repeat it by hand:

1. Start a mission with an Ifrit carrying Karambits at 609.6 m and enemy AShM1 cruise missiles inbound from 24 to 50 km ahead.
2. Select one track at a time and fire one round at each.
3. Look for: every missile fired on inside about 44 km destroyed, and rounds fired from beyond about 46 km self-destructing short of the target.

### Rounds released by the Saboteur and the Q-4D

Proves that the Karambits an LRMC-4S Saboteur and a Q-4D (Suppression) release find and destroy real targets.

Latest result, Observed on game build 27560655:

- A Saboteur fired at one of five UH-90 Ibis helicopters sent one round at each of the four nearest and destroyed all four.
- A Saboteur fired at the first of four jets destroyed the three that were close together. Its fourth round went to its own target. The fourth jet, 10 km behind the first, was left alone, since the Saboteur looks for extra targets inside the Karambit's 8 nautical mile listed range.
- A Q-4D with six Karambits fired one at each of six aircraft 8.7 to 12.3 km away and destroyed all six.
- A Mercator dropped a Q-4D (Suppression). The drone picked three aircraft itself and destroyed all three.

Repeat it by hand:

1. Start a mission with four enemy aircraft close together at medium altitude. Lock one from an Ifrit and fire an LRMC-4S Saboteur.
2. Start a mission with a Mercator carrying the Q-4D (Suppression), drop the drone near three enemy aircraft and let it fight.
3. Look for: one Karambit on each aircraft within 8 nautical miles of the Saboteur's target, and the drone firing without orders.

### Jammed off an aircraft

Proves that a Karambit beaten by an aircraft's ECM never locks that aircraft or its wingman again and no longer steers at it, and that ECM works only while the aircraft also beams the missile.

Latest result, Observed on game build 27560655. An Ifrit fired one Karambit from 15 km at the nearer of two Ifrits crossing at 180 m/s, about 400 m apart. The target switched its radar ECM on for 7 s, just after the first lock at 5.7 km:

- 0.7.0 lost the lock 4 s later and locked the wingman at once. When the ECM stopped, it locked the first Ifrit again and hit it.
- With this change, in 8 of 8 games, it lost the same lock, never locked either jet again and self-destructed 63 to 66 s after launch. The targeted jet flew straight in 5 of them and turned away in 3. The round passed no closer than 155 m to it and 85 m to the wingman, and damaged neither. The blast reaches at most 40 m.
- ECM switched on at 6 km, before the first lock, gave the same result in 8 of 8 games: no lock on either jet and no damage. The round passed no closer than 157 m to the targeted jet.
- One jet alone, ECM on from the lock at about 5.8 km. Moving at 11, 17 and 22 m/s along the line to the missile, it broke the lock every time. At 50, 60 and 75 m/s, ECM did not break the lock and the round destroyed it every time.
- ECM for only 2.5 s, at 11 m/s along that line, did not break the lock, and the round hit.
- A round fired with no target locked nothing, passed 4 km from both jets and self-destructed after 66 s.

Repeat it by hand:

1. Start a mission with two hostile jets side by side 15 km ahead, flying across your nose.
2. Fire one Karambit at the nearer jet. Have it switch its radar ECM on when the Karambit locks it, at about 5 to 6 km, and keep crossing.
3. Look for: `lost_lock` and then `beaten_by_jamming` in `BepInEx/LogOutput.log`, and no later `Karambit lock` line for that round.

### Stock guidance after a seeker fault

Proves that a Karambit whose seeker throws an error mid-flight keeps flying on the stock radar seeker instead of falling out of the sky.

Latest result, Observed, in the same salvo as above with a build that throws once in the seeker on the first round past 5 s of flight:

- `BepInEx/LogOutput.log` held exactly one error, for that round, 12.2 s into the mission, and no later Karambit line for it.
- Stock guidance was searching by 17.3 s and locked at 21.3 s. The round hit by impact after 20.35 s of flight and did not self-destruct or tumble.
- The other 19 rounds hit, and none was left in flight.

Repeat it by hand:

1. Build a copy of `Baanish.Armory.dll` that throws once in `KarambitSeeker` guidance after 5 s of flight, and install it in place of the release DLL.
2. Fly the salvo check above.
3. Look for: one error line naming the round, that round still flying to its target and hitting, and no self-destruct.

### Stock guidance when a game field is missing

Proves that when a game update renames a field Karambit reads, every Karambit flies on the stock radar seeker and the log names the field.

Latest result, Observed, in the same salvo as above with a build that looks up `ARHSeeker.maxLead` under a wrong name:

- At load, `BepInEx/LogOutput.log` held one Karambit warning: `game fields not found: ARHSeeker.maxLeadRenamed`.
- No round started Karambit guidance, so all 20 flew on the stock seeker. All 20 hit, 15 by impact and 5 by proximity fuse, with flights of 17.63 to 20.32 s.

Repeat it by hand:

1. Build a copy of `Baanish.Armory.dll` that looks up one of the fields `KarambitPlugin` resolves in `Awake` under a name the game does not have, and install it in place of the release DLL.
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
| 10 km | not recorded | Flown by hand, hit. Tank killed | Observed |
| 12 km | not recorded | Flown by hand, hit. Tank killed | Observed |

No Lance self-destructed. The cause of the ground hits at 1 and 4 km is not known. The 4 km tank sits lower than its neighbours. The full range mission was then flown by hand, with every tank revealed at the start, and the Lance's behaviour was accepted. That flight recorded the hits at 10 and 12 km and no other per-range results.

Repeat it by hand:

1. In the mission editor, place an SAH-46 Chicane in the air at 1,000 m heading north, and enemy MBT tanks due north at 1, 4, 6, 8, 10 and 12 km that hold position. Add a Reveal Unit outcome 1 s after the start that reveals all six tanks to your side, so each has a HUD marker.
2. Fit `AGK-4 Lance x4` on both stub tip pylons.
3. Hover about 500 m above the ground, target one tank, turn until the nose is within 2 degrees of it, and fire one Lance. The seeker only takes a target within 5 degrees of the nose at launch.
4. Look for: a lock at launch, and a hit on the tank. Note any Lance that hits the ground short, and its range.

## Eyeball-XL

Eyeball-XL has no recorded in-game check.

## LRMC carriers

### Pylon carriage and release

Proves each carrier hangs from every pylon it is offered on and releases its rounds at its target.

Latest result, Observed. Each run flew the aircraft at 3,000 m with a carrier on each pylon and fired one:

| Aircraft | Carrier | Target | Release | Result |
| --- | --- | --- | --- | --- |
| FS-12 Revoker | LRMC-2 Interloper | CI-22 at 20 km | 8,174 m | destroyed |
| FS-20 Vortex | LRMC-2B Assassin | CI-22 at 20 km | 8,058 m | destroyed |
| EW-25 Medusa | LRMC-2 Interloper | CI-22 at 20 km | 8,061 m | destroyed, 2 of 2 runs |
| Alkyon AB-4 | LRMC-4G Trojan | four trucks at 16 km | 7,698 m, one round per truck | all four destroyed, 2 of 2 runs |

Repeat it by hand:

1. Start a mission with a hostile CI-22 20 km ahead (or four hostile trucks 16 km ahead for the Trojan), revealed to your side.
2. Fit a carrier on the pylons you are checking.
3. Lock the target and fire one carrier.
4. Look for: the carrier hanging on the pylon without floating or sinking into the wing, the bay doors opening about 8 km from the target, and the target destroyed.

### Upside-down carriage and flip

Proves the Razor airframe hangs upside down on a pylon without touching the aircraft, drops clear, rolls upright, unfolds and releases its rounds.

Latest result, Observed on game 0.35.4, build 27635720, with Blueprinter 2.2.2. These builds carried a plainer pylon adapter than 0.8.0 does, with the same mounting positions:

- `Baanish.Armory.dll` SHA-256 961ea0de0d6838af8fe9b60d3abfcda100cd4b55e6318309091f2389508ed3dc: carriers hung upside down on the Ifrit, Revoker, Vortex, Medusa and AB-4 pylons and upright in the Darkreach's bays, with no contact. A carrier released from the Ifrit did not jump, rolled about 21 degrees past upright, was level 1.75 s after launch and had its wings open 1.4 s after launch.
- SHA-256 621b41bc7869302e0ad287d2eeac6f5fe973cf674739d7912301bf7e069d5be0: two of each carrier released all their rounds, and every target they were locked to was destroyed or lost with its crew. The bay doors stayed shut until the release.
- SHA-256 9b9cc883cbea7a542703eed92c574b3d2900370534b8418c80ab7f413ec8cee0: nothing touched a carried carrier on the Ifrit or the Revoker with the landing gear and airbrake out and the ailerons deflected. Ten SB-3 Super Buccaneers (1.3.6) that started in the air with two carriers each flew on undamaged for 20 s. Without the fix in this build, some of them broke up within a second.

Repeat it by hand:

1. Fit an Ifrit with a carrier on each inner wing pylon and look at them from outside, on the ground and in the air.
2. In level flight, lock a hostile aircraft 20 km ahead, fire one and follow it with the camera.
3. Look for: the carrier hanging belly up under its adapter, dropping clear, rolling upright and opening its wings within about 2 seconds, and its bay doors staying shut until the release about 8 km from the target.

### Low flight over hills

Proves the carriers pull out of the launch dive and follow the ground without flying into it, and keep control in hard turns.

Latest result, Observed on game build 27560655 with Blueprinter 2.2.2, `Baanish.Armory.dll` SHA-256 0f72eaaa514940e5bca93056b91d73654940c6277eb0318f4bd606cf0939b6c5. A test plugin launched each carrier in the air at 230 m/s, toward a truck its side tracked. Reached means it got to its release point, 5 miles from the truck. The 0.6.1 column is the LRMC-2 alone, from the same launch points, with its 2.5 g limit:

| Launch | Each carrier, 5 g | All four, 5 g | LRMC-2, 0.6.1 |
| --- | --- | --- | --- |
| 1,500 to 4,000 m above the ground, 28 km to the truck, 40 random points on each of Heartland, Ignus and Inverno | 120 | 479 of 480 reached | 113 of 120 |
| 9,000 m, 25 of the same points on Heartland and on Inverno | 50 | 200 of 200 | 44 of 50 |
| 3,000 and 9,000 m, truck 45, 90, 135 and 180 degrees off the nose, Inverno | 8 | 32 of 32 | 6 of 8 |

- The one loss was an LRMC-4G that flew into a high-rise on Ignus. No carrier hit the ground.
- None lost control. The nose stayed within 13.9 degrees of the flight path, and the slowest cruise speed was 266 m/s.
- The four carriers flew alike. On each map, the height each one stayed under for 95% of the cruise was within 10 m of the others.

An Ifrit at 3,000 m then fired two of each carrier from its inner wing pylons. All eight cruised low and released 7.6 to 7.9 km from their targets. The LRMC-2, 2B and 4S destroyed every CI-22 they were fired at (two, two and four, 30 km ahead at launch), and the LRMC-4G destroyed all four trucks, 24 km ahead.

Fast launch: pairs of LRMC-2s fired at about Mach 1.6 from 6,000 m at two CI-22s 16 km ahead, three runs each.

| Launcher | g limit | Release height above the ground | Result |
| --- | --- | --- | --- |
| KR-67 Ifrit | 5 | 274 to 382 m | 6 of 6 CI-22s destroyed |
| A-55B Evictor | 5 | 346 to 513 m | 6 of 6 destroyed |
| KR-67 Ifrit | 2.5, set at launch | 79 to 248 m, still sinking at 92 to 120 m/s | 0 of 6, all 12 Scythes flew into the ground |

Repeat it by hand:

1. On Heartland or Inverno, fit an Ifrit with a carrier on each inner wing pylon and put a hostile truck, revealed to your side, about 30 km away across hills.
2. Fire one carrier from about 3,000 m above the ground and follow it with the camera.
3. Look for: the carrier levelling out above the hills at the bottom of its dive, dropping back down after each crest, and opening its bay about 5 miles from the truck.

### Bay carriage and a full bay load

Proves the bay carriers drop clear one after another without hitting each other or the airframe.

Latest result, Observed:

- SFB-81 Darkreach with six Interlopers (inner front, inner rear and outer bays): all six left the bays 2 s apart and were all still flying 3 s after the last, and one released its Scythes. A single Interloper from a bay released at 8,142 m and destroyed a CI-22.
- Trojan from the bays: the Darkreach destroyed three of four trucks in two runs. In each miss, the round to the carrier's own target, the farthest truck, flew into the ground in front of it.

Repeat it by hand:

1. Start a mission with a hostile CI-22 20 km ahead, revealed to your side.
2. Fit the Darkreach with `LRMC-2 Interloper` in the inner front, inner rear and outer bays.
3. Lock the CI-22 and fire all six, about 2 s apart.
4. Look for: each carrier dropping clear of the open bay, none touching another, and all six flying on.

### Radar warning pings

Proves a target sees a carrier on its radar warning receiver from the 15 mile warning range.

Latest result, Observed. A hostile Ifrit fired an LRMC-4G Trojan at the player's Ifrit from 20 km: the missile warning came 0.7 s after launch and the radar warning receiver showed it at once. The same check passed for the Interloper earlier, including after the player's jamming broke its lock.

Repeat it by hand:

1. Start a mission where a hostile jet carrying a carrier attacks you from inside 15 miles.
2. Look for: a missile warning and the carrier on your radar warning receiver, yellow beyond 12 km and red inside.

### AI pilots carry and launch them

Proves an AI pilot fires a carrier on its own and the carrier releases.

Latest result, Observed. An AI KR-67 Ifrit with Trojans on its inner wing pylons and four hostile trucks 30 km ahead launched two Trojans at 27.3 and 27.5 km. Both released their four AGM-48s 6.7 to 8.0 km from their trucks, splitting the rounds between the two trucks its side tracked.

Repeat it by hand:

1. In the mission editor, add a friendly AI Ifrit with `LRMC-4G Trojan` on its inner wing pylons and hostile trucks 30 km ahead, revealed to its side.
2. Look for: the AI firing Trojans inside 100 km and the bay opening near the trucks.

### A jammed carrier releases untracked

Proves a carrier whose lock was jammed flies on without a target, never warns again, and releases when a hostile aircraft enters its zone.

Latest result, Observed, 2 of 2 runs. A hostile Ifrit fired an Interloper at the player's Ifrit from 20 km. The player's radar ECM broke the lock 6.7 and 7.5 s into the flight and the warning cleared. A friendly CI-22 then flew head-on into the carrier's path: the carrier released both Scythes at it at 7,734 m and 7,658 m, and the player got no new carrier warning. Against a jet flying away at 290 m/s or more, the lost carrier never caught up with where it dead-reckoned the target to be, and never released.

Repeat it by hand:

1. Start a mission where a hostile jet fires a carrier at you from 20 km, with a friendly aircraft about 20 km ahead of you flying toward the carrier.
2. Turn on your radar ECM once the carrier's warning sounds.
3. Look for: the warning clearing a few seconds later and not coming back, then the carrier opening its bay when the friendly aircraft is about 8 km in front of it.

### Multiplayer

Proves a client's carrier flies, unfolds and releases on every peer.

Latest result, Observed. Two games on one PC, then two PCs over Steam:

- A client fired an Interloper at a CI-22 from 20 km. The host released both Scythes (at 8,514 m on one PC, 8,382 m across PCs) and the CI-22 went down. The client saw the carrier's wings deployed, the bay open and the stowed rounds disappear at the release.
- A hostile Ifrit fired an Interloper at a client: the client got the missile warning and the radar warning pings.
- A client's radar ECM reaches the host, which guides the missiles. Observed on game build 27560655, `Baanish.Armory.dll` 46463821, two games on one PC: after about 2.5 minutes of flight it read 8.0 on both, and a host's Karambit never locked the client's jet. A client's jet that starts in the air has no charge on the host, so its ECM is weak there for about the first 40 s. No carrier lock was tested this way.

Repeat it by hand:

1. Host a session and have a second player join.
2. As the client, fire a carrier at a target 20 km away.
3. Look for: the carrier's wings and fins deployed on both screens, the bay opening about 8 km out, and the kill.

## AI loadouts

### Preset airframes carry and fire Armory weapons

Proves the AI spawns the airframes that use stock presets with the Armory presets as well as the stock ones, and fires the Armory weapons they carry.

Latest result, Observed. Five stock Escalation games, AI on both sides, 45 sim minutes each, game build 26327221 (0.34.6). The build is the pull request's commit, before its squash onto `main`. Every game added all six Armory presets. A spawn log recorded the preset picked each time:

| Aircraft | Armory preset picks | Stock preset picks | Armory weapon launches |
| --- | --- | --- | --- |
| A-19 Brawler | Lance Rockets 8 | 30 | 39 Lance |
| UH-90 Ibis | Lance Gunship 12 | 37 | 14 Lance |
| VT-7 Vagrant | Lance Strike 18 | 53 | 31 Lance |
| Alkyon AB-4 | Trojan SEAD 5, Interloper Truck 3 | 8 | 8 Trojan, 6 Interloper |
| SFB-81 Darkreach | Trojan Carriers 3 | 14 | 18 Trojan |

- Stock presets still made up 142 of the 191 preset picks.
- A launch is credited to an airframe type when every AI aircraft with that Armory weapon selected at the launch, on the same target where one matched, was of that type. 5 launches with candidates of more than one type are left out.

Repeat it by hand:

1. Start Escalation as an observer and let it run for 30 minutes or more.
2. Look for: Brawlers, Ibises and Vagrants with Lance pods, AB-4s with carriers on the wing pylons and Darkreaches opening their bays to launch Trojans.

## Mounts on other mods' aircraft

Proves each aircraft listed in `ModdedAircraftMounts.cs` offers and carries its Armory mounts when its mod is installed, that each weapon family launches from one of them, and that Armory loads cleanly without them.

Latest result, Observed, game build 26327221 (0.34.6) with Blueprinter 2.1.1, `Baanish.Karambit.dll` SHA-256 3289daedf77f358ee915a1c212d535253f249ed1ae87555190c4a61adaa84052. Aircraft mods: F-22E 1.0.5, FS-3 Ternion 1.0.1, F-16M 1.2.5, FR-80 Huntsman 0.4.86, OA-27 1.0.3, FS-41 1.2.3, F-99 1.1.4, KR-33 1.0.2, MC-260 1.2.4, RAH-72 1.1.2.

- Each aircraft's hardpoint catalog lists every Armory mount registered for it, and its aircraft menu showed and kept the Armory picks.
- Each aircraft spawned in the air with an Armory loadout and the expected round counts, for example 32 Karambits on the FS-41 (6-round mounts in both bays, a 6-round and a 4-round rack on the pylons) and 16 Lances on the OA-27 and RAH-72.
- One launch per family: LRMC-2 and Karambit from the F-22E at an aircraft, Lance from the F-16M and Eyeball-XL from the MC-260 at a truck.
- With no aircraft mods installed, a stock Ifrit flew with Armory loaded, no Armory or Blueprinter errors, and one Blueprinter warning per modded aircraft entry (`Aircraft <key> not found`, 35 in all, 55 with today's mount list).
- Bay fit was checked offline against each bay's door outline. The FR-80's forward bays put a Karambit rack about 0.26 m past the door, so they carry none.

Latest result for the SB-3 Super Buccaneer 1.3.5 and A-55B Evictor 0.1.0, Observed, game build 27560655 (0.35) with Blueprinter 2.2.2. The build also held #53 (Karambit rebalance) and #54 (one-file plugin): `Baanish.Armory.dll` SHA-256 941f654f14d0cbfb27f8aedca2cc02ef4a500889a74f1f0a8b986b5b8a9af813.

- The game loaded with each mod alone, both and neither, with no Armory or Blueprinter errors. The mounts showed only on the listed hardpoints, and the 13 stock aircraft checked kept the same options as without this change.
- Pylon mounts touch only their own pylon, checked mesh by mesh with the gear, bay doors and control surfaces moving.
- The A-55B's stores point straight ahead at every wing sweep and never touch each other or the airframe. Its own sweep limit counts Armory stores: it stops the wings at 61 of 69 degrees with a carrier on the inner pylons and Lances on the glove and middle pylons.
- In the A-55B's forward bay, the noses of the two front outer Karambits reach about 9 cm into the front wall. This does not show from outside, and all six launched without damaging the aircraft.
- Every weapon was fired from each aircraft that offers it and destroyed a target. All four carriers also flew on for 20 s after a launch with no target. The A-55B fired Karambits, Lances and LRMC-2 carriers with its wings swept. No launch damaged the aircraft.
- The carriers of that build were 1.94 m wide with their fins folded, too wide for the SB-3's bay (1.46 m) and the A-55B's (1.44 m). Neither bay offers them.

Repeat it by hand:

1. Install Armory with one of the listed aircraft mods.
2. Open the aircraft menu on that aircraft and pick an Armory mount on each listed hardpoint.
3. Look for: the mount on the preview aircraft, and the rounds in the station list after Fly.

## Weapon art

### Original models in game

Proves the original Eyeball-XL, Lance and Karambit models and maps load, sit on their mounts and launch, with the game's own single rail and twin adapter beneath them.

Latest result, Observed, game build 26327221 (0.34.6), `Baanish.Karambit.dll` SHA-256 7194cc771a42de919181049efad39aa2f4c729f1ec7314af778c579f8879a558, bundle SHA-256 4cc37d9371ba0537a6e81746762419ffbeb021c7b6738b3f996a4ffca68a577b:

- A Medusa carried the Eyeball-XL on an outer wing pylon, on the game's single rail.
- An Ifrit and a Vagrant carried Lance pods. Lances launched from both, and the Vagrant's partly fired pod showed open, empty tubes.
- An Ifrit and a Revoker carried Karambit x2, x4 and x6 racks and bay mounts, with the lane rails on the rounds and the twin adapter on the x4 and x6 racks. A Karambit launched from the Revoker.
- Every model showed the matte finish, colours and markings of its approved render, with no mirror-like reflections.

Repeat it by hand:

1. Load the weapons above on those aircraft and spawn in the air.
2. Look for: each round seated on its rail with no gap or overlap, the paint and stencils on each round, a matte finish like the stock stores beside it, and the pod tubes emptying as the Lances fire.

## Install

### Old Karambit prototype left installed

Proves 0.4.0 still loads and plays when the old `baanish-karambit-prototype` folder stays in `BepInEx/plugins`.

Latest result, Observed, game build 26327221 with Blueprinter 2.1.1:

- With the 0.3.0 `Baanish.Karambit.dll` next to the 0.4.0 one, BepInEx skipped the 0.3.0 plugin because a newer version with the same ID was present.
- With `baanish-karambit-prototype_0.1.0.nobp` next to `baanish-armory_0.4.0.nobp`, Blueprinter loaded both and logged a duplicate key warning for each of the 7 Karambit entries in the old bundle (the missile and its 6 mounts). The 0.4.0 bundle loaded first and kept them. A jammed Interloper then flew on and released both Scythes on a passing CI-22.
- With a separate `baanish-lrmc` bundle added as well, its 15 carrier entries were skipped the same way and the run passed. One of two such launches crashed while loading the bundles; the other launch and every launch without that extra bundle loaded cleanly.
- Nothing guarantees the 0.4.0 bundle loads first, so the install guide tells players to remove the old folders.

Repeat it by hand:

1. Install 0.4.0 and leave the old `baanish-karambit-prototype` folder in `BepInEx/plugins`.
2. Launch the game and open `BepInEx/LogOutput.log`.
3. Look for: `Skipping [SAAM-18 Karambit 0.3.0]`, duplicate key warnings from `baanish-karambit-prototype`, and SAAM-18 in the Ifrit's loadout.

### No stock asset reload at startup

Proves Blueprinter finds every stock asset the bundle names while the main menu loads, so it never hosts a game world and reloads the main menu to look for one.

Latest result, Observed, game build 27462665 (0.35) with Blueprinter 2.2.0, `Baanish.Karambit.dll` SHA-256 6f54fe47c3be3f855d588c7cd93e66ec42f77451dc2a6b21394ac37c51c8b7af, bundle SHA-256 b5c19ecbe1a9a1b72de205a57a6c17a9b4450a7abfdcf1a362af3cd59200003b:

- The bundle's manifest names the stock `Metal` physic material as `UnityEngine.PhysicsMaterial`. Blueprinter logged no `Loading additional assets`, no unresolved patch and no `Could not set`, and finished in 0.71 s. The game loaded the main menu once before the mission.
- For contrast, the released 0.5.2 bundle (SHA-256 8ff6d0df) names it `UnityEngine.PhysicMaterial`. Blueprinter logged `Loading additional assets`, loaded the game world, reloaded the main menu, still logged `Game asset Metal ... not found` and `Patch Metal|UnityEngine.PhysicMaterial, UnityEngine.PhysicsModule unresolved`, and took 5.06 s. The released bundle never gets the game's Metal material onto its mount colliders on 0.35.
- Both runs launched an Eyeball-XL from a Medusa at a tank and its flight ended normally.

Repeat it by hand:

1. Install Nuclear Option 0.35, Blueprinter 2.2.0 and this build, with no other Blueprinter mod.
2. Launch the game to the main menu and open `BepInEx/LogOutput.log`.
3. Look for: `[Plugin] Done in` with no `Loading additional assets` line and no `unresolved` warning from Blueprinter before it.

### One-file install and 0.6.1 files left behind

Proves `Baanish.Armory.dll` loads the whole mod with no `.nobp` beside it, and records what happens when a player copies it over 0.6.1.

Latest result, Observed, game build 27560655 with Blueprinter 2.2.0, `Baanish.Armory.dll` SHA-256 2d8731280f0c657c92600899e4cc2fca2aedd11164715759f13c57ee58411630, bundle SHA-256 b4f35ee4ae78d23b1b2d6a60db7406394fcf0e4d2f5b4a6a718ddbbdab81b49e. The build also carried the 12.5 g Karambit limit:

- Clean install: Blueprinter loaded the bundle from `resource:Baanish.Armory:baanish-armory_0.6.1.nobp` and registered the same 37 weapons and mounts as 0.6.1. An Ifrit's Karambit destroyed a CI-22, and its Interloper released both Scythes at a UH-90 and destroyed it.
- With `Baanish.Karambit.dll` 0.6.1 and `baanish-armory_0.6.1.nobp` in the same folder as a copy of the new DLL marked 0.7.0, BepInEx skipped the old DLL. Blueprinter loaded the old bundle first, could not load the new one beside it, logged `Bundle loading failed` and registered no weapon from either.
- The same folder with Blueprinter's `FastLoad` setting off (it is on by default): Blueprinter used the 0.7.0 bundle, skipped the 0.6.1 one, and registered the 37 weapons and mounts once.
- With both copies at 0.6.1, no weapon registered with `FastLoad` on or off.

Repeat it by hand:

1. Install this build in an empty `BepInEx/plugins/baanish-armory` folder, launch the game, and open `BepInEx/LogOutput.log`.
2. Look for: `Loaded baanish-armory` from `resource:Baanish.Armory`, and no Blueprinter error.
3. Copy the two 0.6.1 files into the same folder and launch again.
4. Look for: `Bundle loading failed`. Delete the folder and install again to recover.

### No weapons when Armory cannot start

Proves that when `KarambitPlugin.Awake` fails, no Armory weapon loads, the log says why, and other Blueprinter mods still load. Without this, the weapons loaded without their code, and an LRMC carrier fired with no target self-destructed beside its launcher.

Latest result, Observed, game build 27560655 with Blueprinter 2.2.2, OA-27 Cavalier 1.0.4 (a loose bundle) and RAH-72 Knockout 1.1.4 (a bundle inside its DLL), bundle SHA-256 90992bc762e1d8c89213a0772fb47ce8ffb6bd84ff343053416a1e6148e68e3e. The player flew an Ifrit whose saved loadout held an LRMC-4S. Both aircraft mods loaded in every run:

- Normal start (`Baanish.Armory.dll` SHA-256 661816719bdf34f1e8e66cdb7e855065a20e119bf655d1d310b4f8596fd2a96b): all 37 weapons and mounts registered, 17 game methods patched. Two LRMC-4S fired with no target flew on without self-destructing.
- Faulty builds that threw at the start of `Awake`, in patching (a game method that does not exist), and on a game type that does not exist (once in `Awake`, once in a patch): no Armory weapon or mount registered and no game method kept an Armory patch. The log held one Armory error, `Armory is switched off`, with the cause. The Ifrit spawned with that pylon empty.
- A build that looks up `ARHSeeker.maxLead` under a wrong name: only the warning from [Stock guidance when a game field is missing](#stock-guidance-when-a-game-field-is-missing), and all 37 weapons and mounts registered.

Repeat it by hand:

1. Build a copy of `Baanish.Armory.dll` that throws on the first line of `KarambitPlugin.StartArmory`, and install it in place of the release DLL beside one other Blueprinter mod.
2. Launch the game and open `BepInEx/LogOutput.log`.
3. Look for: one `Armory is switched off` error naming the cause, no `Loaded baanish-armory` line, and the other mod's `Loaded` line.
4. Open the Ifrit's loadout. It offers no Armory weapon.

## Nuclear Option 0.35

Proves each weapon loads, mounts, launches and hits on Nuclear Option 0.35 as it did on 0.34.6, and that Blueprinter 2.2.0 raises no version warning for the bundle.

Latest result, Observed, game build 27462665 (0.35) with Blueprinter 2.2.0, `Baanish.Karambit.dll` SHA-256 5b1d001f13dce66c58a2e2185643a4f5c3dd6eecb5489cb18dbb8eb6a8a73d62, bundle SHA-256 929ed27439376d1e454be7b1ceba150408ff85e026f30cf3c0cc913cac226f76:

- Karambit: x2, x4 and x6 racks and bay mounts loaded on the Revoker, Vortex and Ifrit with the expected round counts. Rounds launched, locked their designated targets and hit CI-22s. Against a crossing helicopter the round turned at most 8.4 degrees per second, inside its 10 degree cap, and hit.
- Lance: an Ifrit and a Chicane carried two pods of four. From the Chicane, with the nose on a tank 4.5 km out, a Lance hit it and the pods emptied. From the Ifrit, a hit came when the tank sat inside the laser seeker's 10 degree cone at launch, and misses when it did not.
- LRMC carriers: an Interloper on a Medusa pylon and in Darkreach bays released two Scythes on a CI-22 at about 9.5 km and the CI-22 was destroyed. An Assassin released its Scythe and MMR-S3 and killed its CI-22. A Trojan released one AGM-48 on each of four tanks and all four were destroyed.
- Eyeball-XL: launched from a Medusa at a tank; the player's contacts grew from 6 to 8 during its flight.
- An AI Ifrit fired an Interloper at the player, the player's missile warning showed it, and it released two Scythes at the player.
- AI presets: in a stock Escalation game watched for 22 sim minutes, the Lance Strike, Lance Gunship and Lance Rockets presets were added, AI aircraft launched 16 Lances and 2 Trojans, and the Trojans released on a corvette.
- The aircraft menu offered the Interloper, Assassin, Trojan, Lance and Karambit mounts on the Revoker and Ifrit and kept each pick. The cockpit HUD named the selected Armory weapon, its round count and range, and showed SHOOT on the locked target.
- Blueprinter logged no version warning for the 0.35.0 bundle. The released 0.5.1 bundle, built for 0.34.2, logged `targets game 0.34.2, current 0.35` and still mounted and launched its carriers.
- Weapon info: hovering each Armory weapon in the aircraft menu showed its icon, seeker, range, AP, HE, RCS, cost and description: Karambit (ARH, 12.0 nm, AP 400, $500.0k), Lance (Laser, 6.5 nm, AP 3000, $150.0k), Interloper (SARH, 97.2 nm, AP 800, $4.78m), Assassin (SARH, AP 800, $4.25m), Trojan (SARH, AP 6200, $3.36m) and Eyeball-XL (Optical, 5.4 nm, AP 300, $2.50m).
- Not covered: mounts on other mods' aircraft, since the F-22E 1.0.5 itself fails to load its hardpoints on 0.35 (`Field not found: HardpointSet.weaponMount`), and the encyclopedia browser in the main menu, which was not opened.

Repeat it by hand:

1. Install Nuclear Option 0.35, Blueprinter 2.2.0 and this build.
2. Fly each weapon above from the aircraft named and fire it at the target named.
3. Look for: each weapon in the aircraft menu, on its mount, on the HUD when selected, and the launch, release and hit as described.
