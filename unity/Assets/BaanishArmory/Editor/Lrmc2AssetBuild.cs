using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blueprinter;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // Authors the LRMC-2 Interloper gameplay prototype as its own mod: the stock ALM-C450 flight round scaled up,
    // carrying a submunition dispenser that releases two stock AAM-29 Scythes at 8,047 m, on a copy of the
    // single AShM-300 pylon mount. Re-runnable: each run refreshes the copies from stock and keeps their GUIDs.
    public static class Lrmc2AssetBuild
    {
        private const string ModName = "baanish-lrmc2";
        private const string Version = "0.1.0";
        private const string ModFolder = "Assets/Blueprinter/Mods/" + ModName;
        private const string Prefix = ModFolder + "/baanish_lrmc2";
        private const string ArmoryHardpointOp = "Assets/Blueprinter/Mods/baanish-armory/OpAddWeaponToHardpoint.asset";

        private const string Name = "LRMC-2 Interloper", ShortName = "LRMC-2";
        private const string Description = "Long range missile carrier. Rides the launching jet's radar to its target and releases two AAM-29 Scythes at 8 km.";
        private const float StockLength = 4.4f, Length = 5f, Section = 0.9f, Mass = 1300, StockMass = 900, RadarSize = 0.02f;
        // The jet sustainer holds a subsonic cruise for its whole 600 s burn. The C450 airframe stalls past about 3 g at
        // altitude, so the carrier turns no harder than CruiseGLimit and keeps its speed through the turn.
        private const float CruiseSpeed = 300, CruiseGLimit = 2.5f, CruiseTurnRate = 10;
        private const string ScytheMountKey = "AAM2_single";
        private const float DispenseDistance = 8047, EjectSpeed = 3, MountMass = 30;

        // Each LRMC-2 mount copies a stock AShM-300 mount, and lists the stock hardpoint sets (by index) that carry it.
        internal static readonly (string stock, string suffix, (string aircraft, int[] sets)[] hardpoints)[] Mounts =
        {
            ("AShM1_single", "_single", new[]
            {
                ("Multirole1", new[] { 4 }),        // KR-67 Ifrit: Inner Wing Pylons
            }),
        };

        private static string Stock(string relative) => BlueprinterSettings.GameAssetRootFolder + "/" + relative;

        [MenuItem("Baanish Armory/Build LRMC-2 prototype")]
        public static void AuthorAndBuild()
        {
            Author();
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var output = Path.Combine(workspace, ".local", "builds", "lrmc2-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ"));
            Directory.CreateDirectory(output);
            Build(output);
            Debug.Log("[BaanishArmory] Built LRMC-2 prototype to " + output);
        }

        internal static void Build(string output)
        {
            foreach (var path in Mounts.Select(m => Prefix + m.suffix + ".prefab").Append(Prefix + ".prefab"))
                if (!AssetDatabase.GetDependencies(path).Contains(Lrmc2ModelImport.PrefabPath))
                    throw new InvalidDataException("Missing Interloper model in " + path);
            DependencyBundleBuild.Build(ModName, ModName, Version, output);
            var manifest = JsonUtility.FromJson<PatchManifest>(File.ReadAllText(BlueprinterSettings.GeneratedFolder + "/patch_manifest.json"));
            if (manifest.modName != ModName || manifest.modVersion != Version ||
                manifest.Ops.Count(op => op.opId == "OpAddWeaponToHardpoint") != Mounts.Length)
                throw new InvalidDataException("Unexpected Interloper manifest or hardpoint operations.");
            if (new FileInfo(Path.Combine(output, ModName + "_" + Version + ".nobp")).Length == 0)
                throw new InvalidDataException("Empty Interloper bundle.");
        }

        [MenuItem("Baanish Armory/Author LRMC-2 Interloper")]
        public static void Author()
        {
            GameAssetSetup.InitializeGameTasks();
            Directory.CreateDirectory(ModFolder);
            File.WriteAllText(ModFolder + "/modinfo.json", "{\n  \"displayName\": \"" + ModName + "\",\n  \"version\": \"" + Version + "\"\n}\n");
            AssetDatabase.ImportAsset(ModFolder + "/modinfo.json", ImportAssetOptions.ForceSynchronousImport);

            var copies = new[]
            {
                ("GameObject/CruiseMissile1_PLACEHOLDER.prefab", Prefix + ".prefab"),
                ("MonoBehaviour/CruiseMissile1_PLACEHOLDER.asset", Prefix + "_definition.asset"),
                ("MonoBehaviour/info_CruiseMissile1_PLACEHOLDER.asset", Prefix + "_info.asset"),
            }.Concat(Mounts.SelectMany(m => new[]
            {
                ("GameObject/" + m.stock + "_PLACEHOLDER.prefab", Prefix + m.suffix + ".prefab"),
                ("MonoBehaviour/" + m.stock + "_PLACEHOLDER.asset", Prefix + m.suffix + ".asset"),
            }));
            foreach (var (source, target) in copies)
                RefreshCopy(Stock(source), target);

            var remap = new Dictionary<Object, Object>
            {
                [Load<GameObject>(Stock("GameObject/CruiseMissile1_PLACEHOLDER.prefab"))] = Load<GameObject>(Prefix + ".prefab"),
                [Load<Object>(Stock("MonoBehaviour/CruiseMissile1_PLACEHOLDER.asset"))] = Load<Object>(Prefix + "_definition.asset"),
                [Load<Object>(Stock("MonoBehaviour/info_CruiseMissile1_PLACEHOLDER.asset"))] = Load<Object>(Prefix + "_info.asset"),
                [Load<Object>(Stock("MonoBehaviour/info_AShM1_PLACEHOLDER.asset"))] = Load<Object>(Prefix + "_info.asset"),
            };
            foreach (var mount in Mounts)
            {
                remap[Load<GameObject>(Stock("GameObject/" + mount.stock + "_PLACEHOLDER.prefab"))] = Load<GameObject>(Prefix + mount.suffix + ".prefab");
                remap[Load<Object>(Stock("MonoBehaviour/" + mount.stock + "_PLACEHOLDER.asset"))] = Load<Object>(Prefix + mount.suffix + ".asset");
            }
            var scythe = Load<Object>(Stock("MonoBehaviour/AAM2_info_PLACEHOLDER.asset"));
            var icon = ImportIcon();

            EditAsset(Prefix + "_definition.asset", remap, so =>
            {
                Set(so, "jsonKey", "baanish_lrmc2");
                Set(so, "unitName", Name);
                Set(so, "description", Description);
                Set(so, "length", Length);
                Set(so, "mass", Mass);
                Set(so, "radarSize", RadarSize);
                // The game prices a weapon from its missile's definition value, overwriting the info asset's cost on load.
                Set(so, "value", Lrmc2Stats.CarrierCost(StockCost("info_CruiseMissile1_PLACEHOLDER"), StockCost("AAM2_info_PLACEHOLDER"), StockCost("AAM2_info_PLACEHOLDER")));
            });
            EditAsset(Prefix + "_info.asset", remap, so =>
            {
                Set(so, "weaponName", Name);
                Set(so, "shortName", ShortName);
                Set(so, "description", Description);
                Set(so, "targetRequirements.maxRange", Lrmc2Stats.CarrierRange(StockBurnTime("CruiseMissile1_PLACEHOLDER"), CruiseSpeed));
                Set(so, "effectiveness.antiSurface", 0f);
                Set(so, "effectiveness.antiAir", 1f);
                Set(so, "targetRequirements.maxAltitude", 100000f);
                Set(so, "targetRequirements.maxSpeed", 100000f);
                Set(so, "maxSpeed", CruiseSpeed);
                so.FindProperty("weaponIcon").objectReferenceValue = icon;
            });
            foreach (var mount in Mounts)
                EditAsset(Prefix + mount.suffix + ".asset", remap, so =>
                {
                    var ammo = so.FindProperty("ammo").intValue;
                    var emptyMass = mount.suffix == "_single" ? MountMass : 0f;
                    Set(so, "jsonKey", "baanish_lrmc2" + mount.suffix);
                    Set(so, "mountName", ammo == 1 ? Name : Name + " x" + ammo);
                    Set(so, "emptyMass", emptyMass);
                    Set(so, "mass", emptyMass + ammo * Mass);
                });
            EditPrefab(Prefix + ".prefab", remap, root =>
            {
                root.name = Path.GetFileNameWithoutExtension(Prefix);
                // The C450 body scaled to the LRMC-2's length and slimmed in section; mass and thrust scale together.
                root.transform.localScale = new Vector3(Section, Section, 1) * (Length / StockLength);
                var model = ReplaceVisuals(root.transform);
                var scale = root.transform.localScale;
                model.localScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
                var body = model.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
                model.localPosition = Vector3.back * (body.center.z / scale.z);
                PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                var missile = root.GetComponents<Component>().Single(c => c != null && c.GetType().Name == "Missile");
                var so = new SerializedObject(missile);
                Set(so, "mass", Mass);
                var thrust = so.FindProperty("motors.Array.data[0].thrust");
                thrust.floatValue *= Mass / StockMass;
                var fuel = so.FindProperty("motors.Array.data[0].fuelMass");
                fuel.floatValue *= Mass / StockMass;
                Set(so, "motors.Array.data[0].topSpeed", CruiseSpeed);
                Set(so, "gLimit", CruiseGLimit);
                Set(so, "maxTurnRate", CruiseTurnRate);
                Set(so, "seekerMode", 3);
                // The carrier is inert: its damage comes from the rounds it releases, so the body keeps no C450 warhead.
                Set(so, "blastYield", 0f);
                Set(so, "pierceDamage", 0f);
                so.ApplyModifiedPropertiesWithoutUndo();
                AddSarhSeeker(root, missile);
                AddDispenser(root, missile, scythe);
            });
            foreach (var mount in Mounts)
            {
                EditPrefab(Prefix + mount.suffix + ".prefab", remap, root =>
                {
                    root.name = Path.GetFileNameWithoutExtension(Prefix + mount.suffix);
                    var seat = root.transform.Find("ASHM1");
                    var round = seat.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var model = ReplaceVisuals(seat);
                    var body = model.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
                    model.localPosition = ModelOffset(round, body);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                });
                AuthorHardpointOp(mount.suffix, mount.hardpoints);
            }
            AssetDatabase.SaveAssets();
            if (!PrefabHashWriter.Write(new[] { Prefix + ".prefab" }.Concat(Mounts.Select(m => Prefix + m.suffix + ".prefab")).ToArray()))
                throw new InvalidDataException("Blueprinter could not write the LRMC-2 prefab hashes.");
            Debug.Log("[BaanishArmory] Authored LRMC-2 Interloper assets.");
        }

        internal static Vector3 ModelOffset(Bounds round, Bounds body) =>
            new Vector3(0, round.max.y - body.max.y, round.center.z - body.center.z);

        private static Transform ReplaceVisuals(Transform parent)
        {
            foreach (var mesh in parent.GetComponentsInChildren<MeshFilter>(true))
                mesh.sharedMesh = null;
            var prefab = Load<GameObject>(Lrmc2ModelImport.PrefabPath);
            return ((GameObject)PrefabUtility.InstantiatePrefab(prefab, parent)).transform;
        }

        // The carrier rides the launching jet's radar like the stock radar SAMs, in place of the C450's sea-skimming cruise seeker.
        private static void AddSarhSeeker(GameObject root, Component missile)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SARHSeeker")).FirstOrDefault(t => t != null)
                ?? throw new InvalidDataException("The game's SARHSeeker type is not loaded.");
            // The C450's cruise seeker stays for the plugin to fly the cruise leg on; the missile drives the first seeker it
            // finds, so the SARH seeker goes ahead of it.
            var cruise = root.GetComponents<Component>().Single(c => c != null && c.GetType().Name == "OpticalSeekerCruiseMissile");
            var seeker = root.AddComponent(type);
            while (Array.IndexOf(root.GetComponents<Component>(), seeker) > Array.IndexOf(root.GetComponents<Component>(), cruise))
                UnityEditorInternal.ComponentUtility.MoveComponentUp(seeker);
            var so = new SerializedObject(seeker);
            so.FindProperty("missile").objectReferenceValue = missile;
            Set(so, "triggerMissileWarning", true);
            Set(so, "proximityFuse", true);
            Set(so, "lockPersistence", 2f);
            Set(so, "tangibleDelay", 1.5f);
            Set(so, "armDelay", 2.5f);
            Set(so, "guidanceDelay", 0f);
            Set(so, "selfDestructAtSpeed", 200f);
            Set(so, "seekerAngle", 45f);
            Set(so, "jamTolerance", 0.7f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddDispenser(GameObject root, Component missile, Object scythe)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SubmunitionDispenser")).FirstOrDefault(t => t != null)
                ?? throw new InvalidDataException("The game's SubmunitionDispenser type is not loaded.");
            var model = root.transform.Find(Path.GetFileNameWithoutExtension(Lrmc2ModelImport.PrefabPath));
            var shoes = model.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Pusher") && t.name.EndsWith("Shoe")).ToArray();
            var seats = new[] { "ScytheSeatL", "ScytheSeatR" }.Select(marker =>
            {
                // The plugin spawns the missile whose mount key names the seat, so a seat's type is data, not code. Each seat
                // takes the model's marker for the round's aft end and rides the nearest pusher shoe out of the bay.
                var pose = model.Find(marker);
                var seat = new GameObject(ScytheMountKey);
                seat.transform.SetPositionAndRotation(pose.position, pose.rotation);
                seat.transform.SetParent(shoes.OrderBy(shoe => Vector3.Distance(shoe.position, pose.position)).First(), true);
                return seat;
            }).ToArray();
            var so = new SerializedObject(root.AddComponent(type));
            so.FindProperty("missile").objectReferenceValue = missile;
            so.FindProperty("casings").arraySize = 0;
            var submunitions = so.FindProperty("submunitions");
            submunitions.arraySize = seats.Length;
            for (var i = 0; i < seats.Length; i++)
                submunitions.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
            so.FindProperty("submunitionType").objectReferenceValue = scythe;
            Set(so, "ejectSpeed", EjectSpeed);
            Set(so, "dispenseDistance", DispenseDistance);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static float StockCost(string info) =>
            new SerializedObject(Load<Object>(Stock("MonoBehaviour/" + info + ".asset"))).FindProperty("costPerRound").floatValue;

        private static float StockBurnTime(string prefab)
        {
            var missile = Load<GameObject>(Stock("GameObject/" + prefab + ".prefab")).GetComponents<Component>().Single(c => c != null && c.GetType().Name == "Missile");
            return new SerializedObject(missile).FindProperty("motors.Array.data[0].burnTime").floatValue;
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException("Missing asset: " + path);

        // Overwrites the file with the stock source but keeps an existing .meta, so the GUID survives re-runs.
        private static void RefreshCopy(string source, string target)
        {
            if (!File.Exists(source))
                throw new FileNotFoundException("Missing stock placeholder: " + source);
            File.Copy(source, target, true);
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
        }

        private static void Remap(SerializedObject so, Dictionary<Object, Object> remap)
        {
            var property = so.GetIterator();
            while (property.Next(true))
                if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue != null &&
                    remap.TryGetValue(property.objectReferenceValue, out var replacement))
                    property.objectReferenceValue = replacement;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EditAsset(string path, Dictionary<Object, Object> remap, Action<SerializedObject> edit)
        {
            var asset = Load<Object>(path);
            asset.name = Path.GetFileNameWithoutExtension(path);
            var so = new SerializedObject(asset);
            Remap(so, remap);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void EditPrefab(string path, Dictionary<Object, Object> remap, Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component != null)
                        Remap(new SerializedObject(component), remap);
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // The carrier's own line art (art/source/lrmc2/lrmc2_icon.py), imported with the Eyeball-XL icon's settings since both
        // share the stock icons' canvas.
        private static Sprite ImportIcon()
        {
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var path = Prefix + "_icon.png";
            File.Copy(Path.Combine(workspace, "art", "source", "lrmc2", "lrmc2_icon.png"), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var reference = (TextureImporter)AssetImporter.GetAtPath("Assets/Blueprinter/Mods/baanish-armory/baanish_eyeball_xl_icon.png");
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var settings = new TextureImporterSettings();
            reference.ReadTextureSettings(settings);
            importer.SetTextureSettings(settings);
            importer.maxTextureSize = reference.maxTextureSize;
            importer.textureCompression = reference.textureCompression;
            importer.SaveAndReimport();
            return Load<Sprite>(path);
        }

        private static void Set(SerializedObject so, string path, object value)
        {
            var property = so.FindProperty(path) ?? throw new InvalidDataException("Missing field " + path + " on " + so.targetObject.name);
            switch (value)
            {
                case string text: property.stringValue = text; break;
                case float number: property.floatValue = number; break;
                case int number: property.intValue = number; break;
                case bool flag: property.boolValue = flag; break;
                default: throw new ArgumentException("Unsupported value for " + path);
            }
        }

        private static void AuthorHardpointOp(string suffix, (string aircraft, int[] sets)[] hardpoints)
        {
            var path = ModFolder + "/OpAddWeaponToHardpoint_lrmc2" + (suffix == "_single" ? "" : suffix) + ".asset";
            var op = AssetDatabase.LoadMainAssetAtPath(path);
            if (op == null)
            {
                op = ScriptableObject.CreateInstance(Load<Object>(ArmoryHardpointOp).GetType());
                AssetDatabase.CreateAsset(op, path);
            }
            op.name = Path.GetFileNameWithoutExtension(path);
            var so = new SerializedObject(op);
            Set(so, "weaponJsonKey", "baanish_lrmc2" + suffix);
            var aircraft = so.FindProperty("aircraft");
            aircraft.arraySize = hardpoints.Length;
            for (var i = 0; i < hardpoints.Length; i++)
            {
                var entry = aircraft.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("aircraftJsonKey").stringValue = hardpoints[i].aircraft;
                var indices = entry.FindPropertyRelative("hardpointIndices");
                indices.arraySize = hardpoints[i].sets.Length;
                for (var j = 0; j < hardpoints[i].sets.Length; j++)
                    indices.GetArrayElementAtIndex(j).intValue = hardpoints[i].sets[j];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(op);
        }
    }
}
