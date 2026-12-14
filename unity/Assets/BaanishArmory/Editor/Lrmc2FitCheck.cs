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
                        result.crossings.Add(own.owner + " / " + other.owner);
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
