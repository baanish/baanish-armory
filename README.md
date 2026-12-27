# baanish-armory

A weapon mod for Nuclear Option. Eyeball-XL scouts from the Medusa, AGK-4 Lance is a laser-guided anti-armor rocket, SAAM-18 Karambit intercepts cruise missiles and other airborne targets, and the LRMC carriers fly missiles out to a distant target and release them close in.

Requires Nuclear Option 0.35.4, BepInEx 5 (Windows x64), and [Blueprinter 2.2.0](https://github.com/nikkorap/NOBlueprinter-Releases).

## Install

Download `baanish-armory_0.8.2-manual-install.zip` from the [0.8.2 release](https://github.com/baanish/baanish-armory/releases/tag/v0.8.2). The `-nomm.zip` archive is for NOMM. Close the game and copy the extracted `baanish-armory` folder into the game's `BepInEx/plugins` folder. The whole mod is one file, `Baanish.Armory.dll`. When upgrading, delete the old `baanish-armory` folder first.

See the [install guide](docs/INSTALL.md) for dependencies, upgrades, and removal. NOMM catalog support for this package is unverified.

## Weapons

### Eyeball-XL

A passive optical reconnaissance missile for the EW-25 Medusa, with a two-stage motor and the game's Eyeball optical seeker.

- **Carriage:** EW-25 Medusa outer wing pylons only, 1 round per pylon (2 rounds maximum). No internal bay mount. With the MC-260 Chimera mod installed, also its wing pylons.
- **Cost:** $2,500,000 per round ($0 empty rack).
- **Mass and signature:** 400 kg missile, 425 kg loaded rack (25 kg empty), drag 0.1 loaded / 0.01 empty, RCS 0.005 loaded / 0.001 empty.
- **Propulsion:** Two-stage motor (50 kN for 2 s with 30 kg fuel, then 23 kN for 10 s with 120 kg fuel).
- **Sensor and warhead:** The passive visual detector has a 12 km range setting, 1x magnification, and a 2 s scan interval. Spotting depends on visibility and line of sight. The missile has no active radar. It has 300 pierce damage on direct impact and zero blast yield.

### AGK-4 Lance

A 90 mm, 3.92 m laser-guided rocket, carried in a four-round pod.

- **Carriage:** Four-round pod (`AGK-4 Lance x4`) on nine aircraft:
  - KR-67 Ifrit: outer wing pylons
  - FS-20 Vortex: inner wing pylons
  - FS-12 Revoker: wing pylons
  - A-19 Brawler: inner and outer fuselage pylons
  - SAH-46 Chicane: left and right stub tip pylons
  - UH-90 Ibis: left and right fuselage pylons
  - VT-7 Vagrant: center pylon
  - T/A-30 Compass: inner wing pylons
  - CI-22 Cricket: fuselage pylons
- **Carriage on aircraft from other mods**, offered when that mod is installed:
  - FS-3 Ternion: inner, middle and outer wing pylons
  - F-16M King Viper: mid wing pylons
  - OA-27 Cavalier: inner and outer pylons
  - F-99 Shrike: inner and outer wing pylons
  - KR-33 Agni: inner and middle wing pylons
  - RAH-72 Knockout: inner and outer pylons
  - SB-3 Super Buccaneer: inner, middle and outer wing pylons
  - A-55B Evictor: glove, inner and middle wing pylons
- **Cost:** $150,000 per round plus $30,000 empty pod ($630,000 per loaded pod).
- **Mass and signature:** 116 kg rocket, 559 kg loaded pod (95 kg empty), drag 0.08 loaded and empty, RCS 0.005 loaded and empty.
- **Propulsion and handling:** The motor produces 35.7 kN for 5.15 s and uses 72 kg of fuel. WeaponInfo sets a 4-degree launch alignment requirement and an AI firing range of 1,000 to 12,000 m. The laser seeker's angle setting is 5 degrees.
- **Warhead and protection:** 3,000 pierce damage, blast yield 2, fire armor 6, and fire tolerance 0.3.

### SAAM-18 Karambit

A 1.815 m active-radar interceptor with a 120 mm body. Two rounds fit end to end on each launch rail. Select incoming tracks, switch to SAAM-18, and use the game's burst fire.

- **Carriage:**
  - FS-12 Revoker: 20 rounds max (8 internal across mirrored 4-round bay mounts, 12 external across two 6-round wing racks; no wingtip mount).
  - FS-20 Vortex: 20 rounds max (8 internal across 2-round bay mounts, up to 12 external on inner 2- or 4-round racks and wingtip 2-round racks).
  - KR-67 Ifrit: 28 rounds max (12 internal across 6-round bay mounts, up to 16 external on 2- or 4-round racks across four wing pylons).
  - AB-4 Alkyon: 32 rounds max, with a 16-round drum in each weapon bay.
  - Q-4D Hammerhead: 6 rounds max (4 in the main bay across 2-round mounts, 2 in the IRM-S2 bay across 1-round mounts).
- **Carriage on aircraft from other mods**, offered when that mod is installed:
  - F-22E Strike Raptor: 6-round mounts in the left and right bays, 4-round mounts in the outer bays, 2-round mounts in the inner bays.
  - FS-3 Ternion: 6-round mounts in the forward and rear bays; 2- or 4-round racks on the inner and middle wing pylons, 2-round racks on the outer wing pylons.
  - F-16M King Viper: 2- or 4-round racks on the mid wing pylons.
  - FR-80 Huntsman: a 6-round mount in the rear bays, 2-round mounts in the long heater bays. The forward bays are too short for a Karambit rack.
  - FS-41 Eclipse: 6-round mounts in the forward and rear bays; 2-, 4- or 6-round racks on the wing glove and wing pylons.
  - F-99 Shrike: a 4-round mount in the weapon bay; 2-round racks on the inner and outer wing pylons, a 4-round rack on the centreline pylon.
  - A-55B Evictor: a 6-round mount in the forward bay or across the combined bays, 2-round racks on the inner, middle and outer wing pylons.
  - QS-46 Vandal: a 2-round rack on each wing root pylon.
  - KR-33 Agni: 2- or 4-round racks on the inner wing pylons, 2-round racks on the middle wing pylons and wingtips.
- **Cost:** $650,000 per round. External empty racks add $10,000 (x2), $20,000 (x4), or $30,000 (x6); internal bay mounts add $0.
- **Mass and signature:** 90 kg launch mass (62.31 kg dry). Internal mounts add 0 drag, 0 RCS and no rack mass. External racks weigh 255/75 kg (x2), 510/150 kg (x4), or 765/225 kg (x6) loaded/empty, and add drag 0.225/0.1 (x2), 0.45/0.2 (x4), or 0.675/0.3 (x6) and RCS 0.03/0.015 (x2), 0.06/0.03 (x4), or 0.09/0.045 (x6) loaded/empty.
- **Propulsion and limits:** The booster produces 8.77 kN for 2 s. The sustainer produces 3.25 kN for 10.86 s. A low-altitude shot from a subsonic launcher peaks near Mach 2.1. Faster or higher launches go faster. Once the motor burns out, the round slows quickly, so a target that turns away early can outrun it. The listed range of 8 nautical miles is nominal, not a guaranteed interception range. Against an approaching cruise missile the round reaches much farther.
- **Seeker and guidance:** The radar prefers the designated track and can fall back to another aircraft or missile near the last cue. Shots do not share target assignments and can lock onto the same fallback target. A round jammed off an aircraft never locks that aircraft, its wingman or anything else again. Karambit flies low against sea-skimming cruise missiles when terrain allows. It leads aircraft, anti-air and ballistic missiles, and climbing or higher targets. The prefab has a proximity fuse, blast yield 8, and pierce damage 400.

### LRMC carriers

Four long range missile carriers on one 5 m airframe, Razor, with folding wings and two internal bays. A carrier rides the launching jet's radar (or its side's datalink track) low over the terrain at 300 m/s, then opens its bays 5 miles from the target and releases the missiles it carries.

| Carrier | Payload | Targets | Cost |
| --- | --- | --- | --- |
| LRMC-2 Interloper | 2 AAM-29 Scythe | aircraft, spread over two | $5m |
| LRMC-2B Assassin | 1 AAM-29 Scythe, 1 MMR-S3 | aircraft, one radar and one infrared round | $4.75m |
| LRMC-4G Trojan | 4 AGM-48 | ground vehicles and ships, spread over four | $4m |
| LRMC-4S Saboteur | 4 SAAM-18 Karambit | aircraft, spread over four | $6m |

- **Carriage on stock aircraft:** one carrier per pylon or bay hardpoint:
  - KR-67 Ifrit: inner wing pylons
  - FS-12 Revoker: wing pylons
  - FS-20 Vortex: inner wing pylons
  - EW-25 Medusa: inner wing pylons
  - Alkyon AB-4: wing pylons
  - SFB-81 Darkreach: inner front, inner rear and outer weapon bays (six carriers)
- **Carriage on aircraft from other mods**, offered when that mod is installed: F-22E Strike Raptor inner and outer wing pylons, F-16M King Viper mid wing pylons, SB-3 Super Buccaneer and A-55B Evictor inner wing pylons, MC-260 Chimera wing pylons and bomb bays. Each Chimera bomb bay carries two in tandem, four across both bays.
- **Mass, signature and reach:** 1,300 kg per carrier, 1,330 kg with its pylon rack. Radar cross-section 0.010 for the missile. The motor burns for 600 s, a 180 km cruise reach. AI pilots launch one only inside 100 km.
- **Pylon carriage:** the carrier hangs upside down under a short adapter. After launch it drops clear, rolls upright and unfolds its wings within about 2 seconds. In a bay it rides upright.
- **Warning:** the target gets no missile warning until the carrier is inside 15 miles. From there the carrier shows on its radar warning receiver, even after the target has jammed the lock.
- **Jamming:** a carrier that loses its lock to jamming flies on without a target and releases only if a hostile aircraft crosses within 5 miles and 60 degrees of its nose.
- **Damage:** the carrier body is inert. All its damage comes from the missiles it releases.

### Q-4D (Suppression)

The game's own airdropped Q-4D Hammerhead drone with six SAAM-18 Karambits: four in its main bay and two in its IRM-S2 bay. A player flying the Q-4D can pick the same Karambit mounts in those two bays.

- **Carriage:** C-75 Mercator forward and rear drop bays, one drone per hardpoint. With the MC-260 Chimera mod installed, also its Vertical Bay and Extended Wing Pylons.
- **Cost:** $18m per drone, the price of the game's own Q-4D (A2A) drone, which also leaves its missiles out.
- **Deployment:** an AI Mercator deploys it as it deploys the game's own Q-4D drones.

## AI loadouts

Most AI aircraft pick each pylon's weapon at random, so they already carry Armory weapons wherever they are mounted. Six airframes instead spawn with one of their stock presets. Armory adds a preset to five of them, each a copy of a stock preset with Armory weapons on the listed pylons. The AI picks one preset per spawn at random, so the stock presets still appear as often as each other.

| Aircraft | Armory preset | Copied from | Change |
| --- | --- | --- | --- |
| A-19 Brawler | Lance Rockets | Kingpins | AGK-4 Lance on the inner and outer fuselage pylons |
| UH-90 Ibis | Lance Gunship | Gunship | AGK-4 Lance on both fuselage pylons |
| VT-7 Vagrant | Lance Strike | Vanilla | AGK-4 Lance on the center pylon |
| Alkyon AB-4 | Trojan SEAD | SEAD | LRMC-4G Trojan on the wing pylons |
| Alkyon AB-4 | Interloper Truck | Missile Truck | LRMC-2 Interloper on the wing pylons |
| SFB-81 Darkreach | Trojan Carriers | Cruise Missiles | LRMC-4G Trojan in all three weapon bays (six carriers) |

The VL-49 Tarantula has no Armory mount, so it keeps its stock presets only.

## Compatibility and known limits

The weapons are experimental. Armory needs none of the aircraft mods named above; it adds its mounts to each one that is installed and skips the rest. The LRMC carriers, Karambit and Eyeball-XL are tested in two-player multiplayer.

## Development and licensing

- Build, test, and architecture documentation: [docs/BUILD.md](docs/BUILD.md)
- Why each weapon works the way it does: [docs/DESIGN.md](docs/DESIGN.md)
- In-game checks for each weapon and their latest results: [docs/TESTING.md](docs/TESTING.md)
- Contributions: [CONTRIBUTING.md](CONTRIBUTING.md)
- License: [MIT](LICENSE) for original code and documentation; Blueprinter template under [unity/LICENSE](unity/LICENSE). Third-party and game asset notices live in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Notice

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.
