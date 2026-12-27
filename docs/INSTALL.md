# Install baanish-armory 0.8.2

**Delete the old `baanish-armory` folder first.**

You need Nuclear Option 0.35.4, BepInEx 5 for Windows x64, and
[Blueprinter 2.2.0](https://github.com/nikkorap/NOBlueprinter-Releases).
Keep Blueprinter enabled.

1. Close Nuclear Option.
2. Delete any older copy of the mod. Do not copy the new folder over the old
   one: 0.6.1 and earlier left a separate `baanish-armory_<version>.nobp` file
   there, and with both copies present Blueprinter stops with an error and loads
   no Blueprinter mods. Check `BepInEx/plugins/baanish-armory`,
   `BepInEx/plugins/Blueprinter/addons` for the 0.2.0 addon, and the separate
   `BepInEx/plugins/baanish-karambit-prototype` and `BepInEx/plugins/baanish-lrmc`
   folders if you have them. If NOMM manages the old copy, uninstall it through
   NOMM. Keep backups outside `BepInEx`.
3. Download `baanish-armory_0.8.2-manual-install.zip` from the
   [0.8.2 release](https://github.com/baanish/baanish-armory/releases/tag/v0.8.2).
   Before extracting it, run `Get-FileHash baanish-armory_0.8.2-manual-install.zip`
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

All the weapons are experimental. The LRMC carriers, Karambit and Eyeball-XL are
tested in two-player multiplayer.

NOMM catalog support for this package has not been verified. Use the manual
steps above.

To disable the mod, close the game and move the whole
`BepInEx/plugins/baanish-armory` folder outside `BepInEx`. Delete that folder to
uninstall. Leave Blueprinter enabled if other mods need it.

## Notice

This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright Shockfront Studios Pty Ltd 2026. All rights reserved. Nuclear Option, the Nuclear Option logo, Shockfront Studios, the Shockfront Studios logo, and all associated logos, illustrations, images, names, vehicles, aircraft, locations, weapons, characters, and the distinctive likeness thereof, are either ® or ™, and/or © Shockfront Studios Pty Ltd, variably registered around the world. Developed and published by Shockfront Studios Pty Ltd. All other trademarks, logos, and copyrights are property of their respective owners.
