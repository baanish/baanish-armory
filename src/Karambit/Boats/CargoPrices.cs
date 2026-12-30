using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine.UI;
using static Baanish.Boats.BoatPlugin;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class CargoPrices
{
    private static readonly AccessTools.FieldRef<UnitCargo, List<CarriedUnit>> Aboard =
        AccessTools.FieldRefAccess<UnitCargo, List<CarriedUnit>>("carriedUnits");

    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.VetCargo))]
    [HarmonyPrefix]
    private static void CheckBudget(string carriedUnit, ref float costPerUnit)
    {
        if (carriedUnit is Key or Agm or Sam or Jam or Nuclear && Encyclopedia.Lookup.TryGetValue(carriedUnit, out var boat))
            costPerUnit = boat.value;
    }

    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.GetCurrentValue))]
    [HarmonyPostfix]
    private static void PriceCargo(Aircraft ___aircraft, bool includeCargo, ref float __result)
    {
        if (!includeCargo) return;
        foreach (var station in ___aircraft.weaponStations)
        {
            if (!station.Cargo) continue;
            float total = ValueAboard(station, out bool hasBoat);
            if (hasBoat) __result += total - station.Ammo * station.WeaponInfo.costPerRound;
        }
    }

    internal static float ValueAboard(WeaponStation station, out bool hasBoat)
    {
        float total = 0;
        hasBoat = false;
        foreach (UnitCargo bay in station.Weapons)
        foreach (var unit in Aboard(bay))
        {
            var definition = unit.GetDefinition();
            bool boat = definition.jsonKey is Key or Agm or Sam or Jam or Nuclear;
            hasBoat |= boat;
            total += boat ? definition.value : station.WeaponInfo.costPerRound;
        }
        return total;
    }

    private static bool Cleared(Player player, Airbase airbase)
    {
        var bay = Encyclopedia.Lookup["CargoJet1"].unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets[0];
        var mount = Encyclopedia.WeaponLookup[Bomb + "_internal"];
        return player && airbase && WeaponChecker.MountAllowedNuclear(mount, bay, airbase, player, airbase.CurrentHQ);
    }

    [HarmonyPatch(typeof(CargoManagerUI), "DisplayNumAvailable")]
    [HarmonyPostfix]
    private static void ShowClearance(List<UnitDefinition> ___availableUnitList, TMP_Dropdown ___unitSelector,
        UnitCargo ___unitCargo, Airbase ___airbase, Button ___addButton, TMP_Text ___addText)
    {
        if (!___airbase || ___availableUnitList.Count == 0) return;
        ___addButton.interactable = true;
        if (___availableUnitList[___unitSelector.value].jsonKey != Nuclear) return;
        GameManager.GetLocalPlayer<Player>(out var player);
        int left = ___airbase.GetWarheads() - WarheadsAboard(___unitCargo);
        bool allowed = left > 0 && Cleared(player, ___airbase);
        ___addButton.interactable = allowed;
        ___addText.text = allowed ? $"Add [{left}]" : "Locked";
    }

    [HarmonyPatch(typeof(LoadoutSelector), nameof(LoadoutSelector.GenerateLoadoutFromDropdowns))]
    [HarmonyPostfix]
    private static void CheckSavedCargo(Loadout __result, Airbase ___airbase)
    {
        if (!___airbase) return;
        GameManager.GetLocalPlayer<Player>(out var player);
        CheckClearance(__result, player, ___airbase);
    }

    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.VetLoadout))]
    [HarmonyPrefix]
    private static void CheckClearance(Loadout requestedLoadout, Player player, Airbase airbase)
    {
        for (int i = 0; i < requestedLoadout.mounts.Count; i++)
        {
            var mount = requestedLoadout.mounts[i];
            var units = mount.CargoLoad?.CarriedUnits;
            if (units == null || !units.Contains(Nuclear)) continue;
            int left = Cleared(player, airbase) ? airbase.GetWarheads() : 0;
            var allowed = units.FindAll(key => key != Nuclear || left-- > 0);
            requestedLoadout.mounts[i] = new Loadout.Mount(mount.WeaponMount, new CargoLoad(allowed));
        }
    }

    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.VetCargo))]
    [HarmonyPrefix]
    private static bool HasWarhead(string carriedUnit, ref WeaponChecker.LoadoutResources resources,
        ref string failReason, ref int failCost)
    {
        if (carriedUnit != Nuclear || resources.Warheads > 0) return true;
        failReason = "No warheads left at airbase";
        failCost = 1;
        return false;
    }

    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.VetCargo))]
    [HarmonyPostfix]
    private static void ReserveWarhead(string carriedUnit, ref WeaponChecker.LoadoutResources resources, bool __result)
    {
        if (__result && carriedUnit == Nuclear) resources.Warheads--;
    }

    private static int WarheadsAboard(UnitCargo bay)
    {
        int count = 0;
        foreach (var unit in Aboard(bay))
            if (unit.GetDefinition().jsonKey == Nuclear) count++;
        return count;
    }

    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.GetCurrentWarheads))]
    [HarmonyPostfix]
    private static void CountWarheads(Aircraft ___aircraft, ref int __result)
    {
        foreach (var station in ___aircraft.weaponStations)
            if (station.Cargo)
                foreach (UnitCargo bay in station.Weapons)
                    __result += WarheadsAboard(bay);
    }
}
