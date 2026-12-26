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
    public static class KarambitAssetBuild
    {
        private const string ModFolder = "Assets/Blueprinter/Mods/baanish-armory/karambit";
        private const string Prefix = ModFolder + "/baanish_karambit";
        private const string WeaponName = "SAAM-18 Karambit";
        private const string Description = "Small missile for shooting down cruise missiles and other airborne targets. Flies toward the tracked target, then guides itself with its own active radar.";
        private const float Mass = 90f, Cost = 0.65f, MaxRange = 14816f;
        private const float BoosterThrust = 8772.262f, SustainerThrust = 3252.737f;
        private const float BoosterFuelMass = 8.772262f, SustainerFuelMass = 18.92f, SustainerBurnTime = 10.86f;
        // Added at every angle of the stock Scythe curve, so a burnt-out round loses speed like the stock AAM-36 Scimitar.
        private const float ExtraDrag = .011f, SupersonicDrag = .7f;
        private const float TurnRate = 10f, ManeuverGLimit = 12.5f;
        private const float LaunchPitchDegrees = 5f;
        private const float ExternalTandemGap = .02f;
        private const float ExternalBodyClearance = .01f;
        private const float DrumRadius = .5118f, DrumGap = .04f;
        private const float DoorDelay = .36f, IndexDelay = .46f, IndexSpeed = 600f;
        private static readonly Vector3 LengthScale = new Vector3(1f, 1f, 0.5f);
        private static readonly Quaternion LaunchRotation = Quaternion.Euler(LaunchPitchDegrees, 0, 0);

        private sealed class MountSpec
        {
            public readonly string key, stock;
            public readonly int rounds;
            public readonly bool internalMount;
            public bool rotary => stock == "AAM2x8";
            public readonly float emptyMass, drag, emptyDrag, rcs, emptyRcs;
            public readonly (string aircraft, int[] sets)[] hardpoints;

            public MountSpec(string key, string stock, int rounds, bool internalMount,
                float emptyMass, float drag, float emptyDrag, float rcs, float emptyRcs,
                params (string aircraft, int[] sets)[] hardpoints)
            {
                this.key = key;
                this.stock = stock;
                this.rounds = rounds;
                this.internalMount = internalMount;
                this.emptyMass = emptyMass;
                this.drag = drag;
                this.emptyDrag = emptyDrag;
                this.rcs = rcs;
                this.emptyRcs = emptyRcs;
                this.hardpoints = hardpoints;
            }
        }

        // Two half-length rounds occupy each stock Scythe lane. External empty mass,
        // drag and RCS scale per lane as an explicit prototype balance policy; see docs/DESIGN.md.
        private static readonly MountSpec[] Mounts =
        {
            new MountSpec("6_external", "AAM2_triple", 6, false, 225f, .675f, .3f, .09f, .045f,
                ("Fighter1", new[] { 2 })),
            new MountSpec("4_external", "AAM2_double", 4, false, 150f, .45f, .2f, .06f, .03f,
                ("SmallFighter1", new[] { 3 }), ("Multirole1", new[] { 4, 5 })),
            new MountSpec("2_external", "AAM2_single", 2, false, 75f, .225f, .1f, .03f, .015f,
                ("SmallFighter1", new[] { 3, 4 }), ("Multirole1", new[] { 4, 5 })),
            new MountSpec("4_internal", "AAM2_double_internal", 4, true, 0, 0, 0, 0, 0,
                ("Fighter1", new[] { 1 })),
            new MountSpec("2_internal", "AAM2_single_internal", 2, true, 0, 0, 0, 0, 0,
                ("SmallFighter1", new[] { 1, 2 }), ("UCAV1", new[] { 0 })),
            new MountSpec("6_internal", "AAM2_triple_internal", 6, true, 0, 0, 0, 0, 0,
                ("Multirole1", new[] { 1, 2 })),
            new MountSpec("16_internal", "AAM2x8", 16, true, 0, 0, 0, 0, 0,
                ("FastBomber1", new[] { 0, 1 })),
            // The Q-4D's IRM-S2 bay seat is too short for a tandem pair, so it takes one Karambit.
            new MountSpec("1_internal", "AAM3_single_internal", 1, true, 0, 0, 0, 0, 0,
                ("UCAV1", new[] { 1 })),
        };

        // Q-4D (Suppression): the game's own airdropped Q-4D (A2A) with six Karambits, four in its main bay and two in its
        // IRM-S2 bay, carried in the Mercator's drop bays. Like the stock drone it is priced as the Q-4D alone.
        private const string DroneKey = "baanish_ucav1_karambit6", DroneName = "Q-4D (Suppression)";
        private const string DroneDescription = "Small combat drone in airdrop configuration, with six SAAM-18 Karambits to make hostile aircraft defend.";
        private static readonly (string aircraft, int[] sets)[] DroneHardpoints = { ("CargoJet1", new[] { 1, 2 }) }; // C-75 Mercator: Forward and Rear Drop Bays
        private static string DronePath => ModFolder + "/" + DroneKey;

        [Serializable] private sealed class EncyclopediaPayload { public AssetRef[] entries; }
        [Serializable] private sealed class HardpointPayload { public string weaponJsonKey; }
        [Serializable] private sealed class ModelSubmesh { public int[] indices; }
        [Serializable] private sealed class Model
        {
            public float[] vertices, normals, uv;
            public ModelSubmesh[] submeshes;
        }
        private static string Stock(string relative) => BlueprinterSettings.GameAssetRootFolder + "/" + relative;
        private static string MountPath(MountSpec mount) => Prefix + "_" + mount.key;
        // Two Karambits per stock Scythe lane, or one in a shorter stock seat.
        private static bool Tandem(MountSpec mount) => !mount.stock.StartsWith("AAM3_", StringComparison.Ordinal);
        private static string StockRound(MountSpec mount) => Tandem(mount) ? "AAM2" : "AAM3";

        [MenuItem("Baanish Armory/Author SAAM-18 Karambit prototype")]
        public static void Author()
        {
            GameAssetSetup.InitializeGameTasks();
            BlueprinterAssets.EnsureFolder(ModFolder);
            var stockInfo = new SerializedObject(Load<Object>(Stock("MonoBehaviour/AAM2_info_PLACEHOLDER.asset")));
            if (stockInfo.FindProperty("weaponName").stringValue != "AAM-29 Scythe")
                throw new InvalidDataException("The Karambit source must be the stock AAM-29 Scythe.");

            RefreshCopy("GameObject/AAM2_PLACEHOLDER.prefab", Prefix + ".prefab");
            RefreshCopy("MonoBehaviour/AAM2_PLACEHOLDER.asset", Prefix + "_definition.asset");
            RefreshCopy("MonoBehaviour/AAM2_info_PLACEHOLDER.asset", Prefix + "_info.asset");
            var shortMesh = AuthorMesh();
            var bodyMaterial = ArmoryArt.AuthorBaked(Path.Combine(ArmoryArt.Workspace, ".local", "karambit-art"), "karambit", Prefix + "_paint.mat");
            ArmoryArt.AuthorLaneRail();
            AuthorIcon();
            var remap = RoundRemap();
            EditAsset(Prefix + "_definition.asset", remap, so =>
            {
                Set(so, "jsonKey", "baanish_karambit");
                Set(so, "unitName", WeaponName);
                Set(so, "description", Description);
                Set(so, "length", shortMesh.bounds.size.z);
                Set(so, "value", Cost);
                Set(so, "mass", Mass);
            });
            EditAsset(Prefix + "_info.asset", remap, so =>
            {
                Set(so, "weaponName", WeaponName);
                Set(so, "shortName", "SAAM-18");
                Set(so, "description", Description);
                Set(so, "targetRequirements.maxRange", MaxRange);
                Set(so, "costPerRound", Cost);
                Set(so, "massPerRound", Mass);
            });
            EditPrefab(Prefix + ".prefab", remap, root =>
            {
                root.GetComponent<MeshRenderer>().sharedMaterials = new[] { bodyMaterial };
                // Bake the mesh scale; keeping the root at unit scale also keeps
                // multiplayer spawns correct when stock SendScale is disabled.
                var positions = root.GetComponentsInChildren<Transform>(true).Where(t => t != root.transform)
                    .Select(t => (transform: t, position: root.transform.InverseTransformPoint(t.position))).ToArray();
                foreach (var entry in positions)
                    entry.transform.position = root.transform.TransformPoint(Vector3.Scale(entry.position, LengthScale));
                ShortenColliders(root);
                foreach (var component in Components(root))
                {
                    var so = new SerializedObject(component);
                    if (component.GetType().FullName == "Missile")
                    {
                        if (so.FindProperty("motors").arraySize != 2)
                            throw new InvalidDataException("Expected the Scythe's two-stage motor.");
                        Set(so, "mass", Mass);
                        Set(so, "motors.Array.data[0].thrust", BoosterThrust);
                        Set(so, "motors.Array.data[0].burnTime", 2f);
                        Set(so, "motors.Array.data[1].thrust", SustainerThrust);
                        Set(so, "motors.Array.data[1].burnTime", SustainerBurnTime);
                        Set(so, "motors.Array.data[0].fuelMass", BoosterFuelMass);
                        Set(so, "motors.Array.data[1].fuelMass", SustainerFuelMass);
                        Set(so, "finArea", .15f);
                        Set(so, "supersonicDrag", SupersonicDrag);
                        var dragCurve = so.FindProperty("dragCurve");
                        dragCurve.animationCurveValue = new AnimationCurve(RaisedDrag(dragCurve.animationCurveValue.keys));
                        Set(so, "maxTurnRate", TurnRate);
                        Set(so, "gLimit", ManeuverGLimit);
                        Set(so, "blastYield", 8f);
                    }
                    else if (component.GetType().FullName == "ARHSeeker")
                    {
                        Set(so, "loftAmount", 0f);
                        Set(so, "jamTolerance", .6f);
                        Set(so, "homeOnJam", false);
                        Set(so, "jinkEvasion.amount", 0f);
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                root.GetComponent<Rigidbody>().mass = Mass;
            });
            AuthorMounts();
        }

        private static Keyframe[] RaisedDrag(Keyframe[] stock)
        {
            for (var i = 0; i < stock.Length; i++) stock[i].value += ExtraDrag;
            return stock;
        }

        // The stock Scythe and IRM-S2 rounds and their records, mapped to the authored Karambit round.
        private static Dictionary<Object, Object> RoundRemap()
        {
            var remap = new Dictionary<Object, Object>
            {
                [Load<Sprite>(Stock("Sprite/weaponIcon_AAM2_PLACEHOLDER.asset"))] = Load<Sprite>(Prefix + "_icon.png"),
            };
            foreach (var round in new[] { "AAM2", "AAM3" })
            {
                remap[Load<GameObject>(Stock("GameObject/" + round + "_PLACEHOLDER.prefab"))] = Load<GameObject>(Prefix + ".prefab");
                remap[Load<Object>(Stock("MonoBehaviour/" + round + "_PLACEHOLDER.asset"))] = Load<Object>(Prefix + "_definition.asset");
                remap[Load<Object>(Stock("MonoBehaviour/" + round + "_info_PLACEHOLDER.asset"))] = Load<Object>(Prefix + "_info.asset");
                remap[Load<Mesh>(Stock("Mesh/" + round + "_PLACEHOLDER.asset"))] = Load<Mesh>(Prefix + "_mesh.asset");
            }
            return remap;
        }

        // Re-runnable on the authored round, so the mounts change without rebuilding the round's art.
        [MenuItem("Baanish Armory/Author SAAM-18 Karambit mounts")]
        public static void AuthorMounts()
        {
            GameAssetSetup.InitializeGameTasks();
            foreach (var mount in Mounts)
            {
                RefreshCopy("GameObject/" + mount.stock + "_PLACEHOLDER.prefab", MountPath(mount) + ".prefab");
                RefreshCopy("MonoBehaviour/" + mount.stock + "_PLACEHOLDER.asset", MountPath(mount) + ".asset");
            }
            var remap = RoundRemap();
            foreach (var mount in Mounts)
            {
                remap[Load<GameObject>(Stock("GameObject/" + mount.stock + "_PLACEHOLDER.prefab"))] = Load<GameObject>(MountPath(mount) + ".prefab");
                remap[Load<Object>(Stock("MonoBehaviour/" + mount.stock + "_PLACEHOLDER.asset"))] = Load<Object>(MountPath(mount) + ".asset");
            }
            foreach (var mount in Mounts)
            {
                EditAsset(MountPath(mount) + ".asset", remap, so =>
                {
                    Set(so, "jsonKey", "baanish_karambit_" + mount.key);
                    Set(so, "mountName", mount.rounds == 1 ? WeaponName : WeaponName + " x" + mount.rounds);
                    Set(so, "ammo", mount.rounds);
                    Set(so, "emptyMass", mount.emptyMass);
                    Set(so, "mass", mount.emptyMass + mount.rounds * Mass);
                    Set(so, "drag", mount.drag);
                    Set(so, "emptyDrag", mount.emptyDrag);
                    Set(so, "RCS", mount.rcs);
                    Set(so, "emptyRCS", mount.emptyRcs);
                });
                EditPrefab(MountPath(mount) + ".prefab", remap, root => AuthorSeats(root, mount));
                AuthorHardpointOp("baanish_karambit_" + mount.key, mount.hardpoints);
            }
            AuthorDrone(remap);
            AssetDatabase.SaveAssets();
            if (!PrefabHashWriter.Write(new[] { Prefix + ".prefab", DronePath + ".prefab" }.Concat(Mounts.Select(m => MountPath(m) + ".prefab")).ToArray()))
                throw new InvalidDataException("Blueprinter could not write the Karambit prefab hashes.");
            Validate();
            Debug.Log("[BaanishArmory] Authored SAAM-18 Karambit prototype assets.");
        }

        // The Karambit ships inside the baanish-armory bundle, so PrototypeBuild hands it the combined manifest.
        internal static void ValidateBuild(PatchManifest manifest, string output)
        {
            ValidateManifest(manifest);
            File.WriteAllText(Path.Combine(output, "asset-validation.txt"),
                "SAAM-18 Karambit: reference-shaped 1.814801 m missile, 120 mm body, long strakes and compact tail fins.\n" +
                "90 kg wet, 62.31 kg dry; motors 8772.262 N/2 s and 3252.737 N/10.86 s.\n" +
                "Fuel 8.772262 kg booster and 18.92 kg sustainer; exhaust speeds 2000/1867.057 m/s.\n" +
                "Ideal stage delta-v 205 and 495 m/s; total 700 m/s.\n" +
                "Stock lift curve; stock drag curve raised by .011; supersonic drag .7; no motor speed cutoff.\n" +
                "Fin .15; turn 10; g 12.5; blast 8; price .65 million; nominal range 14816 m.\n" +
                "Revoker 20; Vortex 20; Ifrit 28; AB-4 32. Internal drag/RCS zero.\n" +
                "Every physical seat matches ammo and uses the authored missile info.\n" +
                "Every neutral mounted launch axis is 5 degrees nose-down.\n" +
                "External tandem lanes slope 5 degrees beneath one shared beam at the native aircraft pylon.\n" +
                "External missile meshes clear the hardpoint plane by 10 mm; neutral internal asset centers are unchanged.\n" +
                "Mounted body capsules clear each other before and after aircraft-relative pitch correction.\n" +
                "AB-4 drums index one lane after each pair clears the rail. Stock bay doors retained.\n" +
                "Flight profile/seeker supplied by runtime plugin.\n");
        }

        private static Mesh AuthorMesh()
        {
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var model = JsonUtility.FromJson<Model>(File.ReadAllText(Path.Combine(workspace, ".local", "karambit-art", "karambit.json")));
            var count = model.vertices.Length / 3;
            if (count < 100 || model.vertices.Length % 3 != 0 || model.normals.Length != count * 3 ||
                model.uv.Length != count * 2 || model.submeshes.Length != 1)
                throw new InvalidDataException("Invalid generated Karambit mesh.");
            var mesh = new Mesh { name = "baanish_karambit_mesh" };
            mesh.SetVertices(Enumerable.Range(0, count).Select(i => new Vector3(model.vertices[i * 3], model.vertices[i * 3 + 1], model.vertices[i * 3 + 2])).ToList());
            mesh.SetNormals(Enumerable.Range(0, count).Select(i => new Vector3(model.normals[i * 3], model.normals[i * 3 + 1], model.normals[i * 3 + 2])).ToList());
            mesh.SetUVs(0, Enumerable.Range(0, count).Select(i => new Vector2(model.uv[i * 2], model.uv[i * 2 + 1])).ToList());
            mesh.subMeshCount = model.submeshes.Length;
            for (var i = 0; i < model.submeshes.Length; i++)
                mesh.SetTriangles(model.submeshes[i].indices, i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return SaveMesh(mesh, Prefix + "_mesh.asset");
        }

        private static Sprite AuthorIcon()
        {
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var path = Prefix + "_icon.png";
            File.Copy(Path.Combine(workspace, ".local", "karambit-art", "karambit-icon.png"), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return Load<Sprite>(path);
        }

        private static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
                AssetDatabase.CreateAsset(mesh, path);
            else
            {
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
                EditorUtility.SetDirty(mesh);
            }
            return mesh;
        }

        // The stock Q-4D (A2A) drone mount with the Karambit mounts in its loadout, which the mount remap already maps from the
        // stock Scythe and IRM-S2 bay mounts. Its MountedUnit still deploys the stock Q-4D.
        private static void AuthorDrone(Dictionary<Object, Object> remap)
        {
            var stockMount = Load<Object>(Stock("MonoBehaviour/UCAV1_internal_A2A_PLACEHOLDER.asset"));
            var stockInfo = new SerializedObject(stockMount).FindProperty("info").objectReferenceValue;
            RefreshCopy("GameObject/UCAV1_internal_A2A_PLACEHOLDER.prefab", DronePath + ".prefab");
            RefreshCopy("MonoBehaviour/UCAV1_internal_A2A_PLACEHOLDER.asset", DronePath + ".asset");
            File.Copy(AssetDatabase.GetAssetPath(stockInfo), DronePath + "_info.asset", true);
            AssetDatabase.ImportAsset(DronePath + "_info.asset", ImportAssetOptions.ForceSynchronousImport);
            remap = new Dictionary<Object, Object>(remap)
            {
                [Load<GameObject>(Stock("GameObject/UCAV1_internal_A2A_PLACEHOLDER.prefab"))] = Load<GameObject>(DronePath + ".prefab"),
                [stockMount] = Load<Object>(DronePath + ".asset"),
                [stockInfo] = Load<Object>(DronePath + "_info.asset"),
            };
            EditAsset(DronePath + "_info.asset", remap, so =>
            {
                Set(so, "weaponName", DroneName);
                Set(so, "shortName", DroneName);
                Set(so, "description", DroneDescription);
            });
            EditAsset(DronePath + ".asset", remap, so =>
            {
                Set(so, "jsonKey", DroneKey);
                Set(so, "mountName", DroneName);
            });
            EditPrefab(DronePath + ".prefab", remap, root => { });
            AuthorHardpointOp(DroneKey, DroneHardpoints);
        }

        private static void AuthorSeats(GameObject root, MountSpec mount)
        {
            var seats = Components(root).Where(c => c.GetType().FullName == "MountedMissile").ToArray();
            if (seats.Length * (Tandem(mount) ? 2 : 1) != mount.rounds)
                throw new InvalidDataException("Unexpected stock seat count for " + mount.stock);
            var stockMesh = Load<Mesh>(Stock("Mesh/AAM2_PLACEHOLDER.asset"));
            if (mount.rotary)
                AuthorDrum(root, seats);
            for (var i = 0; i < seats.Length; i++)
            {
                var front = seats[i];
                front.GetComponent<MeshRenderer>().sharedMaterials = new[]
                {
                    Load<Material>(Prefix + "_paint.mat"),
                };
                var transform = front.transform;
                if (!Tandem(mount))
                {
                    var center = SingleSeatCenter(root.transform, transform, mount);
                    ShortenColliders(front.gameObject);
                    front.name = "karambit_lane" + (i + 1);
                    transform.position = center;
                    ConfigureSeat(front, mount, true);
                    continue;
                }
                var mountedRotation = mount.internalMount ? transform.rotation : root.transform.rotation * LaunchRotation;
                var frontCenter = SeatCenter(root.transform, transform, mount, stockMesh, true);
                var rearCenter = SeatCenter(root.transform, transform, mount, stockMesh, false);
                ShortenColliders(front.gameObject);
                var rear = Object.Instantiate(front.gameObject, transform.parent, false);
                front.name = "karambit_lane" + (i + 1) + "_front";
                rear.name = "karambit_lane" + (i + 1) + "_rear";
                transform.position = frontCenter;
                rear.transform.position = rearCenter;
                transform.rotation = mountedRotation;
                rear.transform.rotation = mountedRotation;
                ConfigureSeat(front, mount, true);
                ConfigureSeat(Components(rear).Single(c => c.GetType().FullName == "MountedMissile"), mount, false);
            }
            if (!mount.internalMount)
                AuthorExternalRack(root, mount);
            RenameDuplicateChildren(root.transform);
            foreach (var lod in root.GetComponentsInChildren<LODGroup>(true))
            {
                var renderers = mount.internalMount
                    ? lod.GetComponentsInChildren<Renderer>(true)
                    : root.GetComponentsInChildren<Renderer>(true);
                var levels = lod.GetLODs();
                for (var i = 0; i < levels.Length; i++) levels[i].renderers = renderers;
                lod.SetLODs(levels);
                lod.RecalculateBounds();
            }
        }

        private static Vector3 SeatCenter(Transform root, Transform source, MountSpec mount, Mesh stockMesh, bool front)
        {
            if (mount.rotary)
                return root.position - source.up * DrumRadius + source.forward *
                    ((stockMesh.bounds.size.z * .25f + DrumGap * .5f) * (front ? 1 : -1) - stockMesh.bounds.center.z * .5f);
            var separation = stockMesh.bounds.size.z * .25f + (mount.internalMount ? 0 : ExternalTandemGap * .5f);
            var offset = stockMesh.bounds.center.z * .5f + separation * (front ? 1 : -1);
            var vector = root.InverseTransformVector(source.TransformVector(new Vector3(0, 0, offset)));
            if (!mount.internalMount)
                vector = LaunchRotation * (Vector3.forward * separation * (front ? 1 : -1) - GetMissileCenterOfMass());
            var anchor = root.InverseTransformPoint(source.position);
            if (!mount.internalMount)
            {
                anchor.y = Mathf.Min(anchor.y, -Load<Mesh>(Prefix + "_mesh.asset").bounds.max.y -
                    ExternalBodyClearance - ExternalLaneDrop(stockMesh));
                anchor.z = 0;
            }
            return root.TransformPoint(anchor + vector);
        }

        // A lone Karambit sits centred where the stock round it replaces was centred, on the stock seat's axis.
        private static Vector3 SingleSeatCenter(Transform root, Transform source, MountSpec mount)
        {
            var offset = Load<Mesh>(Stock("Mesh/" + StockRound(mount) + "_PLACEHOLDER.asset")).bounds.center.z - Load<Mesh>(Prefix + "_mesh.asset").bounds.center.z;
            return root.TransformPoint(root.InverseTransformPoint(source.position) + root.InverseTransformVector(source.TransformVector(new Vector3(0, 0, offset))));
        }

        private static Vector3 GetMissileCenterOfMass()
        {
            var missile = Load<GameObject>(Prefix + ".prefab");
            var capsule = missile.GetComponent<CapsuleCollider>();
            var solidColliders = missile.GetComponentsInChildren<Collider>(true).Where(collider => !collider.isTrigger).ToArray();
            // Automatic mass distribution is defined by the sole solid capsule, including its root offset.
            if (capsule == null || solidColliders.Length != 1 || solidColliders[0] != capsule ||
                !new SerializedObject(missile.GetComponent<Rigidbody>()).FindProperty("m_ImplicitCom").boolValue)
                throw new InvalidDataException("Karambit attachment balance requires automatic center of mass from its sole solid capsule.");
            return capsule.center;
        }

        private static float ExternalLaneDrop(Mesh stockMesh)
        {
            var mesh = Load<Mesh>(Prefix + "_mesh.asset");
            var rearOffset = -GetMissileCenterOfMass() - Vector3.forward * (stockMesh.bounds.size.z * .25f + ExternalTandemGap * .5f);
            return Mathf.Max(0, mesh.vertices.Max(vertex =>
                (LaunchRotation * (vertex + rearOffset)).y) - mesh.bounds.max.y);
        }

        private static void AuthorDrum(GameObject root, Component[] seats)
        {
            Object.DestroyImmediate(root.GetComponent<MeshFilter>());
            Object.DestroyImmediate(root.transform.Find("axle1").gameObject);
            var drum = seats[0].transform.parent;
            drum.name = "drum";
            drum.localScale = Vector3.one;
            drum.localPosition = Vector3.zero;
            var rail = Load<Mesh>(ArmoryArt.RailMesh);
            var paint = Load<Material>(ArmoryArt.RailMaterial);
            var railRadius = DrumRadius - .06f + rail.bounds.min.y;
            var hubRadius = railRadius - rail.bounds.max.y;
            var corner = hubRadius * Mathf.Tan(Mathf.PI / 8);
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            for (var i = 0; i < seats.Length; i++)
            {
                var seat = seats[i].transform;
                seat.localScale = Vector3.one;
                var lane = new GameObject("rail" + (i + 1)).transform;
                lane.SetParent(drum, false);
                lane.localRotation = seat.localRotation;
                lane.localPosition = lane.localRotation * new Vector3(0, -railRadius, -rail.bounds.center.z);
                lane.gameObject.AddComponent<MeshFilter>().sharedMesh = rail;
                lane.gameObject.AddComponent<MeshRenderer>().sharedMaterial = paint;

                var left = lane.localRotation * new Vector3(-corner, -hubRadius, 0);
                var right = lane.localRotation * new Vector3(corner, -hubRadius, 0);
                var end = Vector3.forward * 1.08f;
                var n = vertices.Count;
                vertices.AddRange(new[] { left - end, right - end, right + end, left + end,
                    -end, right - end, left - end, end, left + end, right + end });
                indices.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3, n + 4, n + 5, n + 6, n + 7, n + 8, n + 9 });
            }
            var hub = new Mesh { name = "baanish_karambit_drum_mesh" };
            hub.SetVertices(vertices);
            hub.SetTriangles(indices, 0);
            hub.uv = vertices.Select(p => new Vector2(.02f + p.x * .04f, .02f + (p.z + p.y) * .01f)).ToArray();
            hub.RecalculateNormals();
            hub.RecalculateTangents();
            drum.GetComponent<MeshFilter>().sharedMesh = SaveMesh(hub, Prefix + "_drum_mesh.asset");
            drum.GetComponent<MeshRenderer>().sharedMaterials = new[] { paint };
        }

        private static void AuthorExternalRack(GameObject root, MountSpec mount)
        {
            // The game rack's twin adapter stays as it is. Each of its rails becomes the Armory's lane rail, fitted below
            // to the two half-length rounds on that lane; the lane rail is drawn in the game rail's frame for that fit.
            var stockRail = Load<Mesh>(Stock("Mesh/launchpylon1_PLACEHOLDER.asset"));
            var stock = Load<Mesh>(ArmoryArt.RailMesh);
            var paint = Load<Material>(ArmoryArt.RailMaterial);
            var rails = root.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.sharedMesh == stockRail).ToArray();
            Object.DestroyImmediate(root.GetComponent<MeshFilter>());
            var radians = LaunchPitchDegrees * Mathf.Deg2Rad;
            var massCenter = GetMissileCenterOfMass();
            Mesh mesh = null;
            for (var laneIndex = 0; laneIndex < rails.Length; laneIndex++)
            {
                var rail = rails[laneIndex];
                if (mount.stock == "AAM2_triple") mesh = null;
                if (mesh == null)
                {
                    var laneSeats = Components(mount.stock == "AAM2_triple" ? root : rail.gameObject)
                        .Where(component => component.GetType().FullName == "MountedMissile");
                    if (mount.stock == "AAM2_triple")
                    {
                        // Stock triple seats are root siblings; retaining that
                        // placement avoids shear from the rolled, nonuniform rails.
                        var front = laneSeats.Where(seat => seat.name.EndsWith("_front"))
                            .OrderBy(seat => Vector2.Distance(seat.transform.position, rail.transform.position)).First();
                        laneSeats = laneSeats.Where(seat => seat == front || seat.name == front.name.Replace("_front", "_rear"));
                    }
                    var centers = laneSeats
                        .Select(seat => root.transform.InverseTransformPoint(seat.transform.TransformPoint(massCenter))).ToArray();
                    if (centers.Length != 2)
                        throw new InvalidDataException("Each external rail must support exactly two Karambits: " + mount.key);
                    var rearZ = centers.Min(point => point.z);
                    var frontZ = centers.Max(point => point.z);
                    var lane = centers.Aggregate(Vector3.zero, (sum, point) => sum + point) / centers.Length;
                    var nativeVertices = stock.vertices;
                    var triangles = stock.triangles;
                    var normal = root.transform.InverseTransformDirection(rail.transform.up).normalized;
                    var floors = new Dictionary<float, float>();
                    mesh = Object.Instantiate(stock);
                    mesh.name = "baanish_karambit_" + mount.key + "_pylon_mesh";
                    mesh.vertices = nativeVertices.Select(vertex =>
                    {
                        if (!floors.TryGetValue(vertex.z, out var floor))
                        {
                            MeshVerticalSpan(nativeVertices, triangles, 0,
                                Mathf.Clamp(vertex.z, stock.bounds.min.z + .000001f, stock.bounds.max.z - .000001f), out floor, out _);
                            floors.Add(vertex.z, floor);
                        }
                        var native = root.transform.InverseTransformPoint(rail.transform.TransformPoint(vertex));
                        var nativeBottom = root.transform.InverseTransformPoint(rail.transform.TransformPoint(new Vector3(0, floor, vertex.z))).y;
                        // The lane rail's housing and launch rail (below Y 0) move down onto the rounds whole; only
                        // the web above them, up to the hardpoint plane, takes up the drop.
                        var weight = Mathf.Clamp01(vertex.y / stock.bounds.max.y);
                        native.z = Mathf.Lerp(rearZ, frontZ, Mathf.InverseLerp(stock.bounds.min.z, stock.bounds.max.z, vertex.z));
                        if (mount.stock == "AAM2_triple")
                        {
                            var contact = lane - Vector3.up * (Mathf.Tan(radians) * native.z) +
                                normal * (.056f / Mathf.Sqrt(1 - normal.y * normal.y * Mathf.Sin(radians) * Mathf.Sin(radians)));
                            var underside = root.transform.InverseTransformPoint(rail.transform.TransformPoint(new Vector3(0, floor, vertex.z)));
                            var correction = contact - underside;
                            correction.z = 0;
                            native += correction * (1 - weight);
                        }
                        else
                        {
                            var bottom = lane.y + .056f / Mathf.Cos(radians) - Mathf.Tan(radians) * native.z;
                            native.y = Mathf.Min(0, Mathf.Min(0, native.y) + (bottom - nativeBottom) * (1 - weight));
                        }
                        return rail.transform.InverseTransformPoint(root.transform.TransformPoint(native));
                    }).ToArray();
                    // The fit moves and stretches the rail without turning or squeezing it, so the baked normals hold.
                    mesh.RecalculateBounds();
                    mesh.RecalculateTangents();
                    mesh = SaveMesh(mesh, ExternalRailMeshPath(mount, laneIndex));
                }
                rail.sharedMesh = mesh;
                rail.GetComponent<MeshRenderer>().sharedMaterials = new[] { paint };
                foreach (var collider in rail.GetComponents<Collider>()) Object.DestroyImmediate(collider);
                var convex = rail.gameObject.AddComponent<MeshCollider>();
                convex.sharedMesh = mesh;
                convex.convex = true;
            }
        }

        private static string ExternalRailMeshPath(MountSpec mount, int laneIndex) =>
            MountPath(mount) + (mount.stock == "AAM2_triple" ? "_pylon_lane" + (laneIndex + 1) : "_pylon") + "_mesh.asset";

        // Stock sorts a station's seats by priority before distance from the centreline.
        // Front rounds fire before the tandem rounds behind them, so an external missile
        // never launches through a loaded forward round, and bay seats sit in a later
        // tier so every rack round fires before the bay opens.
        private static int SeatPriority(MountSpec mount, bool front, int stockPriority) => mount.rotary
            ? 20 + 2 * stockPriority + (front ? 0 : 1)
            : (mount.internalMount ? 20 : 0) + (front ? 0 : 10);

        private static void ConfigureSeat(Component seat, MountSpec mount, bool front)
        {
            var so = new SerializedObject(seat);
            Set(so, "priority", SeatPriority(mount, front, so.FindProperty("priority").intValue));
            if (mount.rotary)
            {
                Set(so, "railDelay", DoorDelay);
                if (front)
                    so.FindProperty("rotaryTransform").objectReferenceValue = null;
                else
                {
                    Set(so, "rotaryDelay", IndexDelay);
                    Set(so, "rotarySpeed", IndexSpeed);
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ShortenColliders(GameObject root)
        {
            foreach (var box in root.GetComponentsInChildren<BoxCollider>(true))
            {
                box.center = Vector3.Scale(box.center, LengthScale);
                box.size = Vector3.Scale(box.size, LengthScale);
            }
            foreach (var capsule in root.GetComponentsInChildren<CapsuleCollider>(true))
            {
                if (capsule.direction != 2)
                    throw new InvalidDataException("Expected a longitudinal Scythe capsule.");
                var mesh = Load<Mesh>(Prefix + "_mesh.asset");
                capsule.center = mesh.bounds.center;
                capsule.height = mesh.bounds.size.z;
                capsule.radius = .06f;
            }
        }

        private static void RenameDuplicateChildren(Transform root)
        {
            var names = new HashSet<string>();
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (!names.Add(child.name))
                {
                    child.name += "_" + i;
                    if (!names.Add(child.name))
                        throw new InvalidDataException("Ambiguous mount hierarchy: " + child.name);
                }
                RenameDuplicateChildren(child);
            }
        }

        private static void AuthorHardpointOp(string key, (string aircraft, int[] sets)[] hardpoints)
        {
            var path = ModFolder + "/OpAddWeaponToHardpoint_" + key.Replace("baanish_karambit_", "") + ".asset";
            var op = AssetDatabase.LoadAssetAtPath<OpAddWeaponToHardpoint>(path);
            if (op == null)
            {
                op = ScriptableObject.CreateInstance<OpAddWeaponToHardpoint>();
                AssetDatabase.CreateAsset(op, path);
            }
            op.weaponJsonKey = key;
            op.aircraft = hardpoints.Concat(ModdedAircraftMounts.For(op.weaponJsonKey)).Select(h => new OpAddWeaponToHardpoint.AircraftTarget
            {
                aircraftJsonKey = h.aircraft,
                hardpointIndices = h.sets.ToList(),
            }).ToList();
            EditorUtility.SetDirty(op);
        }

        internal static void Validate()
        {
            var stockMesh = Load<Mesh>(Stock("Mesh/AAM2_PLACEHOLDER.asset"));
            var mesh = Load<Mesh>(Prefix + "_mesh.asset");
            if (Mathf.Abs(mesh.bounds.size.z - stockMesh.bounds.size.z * .5f) > .00001f ||
                Mathf.Abs(mesh.bounds.center.z - stockMesh.bounds.center.z * .5f) > .00001f ||
                mesh.bounds.size.x > stockMesh.bounds.size.x || mesh.bounds.size.y > stockMesh.bounds.size.y || mesh.subMeshCount != 1)
                throw new InvalidDataException("Reference-shaped Karambit must retain its half-Scythe length and fit the stock carriage envelope.");
            var bodyMaterial = Load<Material>(Prefix + "_paint.mat");
            var missileRenderer = Load<GameObject>(Prefix + ".prefab").GetComponent<MeshRenderer>();
            if (!missileRenderer.sharedMaterials.SequenceEqual(new[] { bodyMaterial }) || !ArmoryArt.IsOwnArt(missileRenderer) ||
                new SerializedObject(Load<Object>(Prefix + "_info.asset")).FindProperty("weaponIcon").objectReferenceValue != Load<Sprite>(Prefix + "_icon.png"))
                throw new InvalidDataException("Karambit must draw its own mesh and baked paint with the matching authored silhouette.");
            RequireFloat(new SerializedObject(Load<Object>(Prefix + "_info.asset")), "targetRequirements.maxRange", MaxRange);
            RequireFloat(new SerializedObject(Load<Object>(Prefix + "_info.asset")), "massPerRound", Mass);
            RequireFloat(new SerializedObject(Load<Object>(Prefix + "_info.asset")), "costPerRound", Cost);
            RequireFloat(new SerializedObject(Load<Object>(Prefix + "_definition.asset")), "mass", Mass);
            var missile = Components(Load<GameObject>(Prefix + ".prefab")).Single(c => c.GetType().FullName == "Missile");
            RequireFloat(new SerializedObject(missile.GetComponent<Rigidbody>()), "m_Mass", Mass);
            var so = new SerializedObject(missile);
            foreach (var value in new[]
            {
                ("mass", Mass), ("finArea", .15f), ("supersonicDrag", SupersonicDrag), ("maxTurnRate", TurnRate), ("gLimit", ManeuverGLimit), ("blastYield", 8f),
                ("motors.Array.data[0].thrust", BoosterThrust), ("motors.Array.data[0].burnTime", 2f),
                ("motors.Array.data[1].thrust", SustainerThrust), ("motors.Array.data[1].burnTime", SustainerBurnTime),
                ("motors.Array.data[0].fuelMass", BoosterFuelMass), ("motors.Array.data[1].fuelMass", SustainerFuelMass),
            }) RequireFloat(so, value.Item1, value.Item2);
            var stockMissile = Components(Load<GameObject>(Stock("GameObject/AAM2_PLACEHOLDER.prefab"))).Single(c => c.GetType().FullName == "Missile");
            var expectedDrag = RaisedDrag(new SerializedObject(stockMissile).FindProperty("dragCurve").animationCurveValue.keys);
            var authoredDrag = so.FindProperty("dragCurve").animationCurveValue.keys;
            bool Near(float a, float b) => Mathf.Abs(a - b) < .0001f;
            if (authoredDrag.Length != expectedDrag.Length || authoredDrag.Where((key, i) => !Near(key.time, expectedDrag[i].time) || !Near(key.value, expectedDrag[i].value) ||
                    !Near(key.inTangent, expectedDrag[i].inTangent) || !Near(key.outTangent, expectedDrag[i].outTangent)).Any())
                throw new InvalidDataException("Karambit's drag curve must sit " + ExtraDrag + " above the stock Scythe's.");
            // Stage delta-v of 205/495 m/s totals 700 m/s with 62.31 kg of dry hardware.
            double DeltaV(double thrust, double seconds, double fuelMass, double wetMass) =>
                thrust * seconds / fuelMass * Math.Log(wetMass / (wetMass - fuelMass));
            var boosterDeltaV = DeltaV(BoosterThrust, 2, BoosterFuelMass, Mass);
            var sustainerDeltaV = DeltaV(SustainerThrust, SustainerBurnTime, SustainerFuelMass, (double)Mass - BoosterFuelMass);
            if (Math.Abs(boosterDeltaV - 205) > .5 || Math.Abs(sustainerDeltaV - 495) > .5 ||
                Math.Abs(boosterDeltaV + sustainerDeltaV - 700) > .5 ||
                Math.Abs((double)Mass - BoosterFuelMass - SustainerFuelMass - 62.31) > .005)
                throw new InvalidDataException("Motor balance must retain 62.31 kg dry mass and 205/495 m/s ideal delta-v.");
            var seeker = new SerializedObject(Components(missile.gameObject).Single(c => c.GetType().FullName == "ARHSeeker"));
            RequireFloat(seeker, "loftAmount", 0);
            RequireFloat(seeker, "jamTolerance", .6f);
            if (seeker.FindProperty("homeOnJam").boolValue)
                throw new InvalidDataException("Karambit must not home on jammers.");
            var capacities = new Dictionary<(string aircraft, int set), int>();
            foreach (var mount in Mounts)
            {
                var operation = Load<OpAddWeaponToHardpoint>(ModFolder + "/OpAddWeaponToHardpoint_" + mount.key + ".asset");
                var registered = mount.hardpoints.Concat(ModdedAircraftMounts.For("baanish_karambit_" + mount.key)).ToArray();
                if (operation.weaponJsonKey != "baanish_karambit_" + mount.key || operation.aircraft.Count != registered.Length ||
                    registered.Any(target => !operation.aircraft.Any(actual => actual.aircraftJsonKey == target.aircraft &&
                        actual.hardpointIndices.SequenceEqual(target.sets))))
                    throw new InvalidDataException("Unexpected Karambit hardpoint registration: " + mount.key);
                var asset = new SerializedObject(Load<Object>(MountPath(mount) + ".asset"));
                if (asset.FindProperty("ammo").intValue != mount.rounds || asset.FindProperty("missileBay").boolValue != mount.internalMount)
                    throw new InvalidDataException("Wrong ammunition or bay identity: " + mount.key);
                RequireFloat(asset, "drag", mount.drag);
                RequireFloat(asset, "emptyDrag", mount.emptyDrag);
                RequireFloat(asset, "RCS", mount.rcs);
                RequireFloat(asset, "emptyRCS", mount.emptyRcs);
                RequireFloat(asset, "emptyMass", mount.emptyMass);
                RequireFloat(asset, "mass", mount.emptyMass + mount.rounds * Mass);
                var prefab = Load<GameObject>(MountPath(mount) + ".prefab");
                var seats = Components(prefab).Where(c => c.GetType().FullName == "MountedMissile").ToArray();
                if (seats.Length != mount.rounds || seats.Any(seat => new SerializedObject(seat).FindProperty("info").objectReferenceValue != Load<Object>(Prefix + "_info.asset")))
                    throw new InvalidDataException("Physical launcher count or info mismatch: " + mount.key);
                if (mount.internalMount)
                {
                    var lodGroups = prefab.GetComponentsInChildren<LODGroup>(true);
                    foreach (var lod in lodGroups)
                    {
                        var expected = lod.GetComponentsInChildren<Renderer>(true);
                        var levels = lod.GetLODs();
                        if (expected.Length == 0 || levels.Length == 0 || levels.Any(level => level.renderers == null ||
                            level.renderers.Length != expected.Length || expected.Any(renderer => !level.renderers.Contains(renderer))))
                            throw new InvalidDataException("Internal LOD levels must contain exactly their descendant round renderers: " + mount.key + "/" + lod.name);
                    }
                    var covered = new HashSet<Renderer>(lodGroups.SelectMany(lod => lod.GetLODs()).SelectMany(level => level.renderers));
                    if (mount.rotary)
                    {
                        RequireFloat(asset, "emptyCost", 0);
                        if (covered.Count != 25 || covered.Cast<MeshRenderer>().Any(r => !ArmoryArt.IsOwnArt(r)))
                            throw new InvalidDataException("The drum, eight rails and sixteen rounds must use Armory art.");
                        ValidateDrum(seats, mesh);
                    }
                    else if (!covered.SetEquals(seats.Select(seat => (Renderer)seat.GetComponent<MeshRenderer>())))
                        throw new InvalidDataException("Internal LOD groups must cover every mounted round: " + mount.key);
                }
                var stockSeats = Components(Load<GameObject>(Stock("GameObject/" + mount.stock + "_PLACEHOLDER.prefab")))
                    .Where(c => c.GetType().FullName == "MountedMissile").ToArray();
                if (stockSeats.Length * (Tandem(mount) ? 2 : 1) != mount.rounds)
                    throw new InvalidDataException("Unexpected stock Scythe lane count: " + mount.stock);
                var capsule = missile.GetComponent<CapsuleCollider>();
                ValidateSeatPackaging(prefab, capsule, mount.key + " neutral");
                for (var lane = 0; lane < stockSeats.Length; lane++)
                foreach (var suffix in Tandem(mount) ? new[] { "_front", "_rear" } : new[] { "" })
                {
                    var component = seats.Single(c => c.name == "karambit_lane" + (lane + 1) + suffix);
                    var seat = new SerializedObject(component);
                    var original = new SerializedObject(stockSeats[lane]);
                    var originalTransform = stockSeats[lane].transform;
                    var expectedCenter = Tandem(mount)
                        ? SeatCenter(originalTransform.root, originalTransform, mount, stockMesh, suffix == "_front")
                        : SingleSeatCenter(originalTransform.root, originalTransform, mount);
                    expectedCenter = originalTransform.root.InverseTransformPoint(expectedCenter);
                    if (Vector3.Distance(prefab.transform.InverseTransformPoint(component.transform.position), expectedCenter) > .00001f)
                        throw new InvalidDataException("Unexpected " + (mount.internalMount ? "compact" : "sloped") + " tandem center: " + mount.key + "/" + component.name);
                    var expectedRotation = mount.internalMount
                        ? Quaternion.Inverse(originalTransform.root.rotation) * originalTransform.rotation
                        : LaunchRotation;
                    if (Quaternion.Angle(Quaternion.Inverse(prefab.transform.rotation) * component.transform.rotation, expectedRotation) > .001f)
                        throw new InvalidDataException("Mounted axis must follow " + (mount.internalMount ? "the stock bay rail" : "the 5-degree external beam") + ": " + mount.key + "/" + component.name);
                    if (mount.stock == "AAM2_triple" && new[] { Vector3.right, Vector3.up, Vector3.forward }.Any(axis =>
                        Vector3.Distance(prefab.transform.InverseTransformVector(component.transform.TransformVector(axis)), LaunchRotation * axis) > .00001f))
                        throw new InvalidDataException("The rendered six-round missile axes must retain unit scale and 5-degree pitch: " + component.name);
                    if (component.GetComponent<MeshFilter>().sharedMesh != mesh)
                        throw new InvalidDataException("Mounted rounds must use the authored Karambit mesh: " + mount.key);
                    if (!component.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(new[] { bodyMaterial }))
                        throw new InvalidDataException("Mounted Karambit must use its own baked paint: " + mount.key);
                    foreach (var field in new[] { "railLength", "railSpeed", "doorOpenDuration" })
                        RequireFloat(seat, field, original.FindProperty(field).floatValue);
                    RequireFloat(seat, "railDelay", mount.rotary ? DoorDelay : original.FindProperty("railDelay").floatValue);
                    if (seat.FindProperty("railDirection").intValue != original.FindProperty("railDirection").intValue)
                        throw new InvalidDataException("Stock launch direction changed: " + mount.key);
                    if (seat.FindProperty("priority").intValue != SeatPriority(mount, suffix != "_rear", original.FindProperty("priority").intValue))
                        throw new InvalidDataException("Rack seats must fire before bay seats, front before rear: " + mount.key + "/" + component.name);
                }
                if (!mount.internalMount)
                    ValidateExternalLanes(prefab, stockSeats, mesh, mount);
                var paths = prefab.GetComponentsInChildren<Transform>(true).Select(t => AnimationUtility.CalculateTransformPath(t, prefab.transform)).ToArray();
                if (paths.Distinct().Count() != paths.Length)
                    throw new InvalidDataException("Ambiguous Blueprinter hierarchy: " + mount.key);
                foreach (var target in mount.hardpoints)
                {
                    var aircraft = Load<GameObject>(Stock("GameObject/" + target.aircraft + "_PLACEHOLDER.prefab"));
                    var manager = Components(aircraft).Single(c => c.GetType().FullName == "WeaponManager");
                    var sets = new SerializedObject(manager).FindProperty("hardpointSets");
                    foreach (var index in target.sets)
                    {
                        var set = sets.GetArrayElementAtIndex(index);
                        var options = set.FindPropertyRelative("weaponOptions");
                        var sources = (mount.internalMount || mount.stock == "AAM2_triple" ? new[] { mount.stock } : new[] { "AAM2_single", "AAM2_double" })
                            .Select(key => Load<Object>(Stock("MonoBehaviour/" + key + "_PLACEHOLDER.asset"))).ToArray();
                        if (!Enumerable.Range(0, options.arraySize).Any(i => sources.Contains(options.GetArrayElementAtIndex(i).objectReferenceValue)))
                            throw new InvalidDataException("Hardpoint does not carry source Scythe mount: " + target.aircraft + "/" + index);
                        var hardpoints = set.FindPropertyRelative("hardpoints");
                        for (var i = 0; i < hardpoints.arraySize; i++)
                        {
                            var hardpoint = (Transform)hardpoints.GetArrayElementAtIndex(i).FindPropertyRelative("transform").objectReferenceValue;
                            ValidateAircraftPitch(prefab, aircraft.transform, hardpoint, capsule, !mount.internalMount,
                                target.aircraft + "/" + index + "/" + i);
                        }
                        var station = (target.aircraft, index);
                        capacities.TryGetValue(station, out var count);
                        capacities[station] = Mathf.Max(count, mount.rounds * hardpoints.arraySize);
                    }
                }
            }
            var totals = capacities.GroupBy(entry => entry.Key.aircraft).ToDictionary(group => group.Key, group => group.Sum(entry => entry.Value));
            if (totals["FastBomber1"] != 32 || capacities[("FastBomber1", 0)] != 16 || capacities[("FastBomber1", 1)] != 16)
                throw new InvalidDataException("The AB-4 must carry 16 Karambits in each weapon bay and none on the wings.");
            if (totals["Fighter1"] != 20 || totals["SmallFighter1"] != 20 || totals["Multirole1"] != 28 || totals["UCAV1"] != 6)
                throw new InvalidDataException("Expected Revoker 20, Vortex 20, Ifrit 28 and Q-4D 6 rounds.");
            var revoker = Mounts.SelectMany(mount => mount.hardpoints.Where(target => target.aircraft == "Fighter1")
                .SelectMany(target => target.sets.Select(set => (mount.key, set)))).ToArray();
            if (revoker.Length != 2 || !revoker.Contains(("4_internal", 1)) || !revoker.Contains(("6_external", 2)) ||
                capacities[("Fighter1", 1)] != 8 || capacities[("Fighter1", 2)] != 12)
                throw new InvalidDataException("Revoker must carry 8 internal and 12 wing Karambits, with no wingtip option.");
            ValidateDrone();
        }

        private static void ValidateDrum(Component[] seats, Mesh mesh)
        {
            var drum = seats[0].transform.root.Find("drum");
            var rotation = Quaternion.identity;
            var order = seats.Select(s => new SerializedObject(s)).OrderBy(s => s.FindProperty("priority").intValue).ToArray();
            var interval = new SerializedObject(Load<Object>(Prefix + "_info.asset")).FindProperty("fireInterval").floatValue;
            for (var i = 0; i < order.Length; i++)
            {
                var seat = order[i];
                var t = ((Component)seat.targetObject).transform;
                var rear = i % 2 == 1;
                var center = rotation * t.localPosition;
                if (t.parent != drum || new Vector2(center.x, center.y + DrumRadius).magnitude > .00001f ||
                    (center.z < 0) != rear || seat.FindProperty("rotaryTransform").objectReferenceValue != (rear ? drum : null))
                    throw new InvalidDataException("The drum must fire each pair straight down, front first, before advancing.");
                if (mesh.vertices.Any(v => Vector2.SqrMagnitude(drum.InverseTransformPoint(t.TransformPoint(v))) > .61995f * .61995f))
                    throw new InvalidDataException("The rotating fins need 15 mm of clearance under the AB-4 rear bay roof.");
                if (!rear) continue;
                var travel = seat.FindProperty("railLength").floatValue / seat.FindProperty("railSpeed").floatValue;
                var delay = seat.FindProperty("rotaryDelay").floatValue - DoorDelay;
                var angle = seat.FindProperty("rotaryDegrees").floatValue;
                if (DoorDelay < 1f / 3f || delay < travel || delay + Mathf.Abs(angle) / seat.FindProperty("rotarySpeed").floatValue > interval)
                    throw new InvalidDataException("The doors must open before release and the drum must index between shots.");
                rotation *= Quaternion.Euler(0, 0, angle);
            }
            if (Quaternion.Angle(rotation, Quaternion.identity) > .01f)
                throw new InvalidDataException("The empty drum must return to the first lane.");
        }

        // The drone mount deploys the stock Q-4D with a Karambit mount in each of its two bays, from the Mercator's drop bays.
        private static void ValidateDrone()
        {
            var stockMount = Load<Object>(Stock("MonoBehaviour/UCAV1_internal_A2A_PLACEHOLDER.asset"));
            var stockUnit = Components(Load<GameObject>(Stock("GameObject/UCAV1_internal_A2A_PLACEHOLDER.prefab"))).Single(c => c.GetType().FullName == "MountedUnit");
            var unit = Components(Load<GameObject>(DronePath + ".prefab")).Single(c => c.GetType().FullName == "MountedUnit");
            var so = new SerializedObject(unit);
            var loadout = so.FindProperty("loadout._mounts");
            var expected = new[] { "2_internal", "1_internal" }.Select(key => Load<Object>(Prefix + "_" + key + ".asset")).ToArray();
            if (so.FindProperty("definition").objectReferenceValue != new SerializedObject(stockUnit).FindProperty("definition").objectReferenceValue ||
                loadout.arraySize != expected.Length ||
                Enumerable.Range(0, expected.Length).Any(i => loadout.GetArrayElementAtIndex(i).FindPropertyRelative("WeaponMount").objectReferenceValue != expected[i]))
                throw new InvalidDataException("The drone must deploy the stock Q-4D with Karambits in its main and IRM-S2 bays.");
            var mount = new SerializedObject(Load<Object>(DronePath + ".asset"));
            var info = new SerializedObject(Load<Object>(DronePath + "_info.asset"));
            if (mount.FindProperty("jsonKey").stringValue != DroneKey || mount.FindProperty("info").objectReferenceValue != info.targetObject ||
                info.FindProperty("weaponName").stringValue != DroneName || !info.FindProperty("mountedUnit").boolValue ||
                info.FindProperty("weaponIcon").objectReferenceValue != Load<Sprite>(Stock("Sprite/UCAV1_weaponIcon_PLACEHOLDER.asset")))
                throw new InvalidDataException("Unexpected drone mount identity.");
            RequireFloat(info, "costPerRound", new SerializedObject(new SerializedObject(stockMount).FindProperty("info").objectReferenceValue).FindProperty("costPerRound").floatValue);
            var operation = Load<OpAddWeaponToHardpoint>(ModFolder + "/OpAddWeaponToHardpoint_" + DroneKey.Replace("baanish_karambit_", "") + ".asset");
            var registered = DroneHardpoints.Concat(ModdedAircraftMounts.For(DroneKey)).ToArray();
            if (operation.weaponJsonKey != DroneKey || operation.aircraft.Count != registered.Length ||
                registered.Any(target => !operation.aircraft.Any(actual => actual.aircraftJsonKey == target.aircraft && actual.hardpointIndices.SequenceEqual(target.sets))))
                throw new InvalidDataException("Unexpected drone hardpoint registration.");
            foreach (var (aircraft, sets) in DroneHardpoints)
            {
                var hardpointSets = new SerializedObject(Components(Load<GameObject>(Stock("GameObject/" + aircraft + "_PLACEHOLDER.prefab")))
                    .Single(c => c.GetType().FullName == "WeaponManager")).FindProperty("hardpointSets");
                foreach (var index in sets)
                {
                    var options = hardpointSets.GetArrayElementAtIndex(index).FindPropertyRelative("weaponOptions");
                    if (!Enumerable.Range(0, options.arraySize).Any(i => options.GetArrayElementAtIndex(i).objectReferenceValue == stockMount))
                        throw new InvalidDataException("Hardpoint does not carry the stock Q-4D drone: " + aircraft + "/" + index);
                }
            }
        }

        private static void ValidateExternalLanes(GameObject prefab, Component[] originals, Mesh missileMesh, MountSpec mount)
        {
            var seats = Components(prefab).Where(c => c.GetType().FullName == "MountedMissile").ToArray();
            var railMeshes = Enumerable.Range(0, mount.stock == "AAM2_triple" ? 3 : 1)
                .Select(lane => Load<Mesh>(ExternalRailMeshPath(mount, lane))).ToArray();
            var supports = prefab.GetComponentsInChildren<MeshFilter>(true).Where(filter =>
                !seats.Any(seat => seat.transform == filter.transform)).ToArray();
            var native = Load<Mesh>(ArmoryArt.RailMesh);
            var adapter = Load<Mesh>(Stock("Mesh/pylon_double1_PLACEHOLDER.asset"));
            var adapterPaint = Load<Material>(Stock("Material/Missiles1_PLACEHOLDER.mat"));
            var nativePrefab = Load<GameObject>(Stock("GameObject/" + mount.stock + "_PLACEHOLDER.prefab"));
            var nativeRails = nativePrefab.GetComponentsInChildren<MeshFilter>(true)
                .Where(filter => filter.sharedMesh == Load<Mesh>(Stock("Mesh/launchpylon1_PLACEHOLDER.asset"))).ToArray();
            var adapterCount = originals.Length > 1 ? 1 : 0;
            var laneRails = supports.Where(filter => railMeshes.Contains(filter.sharedMesh)).ToArray();
            if (nativeRails.Length != mount.rounds / 2 ||
                supports.Length != originals.Length + adapterCount ||
                laneRails.Length != originals.Length ||
                supports.Count(filter => filter.sharedMesh == adapter) != adapterCount ||
                laneRails.Any(filter => filter.GetComponent<MeshRenderer>() == null ||
                    !filter.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(new[] { Load<Material>(ArmoryArt.RailMaterial) }) ||
                    !ArmoryArt.IsOwnArt(filter.GetComponent<MeshRenderer>())) ||
                supports.Where(filter => filter.sharedMesh == adapter).Any(filter =>
                    !filter.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(new[] { adapterPaint })) ||
                railMeshes.Any(mesh => !mesh.triangles.SequenceEqual(native.triangles) || !mesh.uv.SequenceEqual(native.uv) || mesh.vertexCount != native.vertexCount) ||
                supports.Sum(filter => filter.sharedMesh.triangles.Length / 3) != originals.Length * native.triangles.Length / 3 + adapterCount * adapter.triangles.Length / 3)
                throw new InvalidDataException("External rack must keep the game's twin adapter and draw the Armory lane rail on every lane: " + mount.key);
            for (var i = 0; i < nativeRails.Length; i++)
            {
                var actual = supports.Where(filter => railMeshes.Contains(filter.sharedMesh)).ElementAt(i).transform;
                var original = nativeRails[i].transform;
                if (actual.localPosition != original.localPosition || actual.localRotation != original.localRotation || actual.localScale != original.localScale ||
                    supports.Where(filter => railMeshes.Contains(filter.sharedMesh)).ElementAt(i).sharedMesh != railMeshes[originals.Length == 3 ? i : 0])
                    throw new InvalidDataException("Native rail transforms and lane meshes must remain matched: " + mount.key);
            }
            if (adapterCount != 0)
            {
                var actual = supports.Single(filter => filter.sharedMesh == adapter).transform;
                var original = nativePrefab.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.sharedMesh == adapter).transform;
                if (actual.localPosition != original.localPosition || actual.localRotation != original.localRotation || actual.localScale != original.localScale)
                    throw new InvalidDataException("The native adapter must remain unchanged: " + mount.key);
            }
            var supportGeometry = supports.Select(filter => (vertices: filter.sharedMesh.vertices.Select(vertex =>
                prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex))).ToArray(), triangles: filter.sharedMesh.triangles)).ToArray();
            if (supportGeometry.SelectMany(part => part.vertices).Max(vertex => vertex.y) > .00002f)
                throw new InvalidDataException("External support must meet the native aircraft pylon without extending above its attachment plane: " + mount.key);
            var authoredVertices = missileMesh.vertices;
            var finTriangles = missileMesh.triangles.Select((index, i) => (index, triangle: i / 3))
                .GroupBy(entry => entry.triangle).Where(triangle => triangle.Any(entry =>
                {
                    var vertex = authoredVertices[entry.index];
                    return vertex.x * vertex.x + vertex.y * vertex.y > .061f * .061f;
                })).SelectMany(triangle => triangle.Select(entry => entry.index)).ToArray();
            var massCenter = GetMissileCenterOfMass();
            for (var lane = 0; lane < originals.Length; lane++)
            {
                var front = seats.Single(c => c.name == "karambit_lane" + (lane + 1) + "_front");
                var rear = seats.Single(c => c.name == "karambit_lane" + (lane + 1) + "_rear");
                var frontMass = prefab.transform.InverseTransformPoint(front.transform.TransformPoint(massCenter));
                var rearMass = prefab.transform.InverseTransformPoint(rear.transform.TransformPoint(massCenter));
                var rail = mount.stock == "AAM2_triple"
                    ? supports.Where(filter => railMeshes.Contains(filter.sharedMesh))
                        .OrderBy(filter => Vector2.Distance(front.transform.position, filter.transform.position)).First()
                    : front.transform.parent.GetComponent<MeshFilter>();
                if (rail == null || !railMeshes.Contains(rail.sharedMesh) ||
                    (mount.stock == "AAM2_triple"
                        ? front.transform.parent != prefab.transform || rear.transform.parent != prefab.transform ||
                            front.transform.localScale != Vector3.one || rear.transform.localScale != Vector3.one
                        : rear.transform.parent != rail.transform) ||
                    rail.GetComponent<MeshCollider>() == null || !rail.GetComponent<MeshCollider>().convex || rail.GetComponent<MeshCollider>().sharedMesh != rail.sharedMesh)
                    throw new InvalidDataException("Each tandem lane must keep its own native rail and convex collider: " + mount.key);
                var railMesh = rail.sharedMesh;
                var railVertices = railMesh.vertices.Select(vertex => prefab.transform.InverseTransformPoint(rail.transform.TransformPoint(vertex))).ToArray();
                if (Mathf.Abs(frontMass.z - railVertices.Max(vertex => vertex.z)) > .00001f ||
                    Mathf.Abs(rearMass.z - railVertices.Min(vertex => vertex.z)) > .00001f ||
                    Mathf.Abs((frontMass.z + rearMass.z) * .5f) > .00001f)
                    throw new InvalidDataException("External rail ends must align with the two missile centers of mass: " + mount.key);
                var direction = prefab.transform.InverseTransformVector(front.transform.position - rear.transform.position).normalized;
                if (Vector3.Distance(direction, LaunchRotation * Vector3.forward) > .00001f ||
                    frontMass.y >= rearMass.y ||
                    new SerializedObject(front).FindProperty("priority").intValue != 0 ||
                    new SerializedObject(rear).FindProperty("priority").intValue != 10)
                    throw new InvalidDataException("External tandem lane must slope 5 degrees with front firing first: " + mount.key);
                var top = new[] { front.transform, rear.transform }.SelectMany(seat => missileMesh.vertices.Select(vertex =>
                    prefab.transform.InverseTransformPoint(seat.TransformPoint(vertex)).y)).Max();
                if (top > -ExternalBodyClearance + .00001f)
                    throw new InvalidDataException("External missile meshes must clear the hardpoint plane by 10 mm: " + mount.key);
                foreach (var seat in new[] { front, rear })
                {
                    var center = prefab.transform.InverseTransformPoint(seat.transform.TransformPoint(massCenter));
                    var missileVertices = missileMesh.vertices.Select(vertex => prefab.transform.InverseTransformPoint(seat.transform.TransformPoint(vertex))).ToArray();
                    var contactRotation = Quaternion.FromToRotation(prefab.transform.InverseTransformDirection(rail.transform.up), Vector3.up);
                    var contactCenter = contactRotation * center;
                    MeshVerticalSpan(railVertices.Select(vertex => contactRotation * vertex).ToArray(), railMesh.triangles,
                        contactCenter.x, contactCenter.z - Mathf.Sign(contactCenter.z) * .000001f, out var underside, out _);
                    MeshVerticalSpan(missileVertices.Select(vertex => contactRotation * vertex).ToArray(), missileMesh.triangles,
                        contactCenter.x, contactCenter.z, out _, out var bodyTop);
                    if (bodyTop - underside < .002f || bodyTop - underside > .006f)
                        throw new InvalidDataException("Native rail must contact the rendered body at each COM end with 2-6 mm overlap: " + mount.key + "/" + seat.name);
                    foreach (var support in supportGeometry)
                        ValidateFinClearance(support.vertices, support.triangles, missileVertices, finTriangles, mount.key + "/" + seat.name);
                }
            }
            Debug.Log("[BaanishArmory] Karambit " + mount.key + ": native adapter and shaped rails; rack triangles=" +
                supports.Sum(filter => filter.sharedMesh.triangles.Length / 3) + "; tandem gap=" + ExternalTandemGap + "; minimum fin clearance=0.003 m.");
        }

        private static void MeshVerticalSpan(Vector3[] vertices, int[] triangles, float x, float z, out float bottom, out float top)
        {
            bottom = float.PositiveInfinity;
            top = float.NegativeInfinity;
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]];
                var ab = vertices[triangles[i + 1]] - a;
                var ac = vertices[triangles[i + 2]] - a;
                var determinant = ab.x * ac.z - ab.z * ac.x;
                if (Mathf.Abs(determinant) < .000000000001f) continue;
                var u = ((x - a.x) * ac.z - (z - a.z) * ac.x) / determinant;
                var v = (ab.x * (z - a.z) - ab.z * (x - a.x)) / determinant;
                if (u < -.000001f || v < -.000001f || u + v > 1.000001f) continue;
                var y = a.y + u * ab.y + v * ac.y;
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
            }
            if (float.IsInfinity(bottom)) throw new InvalidDataException("No rendered surface at the rail contact section.");
        }

        private static void ValidateFinClearance(Vector3[] supports, int[] supportTriangles, Vector3[] missile, int[] finTriangles, string label)
        {
            for (var i = 0; i < supportTriangles.Length; i += 3)
            {
                var a = supports[supportTriangles[i]];
                var b = supports[supportTriangles[i + 1]];
                var c = supports[supportTriangles[i + 2]];
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                bounds.Encapsulate(c);
                bounds.Expand(.006f);
                for (var j = 0; j < finTriangles.Length; j += 3)
                {
                    var d = missile[finTriangles[j]];
                    var e = missile[finTriangles[j + 1]];
                    var f = missile[finTriangles[j + 2]];
                    var other = new Bounds(d, Vector3.zero);
                    other.Encapsulate(e);
                    other.Encapsulate(f);
                    if (bounds.Intersects(other) &&
                        Mathf.Min(SegmentTriangleDistanceSquared(a, b, d, e, f), SegmentTriangleDistanceSquared(b, c, d, e, f),
                            SegmentTriangleDistanceSquared(c, a, d, e, f), SegmentTriangleDistanceSquared(d, e, a, b, c),
                            SegmentTriangleDistanceSquared(e, f, a, b, c), SegmentTriangleDistanceSquared(f, d, a, b, c)) < .003f * .003f)
                        throw new InvalidDataException("Native support must retain at least 3 mm of actual rendered fin clearance: " + label);
                }
            }
        }

        private static float PointSegmentDistanceSquared(Vector3 point, Vector3 a, Vector3 b)
        {
            var edge = b - a;
            return (point - a - edge * Mathf.Clamp01(Vector3.Dot(point - a, edge) / Mathf.Max(edge.sqrMagnitude, 1e-20f))).sqrMagnitude;
        }

        private static float PointTriangleDistanceSquared(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a;
            var ac = c - a;
            var normal = Vector3.Cross(ab, ac);
            var projected = point - normal * (Vector3.Dot(point - a, normal) / Mathf.Max(normal.sqrMagnitude, 1e-20f));
            var u = Vector3.Dot(ab, ab);
            var v = Vector3.Dot(ab, ac);
            var w = Vector3.Dot(ac, ac);
            var determinant = u * w - v * v;
            if (determinant > 1e-20f)
            {
                var d = Vector3.Dot(projected - a, ab);
                var e = Vector3.Dot(projected - a, ac);
                var s = (w * d - v * e) / determinant;
                var t = (u * e - v * d) / determinant;
                if (s >= 0 && t >= 0 && s + t <= 1) return (point - projected).sqrMagnitude;
            }
            return Mathf.Min(PointSegmentDistanceSquared(point, a, b), PointSegmentDistanceSquared(point, b, c), PointSegmentDistanceSquared(point, c, a));
        }

        private static float SegmentDistanceSquared(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var minimum = Mathf.Min(PointSegmentDistanceSquared(a, c, d), PointSegmentDistanceSquared(b, c, d),
                PointSegmentDistanceSquared(c, a, b), PointSegmentDistanceSquared(d, a, b));
            var u = b - a;
            var v = d - c;
            var w = a - c;
            var aa = Vector3.Dot(u, u);
            var bb = Vector3.Dot(u, v);
            var cc = Vector3.Dot(v, v);
            var dd = Vector3.Dot(u, w);
            var ee = Vector3.Dot(v, w);
            var determinant = aa * cc - bb * bb;
            if (determinant > 1e-20f)
            {
                var s = (bb * ee - cc * dd) / determinant;
                var t = (aa * ee - bb * dd) / determinant;
                if (s >= 0 && s <= 1 && t >= 0 && t <= 1)
                    minimum = Mathf.Min(minimum, (w + s * u - t * v).sqrMagnitude);
            }
            return minimum;
        }

        private static float SegmentTriangleDistanceSquared(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e)
        {
            var normal = Vector3.Cross(d - c, e - c);
            var denominator = Vector3.Dot(b - a, normal);
            if (Mathf.Abs(denominator) > 1e-20f)
            {
                var t = Vector3.Dot(c - a, normal) / denominator;
                if (t >= 0 && t <= 1 && PointTriangleDistanceSquared(a + t * (b - a), c, d, e) < 1e-14f) return 0;
            }
            return Mathf.Min(PointTriangleDistanceSquared(a, c, d, e), PointTriangleDistanceSquared(b, c, d, e),
                SegmentDistanceSquared(a, b, c, d), SegmentDistanceSquared(a, b, d, e), SegmentDistanceSquared(a, b, e, c));
        }

        private static void ValidateAircraftPitch(GameObject prefab, Transform aircraft, Transform hardpoint, CapsuleCollider capsule, bool levelExternal, string label)
        {
            var frame = new GameObject("Karambit pitch validation") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                frame.transform.rotation = Quaternion.Euler(7, 23, -5);
                var hardpointFrame = new GameObject("Hardpoint").transform;
                hardpointFrame.SetParent(frame.transform, false);
                hardpointFrame.localPosition = aircraft.InverseTransformPoint(hardpoint.position);
                hardpointFrame.localRotation = Quaternion.Inverse(aircraft.rotation) * hardpoint.rotation;
                hardpointFrame.localScale = Vector3.one;
                var mounted = Object.Instantiate(prefab, hardpointFrame, false);
                if (levelExternal)
                    mounted.transform.rotation = frame.transform.rotation;
                foreach (var seat in Components(mounted).Where(c => c.GetType().FullName == "MountedMissile"))
                {
                    var center = seat.transform.position;
                    var mountedRotation = seat.transform.rotation;
                    if (levelExternal)
                        seat.transform.rotation = frame.transform.rotation * LaunchRotation;
                    var expectedRotation = levelExternal ? frame.transform.rotation * LaunchRotation : mountedRotation;
                    if (Vector3.Distance(center, seat.transform.position) > .00001f ||
                        Quaternion.Angle(seat.transform.rotation, expectedRotation) > .001f)
                        throw new InvalidDataException("Mounted correction must preserve centers and the bay or external beam axis: " + label);
                }
                ValidateSeatPackaging(mounted, capsule, label + " corrected");
            }
            finally { Object.DestroyImmediate(frame); }
        }

        private static void ValidateSeatPackaging(GameObject root, CapsuleCollider capsule, string label)
        {
            if (capsule == null || capsule.direction != 2)
                throw new InvalidDataException("Expected the Karambit longitudinal body capsule.");
            var seats = Components(root).Where(c => c.GetType().FullName == "MountedMissile").Select(c => c.transform).ToArray();
            var minimumClearance = float.PositiveInfinity;
            for (var i = 0; i < seats.Length; i++)
            for (var j = i + 1; j < seats.Length; j++)
            {
                var a = seats[i];
                var b = seats[j];
                if (Vector3.Distance(a.forward, b.forward) > .00001f)
                    throw new InvalidDataException("Expected parallel Karambit launch axes: " + label);
                var distance = b.TransformPoint(capsule.center) - a.TransformPoint(capsule.center);
                var along = Mathf.Abs(Vector3.Dot(distance, a.forward));
                var radiusA = capsule.radius * Mathf.Max(Mathf.Abs(a.lossyScale.x), Mathf.Abs(a.lossyScale.y));
                var radiusB = capsule.radius * Mathf.Max(Mathf.Abs(b.lossyScale.x), Mathf.Abs(b.lossyScale.y));
                var segmentA = Mathf.Max(0, capsule.height * Mathf.Abs(a.lossyScale.z) * .5f - radiusA);
                var segmentB = Mathf.Max(0, capsule.height * Mathf.Abs(b.lossyScale.z) * .5f - radiusB);
                var endGap = Mathf.Max(0, along - segmentA - segmentB);
                var clearance = Mathf.Sqrt(Mathf.Max(0, distance.sqrMagnitude - along * along) + endGap * endGap) - radiusA - radiusB;
                minimumClearance = Mathf.Min(minimumClearance, clearance);
                // Tangent tandem capsules acquire float rounding after aircraft-space transforms.
                if (clearance < -.00001f)
                    throw new InvalidDataException("Karambit mounted body capsules overlap: " + label + "/" + a.name + "/" + b.name);
            }
            var points = seats.SelectMany(seat => seat.GetComponent<MeshFilter>().sharedMesh.vertices
                .Select(vertex => root.transform.InverseTransformPoint(seat.TransformPoint(vertex)))).ToArray();
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var point in points) bounds.Encapsulate(point);
            Debug.Log("[BaanishArmory] Karambit packaging " + label + ": bounds=" + bounds + "; minimum body clearance=" + minimumClearance);
        }

        private static void ValidateManifest(PatchManifest manifest)
        {
            if (manifest.Ops.Where(op => op.opId == "OpAddWeaponToHardpoint")
                .Count(op => JsonUtility.FromJson<HardpointPayload>(op.payloadJson).weaponJsonKey.StartsWith("baanish_karambit_", StringComparison.Ordinal)) != Mounts.Length)
                throw new InvalidDataException("Unexpected Karambit hardpoint operations.");
            var entries = manifest.Ops.Where(op => op.opId == "OpAddToEncyclopedia")
                .SelectMany(op => JsonUtility.FromJson<EncyclopediaPayload>(op.payloadJson).entries).Select(e => e.locator)
                .Where(locator => locator.StartsWith(ModFolder + "/", StringComparison.Ordinal)).ToArray();
            var expected = new[] { Prefix + "_definition.asset", DronePath + ".asset" }.Concat(Mounts.Select(m => MountPath(m) + ".asset"));
            if (entries.Length != Mounts.Length + 2 || !new HashSet<string>(entries).SetEquals(expected))
                throw new InvalidDataException("Expected the Karambit definition, all eight mounts and the drone mount in the encyclopedia.");
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new FileNotFoundException("Missing asset: " + path);
            return asset;
        }

        private static IEnumerable<Component> Components(GameObject root)
        {
            var components = root.GetComponentsInChildren<Component>(true);
            if (components.Any(c => c == null))
                throw new InvalidDataException("Missing component in " + root.name);
            return components;
        }

        private static void RefreshCopy(string source, string target)
        {
            File.Copy(Stock(source), target, true);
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
                root.name = Path.GetFileNameWithoutExtension(path);
                foreach (var component in Components(root))
                    Remap(new SerializedObject(component), remap);
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void RequireFloat(SerializedObject so, string path, float expected)
        {
            if (so.FindProperty(path)?.floatValue != expected)
                throw new InvalidDataException("Expected " + path + "=" + expected + " on " + so.targetObject.name);
        }

        private static void Set(SerializedObject so, string path, object value)
        {
            var property = so.FindProperty(path) ?? throw new InvalidDataException("Missing field " + path + " on " + so.targetObject.name);
            switch (value)
            {
                case string text: property.stringValue = text; break;
                case int number: property.intValue = number; break;
                case float number: property.floatValue = number; break;
                case bool flag: property.boolValue = flag; break;
                default: throw new ArgumentException("Unsupported value for " + path);
            }
        }
    }
}
