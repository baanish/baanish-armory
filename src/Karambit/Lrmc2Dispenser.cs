using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace Baanish.Karambit;

// LRMC-2 Interloper: the stock dispenser only opens near its own locked target and only hands submunitions to slow
// surface units (speed <= 60 m/s) near it, spawned owned by the carrier, which has no radar for a SARH seeker to ride.
// Without an accurately tracked live target (dead-reckoning, untargeted, or its target destroyed, whose id the missile
// keeps) the LRMC-2 opens when any hostile aircraft its side knows of enters the Scythes' no-escape zone. Its Scythes go
// to the carrier's target, else the nearest hostile in that zone, else the nearest hostile aircraft its side tracks, and
// fly owned by the launching aircraft so they credit it.
[HarmonyPatch(typeof(SubmunitionDispenser), nameof(SubmunitionDispenser.AssignSubmunitionTargets))]
internal static class Lrmc2Dispenser
{
    private static bool Prefix(ref UniTask __result, SubmunitionDispenser __instance, Missile ___missile, GameObject[] ___submunitions,
        WeaponInfo ___submunitionType, float ___ejectSpeed, float ___ejectInterval, float ___dispenseDistance)
    {
        if (___missile.definition == null || ___missile.definition.jsonKey != Lrmc2Policy.MissileKey)
            return true;
        __result = Dispense(__instance, ___missile, ___submunitions, ___submunitionType, ___ejectSpeed, ___ejectInterval, ___dispenseDistance);
        return false;
    }

    [HarmonyPatch(typeof(SubmunitionDispenser), "TargetApproachCheck")]
    private static class ReleaseCheck
    {
        private static void Postfix(Missile ___missile, bool ___dispensed, byte ___dmgID, float ___detectionRange)
        {
            if (___dispensed || ___missile.NetworkHQ == null || ___missile.definition == null || ___missile.definition.jsonKey != Lrmc2Policy.MissileKey ||
                (___missile.targetID.TryGetUnit(out Unit target) && !target.disabled && ___missile.NetworkHQ.IsTargetPositionAccurate(target, ___detectionRange)) || NearestKnownHostile(___missile, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees) == null)
                return;
            ___missile.Damage(___dmgID, new DamageInfo(0f, 0f, 0f, 1f));
        }
    }

    private static async UniTask Dispense(SubmunitionDispenser dispenser, Missile carrier, GameObject[] submunitions, WeaponInfo type,
        float ejectSpeed, float ejectInterval, float searchRange)
    {
        Unit? target = carrier.targetID.TryGetUnit(out Unit unit) && !unit.disabled ? unit
            : NearestKnownHostile(carrier, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees) ?? NearestKnownHostile(carrier, searchRange * 2f, 180f);
        if (target == null)
            return;
        Lrmc2Animation.OpenBay(carrier.transform);
        Unit owner = carrier.owner != null && !carrier.owner.disabled ? carrier.owner : carrier;
        CancellationToken cancel = dispenser.destroyCancellationToken;
        foreach (GameObject submunition in submunitions)
        {
            await UniTask.WaitForSeconds(ejectInterval);
            if (cancel.IsCancellationRequested || carrier.disabled)
                return;
            if (carrier.IsServer)
            {
                Vector3 side = Vector3.Dot(submunition.transform.position - carrier.transform.position, carrier.transform.right) > 0f ? carrier.transform.right : -carrier.transform.right;
                NetworkSceneSingleton<Spawner>.i.SpawnMissile(SeatWeapon(submunition, type).weaponPrefab, submunition.transform.position,
                    carrier.transform.rotation * Quaternion.Euler(-Lrmc2Policy.ScytheLaunchPitchDegrees, 0f, 0f), carrier.rb.velocity + side * ejectSpeed, target, owner);
            }
            submunition.SetActive(false);
        }
        await UniTask.WaitForSeconds(1);
        if (!cancel.IsCancellationRequested && !carrier.disabled && carrier.IsServer)
        {
            carrier.SetTarget(null);
            carrier.Networkdisabled = true;
            Object.Destroy(carrier.gameObject, 5f);
        }
    }

    // A seat named after a stock weapon mount key (AAM2_single, AAM1_single...) launches that mount's missile, so a carrier
    // variant mixes missile types by naming its seats; any other seat launches the dispenser's submunition type.
    private static WeaponInfo SeatWeapon(GameObject seat, WeaponInfo fallback) =>
        Encyclopedia.WeaponLookup != null && Encyclopedia.WeaponLookup.TryGetValue(seat.name, out WeaponMount mount) && mount.info != null &&
        mount.info.weaponPrefab != null ? mount.info : fallback;

    // The zone is measured to where a known hostile really is: its side's known position stays where it was last spotted,
    // so against a dead-reckoning carrier closing on a fighter that stale point falls outside the zone before the fighter does.
    public static Unit? NearestKnownHostile(Missile carrier, float range, float coneDegrees)
    {
        if (carrier.NetworkHQ == null)
            return null;
        List<Unit> units = new();
        BattlefieldGrid.GetUnitsInRangeNonAlloc(carrier.GlobalPosition(), range, units);
        Unit? nearest = null;
        float best = float.MaxValue;
        foreach (Unit candidate in units)
        {
            if (candidate is not Aircraft || candidate.disabled || candidate.NetworkHQ == null || candidate.NetworkHQ == carrier.NetworkHQ ||
                !carrier.NetworkHQ.TryGetKnownPosition(candidate, out _))
                continue;
            Vector3 toward = candidate.GlobalPosition() - carrier.GlobalPosition();
            float distance = toward.magnitude;
            if (!Lrmc2Policy.InZone(distance, Vector3.Angle(carrier.transform.forward, toward), range, coneDegrees) || distance >= best)
                continue;
            best = distance;
            nearest = candidate;
        }
        return nearest;
    }
}
