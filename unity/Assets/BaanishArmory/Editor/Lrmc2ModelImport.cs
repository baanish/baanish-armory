using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // Imports the LRMC-2 Interloper blockout as a prefab: one transform per moving part (bay doors on their hinge
    // pivots, the four pushers, the wings and fins) and the two Scythe seats, in the carriage pose.
    // The model comes from art/source/lrmc2/export_lrmc2.py (Blender), written to .local/lrmc2-export.
    // Re-runnable: each run rewrites the meshes and the prefab in place and keeps their GUIDs.
    public static class Lrmc2ModelImport
    {
        private const string ModelFolder = "Assets/BaanishArmory/Lrmc2";
        internal const string PrefabPath = ModelFolder + "/baanish_lrmc2_interloper.prefab";
        private const string MeshPath = ModelFolder + "/baanish_lrmc2_interloper_mesh.asset";
        internal const string MaterialPath = ModelFolder + "/Interloper.mat";
        private const string ClipPath = ModelFolder + "/Interloper.anim";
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
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var export = Path.Combine(workspace, ".local", "lrmc2-export");
            var model = JsonUtility.FromJson<Model>(File.ReadAllText(Path.Combine(export, "interloper.json")));
            var triangles = Validate(model);
            var material = ImportMaterial(export);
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
                    if (node.motion.Length != 0)
                        go.transform.localScale = new Vector3(node.motion[7], node.motion[8], node.motion[9]);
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
            if (triangles[0] > 3474 || triangles[0] <= triangles[1] || triangles[1] <= triangles[2] || triangles[2] == 0)
                throw new InvalidDataException($"Expected 3474 >= LOD0 > LOD1 > LOD2 > 0 triangles, got {string.Join("/", triangles)}.");
            if (!model.nodes.Any(n => n.name == "Body" && n.lod == 0))
                throw new InvalidDataException("Missing LOD0 Body mesh.");
            return triangles;
        }

        private static Texture2D ImportTexture(string export, string file, TextureImporterType type)
        {
            var path = ModelFolder + "/" + file;
            File.Copy(Path.Combine(export, file), path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = type;
            importer.sRGBTexture = type != TextureImporterType.NormalMap;
            importer.maxTextureSize = 4096;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path) ?? throw new IOException("Could not load " + path);
        }

        private static Material ImportMaterial(string export)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("Missing URP Lit shader.");
            var color = ImportTexture(export, "Interloper.png", TextureImporterType.Default);
            var normal = ImportTexture(export, "InterloperNormal.png", TextureImporterType.NormalMap);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!material)
            {
                material = new Material(shader) { name = "Interloper" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_SmoothnessTextureChannel", 1);
            material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            EditorUtility.SetDirty(material);
            return material;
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
                for (var channel = 0; channel < Channels.Length; channel++)
                {
                    var keys = new Keyframe[model.frames];
                    for (var frame = 0; frame < model.frames; frame++)
                        keys[frame] = new Keyframe(frame / model.fps, node.motion[frame * Channels.Length + channel]);
                    clip.SetCurve(path, typeof(Transform), Channels[channel], new AnimationCurve(keys));
                }
            }
            clip.EnsureQuaternionContinuity();
            EditorUtility.SetDirty(clip);
            return clip;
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
