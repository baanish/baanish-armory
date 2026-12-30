using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using static Baanish.Boats.BoatPlugin;

namespace Baanish.Boats;

// Carries no class-level [HarmonyPatch], so the assembly-wide patch pass skips it and the StockMissionBoats setting decides.
internal static class BoatDeployment
{
    private const int FlightsPerSide = 3;
    private const float BoatChance = 0.5f;
    private static readonly Dictionary<FactionHQ, Dictionary<Loadout, GlobalPosition>> Orders = new();

    [HarmonyPatch(typeof(MissionManager), nameof(MissionManager.StartMission))]
    [HarmonyPostfix]
    private static void Reset() => Orders.Clear();

    [HarmonyPatch(typeof(Airbase), nameof(Airbase.TrySpawnAircraft))]
    [HarmonyPrefix]
    private static void OfferBoat(Airbase __instance, Player player, AircraftDefinition definition,
        ref Loadout loadout, ref float fuelLevel, out GlobalPosition? __state)
    {
        __state = null;
        if (player != null || definition.jsonKey != "CargoJet1" || !__instance.IsServer || !MissionManager.IsRunning) return;
        var mission = MissionManager.CurrentMission;
        var hq = __instance.CurrentHQ;
        if (mission.LoadKey?.Group != MissionGroup.BuiltIn || mission.MapKey.Path is not (null or "" or "Terrain1" or "Terrain_naval") ||
            !LevelInfo.i.seaLanes.Exists()) return;
        if (Orders.TryGetValue(hq, out var orders) && orders.Count >= FlightsPerSide) return;
        var drawn = loadout;
        if (!System.Array.Exists(definition.aircraftParameters.StandardLoadouts, option => option.Name == "UCAV mixed" && option.loadout == drawn) ||
            Random.value >= BoatChance) return;

        var cargo = System.Array.Find(definition.aircraftParameters.StandardLoadouts, option =>
            !option.disabled && option.loadout.mounts[0].MountType == MountType.Cargo);
        if (cargo == null || !cargo.AllowedByHQ(definition.unitPrefab.GetComponent<Aircraft>().weaponManager, hq)) return;
        var mount = cargo.loadout.mounts[0].WeaponMount;
        if (!WeaponChecker.MountAllowedHQ(mount, hq) || !WeaponChecker.MountAllowedAirbase(mount, __instance)) return;
        if (!TryDropZone(__instance.center.GlobalPosition(), out var aim)) return;

        var strike = new List<string> { Jam, Key, Key, Key, Key, Key };
        var support = new List<string> { Jam, Agm, Sam, Agm, Sam, Random.value < 0.5f ? Agm : Sam };
        bool strikeFirst = Random.value < 0.5f;
        var boats = strikeFirst ? strike : support;
        if (!CanAfford(hq, boats)) boats = strikeFirst ? support : strike;
        if (!CanAfford(hq, boats)) return;
        loadout = cargo.loadout.Clone();
        loadout.mounts[0] = new Loadout.Mount(mount, new CargoLoad(boats));
        fuelLevel = cargo.FuelRatio;
        __state = aim;
    }

    private static bool CanAfford(FactionHQ hq, List<string> boats) =>
        hq.factionFunds >= boats.Sum(key => Encyclopedia.Lookup[key].value);

    [HarmonyPatch(typeof(Airbase), nameof(Airbase.TrySpawnAircraft))]
    [HarmonyPostfix]
    private static void BuyBoat(Airbase __instance, Loadout loadout, GlobalPosition? __state, Airbase.TrySpawnResult __result)
    {
        if (!__state.HasValue || !__result.Allowed) return;
        var hq = __instance.CurrentHQ;
        if (!Orders.TryGetValue(hq, out var orders)) Orders[hq] = orders = new();
        orders.Add(loadout, __state.Value);
        foreach (var key in loadout.mounts[0].CargoLoad.CarriedUnits)
            hq.AddFunds(-Encyclopedia.Lookup[key].value);
    }

    [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.ReturnToInventory))]
    [HarmonyPrefix]
    private static void ReturnBoat(Aircraft __instance)
    {
        var hq = __instance.NetworkHQ;
        var loadout = __instance.loadout;
        if (!hq || loadout == null || !Orders.TryGetValue(hq, out var orders) || !orders.ContainsKey(loadout)) return;
        foreach (var station in __instance.weaponStations)
        {
            if (!station.Cargo || station.Ammo == 0) continue;
            hq.AddFunds(CargoPrices.ValueAboard(station, out _));
            if (station.Ammo == loadout.mounts[0].CargoLoad.CarriedUnits.Count) orders.Remove(loadout);
            return;
        }
    }

    private static bool TryDropZone(GlobalPosition origin, out GlobalPosition aim)
    {
        aim = default;
        float best = 8000;
        foreach (var lane in LevelInfo.i.seaLanes.roads)
        foreach (var point in lane.points)
        {
            float distance = FastMath.Distance(point, origin);
            if (distance >= best) continue;
            var center = new GlobalPosition(point.x, 0, point.z);
            if (Physics.CheckBox(center.ToLocalPosition() + Vector3.up * 495, new Vector3(2200, 500, 2200),
                Quaternion.identity, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore)) continue;
            aim = center;
            best = distance;
        }
        return best < 8000;
    }

    [HarmonyPatch(typeof(AIPilotTransportState), "AirdropCargo")]
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> RedirectAirbaseAim(IEnumerable<CodeInstruction> instructions)
    {
        var position = AccessTools.Field(typeof(AIPilotTransportState), "transportPosition");
        bool replaced = false;
        foreach (var instruction in instructions)
        {
            if (!replaced && instruction.StoresField(position))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(PilotBaseState), "aircraft"));
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BoatDeployment), nameof(DropAim)));
                replaced = true;
            }
            yield return instruction;
        }
    }

    private static GlobalPosition DropAim(GlobalPosition airbase, Aircraft aircraft) =>
        Orders.TryGetValue(aircraft.NetworkHQ, out var orders) && orders.TryGetValue(aircraft.loadout, out var aim) ? aim : airbase;
}
