using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // Imports Razor, the airframe every LRMC carrier flies, as a prefab: one transform per moving part (the bay doors on
    // their hinge pivots, the pusher shoes, the wings and fins) and the two Scythe seats, in the carriage pose.
    // The model comes from art/source/razor/export_razor.py (Blender) and its paint from paint_razor.py, both written to
    // .local/razor-export.
    // Re-runnable: each run rewrites the meshes and the prefab in place and keeps their GUIDs.
    public static class Lrmc2ModelImport
    {
        private const string ModelFolder = "Assets/BaanishArmory/Lrmc2";
        internal const string PrefabPath = ModelFolder + "/baanish_lrmc2_interloper.prefab";
        private const string MeshPath = ModelFolder + "/baanish_lrmc2_interloper_mesh.asset";
        internal const string MaterialPath = ModelFolder + "/Interloper.mat";
        private const string ClipPath = ModelFolder + "/Interloper.anim";
        // The pylon adapter's detail levels, finest first, as the export names them.
        private static readonly string[] AdapterLevels = { "adapter", "adapter_lod1", "adapter_lod2" };
        internal static readonly string[] AdapterMeshPaths = AdapterLevels.Select(level => $"{ModelFolder}/baanish_razor_{level}_mesh.asset").ToArray();
        internal static string ExportFolder => Path.Combine(ArmoryArt.Workspace, ".local", "razor-export");
        private static readonly string[] Channels =
        {
            "localPosition.x", "localPosition.y", "localPosition.z",
            "localRotation.x", "localRotation.y", "localRotation.z", "localRotation.w",
            "localScale.x", "localScale.y", "localScale.z"
        };

        [Serializable]
        private sealed class Node
        {
            public string name;
            public string parent;
            public float[] position;
            public float[] forward;
            public float[] up;
            public float[] vertices;
            public float[] normals;
            public float[] uv;
            public int[] indices;
            public int lod;
            public bool interior;
            public float[] motion;
        }

        [Serializable]
        private sealed class Model
        {
            public Node[] nodes;
            public float fps;
            public int frames;
            public int[] openFrames;
        }

        [MenuItem("Baanish Armory/Import LRMC-2 Interloper")]
        public static void Import()
        {
            var model = JsonUtility.FromJson<Model>(File.ReadAllText(Path.Combine(ExportFolder, "interloper.json")));
            var triangles = Validate(model);
            var material = ArmoryArt.AuthorBaked(ExportFolder, "Interloper", MaterialPath);
            KeepFullSize(AssetDatabase.GetAssetPath(material.GetTexture("_BaseMap")));
            for (var level = 0; level < AdapterLevels.Length; level++)
                ArmoryArt.ImportMesh(Path.Combine(ExportFolder, AdapterLevels[level] + ".json"), AdapterMeshPaths[level]);
            var meshes = ImportMeshes(model.nodes.Where(n => n.lod >= 0).ToList());
            var levels = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };

            var objects = new Dictionary<string, GameObject>();
            var root = new GameObject(model.nodes[0].name);
            try
            {
                foreach (var node in model.nodes)
                {
                    var go = node.parent == "" ? root : new GameObject(node.name);
                    if (go != root)
                        go.transform.SetParent(objects[node.parent].transform, false);
                    go.transform.localPosition = Vec(node.position, 0);
                    go.transform.localRotation = Quaternion.LookRotation(Vec(node.forward, 0), Vec(node.up, 0));
                    // A part that moves starts in its first pose, since a channel that never changes gets no curve.
                    if (node.motion.Length != 0)
                    {
                        Pose(node, 0, out var position, out var rotation, out var scale);
                        go.transform.localPosition = position;
                        go.transform.localRotation = rotation;
                        go.transform.localScale = scale;
                    }
                    objects.Add(node.name, go);
                    if (!meshes.TryGetValue(node.name, out var mesh))
                        continue;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.enabled = !node.interior || model.openFrames[0] == 0;
                    levels[node.lod].Add(renderer);
                }
                var group = root.AddComponent<LODGroup>();
                group.SetLODs(new[]
                {
                    new LOD(0.28f, levels[0].ToArray()),
                    new LOD(0.075f, levels[1].ToArray()),
                    new LOD(0f, levels[2].ToArray())
                });
                group.RecalculateBounds();
                var animation = root.AddComponent<Animation>();
                animation.playAutomatically = false;
                var clip = ImportClip(model, root.transform, objects);
                animation.AddClip(clip, clip.name);
                animation.clip = clip;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out var saved);
                if (!saved)
                    throw new IOException("Could not save " + PrefabPath);
                CheckPoses(model, clip);
                AssetDatabase.SaveAssets();
                Debug.Log($"[LRMC-2] Imported {model.nodes.Length} transforms, {meshes.Count} meshes into {PrefabPath}. " +
                          $"LOD0/1/2 triangles: {string.Join("/", triangles)}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static int[] Validate(Model model)
        {
            if (model.fps <= 0 || model.frames < 2 || model.openFrames?.Length != 2 ||
                model.openFrames[0] < 0 || model.openFrames[0] > model.openFrames[1] || model.openFrames[1] >= model.frames)
                throw new InvalidDataException("Invalid animation timing or interior visibility interval.");
            var triangles = new int[3];
            foreach (var node in model.nodes)
            {
                if (node.motion.Length != 0 && node.motion.Length != model.frames * Channels.Length)
                    throw new InvalidDataException("Incomplete animation on " + node.name);
                if (node.lod == -1 && node.indices.Length == 0)
                    continue;
                var count = node.vertices.Length / 3;
                if (node.lod < 0 || node.lod >= triangles.Length || node.indices.Length == 0 || node.indices.Length % 3 != 0 ||
                    node.vertices.Length != count * 3 || node.normals.Length != count * 3 || node.uv.Length != count * 2 ||
                    node.indices.Any(index => index < 0 || index >= count))
                    throw new InvalidDataException("Invalid mesh data on " + node.name);
                triangles[node.lod] += node.indices.Length / 3;
            }
            if (triangles[0] > 22425 || triangles[0] <= triangles[1] || triangles[1] <= triangles[2] || triangles[2] == 0)
                throw new InvalidDataException($"Expected 22425 >= LOD0 > LOD1 > LOD2 > 0 triangles, got {string.Join("/", triangles)}.");
            if (!model.nodes.Any(n => n.name == "Body" && n.lod == 0))
                throw new InvalidDataException("Missing LOD0 Body mesh.");
            return triangles;
        }

        // The lettering needs the whole 4096 px atlas; a texture imports at 2048 px by default.
        internal static void KeepFullSize(string texturePath)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.maxTextureSize = 4096;
            importer.SaveAndReimport();
        }

        private static AnimationClip ImportClip(Model model, Transform root, Dictionary<string, GameObject> objects)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            if (!clip)
            {
                clip = new AnimationClip { name = "Interloper", legacy = true };
                AssetDatabase.CreateAsset(clip, ClipPath);
            }
            clip.ClearCurves();
            clip.frameRate = model.fps;
            clip.wrapMode = WrapMode.Once;
            var visibility = new AnimationCurve();
            void Visible(int frame, float value) => visibility.AddKey(
                new Keyframe(frame / model.fps, value, float.PositiveInfinity, float.PositiveInfinity));
            if (model.openFrames[0] > 0)
                Visible(0, 0);
            Visible(model.openFrames[0], 1);
            if (model.openFrames[1] + 1 < model.frames)
                Visible(model.openFrames[1] + 1, 0);

            foreach (var node in model.nodes)
            {
                var path = AnimationUtility.CalculateTransformPath(objects[node.name].transform, root);
                if (node.interior && node.lod >= 0)
                    clip.SetCurve(path, typeof(MeshRenderer), "m_Enabled", visibility);
                if (node.motion.Length == 0)
                    continue;
                KeepTurnsShort(node.motion);
                // Position, rotation and scale each get curves only if they move, with keys only where they do.
                foreach (var (first, count) in new[] { (0, 3), (3, 4), (7, 3) })
                {
                    float Value(int frame, int channel) => node.motion[frame * Channels.Length + channel];
                    bool Moves(int from, int to) => Enumerable.Range(first, count).Any(channel => Value(from, channel) != Value(to, channel));
                    var frames = Enumerable.Range(0, model.frames).Where(frame => frame == 0 || frame == model.frames - 1 ||
                        Moves(frame - 1, frame) || Moves(frame, frame + 1)).ToArray();
                    if (frames.Length == 2 && !Moves(0, model.frames - 1))
                        continue;
                    // Each key takes the motion's own slope on either side, so a part holds still between two keys far apart.
                    float Slope(int from, int channel) =>
                        from < 0 || from + 1 >= model.frames ? 0 : (Value(from + 1, channel) - Value(from, channel)) * model.fps;
                    for (var channel = first; channel < first + count; channel++)
                        clip.SetCurve(path, typeof(Transform), Channels[channel], new AnimationCurve(frames.Select(frame =>
                            new Keyframe(frame / model.fps, Value(frame, channel), Slope(frame - 1, channel), Slope(frame, channel))).ToArray()));
                }
            }
            EditorUtility.SetDirty(clip);
            return clip;
        }

        // The saved prefab, played by the clip, must show every part where the export puts it.
        private static void CheckPoses(Model model, AnimationClip clip)
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            try
            {
                var parts = root.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.name);
                for (var frame = 0; frame < model.frames; frame++)
                {
                    clip.SampleAnimation(root, frame / model.fps);
                    foreach (var node in model.nodes.Where(n => n.motion.Length != 0))
                    {
                        Pose(node, frame, out var position, out var rotation, out var scale);
                        var part = parts[node.name];
                        if ((part.localPosition - position).magnitude > 1e-4f || (part.localScale - scale).magnitude > 1e-4f ||
                            Quaternion.Angle(part.localRotation, rotation) > 0.1f)
                            throw new InvalidDataException($"{node.name} is out of place at frame {frame}.");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void Pose(Node node, int frame, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            var at = frame * Channels.Length;
            var m = node.motion;
            position = new Vector3(m[at], m[at + 1], m[at + 2]);
            rotation = new Quaternion(m[at + 3], m[at + 4], m[at + 5], m[at + 6]);
            scale = new Vector3(m[at + 7], m[at + 8], m[at + 9]);
        }

        // A rotation and its negative are the same pose, and only the nearer one interpolates the short way. Unity's own
        // EnsureQuaternionContinuity also replaces the slopes.
        private static void KeepTurnsShort(float[] motion)
        {
            for (var at = Channels.Length + 3; at < motion.Length; at += Channels.Length)
                if (Enumerable.Range(at, 4).Sum(i => motion[i] * motion[i - Channels.Length]) < 0)
                    for (var i = at; i < at + 4; i++)
                        motion[i] = -motion[i];
        }

        // All part meshes live in one asset: the first is the main object, the rest are sub-assets, matched by name.
        private static Dictionary<string, Mesh> ImportMeshes(List<Node> nodes)
        {
            var existing = AssetDatabase.LoadAllAssetsAtPath(MeshPath).OfType<Mesh>().ToDictionary(m => m.name);
            var meshes = new Dictionary<string, Mesh>();
            foreach (var node in nodes)
            {
                var name = "baanish_lrmc2_" + node.name;
                if (!existing.TryGetValue(name, out var mesh))
                {
                    mesh = new Mesh { name = name };
                    if (meshes.Count == 0 && existing.Count == 0)
                        AssetDatabase.CreateAsset(mesh, MeshPath);
                    else
                        AssetDatabase.AddObjectToAsset(mesh, MeshPath);
                }
                mesh.Clear();
                var count = node.vertices.Length / 3;
                mesh.indexFormat = count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                mesh.SetVertices(Enumerable.Range(0, count).Select(i => Vec(node.vertices, i)).ToList());
                mesh.SetNormals(Enumerable.Range(0, count).Select(i => Vec(node.normals, i)).ToList());
                mesh.SetUVs(0, Enumerable.Range(0, count).Select(i => new Vector2(node.uv[i * 2], node.uv[i * 2 + 1])).ToList());
                mesh.SetTriangles(node.indices, 0);
                mesh.RecalculateTangents();
                if (mesh.GetIndexCount(0) != node.indices.Length || mesh.tangents.Length != count)
                    throw new InvalidDataException("Incomplete triangles or tangents on " + node.name);
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                meshes[node.name] = mesh;
            }
            foreach (var stale in existing.Values.Where(m => !meshes.Values.Contains(m)))
                Object.DestroyImmediate(stale, true);
            return meshes;
        }

        private static Vector3 Vec(float[] xyz, int i) => new Vector3(xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]);
    }
}
