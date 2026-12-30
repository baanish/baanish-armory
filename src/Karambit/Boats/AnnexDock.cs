using System.Collections;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using static Baanish.Boats.BoatPlugin;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class AnnexDock
{
    internal const int ShipLaunchRange = 8000;
    private const float LandingRange = 12500, RailAndDoorSeconds = 20;
    internal static ConfigEntry<bool> AnnexSobeks = null!;
    private static readonly AccessTools.FieldRef<UnitStorage, Unit> LastDeployed =
        AccessTools.FieldRefAccess<UnitStorage, Unit>("lastDeployedUnit");
    private static readonly AccessTools.FieldRef<ShipAI, bool> Commanded =
        AccessTools.FieldRefAccess<ShipAI, bool>("commandedDestination");
    private static readonly ConditionalWeakTable<UnitStorage, object> OpenForSobeks = new();

    [HarmonyPatch(typeof(UnitStorage), nameof(UnitStorage.InventoryFoundInMission))]
    [HarmonyPostfix]
    private static void StockDock(UnitStorage __instance, ref SavedInventory foundSavedInventory, ref bool __result,
        Transform ___deployTransform, float ___deployClearance)
    {
        if (!AnnexSobeks.Value || !MissionManager.IsRunning ||
            __instance.UnitPart?.parentUnit is not Ship ship || !ship.IsServer || ship.definition.jsonKey != "AssaultCarrier1") return;
        if (MissionManager.CurrentMission.LoadKey?.Group == MissionGroup.BuiltIn)
        {
            foundSavedInventory ??= new SavedInventory();
            foundSavedInventory.AddOrRemove(Encyclopedia.Lookup[Agm], 2);
            foundSavedInventory.AddOrRemove(Encyclopedia.Lookup[Sam], 2);
            __result = true;
        }
        if (__result && foundSavedInventory.StoredList.Exists(IsSobek))
            ship.StartCoroutine(LaunchSobeks(ship, __instance, foundSavedInventory, ___deployTransform, ___deployClearance));
    }

    private static bool IsSobek(UnitCount item) =>
        item.Count > 0 && item.UnitType is Key or Agm or Sam or Jam or Nuclear;

    private static bool ShipInRange(Ship carrier)
    {
        var hq = carrier.NetworkHQ;
        if (!hq) return false;
        var origin = carrier.GlobalPosition();
        float corvetteLength = Encyclopedia.Lookup["Corvette1"].length;
        foreach (var track in hq.trackingDatabase.Values)
        {
            if (!track.Observed() || !track.TryGetUnit(out var unit) || unit is not Ship target ||
                !target.NetworkHQ || target.NetworkHQ == hq || target.disabled || target.definition.length < corvetteLength) continue;
            if (FastMath.InRange(origin, track.GetPosition(), ShipLaunchRange) && !BoatPilot.IsSinking(target)) return true;
        }
        return false;
    }

    [HarmonyPatch(typeof(UnitStorage), nameof(UnitStorage.DoorsNotClosed))]
    [HarmonyPostfix]
    private static void HandOverOpenDoors(UnitStorage __instance, bool ___deployingUnits, ref bool __result)
    {
        if (___deployingUnits && __result && OpenForSobeks.Remove(__instance)) __result = false;
    }

    private static IEnumerator LaunchSobeks(Ship carrier, UnitStorage dock, SavedInventory cargo, Transform rail, float clearance)
    {
        var tick = new WaitForSeconds(1);
        var ai = carrier.GetComponent<AssaultCarrierAI>();
        bool hasLandingCraft = cargo.StoredList.Exists(item => item.UnitType == "LandingCraft1");
        do
        {
            yield return tick;
            if (carrier.disabled || !dock.HasFinishedDeploying() || !cargo.StoredList.Exists(IsSobek)) yield break;
        } while (!ShipInRange(carrier));

        while (true)
        {
            yield return tick;
            if (carrier.disabled || !dock.HasFinishedDeploying()) break;
            var next = cargo.StoredList.Find(IsSobek);
            var last = LastDeployed(dock);
            bool clearing = last && !last.disabled && FastMath.InRange(last.transform.position, rail.position,
                next == null ? clearance * 2 : clearance);
            if (next == null && !clearing) break;
            if (!clearing && dock.CheckIncomingCount() > 0) continue;
            if (!clearing && hasLandingCraft && !carrier.holdPosition && !Commanded(ai) &&
                MissionPosition.TryGetClosestObjectivePosition(carrier, out var objective) &&
                objective.Distance <= LandingRange + carrier.speed * RailAndDoorSeconds) continue;

            OpenForSobeks.GetOrCreateValue(dock);
            dock.OpenDoors();
            if (next == null || clearing || !dock.DoorsOpen()) continue;
            var definition = Encyclopedia.Lookup[next.UnitType];
            var boat = (Ship)NetworkSceneSingleton<Spawner>.i.SpawnUnit(definition, rail.position, rail.rotation,
                carrier.rb.GetPointVelocity(rail.position), carrier, null);
            cargo.AddOrRemove(definition, -1);
            LastDeployed(dock) = boat;
            dock.enabled = true;
            boat.Launch();
        }
        while (!carrier.disabled && dock.HasFinishedDeploying() && dock.DoorsNotClosed()) yield return tick;
        OpenForSobeks.Remove(dock);
    }
}
