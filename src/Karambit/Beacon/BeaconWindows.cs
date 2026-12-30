using System.IO;
using UnityEngine;

namespace Baanish.Beacon;

/// <summary>Three fixed sensor windows, one for each laser mark: under both wings and under the tail. The electronics behind them fill the middle weapon bay. They are only for looks. The laser still starts at the aircraft's centre.</summary>
internal sealed class BeaconWindows : MonoBehaviour
{
    /// <summary>Drag area of all three together, about one IRM-S2 on an outside pylon.</summary>
    internal const float Drag = 0.04f;
    private static readonly string[] Parts = { "wingRoot_L/wing_L", "wingRoot_R/wing_R", "" };
    private static readonly Mesh[] meshes = new Mesh[Parts.Length];
    private static Material material = null!;
    private static Mesh electronicsMesh = null!;
    private static Material electronicsMaterial = null!;
    [SerializeField] private GameObject[] windows = null!;

    internal static void Load(Material pylon)
    {
        using var stream = typeof(BeaconWindows).Assembly.GetManifestResourceStream("windows.mesh");
        using var data = new BinaryReader(stream);
        for (int i = 0; i < meshes.Length; i++) meshes[i] = VolleyRack.ReadMesh(data, "Beacon window");
        material = VolleyRack.ReadMaterial(data, pylon, "Beacon windows");
        using var electronicsStream = typeof(BeaconWindows).Assembly.GetManifestResourceStream("electronics.mesh");
        using var electronics = new BinaryReader(electronicsStream);
        electronicsMesh = VolleyRack.ReadMesh(electronics, "Beacon electronics");
        electronicsMaterial = VolleyRack.ReadMaterial(electronics, pylon, "Beacon electronics");
    }

    /// <summary>Adds the windows and the electronics to an aircraft's prefab. The wings leave the aircraft's hierarchy in flight, so each copy keeps its own list.</summary>
    internal static void Fit(Aircraft prefab, bool shown)
    {
        var fitted = prefab.gameObject.AddComponent<BeaconWindows>();
        fitted.windows = new GameObject[Parts.Length + 1];
        for (int i = 0; i < Parts.Length; i++)
            fitted.windows[i] = Piece("beacon window", Parts[i] == "" ? prefab.transform : prefab.transform.Find(Parts[i]), meshes[i], material, shown);
        fitted.windows[Parts.Length] = Piece("beacon electronics", prefab.transform, electronicsMesh, electronicsMaterial, shown);
    }

    private static GameObject Piece(string name, Transform parent, Mesh mesh, Material material, bool shown)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(parent, false);
        piece.AddComponent<MeshFilter>().sharedMesh = mesh;
        piece.AddComponent<MeshRenderer>().sharedMaterial = material;
        piece.SetActive(shown);
        return piece;
    }

    internal void Show(bool shown)
    {
        foreach (var window in windows)
            if (window != null) window.SetActive(shown);
    }
}
