# Install baanish-armory 0.3.0

You need Nuclear Option 0.34.2, BepInEx 5 for Windows x64, and
[Blueprinter 2.0.1](https://github.com/nikkorap/NOBlueprinter-Releases).
Keep Blueprinter enabled.

1. Close Nuclear Option.
2. Remove any older copy of the mod. Check `BepInEx/plugins/baanish-armory`,
   `BepInEx/plugins/Blueprinter/addons` for the 0.2.0 addon, and
   `BepInEx/plugins/baanish-karambit-prototype` for the separate prototype.
   If NOMM manages the old copy, uninstall it through NOMM. Keep backups
   outside `BepInEx`.
3. Extract `baanish-armory_0.3.0-manual-install.zip`. If you do not have it,
   download it from the [0.3.0 release](https://github.com/baanish/baanish-armory/releases/tag/v0.3.0).
4. Copy the extracted `baanish-armory` folder into the game's `BepInEx/plugins`
   folder. Keep both `.nobp` bundles, `Baanish.Karambit.dll`, and `meta.json`
   together. The DLL provides Karambit's custom guidance.

NOMM catalog support for this package has not been verified. Use the manual
steps above.

To disable the mod, close the game and move the whole
`BepInEx/plugins/baanish-armory` folder outside `BepInEx`. Delete that folder to
uninstall. Leave Blueprinter enabled if other mods need it.
