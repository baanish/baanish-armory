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
    // Imports the LRMC-2 Interloper blockout as a prefab: one transform per moving part (bay doors on their hinge
    // pivots, the four pushers, the wings and fins) and the two Scythe seats, in the carriage pose.
    // The model comes from art/source/lrmc2/export_lrmc2.py (Blender), written to .local/lrmc2-export.
    // Re-runnable: each run rewrites the meshes and the prefab in place and keeps their GUIDs.
    public static class Lrmc2ModelImport
    {
        private const string ModelFolder = "Assets/BaanishArmory/Lrmc2";
        internal const string PrefabPath = ModelFolder + "/baanish_lrmc2_interloper.prefab";
        private const string MeshPath = ModelFolder + "/baanish_lrmc2_interloper_mesh.asset";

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
            public int[] indices;
        }

        [Serializable] private sealed class Model { public Node[] nodes; }

        [MenuItem("Baanish Armory/Import LRMC-2 Interloper")]
        public static void Import()
        {
            var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
            var model = JsonUtility.FromJson<Model>(File.ReadAllText(Path.Combine(workspace, ".local", "lrmc2-export", "interloper.json")));
            var material = AssetDatabase.LoadAssetAtPath<Material>(BlueprinterSettings.GameAssetRootFolder + "/Material/Missiles4_PLACEHOLDER.mat")
                ?? throw new FileNotFoundException("Missing the stock Missiles4 material.");
            var meshes = ImportMeshes(model.nodes.Where(n => n.indices.Length > 0).ToList());

            var objects = new Dictionary<string, GameObject>();
            foreach (var node in model.nodes)
            {
                var go = new GameObject(node.name);
                if (node.parent != "")
                    go.transform.SetParent(objects[node.parent].transform, false);
                go.transform.localPosition = Vec(node.position, 0);
                go.transform.localRotation = Quaternion.LookRotation(Vec(node.forward, 0), Vec(node.up, 0));
                if (meshes.TryGetValue(node.name, out var mesh))
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = material;
                }
                objects[node.name] = go;
            }
            var root = objects[model.nodes[0].name];
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out var saved);
            Object.DestroyImmediate(root);
            if (!saved)
                throw new IOException("Could not save " + PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LRMC-2] Imported {model.nodes.Length} transforms, {meshes.Count} meshes into {PrefabPath}");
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
                mesh.SetTriangles(node.indices, 0);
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
