using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class BoatTargets
{
    private static readonly ConditionalWeakTable<Unit, List<Ship?>> Assigned = new();

    [HarmonyPatch(typeof(MissileLauncher), nameof(MissileLauncher.Fire))]
    [HarmonyPrefix]
    private static void FaceTarget(Unit owner, Unit target, ref int ___currentCell)
    {
        if (owner is Ship && owner.definition.jsonKey == BoatPlugin.Sam && owner.LocalSim)
            ___currentCell = owner.GetComponent<MissileBoatPilot>().SelectTube(target);
    }

    private static bool EnoughInbound(Unit owner, Unit target, WeaponStation station) =>
        target && owner.definition.jsonKey == BoatPlugin.Agm && owner.NetworkHQ &&
        owner.NetworkHQ.trackingDatabase.TryGetValue(target.persistentID, out var track) &&
        track.missileAttacks >= station.WeaponInfo.CalcAttacksNeeded(target);

    [HarmonyPatch(typeof(Turret), "AssessTargetPriority")]
    [HarmonyPrefix]
    private static bool SkipTarget(Unit targetCandidate, Unit ___attachedUnit, WeaponStation ___currentWeaponStation) =>
        !EnoughInbound(___attachedUnit, targetCandidate, ___currentWeaponStation);

    [HarmonyPatch(typeof(MissileLauncher), nameof(MissileLauncher.Fire))]
    [HarmonyPrefix]
    private static bool HoldFire(Unit owner, Unit target, WeaponStation weaponStation)
    {
        if (!owner.LocalSim || !EnoughInbound(owner, target, weaponStation)) return true;
        Traverse.Create(weaponStation.GetTurret()).Method("DatalinkTargetSearch").GetValue();
        return false;
    }

    private static readonly ConditionalWeakTable<Missile, Collider> Ejecting = new();

    internal static void Eject(Missile missile)
    {
        var body = missile.GetComponent<Collider>();
        body.enabled = false;
        missile.rb.useGravity = false;
        Ejecting.Add(missile, body);
    }

    [HarmonyPatch(typeof(Missile), "ServerFixedUpdate")]
    [HarmonyPrefix]
    private static bool LeaveTube(Missile __instance)
    {
        if (__instance.timeSinceSpawn > .3f || !Ejecting.TryGetValue(__instance, out var body)) return true;
        if (!__instance.EngineOn()) return false;
        Ejecting.Remove(__instance);
        body.enabled = true;
        __instance.rb.useGravity = true;
        return true;
    }

    [HarmonyPatch(typeof(CarriedUnit), nameof(CarriedUnit.Deploy))]
    [HarmonyPrefix]
    private static void Assign(CarriedUnit __instance)
    {
        if (__instance.GetUnit() is not Aircraft plane || !plane.IsServer || !plane.Player ||
            __instance.GetDefinition().jsonKey is not (BoatPlugin.Key or BoatPlugin.Nuclear)) return;
        var assigned = Assigned.GetOrCreateValue(plane);
        var selected = plane.weaponManager.GetTargetList();
        Ship? target = null;
        int fewest = int.MaxValue;
        for (int i = selected.Count - 1; i >= 0; i--)
        {
            if (selected[i] is not Ship ship || !ship || BoatPilot.IsSinking(ship) || !ship.NetworkHQ || ship.NetworkHQ == plane.NetworkHQ) continue;
            int boats = assigned.FindAll(other => other == ship).Count;
            if (boats >= fewest) continue;
            fewest = boats;
            target = ship;
        }
        assigned.Add(target);
    }

    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnUnit))]
    [HarmonyPostfix]
    private static void Launch(Unit owner, Unit __result)
    {
        if (owner && __result.TryGetComponent<BoatPilot>(out var pilot) && Assigned.TryGetValue(owner, out var assigned))
            pilot.assigned = assigned[^1];
    }
}
