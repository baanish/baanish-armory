# Build and test baanish-armory

[DESIGN.md](DESIGN.md) explains why each weapon works the way it does. Read it before changing a weapon's stats or seeker.

## Repository layout

- `unity/Assets/Blueprinter/Mods/baanish-armory/`: the one Blueprinter mod (`0.9.2`). Eyeball-XL and AGK-4 Lance sit at its root, SAAM-18 Karambit in `karambit/` and the LRMC carriers in `lrmc/`. All of them build into one bundle.
- `unity/Assets/BaanishArmory/Editor/`: Unity Editor scripts for reference seeding, weapon authoring, dependency bundling, and asset validation.
- `src/Karambit/`: `netstandard2.1` BepInEx 5 + Harmony plugin (`Baanish.Armory.dll`, version `0.9.2`, GUID `dev.baanish.karambit`). The released DLL also carries the bundle.
- `art/source/`: the generators for every weapon model, its baked maps and its icon. `bake.py` bakes a Blender model's paint, grime and wear into game maps, and `stencils.py` draws the stencil lettering. `eyeball/`, `lance/` and `karambit/` hold each weapon's Blender model scripts; `razor/` holds the airframe the LRMC carriers fly. `beacon/` (the Q-4D Beacon windows and Volley rack) and `sobek/` (the USV-4 Sobek and its parachutes) also hold their finished meshes and maps, which the DLL embeds.
- `config/`: stock GUID map (`game-asset-references.json`), Armory asset hash baseline (`prototype-baseline-0.9.2.json`), and tracked public file manifest (`release-source-files.txt`).
- `scripts/`: PowerShell 7 build, test, packaging, mission generation, and release scripts.
- `tests/`: offline policy tests (`tests/Karambit`) and release packaging tests (`tests/Release`).

## Prerequisites

- Windows, PowerShell 7.2+, Git, and the .NET 8 SDK.
- Unity Editor `2022.3.62f2` (pinned in `unity/ProjectSettings/ProjectVersion.txt`).
- A local copy of Nuclear Option `0.35` with BepInEx 5 installed. The plugin project references `Assembly-CSharp.dll` and `BepInEx.dll` without copying them into build output.
- AssetRipper `2.0.0` (exporting with Script Content Level 1 and Script Export Format set to Decompilation) to extract stock assets for the Unity project.
- Python 3 with Pillow, NumPy and SciPy (`python -m pip install pillow numpy scipy`) and Blender 4.2+ with a GPU Cycles device to regenerate weapon models, maps and icons.

Use regular directories for the repository and AssetRipper export. Source validation rejects symlinks, junctions, and other reparse points in tracked paths.

## Unity project setup

The Unity project pins `com.nikkorap.blueprinter` to commit `9a4a8e509480cbcde901a577985d5e9cbc570d91` in `unity/Packages/manifest.json`.

1. Open `unity/` in Unity `2022.3.62f2` and let Unity restore packages.
2. Open **Blueprinter > Project Setup**, enter game version `0.35.0` (Blueprinter Editor takes three numbers), click **Import Game Assemblies**, and select `NuclearOption.exe`. Wait for compilation and domain reload to finish.
3. Run **Baanish Armory > Import game assets with stable references** and choose the AssetRipper `ExportedProject/Assets` directory. `GameAssetSetup.Import` seeds 67 GUIDs before the Blueprinter import and verifies 68 object references afterward. A plain Blueprinter import can assign GUIDs that do not match the checked-in assets.
4. Import TMP Essentials when prompted, then run **Refresh Op References**.

If a fresh project cannot load the missile definition, repeat **Import Game Assemblies** and let Unity reload. That step registers the game types with Unity. Copying a generated `Packages/nuclearoption` folder into the project or reimporting the missile asset does not.

Imported game assemblies, `_donotship/` placeholders, TMP resources, and Unity caches stay untracked.

## Build and package

Close the Unity Editor before running batch builds. From the repository root in PowerShell 7:

```powershell
./scripts/Build-Prototype.ps1
./scripts/Build-Karambit.ps1 -BuildDirectory '.local/builds/prototype-<timestamp>' -GameDir '<path to Nuclear Option>'
```

`Build-Karambit.ps1`, `Prepare-Release.ps1` and `Publish-Release.ps1` read the game folder from the `NUCLEAR_OPTION_DIR` environment variable when `-GameDir` is omitted.

Pass `-UnityPath '<path to Unity.exe>'` if automatic editor discovery (Windows registry, Unity Hub folder, then `PATH`) does not find `2022.3.62f2`.

- `Build-Prototype.ps1` runs `BaanishArmory.Editor.PrototypeBuild.Build`. It checks the 71 baseline hashes, verifies stock references, and validates the Eyeball-XL, Lance, Karambit and carrier assets. It writes `baanish-armory_0.9.2.nobp`, `baanish-armory_0.9.2.source.zip`, `patch_manifest.json` and `asset-validation.txt` under `.local/builds/prototype-<timestamp>/`.
  - It also records the bundle and carrier asset hashes in `interloper-inputs.txt`. Packaging rejects the bundle if a carrier prefab or model asset has changed since the build.
- `Build-Karambit.ps1` builds `src/Karambit/Karambit.csproj` with the bundle from `-BuildDirectory` and every `Missions/<name>/<name>.json` and the meshes and maps in `art/source/beacon/` and `art/source/sobek/` embedded, and writes `runtime/Baanish.Armory.dll` and `SHA256SUMS.txt` under `.local/karambit-build/`.
  - Pass `-AuthorAssets` to rerun `KarambitAssetBuild.Author` on the art in `.local/karambit-art/` first, then rebuild the bundle with `Build-Prototype.ps1` and the DLL with that bundle.
  - Blueprinter 2.2.0 and later load every embedded resource whose name ends in `.nobp` from each plugin that BepInEx created, including one whose `Awake` threw. `KarambitPlugin.Awake` therefore takes Armory off BepInEx's plugin list when it cannot start, so its weapons never load without their code. The resource keeps the bundle's file name, so the log reads `Loaded baanish-armory 0.9.2 from resource:Baanish.Armory:baanish-armory_0.9.2.nobp`.

### Rebuilding weapon art

Run these steps only when changing a weapon's model, paint, icon, or authored stats:

```powershell
./scripts/Build-Art.ps1 -BlenderPath '<path to blender.exe>'
foreach ($step in 'EyeballVisualImport.Author', 'LanceAssetBuild.Author', 'KarambitAssetBuild.Author', 'Lrmc2ModelImport.Import', 'Lrmc2AssetBuild.Author') {
    & '<path to Unity.exe>' -batchmode -quit -projectPath "$PWD/unity" -executeMethod "BaanishArmory.Editor.$step"
}
```

`Build-Art.ps1` writes the Lance rounds and pod to `.local/lance-export/`, the Eyeball-XL and its icon to `.local/eyeball-art/`, the Karambit and its lane rail to `.local/karambit-art/`, and the carriers' Razor airframe to `.local/razor-export/`: a mesh JSON per model with its colour, normal and occlusion maps. The Unity step gives each material the stock stores' URP Lit layout (`_METALLICSPECGLOSSMAP`, normal and occlusion maps), with a `_metallic.png` it writes from the colour map's alpha: Blueprinter binds the materials to the game's own Lit shader, which has no variant that reads smoothness from the colour map. `python art/source/lance/lance_icon.py` redraws the Lance icon.

Razor is 5.00 m long, 0.916 m wide and 0.676 m high folded. `razor_shape.py` sets its shape and how each part moves, `export_razor.py` the animation's timing, and `paint_razor.py` the coat and each carrier's markings. `adapter.json`, `adapter_lod1.json` and `adapter_lod2.json` are the finished meshes of the pylon adapter, which `export_razor.py` copies into the export. The plugin plays that animation by time, so a timing change in `export_razor.py` needs the same change in `Lrmc2Animation.cs` and `Lrmc2Policy.cs`. The carriers' prices are fixed values in `Lrmc2AssetBuild.Variants`.

The Lance is 3.92 m long and 0.09 m wide. If you change its dimensions, check `lance_shape.py`, `model_pod.py`, `LanceAssetBuild.cs`, and the rail length check in `PrototypeBuild.cs`. `PrototypeBuild.ValidateLanceSettings` also checks the authored stats, so update it with any stat change. After any change to authored Lance assets, update the affected SHA-256 entries in `config/prototype-baseline-0.9.2.json`. Hash PNGs as raw bytes. For other files, hash UTF-8 text with LF line endings and no BOM.

### Creating release packages

```powershell
./scripts/Prepare-Release.ps1 `
  -BuildDirectory '.local/builds/prototype-<timestamp>' `
  -KarambitBuildDirectory '.local/karambit-build' `
  -GameDir '<path to Nuclear Option>'
```

`Prepare-Release.ps1` reads the installed game version from `NuclearOption_Data/globalgamemanagers` and stops if the README or `docs/INSTALL.md` names another `Nuclear Option x.y.z`. It verifies both build checksums, compares the exported `.source.zip` archive against the working tree, verifies that `Baanish.Armory.dll` has assembly version `0.9.2.0` and embeds exactly that bundle, the drone and boat art, and every mission, runs `Test-Source.ps1`, and writes 11 files under `.local/releases/0.9.2-<timestamp>/`:

- `baanish-armory-v0.9.2-nomm.zip` contains the 6 install entries at the archive root, since NOMM supplies the install folder: `Baanish.Armory.dll`, `meta.json`, `docs/INSTALL.md` as `README.md`, and the three license and notice files. Its name sorts first among the release assets, since the NOMM catalog imports the first asset.
- `baanish-armory-v0.9.2-nomnom.json`, the NOMNOM catalog listing generated from `packaging/NOMNOM-MANIFEST.template.json`, with the installed game version and the NOMM archive's SHA-256 and download URL. See [RELEASE.md](RELEASE.md).
- `baanish-armory-v0.9.2-plugin-only.zip` contains the same entries under `BepInEx/plugins/baanish-armory/`, to extract into the game folder.
- `baanish-armory_0.9.2-manual-install.zip` contains the same entries under `baanish-armory/`.
- `baanish-armory_0.9.2-repository-source.zip`
- Loose copies of `baanish-armory_0.9.2.nobp`, `baanish-armory_0.9.2.source.zip` and `Baanish.Armory.dll`
- `meta.json`, `release-manifest.json`, and `SHA256SUMS.txt`

ZIP entries carry the commit's date in UTC, so packaging the same build from the same commit gives the same bytes. Commit before packaging.

The build and packaging checks pin version `0.9.2`. For a new version, update the release metadata, runtime version, asset baseline, game reference map and matching validation checks together.

`Publish-Release.ps1` automates clean-tree validation, both builds, and `Prepare-Release.ps1` locally; passing `-Publish -NotesFile <path>` tags the commit, uploads a draft GitHub prerelease, verifies uploaded SHA-256 digests, and publishes it. The prerelease has three assets: the NOMM archive, the manual-install ZIP, and `SHA256SUMS.txt` listing those two ZIPs. The other files stay local. Before building, it runs the three offline checks under [Tests and checks](#tests-and-checks) and stops at the first failure. After the Karambit build, it stops unless the product version of `Baanish.Armory.dll` names the commit being released.

## Tests and checks

GitHub Actions (`.github/workflows/ci.yml`) runs three offline checks on `ubuntu-latest`:

```powershell
./scripts/Test-Source.ps1
dotnet run --project tests/Karambit/Karambit.Tests.csproj -c Release
./tests/Release/PrepareRelease.Tests.ps1
```

- `Test-Source.ps1` compares `git ls-files` against `config/release-source-files.txt`, rejects build outputs and game folders, checks PowerShell syntax, and verifies the 71 baseline hashes in `config/prototype-baseline-0.9.2.json` plus `modinfo.json` and Unity editor versions. It also pins every published weapon and mount key (`jsonKey` in the Blueprinter assets): missions, saved loadouts and other mods refer to them, so renaming one fails the check.
- `tests/Karambit/Karambit.Tests.csproj` links `KarambitPolicy.cs`, `Lrmc2Policy.cs` and the Unity editor's `Lrmc2Stats.cs` into a `net8.0` executable and runs characterization checks on `SelectProfile`, `InSeekerEnvelope`, `PickCandidate`, `KeepLock`, `DecayJam`, `CruiseAltitude`, `TerrainLookAhead`, `CruiseTrim`, `CruisePitch`, a 2D cruise-capture model, and the LRMC carriers' warning, guidance, retarget and release rules.
- `tests/Release/PrepareRelease.Tests.ps1` creates a git fixture under `.local/tests/`, deleted when the checks pass, builds a stub `Baanish.Armory.dll`, runs `Prepare-Release.ps1`, and checks the 11-file release output, NOMM metadata, the catalog listing, the 6 entries of each install ZIP, and rejection of missing, tampered, or stale inputs.

[TESTING.md](TESTING.md) records the in-game checks for each weapon, their latest results, and how to repeat each by hand.

### Local development mission scripts

These scripts support local single-player testing. CI does not run them:

- `scripts/New-KarambitMission.ps1`: builds the custom `SAAM-18 Karambit - Ignus Interception` mission (an Ifrit with 20 Karambits and 4 comparison Scythes, a friendly Medusa with Radome, a friendly patrol boat, and 20 inbound `AShM1` missiles) from a JsonVersion 6 airborne Ifrit template.
- `scripts/New-KarambitStockMission.ps1`: patches a locally exported copy of the stock `04. Cruise Missile Interception` mission (verified by SHA-256) to arm the Revoker with 20 Karambits (`baanish_karambit_4_internal` and `baanish_karambit_6_external`).

## Weapon assets and runtime

### Shared Blueprinter bundling (`DependencyBundleBuild.cs`, `GameAssetSetup.cs`)

- `GameAssetSetup` seeds `.meta` files from `config/game-asset-references.json` so authored assets can find stock materials, audio, meshes, and sprites. It calls UniTask's `PlayerLoopHelper.Init` by reflection before import so stock UI validation can run in batch mode.
- `DependencyBundleBuild.Build` calls `Blueprinter.ModBuilder` methods by reflection. It bundles the stock dependencies the mod references rather than the full game export. It writes stock physic materials into the patch manifest as `UnityEngine.PhysicsMaterial`, their Unity 6 type: under the editor's `PhysicMaterial` name, Blueprinter finds no match in the game and reloads the main menu on every launch to look for one. Check the signatures of `GetIncludedAssetPaths`, `BuildPatchManifest`, `BuildAssetBundles`, and `CopyBuiltMod` when upgrading Blueprinter Editor.

### Eyeball-XL

Eyeball-XL uses Blueprinter assets in `unity/Assets/Blueprinter/Mods/baanish-armory/`. It has no runtime plugin.

- `baanish_eyeball_xl_definition.asset` (`MissileDefinition`, key `baanish_eyeball_xl`), `baanish_eyeball_xl_info.asset` (`WeaponInfo`), and `baanish_eyeball_xl_single.asset` (`WeaponMount`, key `baanish_eyeball_xl_single`).
- `baanish_eyeball_xl.prefab`: two-stage `Missile` (`50 kN / 2 s / 30 kg`, `23 kN / 10 s / 120 kg`, `mass: 400`, `finArea: 0.5`, `blastYield: 0`, `pierceDamage: 300`), stock `OpticalSeeker` (`loftAmount: 0.4`, `terrainAvoidance: 1`, `useDatalink: 1`, `triggerMissileWarning: 1`), and stock `TargetDetector` (`visualRange: 12000`, `magnification: 1`, `checkInterval: 2`). Draws `baanish_eyeball_xl_mesh.asset` (4,751 vertices, 4,430 triangles) with its own baked paint, `baanish_eyeball_xl.mat`.
- `baanish_eyeball_xl_single.prefab`: single external `MountedMissile` on the game's own single rail (`launchpylon1`), referenced unmodified.
- `OpAddWeaponToHardpoint.asset`: registers `baanish_eyeball_xl_single` on `EW1` hardpoint set `4`.
- Validated by `PrototypeBuild.ValidatePrototypeSettings`, `PrototypeBuild.ValidateVisualModel`, and `EyeballVisualImport.ValidateAuthoredIcon`.

### AGK-4 Lance

Lance uses Blueprinter assets in `unity/Assets/Blueprinter/Mods/baanish-armory/`. It has no runtime plugin.

- `LanceAssetBuild.Author` copies stock Kingpin (`Rocket2` / `Rocket2_4Pod`) placeholders while preserving `.meta` GUIDs, imports the Blender meshes (`lance.json`, `lance_folded.json`, `lance_4pod.json`, `seats.json`) and their baked maps from `.local/lance-export/` into `baanish_agk4_lance.mat` (both rounds) and `baanish_agk4_lance_4pod.mat` (the pod), copies the icon, and writes `OpAddWeaponToHardpoint_agk4_lance.asset`.
- `baanish_agk4_lance.prefab`: `Missile` (`thrust: 35700`, `burnTime: 5.15`, `fuelMass: 72`, `mass: 116`, `finArea: 0.035`, `pierceDamage: 3000`, `blastYield: 2`, `fireArmor: 6`, `fireTolerance: 0.3`) and `LaserSeeker` (`maxSeekerAngle: 5`, `selfDestructAtSpeed: 200`). Motor particle durations and trail `emitLifetime` are stretched to match the 5.15 s burn, and a looping `rocket_fast_loop` `AudioSource` is added beside the stock one-shot `KingpinLaunch` clip.
- `baanish_agk4_lance_4pod.prefab`: the pod (7,968 triangles) with its own strongback and lugs, 4 `MountedMissile` seats with `railLength: 3.92`, `railSpeed: 20`, resized pod `CapsuleCollider` along Z, and updated `LODGroup.size`. The flight round has 928 triangles and the folded round 880.
- `OpAddWeaponToHardpoint_agk4_lance.asset` registers `baanish_agk4_lance_4pod` on `Multirole1` [5], `SmallFighter1` [3], `Fighter1` [2], `CAS1` [2,3], `AttackHelo1` [3,4], `UtilityHelo1` [0,1], `VTOLTrainer1` [0], `trainer` [1], and `COIN` [2].
- Validated by `PrototypeBuild.ValidateLanceSettings` and `PrototypeBuild.ValidateLanceVisuals`.

### SAAM-18 Karambit assets

Authored by `KarambitAssetBuild.Author` into `unity/Assets/Blueprinter/Mods/baanish-armory/karambit/` from stock AAM-29 Scythe (`AAM2`) placeholders and the models and maps in `.local/karambit-art/`, which `Build-Art.ps1` writes from `art/source/karambit/`:

- `baanish_karambit.prefab`: 1.814801 m mesh (2,104 triangles) with its own baked paint, `baanish_karambit_paint.mat`. Sets `Missile` (`mass: 90`, booster `8772.262 N / 2 s / 8.772262 kg`, sustainer `3252.737 N / 10.86 s / 18.92 kg`, the Scythe's `dragCurve` raised by 0.011 at every angle, `supersonicDrag: 0.7`, `finArea: 0.15`, `maxTurnRate: 10`, `gLimit: 12.5`, `blastYield: 8`, `pierceDamage: 400`) and `ARHSeeker` (`loftAmount: 0`, `jamTolerance: 0.6`, `homeOnJam: false`, `jinkEvasion.amount: 0`, inherited `maxRange: 15000`, `minSignal: 0.5`, `maxTrackingAngle: 60`, `terminalRange: 12000`).
- Six mounts (`baanish_karambit_{2,4,6}_{internal,external}`) double each stock Scythe lane into front and rear tandem seats. A seventh, `baanish_karambit_1_internal`, puts one Karambit in the stock IRM-S2 bay seat, centred where the IRM-S2 sat. Rack seats take `priority: 0` (front) and `10` (rear), bay seats `20` and `30`, so every rack round fires before the bay opens. External racks fit the Karambit lane rail (`baanish_karambit_rail_mesh.asset`, 1,792 triangles, `baanish_karambit_rail.mat`) to each lane's 5-degree nose-down tandem bodies, and keep the game's own `pylon_double1` adapter, unmodified, on 4- and 6-round mounts.
- `baanish_karambit_16_internal` uses eight Karambit rails on an octagonal drum. The 511.8 mm lane radius leaves 15 mm between the rotating fins and the rear bay roof. Each lane fires its front round, then its rear round, before the drum turns 45 degrees.
- Eight `OpAddWeaponToHardpoint_*.asset` files register the mounts on `Fighter1` ([1] `4_internal`, [2] `6_external`), `SmallFighter1` ([1,2] `2_internal`, [3] `2_external`/`4_external`, [4] `2_external`), `Multirole1` ([1,2] `6_internal`, [4,5] `2_external`/`4_external`), `FastBomber1` ([0,1] `16_internal`), and `UCAV1` ([0] `2_internal`, [1] `1_internal`).
- `baanish_ucav1_karambit6` (Q-4D (Suppression)) copies the game's `UCAV1_internal_A2A` drone mount with `2_internal` and `1_internal` in its loadout, and registers on `CargoJet1` [1,2]. `KarambitAssetBuild.AuthorMounts` reruns the mounts and the drone on the authored round without its art.
- Validated by `KarambitAssetBuild.Validate` (delta-v/mass math, material/icon checks, seat capsule clearances, external rail contact and 3 mm fin clearance, internal LOD coverage, and hardpoint capacities).

### Mounts on other mods' aircraft

`unity/Assets/BaanishArmory/Editor/ModdedAircraftMounts.cs` lists the hardpoint sets on other mods' aircraft (by aircraft key) that carry each Armory mount. The Lance, Karambit and LRMC authoring steps append these entries after the stock aircraft in each `OpAddWeaponToHardpoint_*.asset`, and the Eyeball-XL entry is added to `OpAddWeaponToHardpoint.asset` by hand. `PrototypeBuild` and `KarambitAssetBuild.Validate` check the registrations against the list. Blueprinter logs a warning and skips each aircraft key that is not loaded, so Armory loads with none of those mods installed. The stock-prefab fit checks do not cover these aircraft: [TESTING.md](TESTING.md#mounts-on-other-mods-aircraft) records their in-game check.

### SAAM-18 Karambit runtime plugin (`src/Karambit/`)

`KarambitPlugin` (`BepInPlugin` GUID `dev.baanish.karambit`, version `0.9.2`) patches four game methods via Harmony:

| Harmony patch | Target method | Behavior |
| --- | --- | --- |
| `InitializePatch` | `ARHSeeker.Initialize` | For `baanish_karambit`, suppresses stock `ARHSeeker.Initialize` (`return false`) and creates a server-side `KarambitSeeker` instance when `IsServer && LocalSim`. |
| `SeekPatch` | `ARHSeeker.Seek` | For registered `KarambitSeeker` instances, runs the custom seeker on the server and suppresses the stock seeker. |
| `KarambitMountPitchPatch` | `Hardpoint.SpawnMount` | Aligns external `baanish_karambit_*` mounts to the aircraft and sets each `MountedMissile` child to 5 degrees nose-down. |
| `KarambitLaunchPitchPatch` | `Spawner.SpawnMissile` | Sets the rotation argument to `aircraft.transform.rotation * Euler(5, 0, 0)` when spawning a free `baanish_karambit` owned by an aircraft. |

Inside `KarambitSeeker`:

- **Cue and radar acquisition:** `UpdateCue` checks faction tracking every second. Between updates, `Seek` advances the cue using its last known velocity. `CheckRadar` runs every 0.5 s. Without a lock, it scans within 1,500 m of the cue once the missile is within 12 km of it. The seeker checks range, radar horizon, line of sight, clutter, and angles relative to the missile nose: 60 degrees to either side, 10 degrees down, and 60 degrees up. `PickCandidate` prefers a detectable designated target, then the strongest qualifying return. Equal signals favor the lowest `persistentID`. A fallback lock returns to the designated track if it detects that track again inside the cue radius. The seeker can hold lock for up to 4 s without a return if the target is still eligible.
- **Jamming and chaff:** `OnJam` accumulates jamming inside the seeker envelope and `OnChaff` adds interference during active lock. `DecayJam` decays accumulation using `JamTolerance = 0.60`. While `jam > 0.60`, `RadarReturn` returns `0` with no home-on-jam. When jamming hides the aircraft a round was fired at, `jammedSince` holds the start and blocks fallback targets. If the lock then runs out, or 4 s pass without a first lock, `GiveUp` clears the missile's target and proximity fuse, points its aim along its current heading, and ends cue updates and radar checks for the rest of the flight.
- **Guidance and terrain:** `SelectProfile` updates every 0.1 s. It uses the air profile for aircraft, anti-air and ballistic missiles, and targets at or above 304.8 m above ground. Unknown altitude or a climb of at least 5 degrees and 5 m/s also calls for air guidance. The ground profile aims for 3.048 m above the surface or 20 m below the target, whichever is higher. The probe looks up to 6 s ahead with terrain samples at most 500 m apart and a turn-limited descent path of up to 24 segments. With a lock inside 1,250 m, the missile switches to terminal lead guidance and still avoids obstacles.
- **Self-destruct:** Checks every 1 s and detonates after 120 s, or after 10 s (or 2 s with engine off) when `speed < 200`, `LosingGround()`, or `MissedTarget()`.
