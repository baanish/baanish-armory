using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Baanish.Boats;

internal sealed class BoatModel
{
    internal readonly Vector3 Hinge;
    internal readonly Vector3[] Cells;
    internal readonly Vector3[] Starts;
    private readonly Dictionary<string, Mesh> near = new(), far = new();
    private readonly Material paint;
    private readonly Material? radiator;

    internal BoatModel(Shader shader, System.Func<string, Vector3> pivot, bool sam = false)
    {
        Texture2D HullMap(string suffix, bool linear, int scale = 1)
        {
            var map = Texture("foil" + suffix, linear, sam);
            if (!sam) return map;
            var hatches = Texture("foil-sam" + suffix, linear, true);
            map.SetPixels(640 / scale, 1148 / scale, hatches.width, hatches.height, hatches.GetPixels());
            map.Apply(true, true);
            Object.Destroy(hatches);
            return map;
        }
        paint = new Material(shader) { name = "Hydrofoil" };
        paint.SetTexture("_BaseMap", HullMap(".png", false));
        paint.SetTexture("_BumpMap", HullMap("-normal.png", true));
        paint.SetTexture("_MetallicGlossMap", HullMap("-metal.png", true, 2));
        paint.EnableKeyword("_NORMALMAP");
        paint.EnableKeyword("_METALLICSPECGLOSSMAP");
        paint.SetFloat("_Smoothness", 1);
        if (!sam)
        {
            radiator = new Material(shader) { name = "Folding array" };
            radiator.SetTexture("_BaseMap", Texture("array.png", false));
            radiator.SetTexture("_BumpMap", Texture("array-normal.png", true));
            radiator.SetTexture("_MetallicGlossMap", Texture("array-metal.png", true));
            radiator.EnableKeyword("_NORMALMAP");
            radiator.EnableKeyword("_METALLICSPECGLOSSMAP");
            radiator.SetFloat("_Smoothness", 1);
        }
        using var data = new BinaryReader(Resource(sam ? "sam.mesh" : "foil.mesh"));
        Vector3 Point() => new(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
        if (!sam) Hinge = Point();
        Cells = new Vector3[sam ? 6 : 8];
        Starts = sam ? new Vector3[6] : Cells;
        for (int i = 0; i < Cells.Length; i++)
        {
            Cells[i] = Point();
            if (sam) Starts[i] = Point();
        }
        foreach (var level in new[] { near, far })
        {
            int count = data.ReadByte();
            for (int p = 0; p < count; p++)
            {
                string name = data.ReadString();
                var offset = name switch
                {
                    "blade0" => Foot(true),
                    "blade1" or "jet" => Foot(false),
                    _ => pivot(name)
                };
                int size = data.ReadUInt16();
                var indices = new int[data.ReadUInt16() * 3];
                var vertices = new Vector3[size];
                var normals = new Vector3[size];
                var uv = new Vector2[size];
                for (int i = 0; i < size; i++)
                {
                    vertices[i] = Point() - offset;
                    normals[i] = Point();
                    uv[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
                }
                for (int i = 0; i < indices.Length; i++) indices[i] = data.ReadUInt16();
                var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = indices };
                mesh.RecalculateTangents();
                level.Add(name, mesh);
            }
        }
    }

    private static Stream Resource(string name) => typeof(BoatModel).Assembly.GetManifestResourceStream(name);

    internal static Texture2D Texture(string file, bool linear, bool readable = false)
    {
        using var data = new BinaryReader(Resource(file));
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
        {
            name = file, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4
        };
        if (!texture.LoadImage(data.ReadBytes((int)data.BaseStream.Length), !readable)) throw new InvalidDataException(file);
        return texture;
    }

    internal void MarkNuclear(Transform bridge, Transform deck)
    {
        var hull = Texture("foil.png", false, true);
        var marks = Texture("foil-trefoil.png", false, true);
        hull.SetPixels(1224, 1351, 116, 116, marks.GetPixels(0, 188, 116, 116));
        hull.SetPixels(1224, 989, 116, 116, marks.GetPixels(116, 188, 116, 116));
        hull.SetPixels(1226, 98, 188, 188, marks.GetPixels(0, 0, 188, 188));
        hull.Apply(true, true);
        Object.Destroy(marks);
        var marked = new Material(paint);
        marked.SetTexture("_BaseMap", hull);
        bridge.GetComponent<MeshRenderer>().sharedMaterial = marked;
        deck.GetComponent<MeshRenderer>().sharedMaterial = marked;
    }

    internal Transform Mount(Transform parent, string name)
    {
        var t = Child(parent, name);
        t.gameObject.AddComponent<MeshFilter>().sharedMesh = near[name];
        t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = name == "radiator" ? radiator : paint;
        return t;
    }

    private static Transform Child(Transform parent, string name)
    {
        var child = new GameObject(name) { layer = parent.gameObject.layer };
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    internal void Section(Transform part, string name)
    {
        part.GetComponent<MeshFilter>().sharedMesh = near[name];
        part.GetComponent<MeshRenderer>().sharedMaterials = new[] { paint };
    }

    private static Vector3 Foot(bool bow) => bow ? new(0, .179f, 2.47f) : new(0, .104f, -2.68f);

    internal Transform Leg(Transform part, int i)
    {
        var leg = Child(part, "strut");
        leg.localPosition = new Vector3(0, -.9f, 0) - part.localPosition;
        Mount(leg, "blade" + i).localPosition = Foot(i == 0);
        Mount(leg, "sleeve" + i);
        Mount(leg, "slider" + i);
        Mount(leg, "post" + i);
        if (i == 1) Mount(leg.GetChild(0), "jet");
        return leg;
    }

    internal static void Extend(Transform leg, bool bow, float fraction)
    {
        var step = Vector3.down * ((bow ? 1.669f : 1.594f) * fraction / 3);
        leg.GetChild(0).localPosition = Foot(bow) + step * 3;
        leg.GetChild(1).localPosition = step;
        leg.GetChild(2).localPosition = step * 2;
        leg.GetChild(3).localPosition = step * 3;
    }

    internal void Distances(GameObject prefab)
    {
        var close = new List<Renderer>();
        var distant = new List<Renderer>();
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            Mesh mesh = filter.sharedMesh;
            if (!mesh || !far.TryGetValue(mesh.name, out var low)) continue;
            var original = filter.GetComponent<MeshRenderer>();
            close.Add(original);
            var parent = mesh.name == "vls" ? filter.transform.parent : filter.transform;
            var child = Child(parent, "Distant").gameObject;
            child.AddComponent<MeshFilter>().sharedMesh = low;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            distant.Add(renderer);
        }
        var group = prefab.AddComponent<LODGroup>();
        group.SetLODs(new[] { new LOD(.046f, close.ToArray()), new LOD(0, distant.ToArray()) });
        group.localReferencePoint = Vector3.zero;
        group.size = 9.3f;
    }
}
