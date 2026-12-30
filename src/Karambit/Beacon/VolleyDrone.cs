using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Baanish.Beacon;

[HarmonyPatch]
internal static class VolleyDrone
{
    internal const string Key = "baanish_q4d_volley";
    internal const int PrefabHash = 0x4B515601;
    private const int DrawsPerPair = 3;
    private const string StockDrones = "UCAV mixed";
    internal static ConfigEntry<bool> AiPairs = null!;
    private static WeaponMount rockets = null!;
    private static StandardLoadout? pairs;

    internal static WeaponMount RegisterRockets(Encyclopedia catalog, Transform holder)
    {
        var pod = catalog.weaponMounts.Find(m => m.jsonKey == "Rocket2_4Pod");
        rockets = Object.Instantiate(pod);
        rockets.name = rockets.jsonKey = "baanish_volley_rockets";
        rockets.prefab = VolleyRack.Build(holder, pod.prefab);
        rockets.ammo = VolleyRack.Rockets;
        rockets.missileBay = true;
        rockets.colorable = false;
        rockets.emptyMass = 90f;
        rockets.drag = rockets.emptyDrag = rockets.RCS = rockets.emptyRCS = 0f;
        catalog.weaponMounts.Add(rockets);
        return rockets;
    }

    internal static void Fit(Aircraft aircraft)
    {
        var sets = aircraft.weaponManager.hardpointSets;
        var station = new GameObject("volleyRack").transform;
        station.SetParent(aircraft.transform, false);
        var points = sets[0].hardpoints;
        points[0].bayDoors = points.SelectMany(p => p.bayDoors).ToArray();
        points[0].transform = station;
        points.RemoveRange(1, points.Count - 1);
        sets[0].weaponOptions = new List<WeaponMount> { null!, rockets };
        sets[1].weaponOptions = new List<WeaponMount> { null! };

        // The stock combat AI reads a designator before it fires laser weapons. Zero range means it never marks anything.
        var laser = Traverse.Create(aircraft.gameObject.AddComponent<LaserDesignator>());
        laser.Field("aircraft").SetValue(aircraft);
        laser.Field("unitPart").SetValue(aircraft.cockpit);
        laser.Field("range").SetValue(0f);
        laser.Field("maxTargets").SetValue(VolleyRack.Rockets);
    }

    /// <summary>Only the AI needs the zero range designator. In a player's cockpit it would show as a laser that never works.</summary>
    [HarmonyPatch(typeof(Aircraft), "OnStartClient")]
    [HarmonyPrefix]
    private static void HideDesignator(Aircraft __instance)
    {
        if (__instance.definition.jsonKey == Key && __instance.Player != null) __instance.SetLaserDesignator(null);
    }

    internal static void OfferPairs(AircraftDefinition mercator, WeaponMount beacon, WeaponMount volley)
    {
        var stock = System.Array.Find(mercator.aircraftParameters.StandardLoadouts, option => option.Name == StockDrones);
        if (stock == null) return;
        var load = stock.loadout.Clone();
        load.mounts[1] = new Loadout.Mount(beacon);
        load.mounts[2] = new Loadout.Mount(volley);
        pairs = new StandardLoadout { Name = "Beacon and Volley pairs", loadout = load, FuelRatio = stock.FuelRatio };
    }

    /// <summary>Only the AI spawner draws standard loadouts, so players never reach this.</summary>
    [HarmonyPatch(typeof(AircraftParameters), nameof(AircraftParameters.GetRandomStandardLoadout))]
    [HarmonyPostfix]
    private static void DrawPairs(AircraftDefinition definition, FactionHQ hq, ref StandardLoadout __result)
    {
        if (pairs == null || definition.jsonKey != "CargoJet1" || __result?.Name != StockDrones || !AiPairs.Value ||
            Random.Range(0, DrawsPerPair) != 0 || !pairs.AllowedByHQ(definition.unitPrefab.GetComponent<Aircraft>().weaponManager, hq)) return;
        __result = pairs;
    }

    [HarmonyPatch(typeof(Pilot), "SetStartingAiState")]
    [HarmonyPostfix]
    private static void StartAttack(Pilot __instance)
    {
        var aircraft = __instance.aircraft;
        if (aircraft.definition.jsonKey != Key || aircraft.TryGetComponent(out VolleyAttack _)) return;
        aircraft.gameObject.AddComponent<VolleyAttack>().Drone = aircraft;
        __instance.flightInfo.EnemyContact = true;
    }
}
