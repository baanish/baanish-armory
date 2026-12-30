using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Outcomes;
using UnityEngine;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class CrocodileWave
{
    private const string Marker = "Crocodile Wave start";
    private const string JammerPrefix = "Jam ";
    private const string SupplyPrefix = "Supply";
    private const float FleetSpeed = 58 / 3.6f;
    private const float EscortLead = 150;
    private static readonly List<Ship> fleet = new();
    private static Ship? flagship;
    private const float LossRange = 25000;
    private static readonly GlobalPosition Feldspar = new(2206, 0, 4153);

    [HarmonyPatch(typeof(MissionManager), nameof(MissionManager.StartMission))]
    [HarmonyPostfix]
    private static void Begin()
    {
        var manager = NetworkSceneSingleton<MissionManager>.i;
        fleet.Clear();
        if (manager && manager.IsServer && MissionManager.IsRunning &&
            MissionManager.CurrentMission.outcomes.Exists(outcome => outcome.UniqueName == Marker))
            manager.StartCoroutine(Run());
    }

    [HarmonyPatch(typeof(BoatJammer), nameof(BoatJammer.Eligible))]
    [HarmonyPostfix]
    private static void KeepToOwnShip(Unit unit, Ship ___ship, ref bool __result)
    {
        if (__result && ___ship.UniqueName is { } name && name.StartsWith(JammerPrefix))
            __result = unit.UniqueName == name.Substring(JammerPrefix.Length);
    }

    [HarmonyPatch(typeof(ShipAI), "Steer")]
    [HarmonyPostfix]
    private static void KeepFleetTogether(Ship ___ship, ShipInputs ___inputs)
    {
        if (!fleet.Contains(___ship)) return;
        bool ahead = InFlagshipGroup(___ship) && flagship && ___ship != flagship && !flagship.disabled &&
            flagship.transform.InverseTransformPoint(___ship.transform.position).z > EscortLead;
        if (ahead || ___ship.speed > FleetSpeed) ___inputs.throttle = 0;
    }

    [HarmonyPatch(typeof(ShipAI), "UpdateObstacles")]
    [HarmonyPostfix]
    private static void KeepEscortClose(Ship ___ship, List<Obstacle> ___obstacles)
    {
        if (fleet.Contains(___ship) && InFlagshipGroup(___ship))
            ___obstacles.RemoveAll(obstacle => obstacle.Unit is Ship other && fleet.Contains(other) && InFlagshipGroup(other));
    }

    [HarmonyPatch(typeof(Rearmer), nameof(Rearmer.ProcessRearmRequest))]
    [HarmonyPrefix]
    private static bool KeepFleetEmpty(Unit unitToRearm, ref int shortfall, ref bool __result)
    {
        if (unitToRearm is not Ship ship || !fleet.Contains(ship)) return true;
        shortfall = 0;
        return __result = false;
    }

    [HarmonyPatch(typeof(AIPilotTransportState), "AirdropCargo")]
    [HarmonyPrefix]
    private static bool FlySupplies(Aircraft ___aircraft, ControlInputs ___controlInputs,
        ref GlobalPosition ___destination, ref float ___targetAlt)
    {
        if (!IsSupplyPlane(___aircraft)) return true;
        if (flagship) ___destination = flagship.GlobalPosition();
        ___targetAlt = 700;
        ___controlInputs.throttle = .5f - (___aircraft.speed - 170) * .1f;
        ___controlInputs.customAxis1 = 1;
        return false;
    }

    [HarmonyPatch(typeof(AIPilotTransportState), "Countermeasures")]
    [HarmonyPrefix]
    private static bool HoldSupplyFlares(Aircraft ___aircraft) => !IsSupplyPlane(___aircraft);

    private static bool IsSupplyPlane(Aircraft aircraft) =>
        fleet.Count > 0 && aircraft.UniqueName is { } name && name.StartsWith(SupplyPrefix);

    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnUnit))]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    private static void SpreadBoats(Unit __result)
    {
        if (fleet.Count == 0 || !__result || !__result.TryGetComponent<BoatPilot>(out var pilot)) return;
        if (__result.definition.jsonKey == BoatPlugin.Nuclear)
        {
            if (flagship && !BoatPilot.IsSinking(flagship)) pilot.assigned = flagship;
            return;
        }
        var taken = new HashSet<Ship>();
        foreach (var unit in UnitRegistry.allUnits)
            if (unit != __result && !unit.disabled && unit.TryGetComponent<BoatPilot>(out var other) && other.assigned)
                taken.Add(other.assigned);
        if (pilot.assigned && !InFlagshipGroup(pilot.assigned) && !taken.Contains(pilot.assigned)) return;
        Ship? nearest = null;
        float distance = float.MaxValue;
        foreach (var ship in fleet)
        {
            if (!ship || InFlagshipGroup(ship) || taken.Contains(ship) || BoatPilot.IsSinking(ship)) continue;
            float range = FastMath.Distance(ship.GlobalPosition(), __result.GlobalPosition());
            if (range >= distance) continue;
            distance = range;
            nearest = ship;
        }
        if (nearest) pilot.assigned = nearest;
    }

    private static bool InFlagshipGroup(Ship ship) => ship.definition.jsonKey is "FleetCarrier1" or "Destroyer1";

    private static IEnumerator Run()
    {
        yield return new WaitForSeconds(1);
        foreach (var unit in UnitRegistry.allUnits)
            if (unit is Ship ship && ship.NetworkHQ && ship.NetworkHQ.faction.factionName == "Primeva") fleet.Add(ship);
        flagship = fleet.Find(ship => ship.definition.jsonKey == "FleetCarrier1");
        int stations = 0;
        foreach (var ship in fleet) stations += EmptySurfaceWeapons(ship);
        Debug.Log($"[Crocodile Wave] Emptied {stations} weapons on {fleet.Count} ships");

        var player = FactionRegistry.HqFromName("Boscali");
        var loaded = new HashSet<Aircraft>();
        var interval = new WaitForSeconds(.5f);
        float spotted = float.MinValue;
        while (GameManager.gameResolution == GameResolution.Ongoing)
        {
            if (LostWithBoats(loaded))
            {
                Debug.Log("[Crocodile Wave] Mercator lost with boats aboard");
                player.DeclareEndGame(EndType.Defeat);
                yield break;
            }
            DownSupplyPlane();
            bool spot = Time.time - spotted >= 2;
            if (spot) spotted = Time.time;
            foreach (var ship in fleet)
            {
                if (!ship || ship.disabled) continue;
                if (spot) player.RpcUpdateTrackingInfo(ship.persistentID);
                var offset = ship.GlobalPosition() - Feldspar;
                offset.y = 0;
                if (offset.sqrMagnitude > LossRange * LossRange) continue;
                Debug.Log($"[Crocodile Wave] {ship.UniqueName} reached {offset.magnitude:F0} m from Feldspar");
                player.DeclareEndGame(EndType.Defeat);
                yield break;
            }
            yield return interval;
        }
    }

    private static void DownSupplyPlane()
    {
        foreach (var unit in UnitRegistry.allUnits)
        {
            if (unit is not Aircraft { disabled: false } plane || !IsSupplyPlane(plane) ||
                !plane.partLookup.Exists(part => part && part.hitPoints < 100)) continue;
            plane.StartEjectionSequence();
            var inputs = plane.GetInputs();
            inputs.throttle = 0;
            inputs.roll = .5f;
        }
    }

    private static int EmptySurfaceWeapons(Ship ship)
    {
        int emptied = 0;
        for (int i = 0; i < ship.weaponStations.Count; i++)
        {
            var station = ship.weaponStations[i];
            var role = station.WeaponInfo.effectiveness;
            if (!station.WeaponInfo.gun && role.antiSurface <= role.antiAir) continue;
            station.SetAmmoLevel(0);
            ship.RpcSetStationAmmoLevel((byte)i, 0);
            emptied++;
        }
        return emptied;
    }

    private static bool LostWithBoats(HashSet<Aircraft> loaded)
    {
        foreach (var aircraft in loaded)
            if (!aircraft || aircraft.disabled && aircraft.unitState != Unit.UnitState.Returned) return true;
        loaded.Clear();
        foreach (var unit in UnitRegistry.allUnits)
            if (unit is Aircraft { disabled: false } aircraft && aircraft.definition.jsonKey == "CargoJet1" &&
                aircraft.weaponManager.GetCurrentWarheads() > 0) loaded.Add(aircraft);
        return false;
    }
}
