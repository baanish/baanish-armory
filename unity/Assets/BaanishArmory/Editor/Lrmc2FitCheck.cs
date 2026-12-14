using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blueprinter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    public static class Lrmc2FitCheck
    {
        private const float Reach = 0.3f;
        private const float Contact = 0.0005f;

        private static readonly (string aircraft, string label, int set, string mount)[] Cases =
        {
            ("FastBomber1", "AB-4", 0, "AShM1_internalx2"),
            ("FastBomber1", "AB-4", 1, "AShM1_internalx2"),
            ("FastBomber1", "AB-4", 0, "AShM1_internalx4_stack"),
            ("FastBomber1", "AB-4", 1, "AShM1_internalx4_stack"),
            ("FastBomber1", "AB-4", 3, "AShM1x2"),
            ("FastBomber1", "AB-4", 3, "AShM1_single"),
            ("Darkreach", "Darkreach", 1, "AShM1_internalx2"),
            ("Darkreach", "Darkreach", 1, "AShM1_internalx4_stack"),
            ("Darkreach", "Darkreach", 2, "AShM1_internalx2"),
            ("Darkreach", "Darkreach", 2, "AShM1_internalx4_stack"),
            ("Darkreach", "Darkreach", 3, "AShM1_internalx2"),
            ("Darkreach", "Darkreach (no stock AShM-300 option)", 0, "AShM1_internalx2"),
            ("Darkreach", "Darkreach (no stock AShM-300 option)", 0, "AShM1_internalx4_stack"),
            ("Multirole1", "KR-67 Ifrit", 4, "AShM1_single"),
            ("Multirole1", "KR-67 Ifrit", 5, "AShM1_single"),
            ("Fighter1", "FS-12 Revoker", 2, "AShM1_single"),
            ("EW1", "EW-25 Medusa", 3, "AShM1_single"),
            ("EW1", "EW-25 Medusa", 4, "AShM1_single"),
            ("SmallFighter1", "FS-20 Vortex", 3, "AShM1_single"),
        };

        // Bays that could take more than one carrier per hardpoint.
        private static readonly (string aircraft, string label, int set)[] BayCases =
        {
            ("FastBomber1", "AB-4", 0),
            ("FastBomber1", "AB-4", 1),
            ("FastBomber1", "AB-4", 2),
            ("Darkreach", "Darkreach", 0),
            ("Darkreach", "Darkreach", 1),
            ("Darkreach", "Darkreach", 2),
            ("Darkreach", "Darkreach", 3),
        };

        private sealed class Placement
        {
            public GameObject interloper;
            public string where;
        }

        [MenuItem("Baanish Armory/LRMC-2 Interloper fit check")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-lrmc2Aircraft");
            var filter = args.ElementAtOrDefault(index + 1);
            var selected = index < 0 ? Cases : Cases.GroupBy(c => c.aircraft)
                .Where(group => group.Key.Equals(filter, StringComparison.OrdinalIgnoreCase)
                    || group.First().label.Split(' ').Last().Equals(filter, StringComparison.OrdinalIgnoreCase))
                .SelectMany(group => group).ToArray();
            if (selected.Length == 0 || args.Count(a => a == "-lrmc2Aircraft") > 1)
                throw new ArgumentException("-lrmc2Aircraft expects one of: " + string.Join(", ", Cases.Select(c => c.aircraft).Distinct()));
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var output = Path.Combine(workspace, ".local", "lrmc2-fit");
            Directory.CreateDirectory(output);
            using var report = new StreamWriter(Path.Combine(output, index < 0 ? "fit.txt" : $"fit-{selected[0].aircraft}.txt")) { AutoFlush = true };
            void Write(string line)
            {
                report.WriteLine(line);
                Debug.Log("[LRMC-2 fit] " + line);
            }
            GameAssetSetup.InitializeGameTasks();
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = Load(Lrmc2ModelImport.PrefabPath);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var parts = Visible(model).ToArray();
                var body = Envelope(model.transform, parts.Where(r => r.name == "Body"));
                var folded = Envelope(model.transform, parts);
                Object.DestroyImmediate(model);
                Write($"Folded LOD0: {folded.size.z:F3} m long, {folded.size.x:F3} m wide, {folded.size.y:F3} m tall");
                Write($"Body only: {body.size.z:F3} m long, {body.size.x:F3} m wide, {body.size.y:F3} m tall, top at y {body.max.y:F3}");
                Write("Static trial poses only. Crossings flag possible overlap, not penetration depth. Contact within 0.5 mm is inconclusive. Sampled clearance cannot rule out containment or moving parts.");
                Write("Single pylons use a reference rack, not a claim that the stock loadout offers it.");
                foreach (var c in selected)
                    foreach (var line in Check(scene, c.aircraft, c.label, c.set, c.mount, prefab, body))
                        Write(line);
                foreach (var c in BayCases.Where(b => selected.Any(s => s.aircraft == b.aircraft)))
                    foreach (var line in BaySweep(scene, c.aircraft, c.label, c.set, prefab, folded))
                        Write(line);
                Write("Complete");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static IEnumerable<string> Check(Scene scene, string aircraftName, string label, int setIndex, string mountName, GameObject prefab, Bounds body)
        {
            var mountPrefab = Load(Stock("GameObject/" + mountName + "_PLACEHOLDER.prefab"));
            foreach (var centred in new[] { false, true })
            {
                if (centred && mountName == "AShM1_single")
                    yield break;
                var aircraft = (GameObject)PrefabUtility.InstantiatePrefab(Load(Stock("GameObject/" + aircraftName + "_PLACEHOLDER.prefab")), scene);
                try
                {
                    var sets = HardpointSets(aircraft);
                    if (setIndex >= sets.arraySize)
                    {
                        yield return $"{label} set {setIndex}: inconclusive, missing hardpoint set";
                        yield break;
                    }
                    var set = sets.GetArrayElementAtIndex(setIndex);
                    var title = $"{label} set {setIndex} {set.FindPropertyRelative("name").stringValue}, {mountName}";
                    var placements = new List<Placement>();
                    float stockLength = 0, stockLowest = float.MaxValue;
                    var hardpoints = set.FindPropertyRelative("hardpoints");
                    for (var h = 0; h < hardpoints.arraySize; h++)
                    {
                        var hardpoint = (Transform)hardpoints.GetArrayElementAtIndex(h).FindPropertyRelative("transform").objectReferenceValue;
                        var mount = Object.Instantiate(mountPrefab, hardpoint).transform;
                        var seats = mount.Cast<Transform>().Where(t => t.name.StartsWith("ASHM1", StringComparison.Ordinal)).ToList();
                        if (seats.Count == 0)
                            throw new InvalidDataException(mountName + " has no AShM1 rounds");
                        stockLowest = Mathf.Min(stockLowest, seats.SelectMany(s => Visible(s.gameObject)).Min(r => r.bounds.min.y));
                        var targets = centred ? seats.OrderByDescending(s => s.localPosition.y).Take(1) : seats;
                        foreach (var seat in targets)
                        {
                            var round = seat.GetComponent<MeshFilter>().sharedMesh.bounds;
                            stockLength = round.size.z;
                            var origin = seat.localPosition;
                            if (centred)
                                origin = new Vector3(seats.Average(s => s.localPosition.x), origin.y, seats.Average(s => s.localPosition.z));
                            var interloper = Object.Instantiate(prefab, mount);
                            interloper.transform.localRotation = seat.localRotation;
                            interloper.transform.localPosition = origin + seat.localRotation * Lrmc2AssetBuild.ModelOffset(round, body);
                            placements.Add(new Placement
                            {
                                interloper = interloper,
                                where = centred ? $"hardpoint {h} centred" : $"hardpoint {h} round {seats.IndexOf(seat)}",
                            });
                        }
                        foreach (var seat in seats)
                            Object.DestroyImmediate(seat.gameObject);
                    }
                    if (placements.Count == 0)
                        throw new InvalidDataException(title + " has no hardpoints");
                    var visible = Visible(aircraft).ToArray();
                    var wheels = visible.Where(r => r.name.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0
                        || r.name.IndexOf("tire", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    yield return $"{title}, {(centred ? "synthetic centre at highest seat" : "one per seat")} (reference round {stockLength:F2} m):";
                    foreach (var placement in placements)
                    {
                        var own = visible.Where(r => r.transform.IsChildOf(placement.interloper.transform)).ToArray();
                        var line = Measure(visible, own, placement, placements);
                        if (wheels.Count > 0 && own.Length > 0)
                        {
                            var ground = wheels.Min(r => r.bounds.min.y);
                            var lowest = own.Min(r => r.bounds.min.y);
                            line += $"; lowest point {lowest - ground:F3} m above the wheel bottoms (stock rounds {stockLowest - ground:F3} m)";
                        }
                        if (mountName == "AShM1_single" && own.Length > 0)
                            line += "; " + Drop(visible, own, placement, placements);
                        yield return "  " + placement.where + ": " + line;
                    }
                }
                finally
                {
                    Object.DestroyImmediate(aircraft);
                }
            }
        }

        // The most folded carriers each hardpoint of a bay set takes, as one layout shared by every hardpoint of the set. A pose is
        // a shift right, up and forward of the top of the stock AShM-300 x4 stack's rounds, and a roll about the carrier's axis.
        // A pose stands alone when, at every hardpoint, it crosses no door, has a closed door under it and clips the rest of
        // the airframe by at most CarrierClipLimit triangles. A greedy packing then adds poses that keep SweepGap from every
        // carrier already placed and let every carrier drop SweepDrop straight down, lowest first, without touching a carrier
        // still in the bay or clipping more airframe than it started with. Several packing orders run; the largest wins.
        private const int CarrierClipLimit = 150;
        private const float SweepGap = 0.02f, SweepDrop = 3f;
        private static readonly float[] SweepRolls = { 0, 20, -20, 45, -45 };

        private static IEnumerable<string> BaySweep(Scene scene, string aircraftName, string label, int setIndex, GameObject prefab, Bounds folded)
        {
            var aircraft = (GameObject)PrefabUtility.InstantiatePrefab(Load(Stock("GameObject/" + aircraftName + "_PLACEHOLDER.prefab")), scene);
            try
            {
                var set = HardpointSets(aircraft).GetArrayElementAtIndex(setIndex);
                var hardpoints = set.FindPropertyRelative("hardpoints");
                yield return $"{label} set {setIndex} {set.FindPropertyRelative("name").stringValue} ({hardpoints.arraySize} hardpoints):";
                var mounts = new List<(Transform mount, Vector3 top, Quaternion rotation)>();
                for (var h = 0; h < hardpoints.arraySize; h++)
                {
                    var hardpoint = (Transform)hardpoints.GetArrayElementAtIndex(h).FindPropertyRelative("transform").objectReferenceValue;
                    var mount = Object.Instantiate(Load(Stock("GameObject/AShM1_internalx4_stack_PLACEHOLDER.prefab")), hardpoint).transform;
                    var seats = mount.Cast<Transform>().Where(t => t.GetComponent("MountedMissile") != null).ToList();
                    var (top, rotation) = StackTop(mount, seats);
                    foreach (var seat in seats)
                        Object.DestroyImmediate(seat.gameObject);
                    mounts.Add((mount, top, rotation));
                }
                var airframe = Visible(aircraft).Where(r => !mounts.Any(m => r.transform.IsChildOf(m.mount))).ToArray();
                var reach = new Bounds(mounts[0].mount.position, Vector3.zero);
                foreach (var m in mounts)
                    reach.Encapsulate(m.mount.position);
                reach.Expand(new Vector3(8, 6, 12));
                var near = airframe.Where(r => r.bounds.Intersects(reach)).SelectMany(r => Triangles(r, r.name)).Where(t => t.box.Intersects(reach)).ToList();
                var doors = near.Where(t => t.owner.IndexOf("door", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                var hull = near.Where(t => t.owner.IndexOf("door", StringComparison.OrdinalIgnoreCase) < 0).ToList();
                if (doors.Count == 0)
                    throw new InvalidDataException(label + " has no bay doors near set " + setIndex);
                var doorTree = new Node(doors, 0, doors.Count);
                var hullTree = new Node(hull, 0, hull.Count);
                var probe = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var mine = Visible(probe).SelectMany(r => Triangles(r, r.name)).ToList();
                Object.DestroyImmediate(probe);
                var bottoms = new[] { -0.3f, 0, 0.3f }.Select(f => new Vector3(folded.center.x, folded.min.y, folded.center.z + f * folded.size.z)).ToArray();

                Matrix4x4 Pose(int h, Vector4 p)
                {
                    var (mount, top, rotation) = mounts[h];
                    return mount.localToWorldMatrix * Matrix4x4.TRS(rotation * (top + new Vector3(p.x, p.y - folded.size.y * 0.5f, p.z)),
                        rotation * Quaternion.Euler(0, 0, p.w), Vector3.one) * Matrix4x4.Translate(-folded.center);
                }
                List<Triangle> Place(Matrix4x4 m, Vector3 shift) => mine.Select(t => new Triangle(m.MultiplyPoint3x4(t.a) + shift,
                    m.MultiplyPoint3x4(t.b) + shift, m.MultiplyPoint3x4(t.c) + shift, t.owner)).ToList();
                Result Cross(List<Triangle> obstacles, Node tree, List<Triangle> placed, int limit)
                {
                    var result = new Result();
                    foreach (var t in placed)
                    {
                        tree.Check(obstacles, t, result);
                        if (result.crossed > limit || limit == 0 && result.contacts.Count > 0)
                            break;
                    }
                    return result;
                }
                Vector3 Down(int h) => mounts[h].mount.TransformDirection(mounts[h].rotation * Vector3.down);

                var alone = new List<(Vector4 pose, int clip)>();
                for (var y = 0f; y >= -1.21f; y -= 0.1f)
                foreach (var roll in SweepRolls)
                for (var x = -1.6f; x <= 1.61f; x += 0.2f)
                for (var z = -2f; z <= 2.01f; z += 0.5f)
                {
                    var pose = new Vector4(x, y, z, roll);
                    var worst = 0;
                    for (var h = 0; h < mounts.Count && worst >= 0; h++)
                    {
                        var m = Pose(h, pose);
                        var placed = Place(m, Vector3.zero);
                        if (Cross(doors, doorTree, placed, 0).crossed > 0 || !bottoms.All(b => RayHits(doors, m.MultiplyPoint3x4(b), Down(h))))
                            worst = -1;
                        else
                        {
                            var clip = Cross(hull, hullTree, placed, CarrierClipLimit).crossed;
                            worst = clip > CarrierClipLimit ? -1 : Mathf.Max(worst, clip);
                        }
                    }
                    if (worst >= 0)
                        alone.Add((pose, worst));
                }
                yield return $"  {alone.Count} poses stand alone" + (alone.Count == 0 ? "" : $", least clipping {alone.Min(a => a.clip)} triangles");
                if (alone.Count == 0)
                    yield break;

                // Release order: lowest pose first, then by pose index and hardpoint.
                bool Releases(List<Vector4> layout)
                {
                    var order = layout.Select((p, i) => (p, i)).OrderBy(e => e.p.y).ThenBy(e => e.i)
                        .SelectMany(e => Enumerable.Range(0, mounts.Count).Select(h => (e.p, h))).ToList();
                    var bodies = order.Select(e => Place(Pose(e.h, e.p), Vector3.zero)).ToList();
                    for (var k = 0; k < order.Count; k++)
                    {
                        var rest = bodies.Skip(k + 1).SelectMany(b => b).ToList();
                        var restTree = rest.Count > 0 ? new Node(rest, 0, rest.Count) : null;
                        var start = Cross(hull, hullTree, bodies[k], int.MaxValue).crossed;
                        var down = Down(order[k].h);
                        for (var d = 0.1f; d <= SweepDrop + 0.01f; d += 0.1f)
                        {
                            var moved = bodies[k].Select(t => new Triangle(t.a + down * d, t.b + down * d, t.c + down * d, t.owner)).ToList();
                            if (restTree != null)
                            {
                                var hit = Cross(rest, restTree, moved, 0);
                                if (hit.crossed > 0 || hit.contacts.Count > 0)
                                    return false;
                            }
                            if (Cross(hull, hullTree, moved, start + 10).crossed > start + 10)
                                return false;
                        }
                    }
                    return true;
                }

                var orders = new List<(string name, List<(Vector4 pose, int clip)> list)>
                {
                    ("least clipping", alone.OrderBy(a => a.clip).ThenByDescending(a => a.pose.y).ToList()),
                    ("top first", alone.OrderByDescending(a => a.pose.y).ThenByDescending(a => Mathf.Abs(a.pose.x)).ThenBy(a => a.clip).ToList()),
                    ("outboard first", alone.OrderByDescending(a => Mathf.Abs(a.pose.x)).ThenByDescending(a => a.pose.y).ToList()),
                    ("ends first", alone.OrderByDescending(a => Mathf.Abs(a.pose.z)).ThenByDescending(a => a.pose.y).ToList()),
                };
                for (var seed = 1; seed <= 8; seed++)
                {
                    var random = new System.Random(seed);
                    orders.Add(($"shuffle {seed}", alone.OrderBy(_ => random.Next()).ToList()));
                }
                (string name, List<Vector4> layout, int clip) best = (null, new List<Vector4>(), int.MaxValue);
                foreach (var (name, list) in orders)
                {
                    var layout = new List<Vector4>();
                    var bodies = new List<(List<Triangle> tris, Node tree, Bounds box)>();
                    int clip = 0, touching = 0, blocking = 0;
                    foreach (var (pose, poseClip) in list)
                    {
                        var placed = Enumerable.Range(0, mounts.Count).Select(h => Place(Pose(h, pose), Vector3.zero)).ToList();
                        var boxes = placed.Select(tris =>
                        {
                            var box = tris[0].box;
                            foreach (var t in tris) box.Encapsulate(t.box);
                            return box;
                        }).ToList();
                        var clear = placed.Select((tris, i) => (tris, i)).All(e =>
                        {
                            var box = boxes[e.i];
                            box.Expand(2 * SweepGap);
                            return bodies.Where(b => b.box.Intersects(box)).All(b =>
                            {
                                var result = Cross(b.tris, b.tree, e.tris, 0);
                                return result.crossed == 0 && result.contacts.Count == 0 && result.nearest >= SweepGap * SweepGap;
                            });
                        });
                        if (!clear)
                        {
                            touching++;
                            continue;
                        }
                        layout.Add(pose);
                        if (!Releases(layout))
                        {
                            layout.RemoveAt(layout.Count - 1);
                            blocking++;
                            continue;
                        }
                        for (var i = 0; i < placed.Count; i++)
                            bodies.Add((placed[i], new Node(placed[i], 0, placed[i].Count), boxes[i]));
                        clip = Mathf.Max(clip, poseClip);
                    }
                    yield return $"  order {name}: {layout.Count} per hardpoint, worst clipping {clip} triangles; {touching} poses touch a carrier, {blocking} block a release";
                    if (layout.Count > best.layout.Count || layout.Count == best.layout.Count && clip < best.clip)
                        best = (name, layout, clip);
                }
                yield return $"  best: {best.layout.Count} per hardpoint, {best.layout.Count * mounts.Count} in the set ({best.name}), worst clipping {best.clip} triangles";
                foreach (var p in best.layout.OrderBy(p => p.y))
                    yield return $"    new Vector4({p.x:0.0#}f, {p.y:0.0#}f, {p.z:0.0#}f, {p.w:0}f),";
            }
            finally
            {
                Object.DestroyImmediate(aircraft);
            }
        }

        // Moller-Trumbore: whether a ray from origin along direction meets any of the triangles.
        private static bool RayHits(List<Triangle> triangles, Vector3 origin, Vector3 direction)
        {
            foreach (var t in triangles)
            {
                Vector3 ab = t.b - t.a, ac = t.c - t.a, p = Vector3.Cross(direction, ac);
                var det = Vector3.Dot(ab, p);
                if (Mathf.Abs(det) < 1e-9f)
                    continue;
                var s = origin - t.a;
                var u = Vector3.Dot(s, p) / det;
                if (u < 0 || u > 1)
                    continue;
                var q = Vector3.Cross(s, ab);
                var v = Vector3.Dot(direction, q) / det;
                if (v < 0 || u + v > 1)
                    continue;
                if (Vector3.Dot(ac, q) / det > 0)
                    return true;
            }
            return false;
        }

        // The top centre of a stock rack's rounds, in its rounds' own frame: a bay carrier hangs from here.
        internal static (Vector3 top, Quaternion rotation) StackTop(Transform mount, IList<Transform> seats)
        {
            var rotation = seats[0].localRotation;
            var points = seats.SelectMany(s => s.GetComponentsInChildren<MeshFilter>().SelectMany(f => f.sharedMesh.vertices
                .Select(v => Quaternion.Inverse(rotation) * mount.InverseTransformPoint(f.transform.TransformPoint(v))))).ToList();
            return (new Vector3((points.Min(v => v.x) + points.Max(v => v.x)) / 2, points.Max(v => v.y), (points.Min(v => v.z) + points.Max(v => v.z)) / 2), rotation);
        }

        internal static Bounds FoldedEnvelope(GameObject model) => Envelope(model.transform, Visible(model));

        private static IEnumerable<Renderer> Visible(GameObject root)
        {
            var lower = new HashSet<Renderer>();
            foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
            {
                var levels = group.GetLODs();
                if (levels.Length > 1)
                    lower.UnionWith(levels.Skip(1).SelectMany(l => l.renderers).Except(levels[0].renderers));
            }
            return root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !lower.Contains(r)
                && (r is SkinnedMeshRenderer skin && skin.sharedMesh != null
                    || r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null));
        }

        private static IEnumerable<Triangle> Triangles(Renderer renderer, string owner)
        {
            Mesh baked = null;
            try
            {
                Mesh mesh;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    baked = new Mesh();
                    skin.BakeMesh(baked, false);
                    mesh = baked;
                }
                else
                    mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var matrix = renderer.localToWorldMatrix;
                for (var i = 0; i < vertices.Length; i++)
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                for (var sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles)
                        continue;
                    var indices = mesh.GetTriangles(sub);
                    for (var i = 0; i < indices.Length; i += 3)
                    {
                        var a = vertices[indices[i]];
                        var b = vertices[indices[i + 1]];
                        var c = vertices[indices[i + 2]];
                        if (Vector3.Cross(b - a, c - a).sqrMagnitude > 0)
                            yield return new Triangle(a, b, c, owner);
                    }
                }
            }
            finally
            {
                if (baked != null)
                    Object.DestroyImmediate(baked);
            }
        }

        private static Bounds Envelope(Transform root, IEnumerable<Renderer> renderers)
        {
            Bounds? bounds = null;
            foreach (var renderer in renderers)
            foreach (var triangle in Triangles(renderer, renderer.name))
            {
                var a = root.InverseTransformPoint(triangle.a);
                var box = bounds ?? new Bounds(a, Vector3.zero);
                box.Encapsulate(a);
                box.Encapsulate(root.InverseTransformPoint(triangle.b));
                box.Encapsulate(root.InverseTransformPoint(triangle.c));
                bounds = box;
            }
            return bounds ?? throw new InvalidDataException("Missing LOD0 geometry");
        }

        private static string Measure(Renderer[] visible, Renderer[] own, Placement placement, List<Placement> all)
        {
            var root = placement.interloper.transform;
            if (own.Length == 0)
                return "inconclusive: missing LOD0 geometry";
            var box = own[0].bounds;
            foreach (var renderer in own)
                box.Encapsulate(renderer.bounds);
            box.Expand(2 * Reach);

            var obstacles = new List<Triangle>();
            foreach (var renderer in visible)
            {
                if (renderer.transform.IsChildOf(root) || !renderer.bounds.Intersects(box))
                    continue;
                var other = all.FirstOrDefault(p => renderer.transform.IsChildOf(p.interloper.transform));
                var label = other != null ? $"Interloper {other.where} {renderer.name}"
                    : renderer.transform.IsChildOf(root.parent) ? "mount " + renderer.name : renderer.name;
                obstacles.AddRange(Triangles(renderer, label).Where(t => t.box.Intersects(box)));
            }
            if (obstacles.Count == 0)
                return $"sampled clearance: no nearby triangles within {Reach:F2} m";
            var tree = new Node(obstacles, 0, obstacles.Count);
            var result = new Result();
            foreach (var renderer in own)
            foreach (var triangle in Triangles(renderer, renderer.name))
                tree.Check(obstacles, triangle, result);
            return result.ToString();
        }

        private const float MaxDrop = 0.8f, DropStep = 0.01f;

        // How far the carrier must drop along its own down axis below a single pylon before none of its triangles cross the
        // airframe's. The mount's own rack and the other carriers are left out: an adapter replaces the first, and the second
        // move with it.
        private static string Drop(Renderer[] visible, Renderer[] own, Placement placement, List<Placement> all)
        {
            var root = placement.interloper.transform;
            var down = -root.up;
            var mine = own.SelectMany(r => Triangles(r, r.name)).ToList();
            var box = own[0].bounds;
            foreach (var renderer in own)
                box.Encapsulate(renderer.bounds);
            box.Expand(2 * (Reach + MaxDrop));
            var obstacles = visible.Where(r => !r.transform.IsChildOf(root.parent) && !all.Any(p => r.transform.IsChildOf(p.interloper.transform))
                    && r.bounds.Intersects(box))
                .SelectMany(r => Triangles(r, r.name)).Where(t => t.box.Intersects(box)).ToList();
            if (obstacles.Count == 0)
                return "no airframe within reach";
            var tree = new Node(obstacles, 0, obstacles.Count);
            Result result = null;
            for (var drop = 0f; drop <= MaxDrop + DropStep / 2; drop += DropStep)
            {
                result = new Result();
                var offset = down * drop;
                foreach (var t in mine)
                    tree.Check(obstacles, new Triangle(t.a + offset, t.b + offset, t.c + offset, t.owner), result);
                if (result.crossings.Count == 0)
                    return drop == 0 ? "no airframe crossings" : $"clears the airframe at a {drop:F2} m drop (sampled clearance {Mathf.Sqrt(result.nearest):F3} m, {result.pair})";
            }
            return $"still crosses the airframe at a {MaxDrop:F2} m drop: " + string.Join(", ", result.crossings);
        }

        private sealed class Result
        {
            public float nearest = Reach * Reach;
            public string pair;
            public readonly SortedSet<string> crossings = new SortedSet<string>();
            public readonly SortedSet<string> contacts = new SortedSet<string>();
            public int crossed;

            public override string ToString()
            {
                contacts.ExceptWith(crossings);
                var overlap = crossings.Count == 0 ? "" : "possible overlap (triangle crossings): " + string.Join(", ", crossings);
                if (contacts.Count > 0)
                    return overlap + (overlap == "" ? "" : "; ") + "inconclusive contact: " + string.Join(", ", contacts);
                if (overlap != "")
                    return overlap;
                return pair == null ? $"sampled clearance: no vertex within {Reach:F2} m"
                    : $"sampled clearance {Mathf.Sqrt(nearest):F3} m ({pair})";
            }
        }

        private readonly struct Triangle
        {
            public readonly Vector3 a, b, c;
            public readonly string owner;
            public readonly Bounds box;

            public Triangle(Vector3 a, Vector3 b, Vector3 c, string owner)
            {
                this.a = a;
                this.b = b;
                this.c = c;
                this.owner = owner;
                var bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                bounds.Encapsulate(c);
                box = bounds;
            }

            public float Separation(Triangle other)
            {
                var ab = b - a;
                var bc = c - b;
                var ca = a - c;
                var normal = Vector3.Cross(ab, bc);
                var otherNormal = Vector3.Cross(other.b - other.a, other.c - other.b);
                var margin = Mathf.Max(Separation(other, normal), Separation(other, otherNormal));
                if (margin > Contact)
                    return margin;
                margin = Mathf.Max(margin, EdgeSeparation(other, ab, normal));
                margin = Mathf.Max(margin, EdgeSeparation(other, bc, normal));
                margin = Mathf.Max(margin, EdgeSeparation(other, ca, normal));
                if (margin >= -Contact && margin <= Contact)
                {
                    margin = Mathf.Max(margin, Separation(other, Vector3.Cross(otherNormal, other.b - other.a)));
                    margin = Mathf.Max(margin, Separation(other, Vector3.Cross(otherNormal, other.c - other.b)));
                    margin = Mathf.Max(margin, Separation(other, Vector3.Cross(otherNormal, other.a - other.c)));
                }
                return margin;
            }

            private float EdgeSeparation(Triangle other, Vector3 edge, Vector3 normal)
            {
                var gap = Separation(other, Vector3.Cross(normal, edge));
                gap = Mathf.Max(gap, Separation(other, Vector3.Cross(edge, other.b - other.a)));
                gap = Mathf.Max(gap, Separation(other, Vector3.Cross(edge, other.c - other.b)));
                return Mathf.Max(gap, Separation(other, Vector3.Cross(edge, other.a - other.c)));
            }

            private float Separation(Triangle other, Vector3 axis)
            {
                var length = axis.magnitude;
                if (length == 0)
                    return float.NegativeInfinity;
                axis /= length;
                float x = Vector3.Dot(b - a, axis), y = Vector3.Dot(c - a, axis);
                float u = Vector3.Dot(other.a - a, axis), v = Vector3.Dot(other.b - a, axis), w = Vector3.Dot(other.c - a, axis);
                return Mathf.Max(Mathf.Min(0, Mathf.Min(x, y)) - Mathf.Max(u, Mathf.Max(v, w)),
                    Mathf.Min(u, Mathf.Min(v, w)) - Mathf.Max(0, Mathf.Max(x, y)));
            }

            public float DistanceSquared(Vector3 p) => (ClosestOnTriangle(p, a, b, c) - p).sqrMagnitude;
        }

        private sealed class Node
        {
            private readonly Bounds box;
            private readonly Node left, right;
            private readonly int start, end;

            public Node(List<Triangle> triangles, int start, int count)
            {
                this.start = start;
                end = start + count;
                var bounds = triangles[start].box;
                for (var i = start + 1; i < end; i++)
                    bounds.Encapsulate(triangles[i].box);
                box = bounds;
                if (count <= 8)
                    return;
                var size = box.size;
                var axis = size.x > size.y ? 0 : 1;
                if (size.z > size[axis])
                    axis = 2;
                triangles.Sort(start, count, Comparer<Triangle>.Create((a, b) => a.box.center[axis].CompareTo(b.box.center[axis])));
                left = new Node(triangles, start, count / 2);
                right = new Node(triangles, start + count / 2, count - count / 2);
            }

            public void Check(List<Triangle> obstacles, Triangle own, Result result)
            {
                var limit = Mathf.Max(result.nearest, Contact * Contact);
                if (GapSquared(box, own.box) > limit)
                    return;
                if (left != null)
                {
                    left.Check(obstacles, own, result);
                    right.Check(obstacles, own, result);
                    return;
                }
                for (var i = start; i < end; i++)
                {
                    var other = obstacles[i];
                    var gap = GapSquared(other.box, own.box);
                    if (gap > limit)
                        continue;
                    var distance = Mathf.Min(other.DistanceSquared(own.a),
                        Mathf.Min(other.DistanceSquared(own.b), other.DistanceSquared(own.c)));
                    var separation = gap <= Contact * Contact ? own.Separation(other) : float.PositiveInfinity;
                    if (distance < result.nearest)
                    {
                        result.nearest = distance;
                        result.pair = own.owner + " / " + other.owner;
                    }
                    if (separation < -Contact)
                    {
                        result.crossings.Add(own.owner + " / " + other.owner);
                        result.crossed++;
                    }
                    else if (separation <= Contact || distance <= Contact * Contact)
                        result.contacts.Add(own.owner + " / " + other.owner);
                }
            }

            private static float GapSquared(Bounds a, Bounds b) =>
                Vector3.Max(Vector3.zero, Vector3.Max(a.min - b.max, b.min - a.max)).sqrMagnitude;
        }

        // Ericson, Real-Time Collision Detection 5.1.5.
        private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            var vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            var vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            var va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            var denom = 1 / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        private static SerializedProperty HardpointSets(GameObject aircraft)
        {
            foreach (var behaviour in aircraft.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null))
            {
                var sets = new SerializedObject(behaviour).FindProperty("hardpointSets");
                if (sets != null)
                    return sets;
            }
            throw new InvalidDataException(aircraft.name + " has no hardpointSets");
        }

        private static string Stock(string relative) => BlueprinterSettings.GameAssetRootFolder + "/" + relative;

        private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new FileNotFoundException(path);
    }
}
