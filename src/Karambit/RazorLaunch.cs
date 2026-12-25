using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Baanish.Karambit;

// A Razor hung upside down on a pylon. Only the drawn model is turned over: its seat, where the missile spawns, stays
// upright with the hung body's balance point.
internal sealed class RazorHang : MonoBehaviour
{
    private const string AdapterName = "RazorPylonAdapter";

    // A missile that appears longer than this after its seat fired was already in flight.
    private const float FreshLaunchSeconds = 3f;

    // How long a joined player's pylon keeps the carrier if its missile never arrives from the server.
    private const float LongestWait = 1f;

    private static readonly AccessTools.FieldRef<MountedMissile, Vector3> MountedPosition = AccessTools.FieldRefAccess<MountedMissile, Vector3>("mountedPosition");
    private static readonly AccessTools.FieldRef<MountedMissile, MountedMissile.RailDirection> RailDirection = AccessTools.FieldRefAccess<MountedMissile, MountedMissile.RailDirection>("railDirection");
    private static readonly AccessTools.FieldRef<MountedMissile, float> RailLength = AccessTools.FieldRefAccess<MountedMissile, float>("railLength");
    private static readonly AccessTools.FieldRef<MountedMissile, float> RailSpeed = AccessTools.FieldRefAccess<MountedMissile, float>("railSpeed");

    private MountedMissile seat = null!;
    private Aircraft aircraft = null!;
    private float firedAt = float.NegativeInfinity;

    public float Side { get; private set; }

    public Vector3 OutwardVelocity => aircraft.transform.right * (Side * RazorPolicy.OutwardSpeed);

    public static void Hang(GameObject mount, Aircraft aircraft, (float forward, float outboard) shift)
    {
        MountedMissile seat = mount.GetComponentInChildren<MountedMissile>();
        Transform? model = seat == null ? null : seat.transform.Find(Lrmc2Animation.ModelName);
        Transform? missile = seat == null || seat.info == null || seat.info.weaponPrefab == null ? null : seat.info.weaponPrefab.transform;
        Transform? flying = missile == null ? null : missile.Find(Lrmc2Animation.ModelName);
        if (seat == null || model == null || missile == null || flying == null)
            return;
        RazorHang hang = seat.gameObject.AddComponent<RazorHang>();
        hang.enabled = false;
        hang.seat = seat;
        hang.aircraft = aircraft;
        hang.Side = RazorPolicy.Side(aircraft.transform.InverseTransformPoint(seat.transform.position).x);
        Vector3 move = new(hang.Side * shift.outboard, 0f, shift.forward);
        Transform adapter = mount.transform.Find(AdapterName);
        if (adapter != null)
        {
            adapter.localPosition += move;
            adapter.gameObject.SetActive(true);
        }
        Vector3 inFlight = Vector3.Scale(missile.localScale, flying.localPosition);
        (float up, float forward) seatMove = RazorPolicy.HungSeatMove((model.localPosition.y, model.localPosition.z), (inFlight.y, inFlight.z));
        seat.transform.localPosition += move + new Vector3(0f, seatMove.up, seatMove.forward);
        // Rearming puts the seat back here.
        MountedPosition(seat) = seat.transform.localPosition;
        model.localPosition = inFlight + Vector3.up * RazorPolicy.HungModelRise;
        model.localRotation = Quaternion.Euler(0f, 0f, RazorPolicy.ModelRoll(0f, hang.Side));
        RailDirection(seat) = MountedMissile.RailDirection.Down;
    }

    // The server's rail ends on its first frame, so the missile spawns at the shove. A joined player's rail holds the
    // carrier still on the pylon until its missile arrives.
    public void Fired(bool server)
    {
        firedAt = Time.timeSinceLevelLoad;
        RailSpeed(seat) = server ? RazorPolicy.DropSpeed : 0f;
        RailLength(seat) = server ? 0.0005f : 1f;
        enabled = !server;
    }

    public void Release()
    {
        if (!enabled)
            return;
        enabled = false;
        RailLength(seat) = 0f;
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (Time.timeSinceLevelLoad - firedAt > LongestWait)
            Release();
    }

    // The hung seat a carrier has just left, or null for one launched upright or already in flight when it reached this game.
    public static RazorHang? JustLeft(Unit? owner, string? missileKey, Vector3 offsetFromOwner)
    {
        if (owner is not Aircraft aircraft || !Lrmc2Policy.IsCarrier(missileKey))
            return null;
        MountedMissile? left = null;
        float nearest = float.MaxValue;
        foreach (WeaponStation station in aircraft.weaponStations)
            foreach (Weapon weapon in station.Weapons)
            {
                if (weapon is not MountedMissile seat || seat == null || seat.GetAmmoLoaded() > 0 || seat.info == null || seat.info.weaponPrefab == null ||
                    seat.info.weaponPrefab.GetComponent<Missile>()?.definition?.jsonKey != missileKey)
                    continue;
                float distance = (seat.transform.position - aircraft.transform.position - offsetFromOwner).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance;
                    left = seat;
                }
            }
        return left != null && left.TryGetComponent(out RazorHang hang) && Time.timeSinceLevelLoad - hang.firedAt < FreshLaunchSeconds ? hang : null;
    }
}

// Draws a released Razor rolling upright. The missile itself is upright from its spawn, and nothing about the roll is sent.
internal sealed class RazorFlip : MonoBehaviour
{
    private static readonly AccessTools.FieldRef<Missile, float> FinArea = AccessTools.FieldRefAccess<Missile, float>("finArea");
    private static readonly AccessTools.FieldRef<Missile, float> CurrentFinArea = AccessTools.FieldRefAccess<Missile, float>("currentFinArea");

    private Missile missile = null!;
    private Transform model = null!;
    private Vector3 rest;
    private Vector3 balance;
    private float side;
    private float start;
    private bool finsOut;

    public bool Turning => missile.timeSinceSpawn < RazorPolicy.UprightTime;

    public static void Begin(Missile missile, RazorHang hang)
    {
        hang.Release();
        Transform model = missile.transform.Find(Lrmc2Animation.ModelName);
        if (model == null)
            return;
        RazorFlip flip = missile.gameObject.AddComponent<RazorFlip>();
        flip.missile = missile;
        flip.model = model;
        flip.rest = model.localPosition;
        flip.balance = Vector3.Scale(model.localScale, new Vector3(0f, RazorPolicy.BalanceHeight, RazorPolicy.BalanceForward));
        Vector3 offset = missile.startOffsetFromOwner, right = missile.owner.transform.right;
        flip.side = RazorPolicy.LaunchSide((offset.x, offset.y, offset.z), (right.x, right.y, right.z));
        flip.start = Time.timeSinceLevelLoad;
        flip.Draw(0f);
        Lrmc2Animation.Unfold(missile.transform, RazorPolicy.FlipUnfoldDelay, RazorPolicy.FlipUnfoldSpeed);
    }

    // A tenth of the fin area is what the game gives a missile with folded fins. The game deploys fins only once, at
    // launch, so the full area is handed back here.
    public void SetFins()
    {
        if (Turning)
            CurrentFinArea(missile) = 0.1f * FinArea(missile);
        else if (!finsOut)
        {
            finsOut = true;
            CurrentFinArea(missile) = FinArea(missile);
        }
    }

    private void Update()
    {
        float t = Time.timeSinceLevelLoad - start;
        Draw(t);
        if (t >= RazorPolicy.RollEnd)
            Destroy(this);
    }

    private void Draw(float t)
    {
        Quaternion roll = Quaternion.Euler(0f, 0f, RazorPolicy.ModelRoll(t, side));
        model.localRotation = roll;
        model.localPosition = rest + balance - roll * balance;
    }
}

[HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
internal static class RazorHangPatch
{
    private static void Postfix(Hardpoint __instance, GameObject __result, Aircraft aircraft, Loadout.Mount mount, HardpointSet hardpointSet)
    {
        if (__result == null || aircraft == null || aircraft.definition == null || mount.WeaponMount == null)
            return;
        int set = System.Array.IndexOf(aircraft.weaponManager.hardpointSets, hardpointSet);
        Transform marker = __instance.transform.Find(RazorPolicy.HangMarker);
        (float, float)? marked = marker == null ? null : (marker.localPosition.z, marker.localPosition.x);
        if (RazorPolicy.HangsInverted(mount.WeaponMount.jsonKey, aircraft.definition.jsonKey, set, marked, out var shift))
            RazorHang.Hang(__result, aircraft, shift);
    }
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetComplexPhysics))]
internal static class RazorBuccaneerSplitPatch
{
    private static void Prefix(Aircraft __instance, out bool __state)
    {
        __state = __instance.simplePhysics && __instance.LocalSim && __instance.definition?.jsonKey == "SuperBuccaneerS1A_Local" &&
            __instance.GetComponentInChildren<RazorHang>() != null;
    }

    private static void Postfix(Aircraft __instance, bool __state)
    {
        if (__state)
            __instance.rb.position = __instance.transform.position;
    }
}

[HarmonyPatch(typeof(MountedMissile), nameof(MountedMissile.Fire))]
internal static class RazorFirePatch
{
    private static void Prefix(MountedMissile __instance, Unit owner)
    {
        if (__instance.GetAmmoLoaded() > 0 && __instance.TryGetComponent(out RazorHang hang))
            hang.Fired(owner.IsServer);
    }
}

[HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnMissile), new[]
{
    typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Unit), typeof(Unit)
})]
internal static class RazorShovePatch
{
    private static void Prefix(GameObject missile, Vector3 launchPosition, Unit owner, ref Vector3 velocity)
    {
        if (owner == null)
            return;
        RazorHang? hang = RazorHang.JustLeft(owner, missile.GetComponent<Missile>()?.definition?.jsonKey, launchPosition - owner.transform.position);
        if (hang != null)
            velocity += hang.OutwardVelocity;
    }
}

[HarmonyPatch(typeof(Missile), "Steering")]
internal static class RazorSteeringPatch
{
    private static bool Prefix(Missile __instance) =>
        !Lrmc2Policy.IsCarrier(__instance.definition?.jsonKey) || !__instance.TryGetComponent(out RazorFlip flip) || !flip.Turning;
}

[HarmonyPatch(typeof(Missile), "ApplyAero")]
internal static class RazorFinPatch
{
    private static void Prefix(Missile __instance)
    {
        if (Lrmc2Policy.IsCarrier(__instance.definition?.jsonKey) && __instance.TryGetComponent(out RazorFlip flip))
            flip.SetFins();
    }
}
