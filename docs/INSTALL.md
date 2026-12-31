# Install baanish-armory 0.9.2

You need Nuclear Option 0.35.4, BepInEx 5 for Windows x64, and
[Blueprinter 2.2.0 or later](https://github.com/nikkorap/NOBlueprinter-Releases) (tested on 2.2.2).
Keep Blueprinter enabled.

If you use NOMM, close the game and install `baanish-armory` from the catalog.
If you installed an older copy by hand, remove it first as described in step 2.

## Manual install

1. Close Nuclear Option.
2. Delete any older copy of the mod. Do not copy the new folder over the old
   one: 0.6.1 and earlier left a separate `baanish-armory_<version>.nobp` file
   there, and with both copies present Blueprinter stops with an error and loads
   no Blueprinter mods. Check `BepInEx/plugins/baanish-armory`,
   `BepInEx/plugins/Blueprinter/addons` for the 0.2.0 addon, and the separate
   `BepInEx/plugins/baanish-karambit-prototype` and `BepInEx/plugins/baanish-lrmc`
   folders if you have them. If NOMM manages the old copy, uninstall it through
   NOMM. Keep backups outside `BepInEx`.
3. Download `baanish-armory_0.9.2-manual-install.zip` from the
   [0.9.2 release](https://github.com/baanish/baanish-armory/releases/tag/v0.9.2).
   Before extracting it, run `Get-FileHash baanish-armory_0.9.2-manual-install.zip`
   in PowerShell and check that the hash matches that ZIP's line in the release's
   `SHA256SUMS.txt`.
4. Copy the extracted `baanish-armory` folder into the game's `BepInEx/plugins`
   folder. The whole mod is in `Baanish.Armory.dll`.
5. Launch the game and check the loadouts. The EW-25 Medusa's outer wing
   pylons offer Eyeball-XL. The FS-20 Vortex's inner wing pylons offer the
   AGK-4 Lance x4 pod. The Revoker, Vortex and Ifrit offer SAAM-18 Karambit,
   up to 20, 20 and 28 rounds. The AB-4 Alkyon carries 32 Karambits, 16 on
   a drum in each weapon bay. The Ifrit's inner wing pylons offer the
   LRMC-2 Interloper, LRMC-2B Assassin, LRMC-4G Trojan and LRMC-4S Saboteur.
   The C-75 Mercator's forward and rear drop bays offer the Q-4D (Beacon) and
   Q-4D (Volley), and its Custom Cargo offers the five USV-4 Sobek boats.
   The VL-49 Tarantula's full Cargo Bay offers the same five boats. Neither
   half bay fits a boat. The Q-4D Hammerhead's main bay offers the Laser
   Designator (Beacon), and its two bays offer the AGR-24 Kingpin (Inner) and
   AGR-24 Kingpin (Outer) racks.
6. Open the mission list. It has five new missions, two named after the
   Q-4D (Beacon), one after the Q-4D (Volley) and two after the USV-4 Sobek.

If no Armory weapon appears, open `BepInEx/LogOutput.log` and search for
`Armory is switched off`. That error means the mod could not start, often after a
game update, and it names the cause. Armory then loads none of its weapons,
because they are unsafe to fire without its code. Other mods still load. Check
for a newer Armory release.

To fire Karambits at a salvo, select the incoming missile tracks, choose
SAAM-18, and use the game's burst fire. Each shot prefers its selected track.
If its seeker cannot see that track, it may take another return near the cue,
so two shots can end up on the same missile. The listed 8 nautical mile range is
nominal, not a guaranteed interception range.

## Drones and boats

- **Q-4D (Beacon), $18m:** marks up to three surface targets within 15 km for
  friendly laser-guided weapons. If you select a target, the Beacon searches
  its last known position unless a known SAM covers the search area. Friendly
  artillery vehicles within 30 km of the Beacon fire on its marks first when
  they can reach them.
- **Laser Designator (Beacon), $500,000:** the same laser for a Q-4D Hammerhead
  you fly yourself. It marks the last three surface targets you selected.
- **AGR-24 Kingpin (Inner) and (Outer), $735,000 each:** eight Kingpins in either
  Hammerhead bay. Kingpins need a laser mark. The Hammerhead has no laser unless
  you fit the Laser Designator (Beacon).
- **Q-4D (Volley), $18m:** stays near a Beacon within 30 km and fires one of its
  16 AGR-24 Kingpins at each marked target.
- **USV-4 Sobek boats:** Explosive $8m, AGM $10m, SAM $10m, Jammer $15m, 1.5kt
  $36m. The Mercator holds six and the Tarantula holds one. Drop them over
  open water. Select enemy ships first and the Explosive and 1.5kt boats
  spread out over them. The 1.5kt boat needs nuclear clearance and a warhead
  from the airbase.

## Settings

Close the game, edit `BepInEx/config/dev.baanish.karambit.cfg`, and start the
game again. Armory writes the file the first time it starts. Every setting is on
(`true`) by default.

- **`[Missions]`:** one setting per mission, under the mission's full name. Set
  one to `false` to take that mission out of the mission list.
  - `Q-4D (Beacon) - Blind Spot`
  - `Q-4D (Beacon) - Short Fuse`
  - `Q-4D (Volley) - Clear Sight`
  - `USV-4 Sobek - Crocodile Wave`
  - `USV-4 Sobek - Drone Boat Range`
- **`[AI] MercatorDronePairs`:** lets AI Mercators sometimes carry two Beacons and
  two Volleys instead of their stock Q-4D drones. The host's setting counts.
- **`[AI] ArtilleryBeacons`:** lets AI sides with artillery near an airbase buy a
  Q-4D (Beacon) and launch it from there. The host's setting counts.
- **`[AI] AnnexSobeks`:** adds two AGM and two SAM Sobeks to each Annex in stock
  missions. In any mission it also lets an Annex launch its Sobeks at nearby
  enemy ships. The host's setting counts.
- **`[Deployment] StockMissionBoats`:** lets AI Mercators sometimes carry six
  Sobek boats instead of Q-4D drones in stock missions, on up to three flights
  per side from bases near open water. The host's setting counts.

If you change a setting from an in-game settings menu, `MercatorDronePairs`
applies to the next Mercator that spawns, and `AnnexSobeks` to the next Annex.
The others need a restart.

## Notes

All the weapons are experimental. The LRMC carriers, Karambit and Eyeball-XL are
tested in two-player multiplayer.

If you installed with NOMM, use it to disable or uninstall Armory.
To disable a manual install, close the game and move the whole
`BepInEx/plugins/baanish-armory` folder outside `BepInEx`. Delete that folder to
uninstall. Leave Blueprinter enabled if other mods need it.

## Notice

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.
