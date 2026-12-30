using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace Baanish.Beacon;

/// <summary>Swings the 16 rockets out of the bay to fire. Every game moves its own copy from the launch message stock bays use to open their doors.</summary>
[HarmonyPatch]
internal sealed class VolleyRack : MonoBehaviour
{
    internal const int Rockets = 16;
    private const float ArmLength = 0.62f;
    private const float Swing = 75f;
    private const float SwingSeconds = 0.5f;
    private const float FoldSeconds = 1f;
    private const float StowDelay = 1f;
    private const float RailSeconds = 0.2f;
    private static readonly float[] Columns = { 0.5040f, 0.3643f, 0.2096f, 0.0699f };
    internal static readonly float[] Rows = { -0.4872f, -0.3425f };
    private static readonly float[] Pivots = { 1.59f, -1.06f };
    private static readonly Vector3 RamAnchor = new(0f, -0.291f, -1.09f);
    private static readonly Vector3 RamPin = new(0f, -0.41485f, -1.635f);

    public Transform Carriage = null!;
    public Transform[] Arms = null!;
    public Transform Cylinder = null!;
    public Transform Rod = null!;
    private Aircraft aircraft = null!;
    private BayDoor[] doors = null!;
    private float travel;
    private readonly List<MountedMissile> waiting = new();
    private readonly Queue<(WeaponStation station, Unit target)> targets = new();
    private float lastLaunch = -StowDelay;
    private bool launching;

    /// <summary>The trigger has been pulled for a rocket that has not left its rail yet.</summary>
    internal bool Firing => waiting.Count > 0 || Time.timeSinceLevelLoad - lastLaunch < RailSeconds;

    internal static GameObject Build(Transform holder, GameObject pod)
    {
        var root = new GameObject("VolleyRack");
        root.transform.SetParent(holder, false);
        var rack = root.AddComponent<VolleyRack>();
        using var stream = typeof(VolleyRack).Assembly.GetManifestResourceStream("volley.mesh");
        using var data = new BinaryReader(stream);
        var carriage = ReadMesh(data, "Volley rack");
        var arm = ReadMesh(data, "Volley rack");
        var brackets = ReadMesh(data, "Volley rack");
        var cylinder = ReadMesh(data, "Volley rack");
        var rod = ReadMesh(data, "Volley rack");
        var material = ReadMaterial(data, pod.transform.Find("pylon").GetComponent<MeshRenderer>().sharedMaterial, "Volley rack");

        rack.Carriage = Piece("carriage", carriage, material, root.transform);
        Piece("brackets", brackets, material, root.transform);
        rack.Arms = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            rack.Arms[i] = Piece("arm", arm, material, root.transform);
            rack.Arms[i].localPosition = new Vector3(i % 2 == 0 ? -0.28695f : 0.28695f, -0.29f, Pivots[i / 2]);
        }
        rack.Cylinder = Piece("cylinder", cylinder, material, root.transform);
        rack.Rod = Piece("rod", rod, material, root.transform);
        rack.Pose(0f);
        HammerheadRacks.CutBlocks(Instantiate(rack, holder));

        var donor = pod.transform.Find("pod/rocket1").gameObject;
        foreach (float y in Rows)
        foreach (float x in Columns)
        for (int side = -1; side <= 1; side += 2)
        {
            var rocket = Instantiate(donor, rack.Carriage);
            rocket.name = "rocket";
            rocket.transform.SetLocalPositionAndRotation(new Vector3(x * side, y, -0.03f), Quaternion.identity);
            Traverse.Create(rocket.GetComponent<MountedMissile>()).Field("railLength").SetValue(2.5f);
        }
        return root;
    }

    private static Transform Piece(string name, Mesh mesh, Material material, Transform parent)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(parent, false);
        piece.AddComponent<MeshFilter>().sharedMesh = mesh;
        piece.AddComponent<MeshRenderer>().sharedMaterial = material;
        return piece.transform;
    }

    internal static Mesh ReadMesh(BinaryReader data, string name)
    {
        var vertices = new Vector3[data.ReadInt32()];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var indices = new int[data.ReadInt32()];
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
            normals[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
            uv[i] = new Vector2(data.ReadSingle(), data.ReadSingle());
        }
        for (int i = 0; i < indices.Length; i++) indices[i] = data.ReadUInt16();
        var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = indices };
        mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>The pylon uses the standard lit shader with every map slot switched on. Only the shader settings are kept.</summary>
    internal static Material ReadMaterial(BinaryReader data, Material pylon, string name)
    {
        var material = new Material(pylon) { name = name };
        var paint = ReadTexture(data, false, name);
        material.SetTexture("_BaseMap", paint);
        material.SetTexture("_MainTex", paint);
        material.SetTexture("_BumpMap", ReadTexture(data, true, name));
        var mask = ReadTexture(data, true, name);
        material.SetTexture("_MetallicGlossMap", mask);
        material.SetTexture("_OcclusionMap", mask);
        return material;
    }

    private static Texture2D ReadTexture(BinaryReader data, bool linear, string name)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = name, anisoLevel = 4 };
        texture.LoadImage(data.ReadBytes(data.ReadInt32()));
        texture.Compress(true);
        texture.Apply(true, true);
        return texture;
    }

    private void Start()
    {
        aircraft = GetComponentInParent<Aircraft>();
        if (aircraft == null || aircraft.weaponManager == null)
        {
            enabled = false;
            return;
        }
        var points = aircraft.weaponManager.hardpointSets[0].hardpoints;
        doors = points.Count == 1 ? points[0].bayDoors : new[] { points[0].bayDoors[0], points[1].bayDoors[0] };
    }

    private void FixedUpdate()
    {
        if (aircraft.disabled)
        {
            enabled = false;
            return;
        }
        float now = Time.timeSinceLevelLoad;
        bool deploy = Firing || now - lastLaunch < StowDelay && aircraft.gearState == LandingGear.GearState.LockedRetracted;
        if (!deploy && travel <= 0f) return;
        bool open = true;
        foreach (var door in doors)
        {
            door.OpenDoor(0.1f);
            open &= door.IsOpen();
        }
        if (deploy && !open) return;
        float next = Mathf.MoveTowards(travel, deploy ? 1f : 0f, Time.fixedDeltaTime / (deploy ? SwingSeconds : FoldSeconds));
        if (next != travel)
        {
            travel = next;
            Pose(Mathf.SmoothStep(0f, Swing, travel));
        }
        if (waiting.Count == 0 || travel < 1f || now - lastLaunch < targets.Peek().station.WeaponInfo.fireInterval) return;
        var (station, target) = targets.Dequeue();
        if (Lost(target))
        {
            // Rearm refills the rocket triggered last, so that one leaves the queue and the others take the targets still waiting.
            waiting.RemoveAt(waiting.FindLastIndex(r => r.info == station.WeaponInfo));
            station.Rearm(1);
            return;
        }
        lastLaunch = now;
        int index = waiting.FindIndex(r => r.info == station.WeaponInfo);
        var rocket = waiting[index];
        waiting.RemoveAt(index);
        launching = true;
        RailLaunch.Invoke(rocket, new object[] { aircraft, target });
        launching = false;

        if (waiting.Count == 0 && station.Ammo == 0 && aircraft.definition.jsonKey == VolleyDrone.Key && aircraft.IsServer && aircraft.Player != null &&
            MissionManager.CurrentMission?.Name == "Q-4D (Volley) - Clear Sight")
        {
            var support = MissionManager.Objectives.AllObjectives.Find(o => o.SavedObjective.UniqueName == "KingpinsEmpty");
            if (support != null)
                AccessTools.Method(typeof(MissionRunner), "StartObjective").Invoke(MissionManager.Runner, new object[] { support, true });
        }
    }

    /// <summary>The target died while the rack swung out, or nothing marks it any more. Players may fire at a target without a mark.</summary>
    private bool Lost(Unit target) =>
        target is not null && (target == null || target.disabled || aircraft.Player == null && !aircraft.NetworkHQ.IsTargetLased(target));

    private static readonly System.Reflection.MethodInfo RailLaunch = AccessTools.Method(typeof(MountedMissile), "RailLaunch");

    /// <summary>Stock rockets wait out a fixed delay for their bay doors. These wait until the rack is out, in every game.</summary>
    [HarmonyPatch(typeof(MountedMissile), "RailLaunch")]
    [HarmonyPrefix]
    private static bool WaitForRack(MountedMissile __instance, Unit owner, Unit target, WeaponStation ___weaponStation)
    {
        var rack = __instance.GetComponentInParent<VolleyRack>();
        if (rack == null || rack.launching) return true;
        rack.waiting.Add(__instance);
        rack.targets.Enqueue((___weaponStation, target));
        VolleyAttack.KeepPlayerMark(owner, target);
        return false;
    }

    /// <summary>Holding the trigger while the rack swings out would spend a rocket every interval, so one press counts once until it is out.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
    [HarmonyPrefix]
    private static bool OneRocketUntilOut(Aircraft ___aircraft)
    {
        if (___aircraft.Player == null) return true;
        if (___aircraft.definition.jsonKey != VolleyDrone.Key &&
            (___aircraft.definition.jsonKey != "UCAV1" || !HammerheadRacks.Selected(___aircraft.weaponManager.currentWeaponStation))) return true;
        var rack = ___aircraft.GetComponentInChildren<VolleyRack>();
        return rack == null || ___aircraft.gearState == LandingGear.GearState.LockedRetracted && (rack.travel >= 1f || !rack.Firing);
    }

    private void Pose(float degrees)
    {
        float angle = degrees * Mathf.Deg2Rad;
        Carriage.localPosition = new Vector3(0f, -ArmLength * Mathf.Sin(angle), ArmLength * (1f - Mathf.Cos(angle)));
        foreach (var arm in Arms) arm.localRotation = Quaternion.Euler(-degrees, 0f, 0f);
        if (!Cylinder.gameObject.activeSelf) return;
        var pin = RamPin + Carriage.localPosition;
        Cylinder.SetLocalPositionAndRotation(RamAnchor, Quaternion.LookRotation(pin - RamAnchor));
        Rod.SetLocalPositionAndRotation(pin, Quaternion.LookRotation(RamAnchor - pin));
    }
}
