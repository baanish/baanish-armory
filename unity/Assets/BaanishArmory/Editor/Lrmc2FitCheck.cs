using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blueprinter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // Fit check of the LRMC-2 Interloper prefab in the stock AShM-300 (AShM1) mounts. For each hardpoint set, the
    // mount is spawned on every hardpoint as the game does (Hardpoint instantiates the mount prefab under its
    // transform), and each stock AShM1 is replaced by an Interloper on the same axis line: tops level (its lugs on
    // the rack face where the AShM1's back sits) and length centres matched. Multi-round mounts are also checked
    // with one Interloper centred under the rack.
    //
    // Per Interloper vertex: if the segment from the stock round's axis out to the vertex crosses any surface (the
    // aircraft, the mount, another Interloper), the vertex is outside the space the stock rounds sit in and the
    // distance past that surface is its interference; otherwise its clearance is the distance to the nearest
    // surface. Writes .local/lrmc2-fit/fit.txt.
    public static class Lrmc2FitCheck
    {
        private const int ProbeLayer = 31;
        private const float Reach = 0.3f;

        // Stock sets that take an AShM-300 mount, with the mounts each offers, and the Darkreach combined bay that
        // spans its front and rear inner bays (no AShM-300 option there, so the stock bay mounts stand in).
        private static readonly (string aircraft, string label, int set, string mount)[] Cases =
        {
            ("FastBomber1", "AB-4", 0, "AShM1_internalx4_stack"),
            ("FastBomber1", "AB-4", 1, "AShM1_internalx4_stack"),
            ("FastBomber1", "AB-4", 3, "AShM1x2"),
            ("Darkreach", "Darkreach", 1, "AShM1_internalx2"),
            ("Darkreach", "Darkreach", 1, "AShM1_internalx4_stack"),
            ("Darkreach", "Darkreach", 2, "AShM1_internalx2"),
            ("Darkreach", "Darkreach", 2, "AShM1_internalx4_stack"),
            ("Darkreach", "Darkreach", 3, "AShM1_internalx2"),
            ("Darkreach", "Darkreach (no stock AShM-300 option)", 0, "AShM1_internalx2"),
            ("Darkreach", "Darkreach (no stock AShM-300 option)", 0, "AShM1_internalx4_stack"),
            ("Multirole1", "KR-67 Ifrit", 4, "AShM1_single"),
            ("Multirole1", "KR-67 Ifrit", 5, "AShM1_single"),
        };

        private sealed class Placement
        {
            public GameObject interloper;
            public Vector3 axisStart, axisEnd;
            public string where;
        }

        private sealed class Surface
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<int> triangles = new List<int>();
            public readonly List<string> owners = new List<string>();
            public readonly Dictionary<Vector3Int, List<int>> grid = new Dictionary<Vector3Int, List<int>>();
        }

        [MenuItem("Baanish Armory/LRMC-2 Interloper fit check")]
        public static void Run()
        {
            GameAssetSetup.InitializeGameTasks();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Physics.queriesHitBackfaces = true;
            var prefab = Load(Lrmc2ModelImport.PrefabPath);
            var body = prefab.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
            var report = new List<string>
            {
                $"Interloper body: {body.size.z:F3} m long, {body.size.x:F3} m wide, {body.size.y:F3} m tall, top at y {body.max.y:F3}",
            };
            foreach (var c in Cases)
                report.AddRange(Check(c.aircraft, c.label, c.set, c.mount, prefab, body));
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var output = Path.Combine(workspace, ".local", "lrmc2-fit");
            Directory.CreateDirectory(output);
            File.WriteAllLines(Path.Combine(output, "fit.txt"), report);
            foreach (var line in report)
                Debug.Log("[LRMC-2 fit] " + line);
        }

        private static IEnumerable<string> Check(string aircraftName, string label, int setIndex, string mountName, GameObject prefab, Bounds body)
        {
            foreach (var centred in new[] { false, true })
            {
                var aircraft = Object.Instantiate(Load(Stock("GameObject/" + aircraftName + "_PLACEHOLDER.prefab")));
                try
                {
                    var set = HardpointSets(aircraft).GetArrayElementAtIndex(setIndex);
                    var title = $"{label} set {setIndex} {set.FindPropertyRelative("name").stringValue}, {mountName}";
                    var mountPrefab = Load(Stock("GameObject/" + mountName + "_PLACEHOLDER.prefab"));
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
                        if (centred && seats.Count == 1)
                            break;
                        var round = seats[0].GetComponent<MeshFilter>().sharedMesh.bounds;
                        stockLength = round.size.z;
                        stockLowest = Mathf.Min(stockLowest, seats.SelectMany(s => s.GetComponentsInChildren<Renderer>()).Min(r => r.bounds.min.y));
                        var lines = centred
                            ? new[] { (axis: new Vector3(seats.Average(s => s.localPosition.x), seats.Average(s => s.localPosition.y), seats.Average(s => s.localPosition.z)),
                                       top: seats.Max(s => s.localPosition.y), where: $"hardpoint {h} centred") }
                            : seats.Select((s, i) => (axis: s.localPosition, top: s.localPosition.y, where: $"hardpoint {h} round {i}")).ToArray();
                        foreach (var line in lines)
                        {
                            var interloper = Object.Instantiate(prefab, mount);
                            interloper.transform.localRotation = Quaternion.identity;
                            interloper.transform.localPosition = new Vector3(line.axis.x, line.top + round.max.y - body.max.y, line.axis.z + round.center.z - body.center.z);
                            var axis = new Vector3(line.axis.x, line.axis.y + round.center.y, line.axis.z + round.center.z);
                            placements.Add(new Placement
                            {
                                interloper = interloper,
                                axisStart = mount.TransformPoint(axis - Vector3.forward * (round.extents.z - 0.05f)),
                                axisEnd = mount.TransformPoint(axis + Vector3.forward * (round.extents.z - 0.05f)),
                                where = line.where,
                            });
                        }
                        foreach (var seat in seats)
                            Object.DestroyImmediate(seat.gameObject);
                    }
                    if (placements.Count == 0)
                        continue;
                    var wheels = aircraft.GetComponentsInChildren<Renderer>().Where(r => r.name.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0
                        || r.name.IndexOf("tire", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    yield return $"{title}, {(centred ? "one Interloper centred on each rack" : "an Interloper on every round's seat")} (stock round {stockLength:F2} m):";
                    foreach (var placement in placements)
                    {
                        var line = Measure(aircraft, placement, placements);
                        if (wheels.Count > 0)
                        {
                            var ground = wheels.Min(r => r.bounds.min.y);
                            var lowest = placement.interloper.GetComponentsInChildren<Renderer>().Min(r => r.bounds.min.y);
                            line += $"; lowest point {lowest - ground:F3} m above the wheel bottoms (stock rounds {stockLowest - ground:F3} m)";
                        }
                        yield return "  " + placement.where + ": " + line;
                    }
                }
                finally
                {
                    Object.DestroyImmediate(aircraft);
                }
            }
        }

        private static string Measure(GameObject aircraft, Placement placement, List<Placement> all)
        {
            var own = placement.interloper.GetComponentsInChildren<MeshFilter>();
            var box = new Bounds(placement.interloper.transform.position, Vector3.zero);
            foreach (var filter in own)
                box.Encapsulate(filter.GetComponent<Renderer>().bounds);
            box.Expand(2 * Reach);

            var surface = new Surface();
            foreach (var renderer in Obstacles(aircraft))
            {
                var label = renderer.transform.IsChildOf(placement.interloper.transform.parent) ? "mount " + renderer.name : renderer.name;
                var other = all.FirstOrDefault(p => p != placement && renderer.transform.IsChildOf(p.interloper.transform));
                if (other != null)
                    label = "the Interloper at " + other.where;
                else if (all.Any(p => renderer.transform.IsChildOf(p.interloper.transform)))
                    continue;
                AddRenderer(surface, renderer, label, box);
            }
            if (surface.owners.Count == 0)
                return $"fits, nothing within {Reach:F2} m";
            BuildGrid(surface);
            var probe = new GameObject("lrmc2 fit probe") { layer = ProbeLayer };
            var probeMesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            probeMesh.SetVertices(surface.vertices);
            probeMesh.SetTriangles(surface.triangles, 0);
            probe.AddComponent<MeshCollider>().sharedMesh = probeMesh;
            Physics.SyncTransforms();

            float worstDepth = 0, nearest = float.MaxValue;
            string depthAt = "", nearAt = "";
            var into = new Dictionary<string, float>();
            var root = placement.interloper.transform;
            foreach (var filter in own)
            {
                foreach (var local in filter.sharedMesh.vertices)
                {
                    var point = filter.transform.TransformPoint(local);
                    var station = root.InverseTransformPoint(point).z;
                    var from = ClosestOnSegment(placement.axisStart, placement.axisEnd, point);
                    if (Physics.Linecast(from, point, out var hit, 1 << ProbeLayer, QueryTriggerInteraction.Ignore))
                    {
                        var depth = Vector3.Distance(hit.point, point);
                        var owner = surface.owners[hit.triangleIndex];
                        into[owner] = Mathf.Max(into.TryGetValue(owner, out var d) ? d : 0, depth);
                        if (depth > worstDepth)
                            (worstDepth, depthAt) = (depth, $"{filter.name} {station:F2} m from the nozzle exit, into {owner}");
                        continue;
                    }
                    var (distance, owner2) = Nearest(surface, point);
                    if (distance < nearest)
                        (nearest, nearAt) = (distance, $"{filter.name} {station:F2} m from the nozzle exit, to {owner2}");
                }
            }
            Object.DestroyImmediate(probe);
            Object.DestroyImmediate(probeMesh);
            var clearance = nearest < Reach ? $"closest {nearest:F3} m ({nearAt})" : $"nothing within {Reach:F2} m";
            if (worstDepth <= 0)
                return "fits, " + clearance;
            var hits = string.Join(", ", into.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value:F3} m"));
            return $"interferes, worst {worstDepth:F3} m ({depthAt}); by surface: {hits}; elsewhere {clearance}";
        }

        // Visible geometry only: the highest-detail LOD, no colliders, no effects.
        private static IEnumerable<Renderer> Obstacles(GameObject aircraft)
        {
            var lesser = new HashSet<Renderer>(aircraft.GetComponentsInChildren<LODGroup>(true)
                .SelectMany(g => g.GetLODs().Skip(1)).SelectMany(l => l.renderers).Where(r => r != null));
            return aircraft.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !lesser.Contains(r)
                && (r is SkinnedMeshRenderer || (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)));
        }

        private static void AddRenderer(Surface surface, Renderer renderer, string owner, Bounds box)
        {
            if (!renderer.bounds.Intersects(box))
                return;
            Mesh mesh;
            Matrix4x4 toWorld;
            if (renderer is SkinnedMeshRenderer skinned)
            {
                mesh = new Mesh();
                skinned.BakeMesh(mesh, true);
                toWorld = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
            }
            else
            {
                mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                toWorld = renderer.localToWorldMatrix;
            }
            var vertices = mesh.vertices.Select(v => toWorld.MultiplyPoint3x4(v)).ToArray();
            for (var sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles)
                    continue;
                var indices = mesh.GetTriangles(sub);
                for (var i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                    var triangle = new Bounds(a, Vector3.zero);
                    triangle.Encapsulate(b);
                    triangle.Encapsulate(c);
                    if (!triangle.Intersects(box))
                        continue;
                    var start = surface.vertices.Count;
                    surface.vertices.Add(a);
                    surface.vertices.Add(b);
                    surface.vertices.Add(c);
                    surface.triangles.Add(start);
                    surface.triangles.Add(start + 1);
                    surface.triangles.Add(start + 2);
                    surface.owners.Add(owner);
                }
            }
        }

        private static Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / Reach);

        private static void BuildGrid(Surface surface)
        {
            for (var t = 0; t < surface.owners.Count; t++)
            {
                Vector3 a = surface.vertices[t * 3], b = surface.vertices[t * 3 + 1], c = surface.vertices[t * 3 + 2];
                var lo = Cell(Vector3.Min(a, Vector3.Min(b, c)));
                var hi = Cell(Vector3.Max(a, Vector3.Max(b, c)));
                for (var x = lo.x; x <= hi.x; x++)
                for (var y = lo.y; y <= hi.y; y++)
                for (var z = lo.z; z <= hi.z; z++)
                {
                    var key = new Vector3Int(x, y, z);
                    if (!surface.grid.TryGetValue(key, out var list))
                        surface.grid[key] = list = new List<int>();
                    list.Add(t);
                }
            }
        }

        private static (float distance, string owner) Nearest(Surface surface, Vector3 p)
        {
            var best = float.MaxValue;
            var owner = "";
            var centre = Cell(p);
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            for (var z = -1; z <= 1; z++)
            {
                if (!surface.grid.TryGetValue(centre + new Vector3Int(x, y, z), out var list))
                    continue;
                foreach (var t in list)
                {
                    var d = (ClosestOnTriangle(p, surface.vertices[t * 3], surface.vertices[t * 3 + 1], surface.vertices[t * 3 + 2]) - p).sqrMagnitude;
                    if (d < best)
                        (best, owner) = (d, surface.owners[t]);
                }
            }
            return (Mathf.Sqrt(best), owner);
        }

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            var ab = b - a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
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
