using System.Collections.Generic;
using HarmonyLib;

namespace Baanish.Beacon;

[HarmonyPatch(typeof(Turret), "ChooseTarget")]
internal static class ArtilleryPriority
{
    internal const float SupportRange = 30000f;

    private static void Prefix(Turret __instance, bool ___manual, bool ___onlyDefensive, FiringCone[] ___firingCones,
        float ___armorTierOptimism, ref List<Unit> ___potentialTargets, out List<Unit>? __state)
    {
        __state = null;
        var gun = __instance.GetAttachedUnit();
        if (___manual || ___onlyDefensive || ___potentialTargets.Count == 0 ||
            gun.definition is not VehicleDefinition { vehicleType: VehicleType.ART } || !gun.LocalSim || gun.disabled) return;

        var candidates = ___potentialTargets;
        var current = __instance.GetTarget();
        foreach (var drone in UnitRegistry.allAircraft)
        {
            if (drone == null || drone.disabled || drone.NetworkHQ != gun.NetworkHQ ||
                (drone.definition.jsonKey != BeaconPlugin.Key && !BeaconPlugin.HasKit(drone)) ||
                (drone.transform.position - gun.transform.position).sqrMagnitude > SupportRange * SupportRange) continue;
            var laser = drone.GetLaserDesignator();
            if (laser == null) continue;
            foreach (var mark in laser.GetLasedTargets())
            {
                if (mark == null || mark.disabled || mark.NetworkHQ == null || mark.NetworkHQ == gun.NetworkHQ ||
                    !candidates.Contains(mark) || !CanEngage(__instance, mark, ___firingCones, ___armorTierOptimism)) continue;
                if (__state == null)
                {
                    __state = candidates;
                    ___potentialTargets = new List<Unit>(BeaconOrbit.TargetCount);
                }
                if (mark == current) ___potentialTargets.Clear();
                ___potentialTargets.Add(mark);
                if (mark == current) return;
            }
        }
    }

    private static bool CanEngage(Turret turret, Unit mark, FiringCone[] cones, float optimism)
    {
        var gun = turret.GetAttachedUnit();
        var track = gun.NetworkHQ.GetTrackingData(mark.persistentID);
        var delta = mark.transform.position - turret.transform.position;
        if (track == null || !FiringConeChecker.VectorWithinFiringCones(cones, delta, out _)) return false;
        float distance = delta.magnitude;
        foreach (var station in turret.GetWeaponStations())
        {
            var limits = station.WeaponInfo.targetRequirements;
            if (station.Ammo <= 0 || distance < limits.minRange || distance >= limits.maxRange ||
                station.WeaponInfo.effectiveness.antiSurface <= 0f) continue;
            if (CombatAI.AnalyzeTarget(station, gun, track, out _, optimism, distance, 1.2f).opportunity > 0f) return true;
        }
        return false;
    }

    private static void Postfix(bool clearAfterSearch, ref List<Unit> ___potentialTargets, List<Unit>? __state)
    {
        if (__state == null) return;
        if (clearAfterSearch) __state.Clear();
        ___potentialTargets = __state;
    }
}
