using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Baanish.Beacon;

internal static class BeaconDeployment
{
    private const float ReplacementDelaySeconds = 10 * 60;
    private static readonly Dictionary<FactionHQ, float> ReplaceAfter = new();

    [HarmonyPatch(typeof(MissionManager), nameof(MissionManager.StartMission))]
    [HarmonyPostfix]
    private static void Reset() => ReplaceAfter.Clear();

    [HarmonyPatch(typeof(Hangar), nameof(Hangar.CanSpawnAircraft))]
    [HarmonyPrefix]
    private static void UseHammerheadHangars(Hangar __instance, ref AircraftDefinition definition)
    {
        if (__instance.IsServer && definition.jsonKey == BeaconPlugin.Key)
            definition = (AircraftDefinition)Encyclopedia.Lookup["UCAV1"];
    }

    [HarmonyPatch(typeof(FactionHQ), nameof(FactionHQ.RemoveFactionUnit))]
    [HarmonyPostfix]
    private static void LostBeacon(FactionHQ __instance, Unit unit)
    {
        if (__instance.IsServer && unit is Aircraft aircraft && aircraft.definition.jsonKey == BeaconPlugin.Key &&
            aircraft.Player == null && aircraft.unitState != Unit.UnitState.Returned)
            ReplaceAfter[__instance] = Time.timeSinceLevelLoad + ReplacementDelaySeconds;
    }

    [HarmonyPatch(typeof(FactionHQ), "DeployAIAircraft")]
    [HarmonyPostfix]
    private static void Deploy(FactionHQ __instance)
    {
        var hq = __instance;
        if (!hq.IsServer || !MissionManager.IsRunning || hq.AIAircraftLimit <= 0 ||
            ReplaceAfter.TryGetValue(hq, out var ready) && Time.timeSinceLevelLoad < ready) return;
        var drone = (AircraftDefinition)Encyclopedia.Lookup[BeaconPlugin.Key];
        if (hq.factionFunds < drone.value) return;
        foreach (var aircraft in hq.GetActiveAircraft(false))
            if (aircraft.definition == drone && aircraft.Player == null && !aircraft.disabled) return;

        foreach (var gun in hq.GetActiveGroundVehicles())
        {
            if (gun.disabled || gun.definition is not VehicleDefinition { vehicleType: VehicleType.ART }) continue;
            foreach (var airbase in hq.GetAirbases())
            {
                if (airbase.AttachedAirbase || airbase.CurrentHQ != hq ||
                    (airbase.center.position - gun.transform.position).sqrMagnitude > ArtilleryPriority.SupportRange * ArtilleryPriority.SupportRange ||
                    !airbase.CanSpawnAircraft(drone)) continue;
                var parameters = drone.aircraftParameters;
                var livery = new LiveryKey(parameters.GetRandomLiveryForFaction(hq.faction));
                bool needsAirframe = hq.GetUnitSupply(drone) == 0;
                if (needsAirframe) hq.ModifyUnitSupply(drone, 1);
                if (airbase.TrySpawnAircraft(null, drone, livery, BeaconPlugin.BeaconLoadout.Clone(), null, parameters.DefaultFuelLevel).Allowed)
                {
                    hq.AddFunds(-drone.value);
                    return;
                }
                if (needsAirframe) hq.ModifyUnitSupply(drone, -1);
            }
        }
    }
}
