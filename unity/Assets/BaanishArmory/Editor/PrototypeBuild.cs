using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Blueprinter;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    public static class PrototypeBuild
    {
        private const string ModName = "baanish-armory";
        private const string ModFolder = "Assets/Blueprinter/Mods/" + ModName;

        [Serializable]
        private sealed class ModInfo
        {
            public string displayName;
            public string version;
        }

        [Serializable]
        private sealed class BaselineFile { public string path; public string sha256; }

        [Serializable]
        private sealed class SourceBaseline
        {
            public int schemaVersion;
            public string modVersion;
            public string unityVersion;
            public string hashPolicy;
            public BaselineFile[] files;
        }

        [Serializable]
        private sealed class SourceArchiveInfo { public string modName; public string displayName; public string version; }

        [Serializable]
        private sealed class HardpointPayload
        {
            public string weaponJsonKey;
            public AircraftStations[] aircraft;
        }

        [Serializable]
        private sealed class AircraftStations
        {
            public string aircraftJsonKey;
            public int[] hardpointIndices;
        }

        [Serializable]
        private sealed class EncyclopediaPayload
        {
            public AssetRef[] entries;
        }

        [MenuItem("Baanish Armory/Build prototype")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("Finish play mode or compilation before building.");

            var info = JsonUtility.FromJson<ModInfo>(File.ReadAllText(ModFolder + "/modinfo.json"));
            if (info.displayName != ModName || info.version != "0.7.0" || !ModBuilder.ValidateVersion(info.version, out var version))
                throw new InvalidDataException("Expected the authored baanish-armory 0.7.0 source.");
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var baseline = JsonUtility.FromJson<SourceBaseline>(File.ReadAllText(Path.Combine(workspace, "config", "prototype-baseline-0.7.0.json")));
            ValidateSourceBaseline(workspace, baseline);
            if (Application.unityVersion != baseline.unityVersion)
                throw new InvalidDataException("Use Unity " + baseline.unityVersion + " for this source baseline.");

            GameAssetSetup.InitializeGameTasks();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            GameAssetSetup.VerifyImportedReferences();
            // Blueprinter collects the karambit and lrmc subfolders into this one mod and bundle.
            var assets = BlueprinterAssets.GetModAssetPaths(ModName);
            if (assets.Length != 158)
                throw new InvalidDataException("Expected 33 Eyeball-XL and Lance, 46 Karambit and drone, and 79 carrier assets.");
            foreach (var path in assets)
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null)
                    throw new InvalidDataException("Unity could not load " + path);
                if (asset is GameObject prefab)
                {
                    var paths = new HashSet<string>();
                    foreach (var child in prefab.GetComponentsInChildren<Transform>(true))
                    {
                        var relative = AnimationUtility.CalculateTransformPath(child, prefab.transform);
                        if (!paths.Add(relative))
                            throw new InvalidDataException("Ambiguous Blueprinter hierarchy path: " + path + "/" + relative);
                    }
                }
            }
            ValidatePrototypeSettings();
            ValidateVisualModel();
            KarambitAssetBuild.Validate();
            Lrmc2AssetBuild.ValidateModels();

            var output = Path.Combine(workspace, ".local", "builds", "prototype-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"));
            if (Directory.Exists(output))
                throw new IOException("Build output already exists: " + output);
            Directory.CreateDirectory(output);

            // Blueprinter's void APIs may log an error and return without throwing.
            var errors = new List<string>();
            var editorDiagnostics = new List<string>();
            Application.LogCallback capture = (message, stack, type) =>
            {
                if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert) && !IsUnity6RendererFeatureError(message))
                {
                    errors.Add(message);
                    editorDiagnostics.Add(message + "\n" + stack);
                }
            };
            Application.logMessageReceived += capture;
            try
            {
                DependencyBundleBuild.Build(ModName, info.displayName, version, output);
                File.WriteAllText(Path.Combine(output, "editor-diagnostics.txt"), string.Join("\n", editorDiagnostics));
                ThrowBuildErrors(errors);
                var bundle = Path.Combine(output, ModName + "_" + version + ".nobp");
                RequireFile(bundle);
                var cache = "BlueprinterCache/Assetbundles/" + ModName;
                if (HashFile(bundle) != HashFile(cache))
                    throw new InvalidDataException("Output bundle differs from Unity's build cache.");
                var manifestPath = "Assets/Blueprinter/Generated/patch_manifest.json";
                var manifest = JsonUtility.FromJson<PatchManifest>(File.ReadAllText(manifestPath));
                ValidateManifest(manifest, version);
                KarambitAssetBuild.ValidateBuild(manifest, output);
                Lrmc2AssetBuild.ValidateManifest(manifest);
                File.Copy(manifestPath, Path.Combine(output, "patch_manifest.json"));

                var source = Path.Combine(output, ModName + "_" + version + ".source.zip");
                SourceExporter.ExportMod(ModName, info.displayName, version, source);
                ThrowBuildErrors(errors);
                RequireFile(source);
                ValidateSourceArchive(source, assets, version);
                ValidateSourceBaseline(workspace, baseline);
                File.WriteAllText(Path.Combine(output, "SHA256SUMS.txt"),
                    HashFile(bundle) + "  " + Path.GetFileName(bundle) + "\n" +
                    HashFile(source) + "  " + Path.GetFileName(source) + "\n");
                Debug.Log("[BaanishArmory] Build and source export complete: " + output);
            }
            finally
            {
                Application.logMessageReceived -= capture;
            }
        }

        private static void ValidateManifest(PatchManifest manifest, string version)
        {
            if (manifest.modName != ModName || manifest.modVersion != version ||
                manifest.schemaVersion != 3 || manifest.gameVersion != "0.35.0" ||
                manifest.Ops.Any(op => op.opId != "OpAddWeaponToHardpoint" && op.opId != "OpAddToEncyclopedia"))
                throw new InvalidDataException("Unexpected prototype manifest identity or operation count.");
            var targets = new HashSet<string>();
            foreach (var patch in manifest.Patches)
            foreach (var location in patch.PatchLocations)
            {
                // The Q-4D (Suppression) drone shows the stock Q-4D icon, as the stock drone mounts do; every other icon is our own.
                if (location.memberPath == "weaponIcon" &&
                    (location.asset.locator != "Assets/Blueprinter/Mods/baanish-armory/karambit/baanish_ucav1_karambit6_info.asset" || patch.GameAsset.asset.locator != "UCAV1_weaponIcon"))
                    throw new InvalidDataException("The authored icon must remain a bundle reference, not a stock sprite patch.");
                var key = string.Join("|", location.asset.locator, location.hierarchyPath,
                    location.componentType, location.componentIndex, location.memberPath);
                if (!targets.Add(key))
                    throw new InvalidDataException("Duplicate runtime patch target: " + key);
            }
            var registrations = manifest.Ops.Where(op => op.opId == "OpAddWeaponToHardpoint")
                .Select(op => JsonUtility.FromJson<HardpointPayload>(op.payloadJson)).ToList();
            if (registrations.Count != 30)
                throw new InvalidDataException("Expected one hardpoint registration per mount: 2 here, 7 Karambit, 1 drone and 20 carrier.");
            RequireRegistration(registrations, "baanish_eyeball_xl_single", new[] { ("EW1", new[] { 4 }) });
            RequireRegistration(registrations, "baanish_agk4_lance_4pod", LanceAssetBuild.Hardpoints);
            var entries = manifest.Ops.Where(op => op.opId == "OpAddToEncyclopedia")
                .SelectMany(op => JsonUtility.FromJson<EncyclopediaPayload>(op.payloadJson).entries).Select(entry => entry.locator)
                .Where(locator => locator.LastIndexOf('/') == ModFolder.Length).ToList();
            var expected = new[] { "baanish_eyeball_xl_definition", "baanish_eyeball_xl_single", "baanish_agk4_lance_definition", "baanish_agk4_lance_4pod" }
                .Select(name => ModFolder + "/" + name + ".asset");
            if (entries.Count != 4 || !new HashSet<string>(entries).SetEquals(expected))
                throw new InvalidDataException("Expected each weapon's independent missile definition and mount in the encyclopedia.");
        }

        private static void RequireRegistration(List<HardpointPayload> registrations, string weapon, (string aircraft, int[] sets)[] expected)
        {
            var registration = registrations.Find(candidate => candidate.weaponJsonKey == weapon)
                ?? throw new InvalidDataException("Missing hardpoint registration for " + weapon);
            var actual = registration.aircraft.Select(entry => entry.aircraftJsonKey + ":" + string.Join(",", entry.hardpointIndices)).ToList();
            if (!actual.SequenceEqual(expected.Concat(ModdedAircraftMounts.For(weapon)).Select(entry => entry.aircraft + ":" + string.Join(",", entry.sets))))
                throw new InvalidDataException("Unexpected hardpoints for " + weapon + ": " + string.Join(" ", actual));
        }

        private static void ValidatePrototypeSettings()
        {
            var mount = AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_eyeball_xl_single.asset");
            if (mount == null)
                throw new InvalidDataException("Missing single-missile mount.");
            var serializedMount = new SerializedObject(mount);
            if (serializedMount.FindProperty("ammo").intValue != 1 || serializedMount.FindProperty("missileBay").boolValue)
                throw new InvalidDataException("Eyeball-XL must carry one missile per external rack.");
            if (serializedMount.FindProperty("mass").floatValue != 425 || serializedMount.FindProperty("emptyMass").floatValue != 25)
                throw new InvalidDataException("Expected the ARAD single rack mass: 425 kg loaded, 25 kg empty.");
            var info = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_eyeball_xl_info.asset"));
            var definition = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_eyeball_xl_definition.asset"));
            if (serializedMount.FindProperty("mountName").stringValue != "Eyeball-XL" ||
                info.FindProperty("weaponName").stringValue != "Eyeball-XL" || info.FindProperty("shortName").stringValue != "Eyeball-XL" ||
                definition.FindProperty("unitName").stringValue != "Eyeball-XL")
                throw new InvalidDataException("All displayed weapon names must be Eyeball-XL.");
            if (info.FindProperty("costPerRound").floatValue != 2.5f || definition.FindProperty("value").floatValue != 2.5f ||
                serializedMount.FindProperty("emptyCost").floatValue != 0)
                throw new InvalidDataException("Expected $2.5 million per missile and $5 million for the outer-pylon pair.");

            var rack = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/baanish_eyeball_xl_single.prefab");
            if (rack == null)
                throw new InvalidDataException("Missing single-missile rack prefab.");
            var launchers = 0;
            foreach (var component in rack.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    throw new InvalidDataException("Rack contains a missing component.");
                if (component.GetType().FullName == "MountedMissile") launchers++;
            }
            if (launchers != 1)
                throw new InvalidDataException("Expected exactly one physical missile launcher per rack.");

            var missile = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/baanish_eyeball_xl.prefab");
            if (missile == null)
                throw new InvalidDataException("Missing flight prefab.");
            var detectors = 0;
            var opticalSeekers = 0;
            var missileComponents = 0;
            foreach (var component in missile.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    throw new InvalidDataException("Flight prefab contains a missing component.");
                var type = component.GetType().FullName;
                if (type == "ARMSeeker" || type == "Radar")
                    throw new InvalidDataException("Eyeball-XL must use passive optical reconnaissance.");
                if (type == "OpticalSeeker") opticalSeekers++;
                if (type == "Missile")
                {
                    missileComponents++;
                    var flight = new SerializedObject(component);
                    if (flight.FindProperty("mass").floatValue != 400 || flight.FindProperty("seekerMode").intValue != 1 ||
                        flight.FindProperty("blastYield").floatValue != 0 || flight.FindProperty("pierceDamage").floatValue != 300)
                        throw new InvalidDataException("Expected ARAD mass with Eyeball guidance and non-explosive collision behavior.");
                }
                if (type != "TargetDetector") continue;
                detectors++;
                var detector = new SerializedObject(component);
                if (detector.FindProperty("visualRange").floatValue != 12000 || detector.FindProperty("magnification").floatValue != 1)
                    throw new InvalidDataException("Expected a 12 km passive search setting and 1x magnification.");
            }
            if (detectors != 1 || opticalSeekers != 1 || missileComponents != 1)
                throw new InvalidDataException("Expected one missile, optical seeker and passive detector.");
            ValidateLanceSettings();
        }

        // The AGK-4 Lance numbers from docs/LANCE-CONCEPT.md, as authored by LanceAssetBuild.
        private static void ValidateLanceSettings()
        {
            var mount = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_agk4_lance_4pod.asset"));
            if (mount.FindProperty("ammo").intValue != 4 || mount.FindProperty("mass").floatValue != 559 ||
                mount.FindProperty("emptyMass").floatValue != 95 || mount.FindProperty("drag").floatValue != 0.08f ||
                mount.FindProperty("RCS").floatValue != 0.005f)
                throw new InvalidDataException("Expected four Lance rounds per pod: 559 kg loaded, 95 kg empty, drag 0.08, RCS 0.005.");
            var info = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_agk4_lance_info.asset"));
            var definition = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(ModFolder + "/baanish_agk4_lance_definition.asset"));
            if (info.FindProperty("weaponName").stringValue != "AGK-4 Lance" || info.FindProperty("shortName").stringValue != "AGK-4" ||
                definition.FindProperty("unitName").stringValue != "AGK-4 Lance" || mount.FindProperty("mountName").stringValue != "AGK-4 Lance x4")
                throw new InvalidDataException("Lance display names must be AGK-4 Lance.");
            if (info.FindProperty("costPerRound").floatValue != 0.15f || definition.FindProperty("value").floatValue != 0.15f ||
                info.FindProperty("targetRequirements.minAlignment").floatValue != 4)
                throw new InvalidDataException("Expected $150,000 per Lance round and a 4-degree launch arc.");

            var missile = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/baanish_agk4_lance.prefab");
            var flights = 0;
            var seekers = 0;
            foreach (var component in missile.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    throw new InvalidDataException("Lance flight prefab contains a missing component.");
                var type = component.GetType().FullName;
                var serialized = new SerializedObject(component);
                if (type == "Missile")
                {
                    flights++;
                    if (serialized.FindProperty("pierceDamage").floatValue != 3000 || serialized.FindProperty("blastYield").floatValue != 2 ||
                        serialized.FindProperty("motors.Array.data[0].thrust").floatValue != 35700 ||
                        serialized.FindProperty("motors.Array.data[0].burnTime").floatValue != 5.15f ||
                        serialized.FindProperty("finArea").floatValue != 0.035f ||
                        serialized.FindProperty("armorProperties.fireArmor").floatValue != 6 ||
                        serialized.FindProperty("armorProperties.fireTolerance").floatValue != 0.3f)
                        throw new InvalidDataException("Expected the Lance motor, fins, penetrator and GPO-500 fire armor.");
                    var burn = serialized.FindProperty("motors.Array.data[0].burnTime").floatValue;
                    var effects = References<ParticleSystem>(serialized, "motors.Array.data[0].particleSystems");
                    var trails = References<Object>(serialized, "motors.Array.data[0].trailEmitters");
                    if (effects.Count == 0 || trails.Count == 0)
                        throw new InvalidDataException("Expected the Lance motor's flame effects and smoke trail.");
                    if (effects.Any(effect => !effect.main.loop && effect.main.duration < burn))
                        throw new InvalidDataException("A Lance motor effect stops before burnout.");
                    var sounds = References<AudioSource>(serialized, "motors.Array.data[0].audioSources");
                    if (sounds.Count != 2 || sounds.Count(sound => sound.loop) != 1)
                        throw new InvalidDataException("Expected the Lance motor's one-shot launch sound and a motor loop until burnout.");
                    if (trails.Any(trail => new SerializedObject(trail).FindProperty("emitLifetime").floatValue < burn))
                        throw new InvalidDataException("The Lance motor trail stops before burnout.");
                }
                if (type == "LaserSeeker")
                {
                    seekers++;
                    if (serialized.FindProperty("maxSeekerAngle").floatValue != 5)
                        throw new InvalidDataException("Expected the Lance's 5-degree laser seeker cone.");
                }
            }
            if (flights != 1 || seekers != 1)
                throw new InvalidDataException("Expected one Lance missile and one laser seeker.");
            var pod = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/baanish_agk4_lance_4pod.prefab");
            var launchers = pod.GetComponentsInChildren<Component>(true).Where(component => component != null && component.GetType().FullName == "MountedMissile").ToList();
            if (launchers.Count != 4)
                throw new InvalidDataException("Expected four physical Lance launchers per pod.");
            if (launchers.Any(launcher => new SerializedObject(launcher).FindProperty("railLength").floatValue < 3.92f))
                throw new InvalidDataException("Each Lance must clear its 3.92 m tube before the flight round spawns.");
            var podMesh = AssetDatabase.LoadAssetAtPath<Mesh>(ModFolder + "/baanish_agk4_lance_4pod_mesh.asset");
            var podFilters = pod.GetComponentsInChildren<MeshFilter>(true).Where(filter => podMesh != null && filter.sharedMesh == podMesh).ToList();
            if (podFilters.Count != 1)
                throw new InvalidDataException("Expected one Lance pod model in its prefab.");
            var length = podMesh.bounds.size.z;
            var capsule = podFilters[0].GetComponent<CapsuleCollider>();
            if (capsule == null || capsule.direction != 2 || Mathf.Abs(capsule.height - length) > 0.01f)
                throw new InvalidDataException("The Lance pod collider must span the pod's length.");
            var lod = pod.GetComponentInChildren<LODGroup>(true);
            if (lod == null || Mathf.Abs(lod.size - length) > 0.01f)
                throw new InvalidDataException("The Lance pod LOD group must measure the pod's length.");
        }

        // Every assigned object in a serialized reference array; a missing or mistyped entry is a broken asset.
        private static List<T> References<T>(SerializedObject owner, string path) where T : Object
        {
            var array = owner.FindProperty(path) ?? throw new InvalidDataException("Missing field " + path);
            var result = new List<T>();
            for (var i = 0; i < array.arraySize; i++)
                result.Add(array.GetArrayElementAtIndex(i).objectReferenceValue as T
                    ?? throw new InvalidDataException("Unassigned or mistyped reference in " + path));
            return result;
        }

        // The game's volumetric cloud and 3D HUD glow renderer features override Unity 6 render graph methods that the
        // Unity 2022.3 editor lacks, so loading the game's URP renderer asset logs these type load errors. The bundle
        // carries neither feature.
        internal static bool IsUnity6RendererFeatureError(string message) =>
            message == "TypeLoadException: VTable setup of type NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature+PreCloudObjectsPass failed" ||
            message == "TypeLoadException: VTable setup of type NuclearOption.PhysicalHUD.Rendering.HUDUnifiedGlowFeature+HUDUnifiedGlowPass failed";

        private static void ThrowBuildErrors(List<string> errors)
        {
            if (errors.Count > 0)
                throw new InvalidOperationException("Build logged errors: " + string.Join("\n", errors));
        }

        private static void ValidateSourceArchive(string path, string[] assets, string version)
        {
            var expected = new HashSet<string>(assets.SelectMany(asset => new[] { asset, asset + ".meta" }), StringComparer.Ordinal)
                { "source_manifest.json" };
            using (var archive = ZipFile.OpenRead(path))
            {
                if (archive.Entries.Count != expected.Count)
                    throw new InvalidDataException("Source ZIP has an unexpected entry count.");
                foreach (var entry in archive.Entries)
                {
                    if (!expected.Remove(entry.FullName))
                        throw new InvalidDataException("Unexpected or duplicate source ZIP entry: " + entry.FullName);
                    using (var stream = entry.Open())
                    {
                        if (entry.FullName == "source_manifest.json")
                        {
                            using (var reader = new StreamReader(stream))
                            {
                                var info = JsonUtility.FromJson<SourceArchiveInfo>(reader.ReadToEnd());
                                if (info == null || info.modName != ModName || info.displayName != ModName || info.version != version)
                                    throw new InvalidDataException("Source ZIP manifest identity differs from the bundle.");
                            }
                        }
                        else
                        {
                            using (var sha = SHA256.Create())
                                if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != HashFile(entry.FullName))
                                    throw new InvalidDataException("Source ZIP bytes differ from authored source: " + entry.FullName);
                        }
                    }
                }
            }
        }

        private static void ValidateSourceBaseline(string workspace, SourceBaseline baseline)
        {
            if (baseline == null || baseline.schemaVersion != 1 || baseline.modVersion != "0.7.0" ||
                baseline.unityVersion != "2022.3.62f2" || baseline.hashPolicy != "png-bytes;other-files-utf8-lf-no-bom" ||
                baseline.files == null || baseline.files.Length != 71)
                throw new InvalidDataException("Expected the checked-in 0.7.0 source baseline with 71 files.");
            var relativeMod = "unity/" + ModFolder;
            var modPath = Path.GetFullPath(Path.Combine(workspace, relativeMod));
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in baseline.files)
            {
                if (file == null || string.IsNullOrEmpty(file.path) || Path.IsPathRooted(file.path) || file.path.Contains("\\") ||
                    file.path.Split('/').Any(part => part.Length == 0 || part == "." || part == "..") ||
                    file.sha256?.Length != 64 || file.sha256.Any(character => !Uri.IsHexDigit(character)))
                    throw new InvalidDataException("Invalid relative baseline path or SHA256.");
                var path = Path.GetFullPath(Path.Combine(workspace, file.path));
                if ((file.path != relativeMod + ".meta" && Path.GetDirectoryName(path) != modPath) ||
                    Path.GetFileName(path) == ".prototype-receipt.json" || !expected.Add(path))
                    throw new InvalidDataException("Repeated or out-of-scope baseline path: " + file.path);
                for (var current = path; current != null; current = Path.GetDirectoryName(current))
                    if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Redirected source path: " + current);
                if (!File.Exists(path) || HashBaselineFile(path) != file.sha256.ToLowerInvariant())
                    throw new InvalidDataException("Authored source differs from the checked-in baseline: " + file.path);
            }
            var actual = Directory.GetFiles(modPath).Where(path => Path.GetFileName(path) != ".prototype-receipt.json")
                .Concat(new[] { modPath + ".meta" });
            var subfolders = Directory.GetDirectories(modPath).Select(Path.GetFileName);
            if (!subfolders.OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(new[] { "karambit", "lrmc" }) || !expected.SetEquals(actual))
                throw new InvalidDataException("Unexpected authored files or missing asset metas; update the reviewed baseline for intentional source changes.");
        }

        private static string HashBaselineFile(string path)
        {
            // Git line-ending conversion must not invalidate otherwise identical Unity text assets.
            var bytes = path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? File.ReadAllBytes(path) : Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n"));
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static void ValidateVisualModel()
        {
            EyeballVisualImport.ValidateAuthoredIcon();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(EyeballVisualImport.MeshPath);
            var paint = AssetDatabase.LoadAssetAtPath<Material>(EyeballVisualImport.MaterialPath);
            if (mesh == null || mesh.subMeshCount != 1 || paint == null)
                throw new InvalidDataException("Expected the Eyeball-XL model and its own paint.");
            foreach (var name in new[] { "baanish_eyeball_xl.prefab", "baanish_eyeball_xl_single.prefab" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/" + name);
                var models = prefab.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh == mesh).ToList();
                if (models.Count != 1 || !models[0].GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(new[] { paint }))
                    throw new InvalidDataException("Expected one Eyeball-XL model with its own paint in " + name);
                RequireOwnArt(prefab);
            }
            ValidateLanceVisuals();
        }

        private static void ValidateLanceVisuals()
        {
            EyeballVisualImport.ValidateAuthoredIcon(ModFolder + "/baanish_agk4_lance_icon.png", ModFolder + "/baanish_agk4_lance_info.asset");
            var models = new[]
            {
                (prefab: "baanish_agk4_lance.prefab", mesh: "baanish_agk4_lance_mesh.asset", material: "baanish_agk4_lance.mat", renderers: 1),
                (prefab: "baanish_agk4_lance_4pod.prefab", mesh: "baanish_agk4_lance_folded_mesh.asset", material: "baanish_agk4_lance.mat", renderers: 4),
                (prefab: "baanish_agk4_lance_4pod.prefab", mesh: "baanish_agk4_lance_4pod_mesh.asset", material: "baanish_agk4_lance_4pod.mat", renderers: 1),
            };
            foreach (var model in models)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(ModFolder + "/" + model.mesh);
                var paint = AssetDatabase.LoadAssetAtPath<Material>(ModFolder + "/" + model.material);
                if (mesh == null || mesh.subMeshCount != 1 || paint == null)
                    throw new InvalidDataException("Expected the Lance model " + model.mesh + " and its own paint.");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModFolder + "/" + model.prefab);
                var renderers = prefab.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh == mesh)
                    .Select(filter => filter.GetComponent<MeshRenderer>()).ToList();
                if (renderers.Count != model.renderers || renderers.Any(renderer => renderer == null || !renderer.sharedMaterials.SequenceEqual(new[] { paint })))
                    throw new InvalidDataException("Lance model " + model.mesh + " must use " + model.material + " in " + model.prefab);
                RequireOwnArt(prefab);
            }
        }

        // NOMNOM policy 3.2: an Armory model draws only the mod's own meshes and textures, never the game's. The game's
        // own rail and twin adapter stay referenced, unmodified.
        internal static void RequireOwnArt(GameObject prefab)
        {
            var foreign = prefab.GetComponentsInChildren<MeshRenderer>(true)
                .Where(renderer => renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null &&
                    !ArmoryArt.IsStockMount(filter) && !ArmoryArt.IsOwnArt(renderer))
                .Select(renderer => renderer.name).ToList();
            if (foreign.Count != 0)
                throw new InvalidDataException(prefab.name + " draws game art on: " + string.Join(", ", foreign));
        }

        private static void RequireFile(string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                throw new IOException("Expected nonempty build output: " + path);
        }

        private static string HashFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
