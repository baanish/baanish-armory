using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using NuclearOption.SavedMission;
using UnityEngine;
using static UnityEngine.Object;

namespace Baanish.Beacon;

[HarmonyPatch]
internal static class BeaconPlugin
{
    internal const string Key = "baanish_q4l_beacon";
    internal static Loadout BeaconLoadout { get; private set; } = null!;
    private static WeaponMount rack = null!;
    private static WeaponMount volleyRack = null!;
    private static WeaponMount kit = null!;

    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new System.Type[0])]
    [HarmonyPrefix]
    private static void Register(Encyclopedia __instance)
    {
        var catalog = __instance;
        if (catalog.otherUnits.Exists(u => u.jsonKey == Key)) return;
        var hammerhead = catalog.aircraft.Find(a => a.jsonKey == "UCAV1");
        var mercator = catalog.aircraft.Find(a => a.jsonKey == "CargoJet1");
        var donor = catalog.weaponMounts.Find(m => m.jsonKey == "UCAV1_internal_A2A");
        var holder = new GameObject("BeaconPrefabs");
        holder.SetActive(false);
        holder.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(holder);

        BeaconWindows.Load(catalog.weaponMounts.Find(m => m.jsonKey == "Rocket2_4Pod").prefab.transform.Find("pylon").GetComponent<MeshRenderer>().sharedMaterial);
        rack = AddDrone(catalog, holder.transform, hammerhead, mercator, donor, Key, 0x4B514C01, "Q-4D (Beacon)",
            "The Beacon searches for surface targets and marks up to three for friendly laser weapons. It flies lower to find targets and keep them in sight. Friendly artillery within 30 km of the Beacon prioritizes its marks. A glorified laser pointer with two IRM-S2s in case anyone tries to invade its personal space.",
            aircraft =>
            {
                FitOptics(aircraft, aircraft.gameObject);
                BeaconWindows.Fit(aircraft, true);
                aircraft.GetComponent<AeroPart>().dragArea += BeaconWindows.Drag;
            }, out var load);
        load.mounts[0] = Loadout.Mount.Empty;
        load.DebugCopyRuntimeToInspector();
        BeaconLoadout = load;

        var rockets = VolleyDrone.RegisterRockets(catalog, holder.transform);
        volleyRack = AddDrone(catalog, holder.transform, hammerhead, mercator, donor, VolleyDrone.Key, VolleyDrone.PrefabHash, "Q-4D (Volley)",
            "The Volley pairs with a Beacon and fires on what it marks. It carries 16 AGR-24 Kingpins on a rack that swings out of the bay, and fires one at each marked target. The cat that follows the Beacon's laser pointer. The 16 AGRs are just a bonus.",
            VolleyDrone.Fit, out load);
        load.mounts[0] = new Loadout.Mount(rockets);
        load.mounts[1] = Loadout.Mount.Empty;
        load.DebugCopyRuntimeToInspector();
        VolleyDrone.OfferPairs(mercator, rack, volleyRack);

        kit = ScriptableObject.CreateInstance<WeaponMount>();
        kit.name = kit.jsonKey = "baanish_beacon_designator";
        kit.info = ScriptableObject.CreateInstance<WeaponInfo>();
        kit.info.name = kit.jsonKey;
        kit.mountName = kit.info.weaponName = "Laser Designator (Beacon)";
        kit.info.shortName = "BEACON";
        kit.description = kit.info.description = "Mark up to three selected surface targets within 15 km. Friendly artillery within 30 km prioritizes your marks.";
        kit.info.weaponIcon = catalog.weaponMounts.Find(m => m.jsonKey == "laser_EW1").info.weaponIcon;
        kit.info.energy = true;
        kit.info.useWeaponDoors = false;
        kit.info.targetRequirements.maxRange = BeaconOrbit.LaserRange;
        kit.info.effectiveness.antiSurface = 1f;
        kit.emptyCost = 0.25f;
        kit.mass = kit.emptyMass = 50f;
        // The bay has two hardpoints, and each one adds the mount's drag.
        kit.drag = kit.emptyDrag = BeaconWindows.Drag / 2f;
        kit.prefab = new GameObject(kit.name);
        kit.prefab.transform.SetParent(holder.transform, false);
        var weapon = kit.prefab.AddComponent<Weapon>();
        weapon.info = kit.info;
        weapon.ammo = kit.ammo = 1;
        weapon.Rearmable = false;
        catalog.weaponMounts.Add(kit);
        var stock = hammerhead.unitPrefab.GetComponent<Aircraft>();
        stock.weaponManager.hardpointSets[0].weaponOptions.Add(kit);
        BeaconWindows.Fit(stock, false);
    }

    private static WeaponMount AddDrone(Encyclopedia catalog, Transform holder, AircraftDefinition hammerhead, AircraftDefinition mercator,
        WeaponMount donor, string key, int hash, string name, string description, System.Action<Aircraft> fit, out Loadout load)
    {
        var drone = Instantiate(hammerhead);
        drone.name = drone.jsonKey = key;
        drone.unitName = name;
        drone.code = "Q-4D";
        drone.description = description;
        drone.unitPrefab = Instantiate(hammerhead.unitPrefab, holder);
        drone.unitPrefab.name = key;
        var aircraft = drone.unitPrefab.GetComponent<Aircraft>();
        ((Unit)aircraft).definition = drone;
        aircraft.GetComponent<NetworkIdentity>().PrefabHash = hash;
        fit(aircraft);

        var mount = Instantiate(donor);
        mount.name = mount.jsonKey = key + "_internal";
        mount.prefab = Instantiate(donor.prefab, holder);
        mount.prefab.name = mount.jsonKey;
        mount.info = Instantiate(donor.info);
        mount.info.name = mount.jsonKey;
        mount.mountName = mount.info.weaponName = name;
        mount.info.shortName = name;
        mount.description = mount.info.description = description;
        var store = mount.prefab.GetComponentInChildren<MountedUnit>(true);
        store.definition = drone;
        store.info = mount.info;
        load = Traverse.Create(store).Field("loadout").GetValue<Loadout>();
        catalog.otherUnits.Add(drone);
        catalog.weaponMounts.Add(mount);
        foreach (var set in mercator.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            if (set.weaponOptions.Contains(donor)) set.weaponOptions.Add(mount);
        return mount;
    }

    private static LaserDesignator FitOptics(Aircraft aircraft, GameObject mount)
    {
        Traverse.Create(aircraft.EOTS).Field("magnification").SetValue(1.5f);
        var designator = mount.AddComponent<LaserDesignator>();
        var laser = Traverse.Create(designator);
        laser.Field("aircraft").SetValue(aircraft);
        laser.Field("unitPart").SetValue(aircraft.cockpit);
        laser.Field("range").SetValue(BeaconOrbit.LaserRange);
        laser.Field("maxTargets").SetValue(BeaconOrbit.TargetCount);
        return designator;
    }

    internal static bool HasKit(Aircraft aircraft) =>
        aircraft.definition.jsonKey == "UCAV1" && kit != null &&
        aircraft.loadout?.mounts.Count > 0 && aircraft.loadout.mounts[0].WeaponMount == kit;

    [HarmonyPatch(typeof(Aircraft), "OnStartClient")]
    [HarmonyPrefix]
    private static void EquipPlayer(Aircraft __instance)
    {
        if (!__instance.networked || !HasKit(__instance)) return;
        var mount = new GameObject(kit.name);
        mount.SetActive(false);
        mount.transform.SetParent(__instance.transform, false);
        var laser = FitOptics(__instance, mount);
        mount.SetActive(true);
        var targets = new List<Unit>(BeaconOrbit.TargetCount);
        Traverse.Create(laser).Field("targetList").SetValue(targets);
        laser.OnLasedTargetsChanged += () =>
        {
            targets.Clear();
            var selected = __instance.weaponManager.GetTargetList();
            for (int i = selected.Count - 1; i >= 0 && targets.Count < BeaconOrbit.TargetCount; i--)
            {
                var unit = selected[i];
                if (unit != null && !unit.disabled && unit.NetworkHQ != null && unit.NetworkHQ != __instance.NetworkHQ &&
                    unit is GroundVehicle or Ship or Building or Container)
                    targets.Add(unit);
            }
        };
    }

    /// <summary>Runs whenever a loadout is fitted, on every player's game and in the aircraft selection menu.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.SpawnWeapons))]
    [HarmonyPostfix]
    private static void ShowWindows(Aircraft ___aircraft)
    {
        if (___aircraft.definition.jsonKey != "UCAV1") return;
        ___aircraft.GetComponent<BeaconWindows>().Show(HasKit(___aircraft));
        HammerheadRacks.Fit(___aircraft);
    }

    [HarmonyPatch(typeof(WeaponChecker), nameof(WeaponChecker.PreferNukesFilter))]
    [HarmonyPrefix]
    private static void ExcludeFromRandomLoadouts(List<WeaponMount> listToFilter)
    {
        listToFilter.Remove(rack);
        listToFilter.Remove(volleyRack);
        listToFilter.Remove(kit);
        listToFilter.Remove(HammerheadRacks.Inner);
        listToFilter.Remove(HammerheadRacks.Outer);
    }

    [HarmonyPatch(typeof(InertialSeekerShell), "UpdateTargetPosition")]
    [HarmonyPrefix]
    private static bool KeepLastPosition(Unit ___targetUnit, ref Vector3 ___knownVel)
    {
        if (___targetUnit != null) return true;
        ___knownVel = Vector3.zero;
        return false;
    }

    /// <summary>The stock pilot enters combat when it starts in the air and after a takeoff.</summary>
    [HarmonyPatch(typeof(AIPilotCombatModes), nameof(AIPilotCombatModes.EnterState))]
    [HarmonyPostfix]
    private static void StartOrbit(Pilot pilot)
    {
        if (pilot.aircraft.definition.jsonKey == Key) pilot.SwitchState(new BeaconOrbit());
    }
}
