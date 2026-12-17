using System;
using System.IO;
using System.Linq;
using Blueprinter;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BaanishArmory.Editor
{
    // The Armory's own meshes and paint. Every weapon model and texture the bundle ships comes through here from
    // the generators under art/source; none is copied or reshaped from the game's.
    internal static class ArmoryArt
    {
        internal const string ModFolder = "Assets/Blueprinter/Mods/baanish-armory";
        internal const string RailMesh = ModFolder + "/karambit/baanish_karambit_rail_mesh.asset";
        internal const string RailMaterial = ModFolder + "/karambit/baanish_karambit_rail.mat";

        [Serializable] private sealed class Submesh { public int[] indices; }

        [Serializable]
        private sealed class Model
        {
            public float[] vertices;
            public float[] normals;
            public float[] uv;
            public Submesh[] submeshes;
        }

        internal static string Workspace => Directory.GetParent(Application.dataPath).Parent.FullName;

        // Writes the generator's JSON into the mesh asset in place, so an existing asset keeps its GUID.
        internal static Mesh ImportMesh(string jsonPath, string assetPath)
        {
            var model = JsonUtility.FromJson<Model>(File.ReadAllText(jsonPath));
            var count = model.vertices.Length / 3;
            if (count == 0 || model.normals.Length != count * 3 || model.uv.Length != count * 2)
                throw new InvalidDataException("Invalid generated mesh: " + jsonPath);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            var created = mesh == null;
            if (created)
                mesh = new Mesh();
            mesh.Clear();
            mesh.name = Path.GetFileNameWithoutExtension(assetPath);
            mesh.indexFormat = count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(Enumerable.Range(0, count).Select(i => new Vector3(model.vertices[i * 3], model.vertices[i * 3 + 1], model.vertices[i * 3 + 2])).ToList());
            mesh.SetNormals(Enumerable.Range(0, count).Select(i => new Vector3(model.normals[i * 3], model.normals[i * 3 + 1], model.normals[i * 3 + 2])).ToList());
            mesh.SetUVs(0, Enumerable.Range(0, count).Select(i => new Vector2(model.uv[i * 2], model.uv[i * 2 + 1])).ToList());
            mesh.subMeshCount = model.submeshes.Length;
            for (var i = 0; i < model.submeshes.Length; i++)
                mesh.SetTriangles(model.submeshes[i].indices, i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (created)
                AssetDatabase.CreateAsset(mesh, assetPath);
            else
                EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // A URP Lit material over a model's baked maps (art/source/bake.py): <name>.png is the albedo with smoothness
        // in alpha, <name>_normal.png the tangent-space normal map and <name>_ao.png the ambient occlusion.
        // Blueprinter rebinds bundle materials to the game's own Lit shader, which ships only the keyword variants the
        // game's materials use. Smoothness read from albedo alpha has no such variant, so in game it fell back to the
        // uniform _Smoothness of 1 and the weapons read as mirrors. The material therefore takes the stock stores'
        // layout: a metallic-gloss map (<name>_metallic.png) with metallic 0 and the baked smoothness in alpha.
        internal static Material AuthorBaked(string artDir, string name, string materialPath)
        {
            var stem = Path.Combine(Path.GetDirectoryName(materialPath), Path.GetFileNameWithoutExtension(materialPath));
            var albedo = ImportTexture(Path.Combine(artDir, name + ".png"), stem + ".png", TextureImporterType.Default, true);
            var normal = ImportTexture(Path.Combine(artDir, name + "_normal.png"), stem + "_normal.png", TextureImporterType.NormalMap, false);
            var occlusion = ImportTexture(Path.Combine(artDir, name + "_ao.png"), stem + "_ao.png", TextureImporterType.Default, false);
            var gloss = AuthorGlossMap(Path.Combine(artDir, name + ".png"), stem + "_metallic.png");
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? throw new InvalidOperationException("Missing URP Lit shader.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.shader = shader;
            material.name = Path.GetFileNameWithoutExtension(materialPath);
            material.shaderKeywords = new[] { "_METALLICSPECGLOSSMAP", "_NORMALMAP", "_OCCLUSIONMAP" };
            material.SetTexture("_BaseMap", albedo);
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_MetallicGlossMap", gloss);
            material.SetFloat("_Metallic", 0);
            material.SetFloat("_Smoothness", 1f);
            material.SetFloat("_SmoothnessTextureChannel", 0);
            material.SetTexture("_BumpMap", normal);
            material.SetFloat("_BumpScale", 1f);
            material.SetTexture("_OcclusionMap", occlusion);
            material.SetFloat("_OcclusionStrength", 1f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Unpainted atlas texels are black with alpha 255; they get smoothness 0 so the distant mips, which average them
        // into the painted islands, stay matte.
        private static Texture2D AuthorGlossMap(string albedoSource, string glossPath)
        {
            var albedo = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            albedo.LoadImage(File.ReadAllBytes(albedoSource));
            var pixels = albedo.GetPixels32();
            for (var i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                pixels[i] = new Color32(0, 0, 0, p.r == 0 && p.g == 0 && p.b == 0 && p.a == 255 ? (byte)0 : p.a);
            }
            var gloss = new Texture2D(albedo.width, albedo.height, TextureFormat.RGBA32, false);
            gloss.SetPixels32(pixels);
            File.WriteAllBytes(glossPath, gloss.EncodeToPNG());
            Object.DestroyImmediate(albedo);
            Object.DestroyImmediate(gloss);
            return ImportTexture(glossPath, glossPath, TextureImporterType.Default, false);
        }

        private static Texture2D ImportTexture(string source, string texturePath, TextureImporterType type, bool srgb)
        {
            if (Path.GetFullPath(source) != Path.GetFullPath(texturePath))
                File.Copy(source, texturePath, true);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
        }

        // The Karambit lane rail (art/source/karambit/model_rail.py), drawn in the frame of the game's single missile
        // rail so the external racks fit it to each tandem lane. Every other rail and adapter is the game's own part.
        internal static (Mesh rail, Material paint) AuthorLaneRail()
        {
            var art = Path.Combine(Workspace, ".local", "karambit-art");
            return (ImportMesh(Path.Combine(art, "karambit_rail.json"), RailMesh),
                    AuthorBaked(art, "karambit_rail", RailMaterial));
        }

        // The game's single rail and twin adapter carry the weapons as the game's own racks do, referenced unmodified
        // and never shipped. Every other model the Armory draws is its own.
        internal static bool IsStockMount(MeshFilter filter)
        {
            return new[] { "Mesh/launchpylon1_PLACEHOLDER.asset", "Mesh/pylon_double1_PLACEHOLDER.asset" }
                .Any(path => filter.sharedMesh == AssetDatabase.LoadAssetAtPath<Mesh>(BlueprinterSettings.GameAssetRootFolder + "/" + path));
        }

        // True when the renderer draws nothing from the game: its mesh and every material are the mod's own assets.
        internal static bool IsOwnArt(MeshRenderer renderer)
        {
            return renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null && IsModAsset(filter.sharedMesh) &&
                renderer.sharedMaterials.All(material => material != null && IsModAsset(material) &&
                    material.GetTexturePropertyNames().Select(material.GetTexture).All(texture => texture == null || IsModAsset(texture)));
        }

        private static bool IsModAsset(Object asset) => AssetDatabase.GetAssetPath(asset).StartsWith(ModFolder + "/", StringComparison.Ordinal);
    }
}
