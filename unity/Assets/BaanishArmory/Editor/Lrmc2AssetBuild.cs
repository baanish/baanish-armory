using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Blueprinter;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // Authors the LRMC-2 Interloper gameplay prototype as its own mod: the stock ALM-C450 flight round scaled up,
    // carrying a submunition dispenser that releases two stock AAM-29 Scythes at 8,047 m, on a copy of the
    // single AShM-300 pylon mount. The LRMC-2B is the same carrier with one Scythe and one stock MMR-S3, the LRMC-4G
    // the same carrier with four stock AGM-48s for ground targets, and the LRMC-4S the same carrier with four Karambits.
    // Re-runnable: each run refreshes the copies from stock and keeps their GUIDs.
    public static class Lrmc2AssetBuild
    {
        private const string ModFolder = "Assets/Blueprinter/Mods/baanish-armory/lrmc";
        private const string ArmoryHardpointOp = "Assets/Blueprinter/Mods/baanish-armory/OpAddWeaponToHardpoint.asset";

        private const string FlightCollisionPath = "Assets/BaanishArmory/Lrmc2/baanish_lrmc2_flight_collision.asset";

        private const float StockLength = 4.4f, Length = 5f, Section = 0.9f, Mass = 1300, StockMass = 900, RadarSize = 0.01f;
        // The jet sustainer holds a subsonic cruise for its whole 600 s burn. CruiseGLimit lets the carrier pull out of
        // its launch dive over hills. With no limit the C450 airframe tumbles in a hard turn at high altitude.
        private const float CruiseSpeed = 300, CruiseGLimit = 5, CruiseTurnRate = 10;
        private const float DispenseDistance = 8047, EjectSpeed = 3, MountMass = 30;

        // A seat is named after the stock mount whose missile it launches, and sits at a model marker for a round's aft end,
        // moved forward along the round's axis. The AGM-48s ride two to a bay in tandem, one over each pusher: the forward
        // pair sits the 1.85 m pusher spacing ahead, leaving 0.25 m between the 1.6 m rounds and 0.25 m to the bay's end.
        internal sealed class Variant
        {
            public string Key, Name, ShortName, Description;
            public float Cost;
            // The atlas in the export folder with this carrier's own name and bars; without one it wears the Interloper's.
            public string Skin;
            public (string mountKey, string marker, float forward)[] Seats;
            public bool AntiAir;
            public string Prefix => ModFolder + "/" + Key;
        }

        internal static readonly Variant[] Variants =
        {
            new Variant
            {
                Key = "baanish_lrmc2", Name = "LRMC-2 Interloper", ShortName = "LRMC-2", Cost = 5f, AntiAir = true,
                Description = "Long range missile carrier. Rides the launching jet's radar to its target and releases two AAM-29 Scythes at 8 km.",
                Seats = new[] { ("AAM2_single", "ScytheSeatL", 0f), ("AAM2_single", "ScytheSeatR", 0f) },
            },
            new Variant
            {
                Key = "baanish_lrmc2b", Name = "LRMC-2B Assassin", ShortName = "LRMC-2B", Cost = 4.75f, AntiAir = true, Skin = "Interloper2B.png",
                Description = "Long range missile carrier. Rides the launching jet's radar to its target and at 8 km releases an AAM-29 Scythe and an MMR-S3 at it, one radar and one infrared.",
                Seats = new[] { ("AAM2_single", "ScytheSeatR", 0f), ("AAM1_single", "ScytheSeatL", 0f) },
            },
            new Variant
            {
                Key = "baanish_lrmc4g", Name = "LRMC-4G Trojan", ShortName = "LRMC-4G", Cost = 4f, AntiAir = false, Skin = "Interloper4G.png",
                Description = "Long range missile carrier for ground targets. Flies to its target and at 8 km releases four AGM-48s, one at the target and one each at the nearest other hostile vehicles or ships it can see.",
                Seats = new[]
                {
                    ("AGM1_single", "ScytheSeatL", 0f), ("AGM1_single", "ScytheSeatR", 0f),
                    ("AGM1_single", "ScytheSeatL", 1.85f), ("AGM1_single", "ScytheSeatR", 1.85f),
                },
            },
            new Variant
            {
                Key = "baanish_lrmc4s", Name = "LRMC-4S Saboteur", ShortName = "LRMC-4S", Cost = 6f, AntiAir = true, Skin = "Interloper4S.png",
                Description = "Long range missile carrier for suppression. Rides the launching jet's radar to its target and at 8 km releases four SAAM-18 Karambits, one at the target and one each at the nearest other hostile aircraft.",
                // Two Karambits fill each Scythe seat nose to tail: a Karambit is half a Scythe long.
                Seats = new[]
                {
                    (KarambitSeat, "ScytheSeatL", 0f), (KarambitSeat, "ScytheSeatR", 0f),
                    (KarambitSeat, "ScytheSeatL", KarambitLength), (KarambitSeat, "ScytheSeatR", KarambitLength),
                },
            },
        };

        // A seat named after one of the mod's own Karambit mounts launches a Karambit.
        private const string KarambitSeat = "baanish_karambit_2_internal";
        private const float KarambitLength = 1.814801f;

        // Each LRMC-2 mount copies a stock AShM-300 mount, and lists the stock hardpoint sets (by index) that carry it. A Darkreach bay
        // mount carries one folded carrier per hardpoint, shifted up and forward from the top of the stock stack's rounds,
        // within minor clipping of the Darkreach's airframe. Lrmc2FitCheck's bay sweep finds no shifted, staggered, nested or
        // rolled layout that fits a second carrier on any of these hardpoints. The AB-4 has no bay mount: its forward and rear
        // bays take one carrier each, too few to give up a bay for.
        private const string ChimeraBay = "_chimera";
        internal static readonly (string stock, string suffix, (string aircraft, int[] sets)[] hardpoints, (float up, float forward)? bay)[] Mounts =
        {
            ("AShM1_single", "_single", new[]
            {
                ("Fighter1", new[] { 2 }),          // FS-12 Revoker: Wing Pylons
                ("SmallFighter1", new[] { 3 }),     // FS-20 Vortex: Inner wing pylons
                ("Multirole1", new[] { 4 }),        // KR-67 Ifrit: Inner Wing Pylons
                ("EW1", new[] { 3 }),               // EW-25 Medusa: Inner Wing Pylons
                ("FastBomber1", new[] { 3 }),       // Alkyon AB-4: Wing Pylons
            }, null),
            ("AShM1_internalx4_stack", "_bay", new[]
            {
                ("Darkreach", new[] { 2 }),         // SFB-81 Darkreach: Inner Weapon Bays (Front)
            }, (-0.2f, -0.5f)),
            ("AShM1_internalx4_stack", "_bayaft", new[]
            {
                ("Darkreach", new[] { 1 }),         // SFB-81 Darkreach: Inner Weapon Bays (Rear)
            }, (-0.2f, 0.5f)),
            ("AShM1_internalx4_stack", "_bayouter", new[]
            {
                ("Darkreach", new[] { 3 }),         // SFB-81 Darkreach: Outer weapon bays
            }, (-0.5f, 0f)),
            ("AShM1_internalx4_stack", ChimeraBay, new[] { ("Aryx_CargoPlane1", new[] { 2 }) }, null),
        };

        private static string Stock(string relative) => BlueprinterSettings.GameAssetRootFolder + "/" + relative;

        [Serializable] private sealed class HardpointPayload { public string weaponJsonKey; }

        internal static void ValidateModels()
        {
            foreach (var path in Variants.SelectMany(v => Mounts.Select(m => v.Prefix + m.suffix + ".prefab").Append(v.Prefix + ".prefab")))
                if (!AssetDatabase.GetDependencies(path).Contains(Lrmc2ModelImport.PrefabPath))
                    throw new InvalidDataException("Missing Interloper model in " + path);
        }

        // The carriers ship inside the baanish-armory bundle, so PrototypeBuild hands them the combined manifest.
        internal static void ValidateManifest(PatchManifest manifest)
        {
            if (manifest.Ops.Where(op => op.opId == "OpAddWeaponToHardpoint")
                .Count(op => JsonUtility.FromJson<HardpointPayload>(op.payloadJson).weaponJsonKey.StartsWith("baanish_lrmc", StringComparison.Ordinal)) != Mounts.Length * Variants.Length)
                throw new InvalidDataException("Unexpected carrier hardpoint operations.");
        }

        [MenuItem("Baanish Armory/Author LRMC-2 Interloper")]
        public static void Author()
        {
            GameAssetSetup.InitializeGameTasks();
            Directory.CreateDirectory(ModFolder);
            foreach (var variant in Variants)
                AuthorVariant(variant);
            AssetDatabase.SaveAssets();
            if (!PrefabHashWriter.Write(Variants.SelectMany(v => Mounts.Select(m => v.Prefix + m.suffix + ".prefab").Prepend(v.Prefix + ".prefab")).ToArray()))
                throw new InvalidDataException("Blueprinter could not write the LRMC-2 prefab hashes.");
            Debug.Log("[BaanishArmory] Authored LRMC-2 Interloper assets.");
        }

        private static void AuthorVariant(Variant variant)
        {
            var prefix = variant.Prefix;
            var skin = SkinMaterial(variant);
            var copies = new[]
            {
                ("GameObject/CruiseMissile1_PLACEHOLDER.prefab", prefix + ".prefab"),
                ("MonoBehaviour/CruiseMissile1_PLACEHOLDER.asset", prefix + "_definition.asset"),
                ("MonoBehaviour/info_CruiseMissile1_PLACEHOLDER.asset", prefix + "_info.asset"),
            }.Concat(Mounts.SelectMany(m => new[]
            {
                ("GameObject/" + m.stock + "_PLACEHOLDER.prefab", prefix + m.suffix + ".prefab"),
                ("MonoBehaviour/" + m.stock + "_PLACEHOLDER.asset", prefix + m.suffix + ".asset"),
            }));
            foreach (var (source, target) in copies)
                RefreshCopy(Stock(source), target);

            var remap = new Dictionary<Object, Object>
            {
                [Load<GameObject>(Stock("GameObject/CruiseMissile1_PLACEHOLDER.prefab"))] = Load<GameObject>(prefix + ".prefab"),
                [Load<Object>(Stock("MonoBehaviour/CruiseMissile1_PLACEHOLDER.asset"))] = Load<Object>(prefix + "_definition.asset"),
                [Load<Object>(Stock("MonoBehaviour/info_CruiseMissile1_PLACEHOLDER.asset"))] = Load<Object>(prefix + "_info.asset"),
                [Load<Object>(Stock("MonoBehaviour/info_AShM1_PLACEHOLDER.asset"))] = Load<Object>(prefix + "_info.asset"),
            };
            foreach (var mount in Mounts)
            {
                remap[Load<GameObject>(Stock("GameObject/" + mount.stock + "_PLACEHOLDER.prefab"))] = Load<GameObject>(prefix + mount.suffix + ".prefab");
                remap[Load<Object>(Stock("MonoBehaviour/" + mount.stock + "_PLACEHOLDER.asset"))] = Load<Object>(prefix + mount.suffix + ".asset");
            }
            // The dispenser's own type only arms a seat named after no stock mount, and every seat here names one, so the
            // Scythe the stock asset map already holds serves every variant.
            var submunition = Load<Object>(Stock("MonoBehaviour/AAM2_info_PLACEHOLDER.asset"));
            var icon = ImportIcon();

            EditAsset(prefix + "_definition.asset", remap, so =>
            {
                Set(so, "jsonKey", variant.Key);
                Set(so, "unitName", variant.Name);
                Set(so, "description", variant.Description);
                Set(so, "length", Length);
                Set(so, "mass", Mass);
                Set(so, "radarSize", RadarSize);
                // The game prices a weapon from its missile's definition value, overwriting the info asset's cost on load.
                Set(so, "value", variant.Cost);
            });
            EditAsset(prefix + "_info.asset", remap, so =>
            {
                Set(so, "weaponName", variant.Name);
                Set(so, "shortName", variant.ShortName);
                Set(so, "description", variant.Description);
                Set(so, "targetRequirements.maxRange", Lrmc2Stats.CarrierRange(StockBurnTime("CruiseMissile1_PLACEHOLDER"), CruiseSpeed));
                if (variant.AntiAir)
                {
                    Set(so, "effectiveness.antiSurface", 0f);
                    Set(so, "effectiveness.antiAir", 1f);
                    Set(so, "targetRequirements.maxAltitude", 100000f);
                    Set(so, "targetRequirements.maxSpeed", 100000f);
                }
                Set(so, "maxSpeed", CruiseSpeed);
                so.FindProperty("weaponIcon").objectReferenceValue = icon;
            });
            foreach (var mount in Mounts)
                EditAsset(prefix + mount.suffix + ".asset", remap, so =>
                {
                    if (mount.bay != null || mount.suffix == ChimeraBay)
                    {
                        so.FindProperty("prefab").objectReferenceValue = Load<GameObject>(prefix + mount.suffix + ".prefab");
                        Set(so, "ammo", mount.suffix == ChimeraBay ? 2 : 1);
                    }
                    var ammo = so.FindProperty("ammo").intValue;
                    var emptyMass = mount.suffix == "_single" ? MountMass : 0f;
                    Set(so, "jsonKey", variant.Key + mount.suffix);
                    Set(so, "mountName", ammo == 1 ? variant.Name : variant.Name + " x" + ammo);
                    Set(so, "emptyMass", emptyMass);
                    Set(so, "mass", emptyMass + ammo * Mass);
                });
            EditPrefab(prefix + ".prefab", remap, root =>
            {
                root.name = Path.GetFileNameWithoutExtension(prefix);
                // The C450's flight round at the carrier's length; mass and thrust scale together.
                root.transform.localScale = new Vector3(Section, Section, 1) * (Length / StockLength);
                var model = ReplaceVisuals(root.transform, skin);
                var scale = root.transform.localScale;
                model.localScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
                var body = model.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
                model.localPosition = Vector3.back * (body.center.z / scale.z);
                PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                ReplaceCollider(root, root, FlightCollisionMesh(model));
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
                // The C450's 1,000 kg explosion effects carry their own shockwave, which a zero blast yield leaves live. The 10 kg
                // effects carry none.
                foreach (var (effect, stock) in new[] { ("airEffect", "explosion_10kg"), ("armorEffect", "explosion_10kg_armor"),
                    ("terrainEffect", "explosion_10kg_dusty"), ("underwaterEffect", "WaterSurfaceExplosion_10kg") })
                    so.FindProperty("warhead." + effect).objectReferenceValue = Load<GameObject>(Stock("GameObject/" + stock + "_PLACEHOLDER.prefab"));
                so.ApplyModifiedPropertiesWithoutUndo();
                AddSarhSeeker(root, missile);
                AddDispenser(root, missile, submunition, variant);
            });
            foreach (var mount in Mounts)
            {
                EditPrefab(prefix + mount.suffix + ".prefab", remap, root =>
                {
                    root.name = Path.GetFileNameWithoutExtension(prefix + mount.suffix);
                    if (mount.suffix == ChimeraBay)
                    {
                        FitChimeraBay(root.transform, skin);
                        return;
                    }
                    if (mount.bay is (float up, float forward))
                    {
                        var seats = root.transform.Cast<Transform>().Where(t => t.name.StartsWith("ASHM1", StringComparison.Ordinal)).ToList();
                        var (top, rotation) = Lrmc2FitCheck.StackTop(root.transform, seats);
                        foreach (var extra in seats.Skip(1))
                            Object.DestroyImmediate(extra.gameObject);
                        var bayModel = ReplaceVisuals(seats[0], skin);
                        var folded = Lrmc2FitCheck.FoldedEnvelope(bayModel.gameObject);
                        var bodyZ = bayModel.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds.center.z;
                        // The model sits where it sits in flight, so the carrier does not jump when the bay lets it go.
                        bayModel.localPosition = Vector3.back * bodyZ;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(bayModel);
                        var centre = top + new Vector3(0, up - folded.size.y * 0.5f, forward);
                        seats[0].localPosition = rotation * (centre - folded.center + Vector3.forward * bodyZ);
                        return;
                    }
                    var seat = root.transform.Find("ASHM1");
                    var round = seat.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var model = ReplaceVisuals(seat, skin);
                    var body = model.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
                    model.localPosition = ModelOffset(round, body);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                    // The plugin turns the drawn model over on a pylon, so its collision shape hangs from the model.
                    var hull = new GameObject("RazorCollision") { layer = seat.gameObject.layer };
                    hull.transform.SetParent(model, false);
                    ReplaceCollider(seat.gameObject, hull, HullMesh(model));
                    AddPylonAdapter(root.transform, seat.localPosition + model.localPosition, model);
                });
                AuthorHardpointOp(variant.Key, mount.suffix, mount.hardpoints);
            }
        }

        // The rack between a pylon and the lips of the upside-down carrier's wing pocket. It is stowed here, switched off, at
        // the station of an unshifted carrier; the plugin shows it on the pylons that carry one that way.
        private static void AddPylonAdapter(Transform mount, Vector3 station, Transform model)
        {
            var adapter = new GameObject("RazorPylonAdapter") { layer = mount.gameObject.layer };
            adapter.transform.SetParent(mount, false);
            adapter.transform.localPosition = station;
            var levels = Lrmc2ModelImport.AdapterMeshPaths.Select((path, level) =>
            {
                var part = new GameObject("RazorPylonAdapter_LOD" + level) { layer = adapter.layer };
                part.transform.SetParent(adapter.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = Load<Mesh>(path);
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = model.Find("Body").GetComponent<MeshRenderer>().sharedMaterial;
                return renderer;
            }).ToArray();
            var group = adapter.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.1f, new Renderer[] { levels[0] }), new LOD(0.03f, new Renderer[] { levels[1] }), new LOD(0f, new Renderer[] { levels[2] }) });
            group.RecalculateBounds();
            adapter.SetActive(false);
        }

        private static Mesh HullMesh(Transform model) => model.Find("Body/Body_LOD2").GetComponent<MeshFilter>().sharedMesh;

        // The stock round's capsule does not match the carrier: it is deeper than the body and stops short of both ends. The
        // convex hull of the body's coarsest mesh takes its place.
        private static void ReplaceCollider(GameObject from, GameObject to, Mesh hull)
        {
            var stock = from.GetComponents<Collider>().Single();
            var surface = stock.sharedMaterial;
            Object.DestroyImmediate(stock);
            var collider = to.AddComponent<MeshCollider>();
            collider.sharedMaterial = surface;
            collider.convex = true;
            collider.sharedMesh = hull;
        }

        // The flight round's collider has to sit on its scaled root, so its hull is the body's in the root's own space.
        private static Mesh FlightCollisionMesh(Transform model)
        {
            var hull = HullMesh(model);
            var toRoot = Matrix4x4.TRS(model.localPosition, model.localRotation, model.localScale);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FlightCollisionPath);
            if (!mesh)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, FlightCollisionPath);
            }
            mesh.Clear();
            mesh.name = Path.GetFileNameWithoutExtension(FlightCollisionPath);
            mesh.SetVertices(hull.vertices.Select(v => toRoot.MultiplyPoint3x4(v)).ToList());
            mesh.SetTriangles(hull.triangles, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static void FitChimeraBay(Transform rack, Material skin)
        {
            rack.localPosition = Vector3.zero;
            var seats = rack.Cast<Transform>().Where(t => t.name.StartsWith("ASHM1", StringComparison.Ordinal)).ToArray();
            var longRails = seats.Where(t => new SerializedObject(t.GetComponent("MountedMissile")).FindProperty("railLength").floatValue == 3f).ToArray();
            if (longRails.Length != 2)
                throw new InvalidDataException("The Chimera needs two 3 m rails to clear its open doors.");
            foreach (var extra in seats.Except(longRails))
                Object.DestroyImmediate(extra.gameObject);
            foreach (var seat in longRails)
            {
                var forward = seat == longRails[0];
                var model = ReplaceVisuals(seat, skin);
                model.localPosition = Vector3.back * model.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds.center.z;
                model.localRotation = Quaternion.Euler(0f, 0f, 22f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                seat.localRotation = Quaternion.Euler(forward ? -3f : 0f, 0f, 0f);
                seat.localPosition = forward ? new Vector3(0.082f, -0.21f, 2.67f) : new Vector3(0.082f, -0.31f, -2.43f);
            }
        }

        internal static Vector3 ModelOffset(Bounds round, Bounds body) =>
            new Vector3(0, round.max.y - body.max.y, round.center.z - body.center.z);

        private static Transform ReplaceVisuals(Transform parent, Material skin)
        {
            foreach (var mesh in parent.GetComponentsInChildren<MeshFilter>(true))
                mesh.sharedMesh = null;
            var prefab = Load<GameObject>(Lrmc2ModelImport.PrefabPath);
            var model = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, parent)).transform;
            if (skin != null)
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.sharedMaterial = skin;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
            return model;
        }

        // The Interloper material with the variant's own atlas in place of the Interloper's.
        private static Material SkinMaterial(Variant variant)
        {
            if (variant.Skin == null)
                return null;
            var texturePath = variant.Prefix + "_skin.png";
            File.Copy(Path.Combine(Lrmc2ModelImport.ExportFolder, variant.Skin), texturePath, true);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            Lrmc2ModelImport.KeepFullSize(texturePath);
            var source = Load<Material>(Lrmc2ModelImport.MaterialPath);
            var materialPath = variant.Prefix + "_skin.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.shader = source.shader;
            material.CopyPropertiesFromMaterial(source);
            material.SetTexture("_BaseMap", Load<Texture2D>(texturePath));
            EditorUtility.SetDirty(material);
            return material;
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

        private static void AddDispenser(GameObject root, Component missile, Object submunition, Variant variant)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SubmunitionDispenser")).FirstOrDefault(t => t != null)
                ?? throw new InvalidDataException("The game's SubmunitionDispenser type is not loaded.");
            var model = root.transform.Find(Path.GetFileNameWithoutExtension(Lrmc2ModelImport.PrefabPath));
            var shoes = model.GetComponentsInChildren<Transform>().Where(t => t.name == "ShoesR" || t.name == "ShoesL").ToArray();
            var seats = variant.Seats.Select(s =>
            {
                // The plugin spawns the missile whose mount key names the seat, so a seat's type is data, not code. Each seat
                // takes the model's marker for the round's aft end, moved forward along the round's axis for a tandem round,
                // and rides the nearest pusher shoe out of the bay.
                var pose = model.Find(s.marker);
                var seat = new GameObject(s.mountKey);
                seat.transform.SetPositionAndRotation(pose.position + pose.forward * s.forward, pose.rotation);
                var rail = shoes.OrderBy(shoe => Vector3.Distance(shoe.position, seat.transform.position)).First();
                // Blueprinter finds objects by path, so two rounds of one type on a rail need different parents.
                if (s.forward > 0f)
                {
                    var front = new GameObject("FrontRound").transform;
                    front.SetParent(rail, false);
                    rail = front;
                }
                seat.transform.SetParent(rail, true);
                return seat;
            }).ToArray();
            var so = new SerializedObject(root.AddComponent(type));
            so.FindProperty("missile").objectReferenceValue = missile;
            so.FindProperty("casings").arraySize = 0;
            var submunitions = so.FindProperty("submunitions");
            submunitions.arraySize = seats.Length;
            for (var i = 0; i < seats.Length; i++)
                submunitions.GetArrayElementAtIndex(i).objectReferenceValue = seats[i];
            so.FindProperty("submunitionType").objectReferenceValue = submunition;
            Set(so, "ejectSpeed", EjectSpeed);
            Set(so, "dispenseDistance", DispenseDistance);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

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
            // The game's Unity 6 renamed these fields, and this editor drops the names it does not know.
            var text = Regex.Replace(File.ReadAllText(source), @"m_audioClip: \{fileID: 0\}\r?\n  m_Resource:", "m_audioClip:")
                .Replace("m_LinearDamping:", "m_Drag:").Replace("m_AngularDamping:", "m_AngularDrag:");
            File.WriteAllText(target, text);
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

        // The carrier's own line art (art/source/razor/razor_icon.py), shared by every variant since they fly one airframe,
        // imported with the Eyeball-XL icon's settings since both share the stock icons' canvas.
        private static Sprite ImportIcon()
        {
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var path = ModFolder + "/baanish_lrmc2_icon.png";
            File.Copy(Path.Combine(workspace, "art", "source", "razor", "razor_icon.png"), path, true);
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

        private static void AuthorHardpointOp(string key, string suffix, (string aircraft, int[] sets)[] hardpoints)
        {
            var path = ModFolder + "/OpAddWeaponToHardpoint_" + key.Replace("baanish_", "") + (suffix == "_single" ? "" : suffix) + ".asset";
            var op = AssetDatabase.LoadMainAssetAtPath(path);
            if (op == null)
            {
                op = ScriptableObject.CreateInstance(Load<Object>(ArmoryHardpointOp).GetType());
                AssetDatabase.CreateAsset(op, path);
            }
            op.name = Path.GetFileNameWithoutExtension(path);
            var so = new SerializedObject(op);
            Set(so, "weaponJsonKey", key + suffix);
            hardpoints = hardpoints.Concat(ModdedAircraftMounts.For(key + suffix)).ToArray();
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
