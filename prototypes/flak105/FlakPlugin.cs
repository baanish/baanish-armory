using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Mirage;
using UnityEngine;

namespace Baanish.FlakPrototype;

/// <summary>
/// Throwaway proof for a 105 mm flak truck: copies the stock HLT Mobile Artillery when the encyclopedia loads and
/// gives the copy an unguided gun with the stock proximity fuse. It ships no art and is not the release route.
/// </summary>
[BepInPlugin(Guid, "105 mm Flak Prototype", "0.0.1")]
public sealed class FlakPlugin : BaseUnityPlugin
{
    public const string Guid = "dev.baanish.flakprototype";
    public const string VehicleKey = "baanish_flak105_prototype";
    private const string DonorTruckKey = "HLT-MART";
    private const string DonorGunKey = "SPAAG2";
    private const int PrefabHash = 0x0F1A4105;

    internal static ManualLogSource Log = null!;
    internal static new WeaponInfo Info = null!;
    internal static GameObject Prefab = null!;
    internal static int Fired, Bursts, EarlyBursts, DamagingHits, PartsLost, Expired;
    internal static float NearestBurst = -1f;
    internal static string LastBurst = "";

    private static readonly List<Action> Settings = new();
    private static GameObject holder = null!;

    private void Awake()
    {
        Log = Logger;
        Bind("MuzzleVelocity", 881f, v => { Info.muzzleVelocity = v; Info.maxSpeed = v; });
        Bind("DragCoef", 0.03f, v => Info.dragCoef = v);
        Bind("BlastKg", 4f, v => Info.blastDamage = v);
        Bind("MaxRange", 8000f, v => Info.targetRequirements.maxRange = v);
        Bind("RoundsPerMinute", 20f, v => { Info.fireInterval = 60f / v; SetGun("fireRate", v); });
        Bind("Spread", 1.5f, v => SetGun("bulletSpread", v));
        Bind("FuseSeconds", 14f, v => SetGun("bulletSelfDestruct", v));
        Bind("MagazineRounds", 6f, v => SetGun("magazineCapacity", (int)v));
        Bind("SpareMagazines", 7f, v => SetGun("magazines", (int)v));
        Bind("ReloadSeconds", 10f, v => SetGun("reloadTime", v));
        Bind("Rake", 0f, v => SetAim("rakeAmount", v));
        new Harmony(Guid).PatchAll(typeof(FlakPlugin).Assembly);
    }

    private void Bind(string key, float value, Action<float> apply)
    {
        ConfigEntry<float> entry = Config.Bind("Flak", key, value);
        void Run() { if (Prefab != null) apply(entry.Value); }
        entry.SettingChanged += (_, _) => Run();
        Settings.Add(Run);
    }

    private static Gun PrefabGun => Prefab.GetComponentInChildren<Gun>(true);
    private static Turret PrefabTurret => Prefab.GetComponentInChildren<Turret>(true);
    private static void SetGun(string field, object value) => Traverse.Create(PrefabGun).Field(field).SetValue(value);
    private static void SetAim(string field, object value) =>
        Traverse.Create(PrefabTurret).Field("aimSolver").Field(field).SetValue(value);

    internal static void AddVehicle(Encyclopedia encyclopedia)
    {
        if (encyclopedia.vehicles.Exists(v => v.jsonKey == VehicleKey)) return;
        VehicleDefinition truck = encyclopedia.vehicles.Find(v => v.jsonKey == DonorTruckKey);
        VehicleDefinition donor = encyclopedia.vehicles.Find(v => v.jsonKey == DonorGunKey);
        Gun donorGun = donor.unitPrefab.GetComponentInChildren<Gun>(true);

        holder = new GameObject("FlakPrototypePrefabs");
        holder.SetActive(false);
        DontDestroyOnLoad(holder);
        holder.hideFlags = HideFlags.HideAndDontSave;

        Prefab = Instantiate(truck.unitPrefab, holder.transform);
        Prefab.name = VehicleKey;
        Prefab.GetComponent<NetworkIdentity>().PrefabHash = PrefabHash;
        DestroyImmediate(Prefab.GetComponent<MobileArtilleryAI>());

        Info = Instantiate(donorGun.info);
        Info.name = "Gun105mm_Flak";
        Info.weaponName = "105mm Flak Cannon";
        Info.massPerRound = 28f;
        Info.costPerRound = 0.01f;
        Info.pierceDamage = 700f;
        Info.visibilityWhenFired = 6000f;

        Gun gun = PrefabGun;
        gun.info = Info;
        Traverse gunFields = Traverse.Create(gun);
        Traverse donorFields = Traverse.Create(donorGun);
        gunFields.Field("guidedProjectile").SetValue(null);
        gunFields.Field("proximityTimer").SetValue(true);
        gunFields.Field("tracerRatio").SetValue(1);
        gunFields.Field("tracerSize").SetValue(5f);
        foreach (string field in new[] { "tracerColor", "impactEffectGround", "impactEffectConcrete", "impactEffectArmor", "impactEffectWater", "selfDestructEffect" })
            gunFields.Field(field).SetValue(donorFields.Field(field).GetValue());

        Traverse turret = Traverse.Create(PrefabTurret);
        turret.Field("maxElevation").SetValue(80f);
        turret.Field("targetAssessmentInterval").SetValue(2f);
        SetAim("artillery", false);
        SetAim("allowHighTrajectory", false);
        SetAim("simulationInterval", 1f);

        VehicleDefinition definition = Instantiate(truck);
        definition.name = VehicleKey;
        definition.jsonKey = VehicleKey;
        definition.unitName = "HLT 105 mm Flak (prototype)";
        definition.vehicleType = VehicleType.AAA;
        definition.roleIdentity = donor.roleIdentity;
        definition.unitPrefab = Prefab;
        Prefab.GetComponent<GroundVehicle>().definition = definition;
        encyclopedia.vehicles.Add(definition);

        foreach (Action apply in Settings) apply();
        Log.LogInfo("Added " + VehicleKey + ": muzzle " + Info.muzzleVelocity + " m/s, blast " + Info.blastDamage + " kg, range " + Info.targetRequirements.maxRange + " m");
    }

    public Dictionary<string, object> AgenticState()
    {
        var state = new Dictionary<string, object>
        {
            ["fired"] = Fired, ["bursts"] = Bursts, ["early_bursts"] = EarlyBursts, ["expired"] = Expired,
            ["damaging_hits"] = DamagingHits, ["parts_lost"] = PartsLost, ["nearest_burst_m"] = NearestBurst, ["last_burst"] = LastBurst,
            ["alive"] = false, ["target"] = "", ["on_target"] = false, ["ammo"] = 0,
        };
        foreach (Unit unit in UnitRegistry.allUnits)
        {
            if (unit == null || unit.definition == null || unit.definition.jsonKey != VehicleKey || unit.disabled) continue;
            Turret turret = unit.GetComponentInChildren<Turret>();
            if (turret == null) continue;
            state["alive"] = true;
            state["target"] = turret.GetTarget() != null ? turret.GetTarget().UniqueName : "";
            state["on_target"] = turret.IsOnTarget();
            state["ammo"] = turret.GetWeapon().ammo;
            break;
        }
        return state;
    }
}

[HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[0])]
internal static class AddVehiclePatch
{
    private static void Prefix(Encyclopedia __instance) => FlakPlugin.AddVehicle(__instance);
}

[HarmonyPatch(typeof(BulletSim), nameof(BulletSim.AddBullet))]
internal static class CountShotPatch
{
    private static void Prefix(BulletSim __instance, Unit target, Gun ___gun)
    {
        if (___gun.info != FlakPlugin.Info) return;
        FlakPlugin.Fired++;
        float range = target != null ? Vector3.Distance(target.transform.position, ___gun.transform.position) : -1f;
        FlakPlugin.Log.LogInfo($"[flak] shot {FlakPlugin.Fired} t={Time.timeSinceLevelLoad:F2} target={(target != null ? target.UniqueName : "none")} range={range:F0}");
    }
}

[HarmonyPatch(typeof(BulletSim.Bullet), nameof(BulletSim.Bullet.TrajectoryTrace))]
internal static class BurstPatch
{
    internal static bool InFlakTrace;

    private static void Prefix(BulletSim.Bullet __instance, WeaponInfo info, out bool __state)
    {
        __state = info == FlakPlugin.Info && __instance.active;
        InFlakTrace = __state;
    }

    private static void Postfix(BulletSim.Bullet __instance, Unit owner, bool __state)
    {
        InFlakTrace = false;
        if (!__state || __instance.active) return;
        Unit target = __instance.target;
        Vector3 at = __instance.position.ToLocalPosition();
        float miss = target != null ? Vector3.Distance(target.transform.position, at) : -1f;
        bool fused = __instance.proximityFuse && !__instance.impacted && miss >= 0f && miss < 120f;
        if (!fused) { FlakPlugin.Expired++; }
        else
        {
            FlakPlugin.Bursts++;
            if (__instance.reliability < 0.1f) FlakPlugin.EarlyBursts++;
            else if (FlakPlugin.NearestBurst < 0f || miss < FlakPlugin.NearestBurst) FlakPlugin.NearestBurst = miss;
        }
        FlakPlugin.LastBurst = $"{(fused ? "burst" : __instance.impacted ? "impact" : "expired")} miss={miss:F1} early={(__instance.reliability < 0.1f ? 1 : 0)} range={Vector3.Distance(owner.transform.position, at):F0} flown={__instance.destructTimer:F2}";
        FlakPlugin.Log.LogInfo($"[flak] {FlakPlugin.LastBurst} t={Time.timeSinceLevelLoad:F2} target={(target != null ? target.UniqueName : "none")}");
    }
}

[HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
internal static class DamagePatch
{
    private static void Prefix(UnitPart __instance, out float __state) => __state = __instance.hitPoints;

    private static void Postfix(UnitPart __instance, float __state)
    {
        if (!BurstPatch.InFlakTrace || __instance.hitPoints >= __state) return;
        FlakPlugin.DamagingHits++;
        if (__state > 0f && __instance.hitPoints <= 0f) FlakPlugin.PartsLost++;
        FlakPlugin.Log.LogInfo($"[flak] damage unit={__instance.parentUnit.UniqueName} part={__instance.name} hp={__state:F0}->{__instance.hitPoints:F0} t={Time.timeSinceLevelLoad:F2}");
    }
}

[HarmonyPatch(typeof(Missile), nameof(Missile.TakeDamage))]
internal static class MissileDamagePatch
{
    private static void Prefix(Missile __instance, float blastDamage)
    {
        if (!BurstPatch.InFlakTrace) return;
        FlakPlugin.DamagingHits++;
        FlakPlugin.Log.LogInfo($"[flak] missile hit unit={__instance.UniqueName} blast={blastDamage:F0} t={Time.timeSinceLevelLoad:F2}");
    }
}

[HarmonyPatch(typeof(Unit), nameof(Unit.BreakPart))]
internal static class PartLossPatch
{
    private static void Prefix(Unit __instance, DamageableIndex partID) =>
        FlakPlugin.Log.LogInfo($"[flak] part off unit={__instance.UniqueName} part={partID} t={Time.timeSinceLevelLoad:F2}");
}

[HarmonyPatch(typeof(Aircraft), nameof(Aircraft.StartEjectionSequence))]
internal static class EjectionPatch
{
    private static void Prefix(Aircraft __instance) =>
        FlakPlugin.Log.LogInfo($"[flak] eject unit={__instance.UniqueName} t={Time.timeSinceLevelLoad:F2}");
}
