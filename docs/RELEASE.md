# Releasing baanish-armory

Releases come from `main`. Each one is a GitHub prerelease whose first asset is the NOMM archive, and the NOMNOM catalog picks up every release after the first on its own.

## Bump the version

Open a pull request that moves every pinned version together: `modinfo.json`, `src/Karambit/Karambit.csproj`, `KarambitPlugin.cs`, the asset baseline (renamed to the new version, with its line in `config/release-source-files.txt`), `config/game-asset-references.json`, and the checks in `Test-Source.ps1`, `Prepare-Release.ps1`, `GameAssetSetup.cs`, `PrototypeBuild.cs` and `PrepareRelease.Tests.ps1`. Update the archive names in the README, `docs/INSTALL.md` and `docs/BUILD.md`. Write the player-facing release notes in the pull request.

Never rename a published weapon or mount key. `Test-Source.ps1` pins them.

## Build and publish

After the pull request merges, on a clean checkout of `main` with the game installed:

```powershell
./scripts/Publish-Release.ps1 -GameDir '<Nuclear Option folder>'
```

This runs the offline checks, builds the bundle and `Baanish.Karambit.dll`, and packages the 11 release files described in [BUILD.md](BUILD.md#creating-release-packages) under `.local/releases/`. It uploads nothing. Install `baanish-armory_<version>-manual-install.zip` into a clean game profile and check that the weapons load before publishing.

Then publish:

```powershell
./scripts/Publish-Release.ps1 -GameDir '<Nuclear Option folder>' -Publish -NotesFile '<release notes>.md'
```

It requires the local commit to match `main` on GitHub and tags it `v<version>`. It uploads a draft prerelease with three assets in this order: `baanish-armory-v<version>-nomm.zip`, `baanish-armory_<version>-manual-install.zip`, and `SHA256SUMS.txt` listing those two ZIPs. It checks the order and SHA-256 of every uploaded asset, then publishes the prerelease. The other eight files stay under `.local/releases/`.

GitHub lists release assets by name, ignoring case. `baanish-armory-v<version>-nomm.zip` sorts before every other asset, so the catalog imports it. Keep the asset names.

## Register in NOMNOM once

Fork [KopterBuzz/NOMNOM](https://github.com/KopterBuzz/NOMNOM) and submit `baanish-armory-v<version>-nomnom.json` from the release's folder under `.local/releases/` as `modManifests/baanish-armory.json` in a pull request to `main`. Do not edit the compiled catalog. After it is accepted, refresh NOMM and install baanish-armory from its catalog to check the dependency install and toggling.

The listing sets `autoUpdateArtifacts` to the string `"True"`. NOMNOM's hourly updater then finds later GitHub releases of this repository and imports the first asset of each. No further catalog pull request is needed for a new version. The updater copies the dependencies and game version from the previous artifact, so changing either needs a catalog correction as well as a template change.

## Listing and dependency contract

`packaging/NOMNOM-MANIFEST.template.json` is the single source for the listing and for the `meta.json` inside each archive: the id `baanish-armory`, the category, type and game version, and the dependency on Blueprinter 2.2.0 (`com.nikkorap.blueprinter`). NOMM matches the installed mod to its listing by that id, so never change it.

- [NOMNOM's schema](https://github.com/KopterBuzz/NOMNOM/blob/main/SCHEMA.md#dependencies) treats dependency versions as minimum versions, and [ValidationSchema.json](https://github.com/KopterBuzz/NOMNOM/blob/main/ValidationSchema.json) requires an `id` and `version` for each.
- NOMNOM's schema requires `isAiAssisted`, and its [acceptance policy](https://github.com/KopterBuzz/NOMNOM#1-source-code-availability-and-ai-assistance-declaration-mandate) counts a mod as AI assisted when AI generated its art or a significant part of its code. The listing declares `"True"`, matching THIRD-PARTY-NOTICES.md.
- [Blueprinter's catalog entry](https://github.com/KopterBuzz/NOMNOM/blob/main/modManifests/com.nikkorap.blueprinter.json) uses the id `com.nikkorap.blueprinter`. The mod is `type: plugin` without `extends`, because its DLL and bundles belong together in their own folder.
- NOMM installs missing dependencies at their latest catalog version and does not enforce the minimum version. Players need Blueprinter enabled and at least 2.2.0.
- [NOMNOM's acceptance policy](https://github.com/KopterBuzz/NOMNOM#mod-submission-acceptance-policy) requires public source matching the release, BepInEx 5 compatibility, parseable version tags and the intended package as the first asset.

The template emits `preRelease`. When releases become stable, change the category to `release` in the template and drop `--prerelease` from `Publish-Release.ps1` in the same pull request.
