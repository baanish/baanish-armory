using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static UnityEngine.Object;

namespace Baanish.Beacon;

[HarmonyPatch]
internal static class HammerheadRacks
{
    internal static WeaponMount Inner = null!;
    internal static WeaponMount Outer = null!;
    private static VolleyRack full = null!;
    private static Mesh block = null!;
    private static Mesh brackets = null!;
    private const float HalfPitch = 0.06985f;
    private const float OuterCenter = 0.43415f;
    private const float ArmCenter = 0.28695f;

    internal static void CutBlocks(VolleyRack frame)
    {
        full = frame;
        block = Cut(frame.Carriage, false);
        brackets = Cut(frame.transform.Find("brackets"), true);
    }

    private static Mesh Cut(Transform piece, bool roof)
    {
        var mesh = Instantiate(piece.GetComponent<MeshFilter>().sharedMesh);
        var vertices = mesh.vertices;
        var triangles = mesh.triangles;
        var keep = new List<int>();
        bool Frame(Vector3 p) => !roof && (Mathf.Abs(p.z - 0.68f) < 0.0151f || Mathf.Abs(p.z + 0.05f) < 0.0151f || Mathf.Abs(p.z + 0.80f) < 0.0151f);
        bool Support(Vector3 p) => !Frame(p) && Mathf.Abs(p.x - ArmCenter) < (roof ? 0.07f : 0.039f);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]];
            var b = vertices[triangles[i + 1]];
            var c = vertices[triangles[i + 2]];
            if (!(Support(a) && Support(b) && Support(c)) &&
                !(Frame(a) && Frame(b) && Frame(c) && Mathf.Max(a.x, Mathf.Max(b.x, c.x)) > 0.293f)) continue;
            keep.Add(triangles[i]);
            keep.Add(triangles[i + 1]);
            keep.Add(triangles[i + 2]);
        }
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = vertices[i];
            vertices[i].x = Frame(p) ? Mathf.Max(0.293f, p.x) - OuterCenter : (p.x - ArmCenter) * (roof ? 1f : 0.8f);
        }
        mesh.vertices = vertices;
        mesh.SetTriangles(keep, 0);
        return mesh;
    }

    private static System.Reflection.MethodBase TargetMethod() => AccessTools.Method("Blueprinter.PatchRunner:ApplyAllOps");

    [HarmonyPostfix]
    private static void Register(Encyclopedia encyclopedia)
    {
        var stock = Encyclopedia.Lookup["UCAV1"].unitPrefab.GetComponent<Aircraft>();
        var donor = Encyclopedia.WeaponLookup["baanish_volley_rockets"];
        Inner = Add(0, "Inner");
        Outer = Add(1, "Outer");

        WeaponMount Add(int bay, string label)
        {
            var mount = Instantiate(donor);
            mount.name = mount.jsonKey = "baanish_kingpin_" + label.ToLowerInvariant();
            mount.info = Instantiate(donor.info);
            mount.info.name = mount.jsonKey;
            mount.info.weaponName = $"AGR-24 Kingpin ({label})";
            mount.info.shortName = "AGR-24 " + label;
            mount.description = mount.info.description = "Kingpins need a laser mark. The Hammerhead has no laser unless you fit the Laser Designator (Beacon).";
            mount.ammo = donor.ammo / 4;
            mount.mountName = $"{mount.info.weaponName} x{mount.ammo}";
            mount.emptyMass = donor.emptyMass / 4;
            mount.emptyCost = donor.emptyCost / 4;
            mount.sortWeapons = false;
            mount.prefab = new GameObject(mount.name);
            mount.prefab.transform.SetParent(full.transform.parent, false);
            var seats = new GameObject("rockets").transform;
            seats.SetParent(mount.prefab.transform, false);
            var rocket = donor.prefab.GetComponent<VolleyRack>().Carriage.GetChild(0);
            for (int i = 0; i < mount.ammo; i++)
            {
                var seat = Instantiate(rocket, seats);
                seat.localPosition = new Vector3(i % 2 == 0 ? HalfPitch : -HalfPitch, VolleyRack.Rows[i / 2], rocket.localPosition.z);
                seat.GetComponent<MountedMissile>().info = mount.info;
            }
            mount.Initialize();
            encyclopedia.weaponMounts.Add(mount);
            Encyclopedia.WeaponLookup.Add(mount.jsonKey, mount);
            ((INetworkDefinition)mount).LookupIndex = encyclopedia.IndexLookup.Count;
            encyclopedia.IndexLookup.Add(mount);
            stock.weaponManager.hardpointSets[bay].weaponOptions.Add(mount);
            return mount;
        }
    }

    internal static bool Selected(WeaponStation station) =>
        station != null && (station.WeaponInfo == Inner.info || station.WeaponInfo == Outer.info);

    internal static void Fit(Aircraft aircraft)
    {
        var sets = aircraft.weaponManager.hardpointSets;
        bool inner = sets[0].mount.WeaponMount == Inner;
        bool outer = sets[1].mount.WeaponMount == Outer;
        if (!inner && !outer) return;
        var parent = sets[inner ? 0 : 1].hardpoints[0].GetSpawnedPrefab();
        if (parent == null) return;
        var rack = Instantiate(full, aircraft.transform.position, aircraft.transform.rotation, parent.transform);
        if (!inner || !outer)
        {
            float center = inner ? 0.145f : OuterCenter + 0.024f;
            rack.Cylinder.gameObject.SetActive(false);
            rack.Rod.gameObject.SetActive(false);
            foreach (var arm in rack.Arms)
            {
                var p = arm.localPosition;
                arm.localPosition = new Vector3(Mathf.Sign(p.x) * center, p.y, p.z);
            }
            Split(rack.Carriage, block, center);
            Split(rack.transform.Find("brackets"), brackets, center);
            Attach(inner ? 0 : 1, center);
        }
        else
        {
            Attach(0, 0.13975f);
            Attach(1, OuterCenter);
        }
        foreach (var station in aircraft.weaponStations)
            if (Selected(station)) station.SortWeapons(aircraft);

        void Attach(int bay, float center)
        {
            foreach (var point in sets[bay].hardpoints)
            {
                var seats = point.GetSpawnedPrefab().transform.Find("rockets");
                float side = Mathf.Sign(point.transform.localPosition.x);
                seats.SetParent(rack.Carriage, false);
                seats.localPosition = Vector3.right * (side * center);
                for (int i = 0; i < seats.childCount; i++)
                {
                    var seat = seats.GetChild(i);
                    int column = seat.localPosition.x * side > 0f ? 0 : 2;
                    seat.GetComponent<MountedMissile>().priority = (i / 2) * 4 + column + (side < 0f ? 0 : 1);
                }
            }
        }
    }

    private static void Split(Transform piece, Mesh mesh, float center)
    {
        var renderer = piece.GetComponent<MeshRenderer>();
        renderer.enabled = false;
        for (int side = -1; side <= 1; side += 2)
        {
            var half = new GameObject(piece.name).transform;
            half.SetParent(piece, false);
            half.localPosition = Vector3.right * (side * center);
            half.localScale = new Vector3(side, 1f, 1f);
            half.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            half.gameObject.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
        }
    }
}
