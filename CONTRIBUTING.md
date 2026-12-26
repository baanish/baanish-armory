# Contributing

Bug reports, balance feedback, and focused pull requests are welcome. Open an issue before starting a new weapon or a full model replacement.

## Bug reports

Include:

- Nuclear Option version, Blueprinter version, and `baanish-armory` version
- Aircraft, hardpoint, and loadout used
- Steps to reproduce and whether it occurred in singleplayer or multiplayer

## Models and art

- **Eyeball-XL:** Edit the scripts in `art/source/eyeball/` (the body, fins and strakes are in `eyeball_shape.py`, shared with the icon). Keep the body size, which the rail fit and launch depend on, and the three recessed downward-facing windows on the lower nose (center facing straight down, side windows angled 45 degrees down and outward, upper nose clear).
- **AGK-4 Lance:** Edit the scripts in `art/source/lance/`. Keep `3.92` m length and `0.09` m diameter synchronized across `lance_shape.py`, `model_pod.py`, `LanceAssetBuild.cs`, and `PrototypeBuild.cs`.
- **SAAM-18 Karambit:** Edit `art/source/karambit/build_karambit.py` (shape), `model_karambit.py` (paint) or `model_rail.py` (lane rail). Keep the 1.814801 m length, 120 mm body, and two blue bands unless a design change is agreed first.

Rebuild every model with `./scripts/Build-Art.ps1` and its Unity authoring step, as described in [docs/BUILD.md](docs/BUILD.md#rebuilding-weapon-art), then `./scripts/Build-Prototype.ps1`. Do not edit exported mesh or texture assets by hand.

Submit editable source files for new art. Do not commit extracted game textures, game assemblies, asset dumps, or third-party reference photographs.

## Code and testing

1. Follow [docs/BUILD.md](docs/BUILD.md) to set up Unity `2022.3.62f2` and build locally.
2. If you change authored assets under `unity/Assets/Blueprinter/Mods/baanish-armory/`, update `config/prototype-baseline-0.8.1.json` in the same pull request.
3. If you add, move, or remove a tracked file, update `config/release-source-files.txt`.
4. Run the local checks before submitting:

```powershell
./scripts/Test-Source.ps1
dotnet run --project tests/Karambit/Karambit.Tests.csproj -c Release
./tests/Release/PrepareRelease.Tests.ps1
```

State what you tested in game (equipping, launching, guidance, spotting, rearming, and whether multiplayer was tested).
