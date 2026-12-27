using System.Collections.Generic;
using System.Linq;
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
// fly owned by the launching aircraft so they credit it. The rounds spread over the carrier's target and the hostiles nearest
// it inside the Scythe's own reach at release (Lrmc2Policy.AssignTargets), so a pair of Scythes takes two aircraft. The
// LRMC-2B releases a Scythe and an MMR-S3 the same way; its MMR-S3 goes to the hostile its IR seeker can lock (InfraredTarget).
// The LRMC-4G does the same against hostile ground vehicles and ships with its four AGM-48s, inside the AGM-48's reach.
// The LRMC-4S spreads its four Karambits over hostile aircraft the same way, inside the Karambit's reach.
[HarmonyPatch(typeof(SubmunitionDispenser), nameof(SubmunitionDispenser.AssignSubmunitionTargets))]
internal static class Lrmc2Dispenser
{
    // True while a carrier spawns a round. The round is owned by the launching aircraft, far from it, so the Karambit launch
    // pitch, which aims a round along its owner's nose, must leave it as the carrier released it.
    public static bool ReleasingRound { get; private set; }

    private static bool Prefix(ref UniTask __result, SubmunitionDispenser __instance, Missile ___missile, GameObject[] ___submunitions,
        WeaponInfo ___submunitionType, float ___ejectSpeed, float ___dispenseDistance)
    {
        if (___missile.definition == null || !Lrmc2Policy.IsCarrier(___missile.definition.jsonKey))
            return true;
        __result = Dispense(__instance, ___missile, ___submunitions, ___submunitionType, ___ejectSpeed, ___dispenseDistance);
        return false;
    }

    [HarmonyPatch(typeof(SubmunitionDispenser), "TargetApproachCheck")]
    private static class ReleaseCheck
    {
        // The carrier cruises low right through release, so a tracked target is measured across the ground: the stock slant
        // range never closes on an aircraft flying more than release range above it. A tracked target needs no sight from the
        // carrier: low over land it only sees past the last crest, too close for the rounds to turn, so they are released
        // at range and acquire after the crest, as an AGM-48 launched from an aircraft does.
        private static void Postfix(Missile ___missile, bool ___dispensed, DamageableIndex ___damageableIndex, float ___detectionRange)
        {
            if (___dispensed || ___missile.NetworkHQ == null || ___missile.definition == null || !Lrmc2Policy.IsCarrier(___missile.definition.jsonKey))
                return;
            bool tracked = ___missile.targetID.TryGetUnit(out Unit target) && !target.disabled && ___missile.NetworkHQ.IsTargetPositionAccurate(target, ___detectionRange);
            Vector3 toTarget = tracked ? target.GlobalPosition() - ___missile.GlobalPosition() : Vector3.zero;
            if (tracked ? !Lrmc2Policy.InReleaseReach(toTarget.x, toTarget.z)
                    : NearestKnownHostile(___missile, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees) == null)
                return;
            ___missile.Damage(___damageableIndex, new DamageInfo(0f, 0f, 0f, 1f));
        }
    }

    [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.DisplayInfo))]
    private static class PayloadStats
    {
        private static void Postfix(AircraftSelectionMenu __instance, WeaponMount mount)
        {
            WeaponInfo? weaponInfo = mount != null ? mount.info : null;
            if (weaponInfo == null || weaponInfo.weaponIcon == null || weaponInfo.cargo || weaponInfo.troops || weaponInfo.weaponPrefab == null ||
                !weaponInfo.weaponPrefab.TryGetComponent(out Missile carrier) || carrier.definition == null ||
                !Lrmc2Policy.IsCarrier(carrier.definition.jsonKey) || !weaponInfo.weaponPrefab.TryGetComponent(out SubmunitionDispenser dispenser))
                return;
            Traverse seats = Traverse.Create(dispenser);
            WeaponInfo type = seats.Field<WeaponInfo>("submunitionType").Value;
            (float pierce, float yield) payload = Lrmc2Policy.PayloadDamage(seats.Field<GameObject[]>("submunitions").Value
                .Select(seat => SeatWeapon(seat, type).weaponPrefab.GetComponent<Missile>()).Select(round => (round.GetPierce(), round.GetYield())));
            Traverse menu = Traverse.Create(__instance);
            menu.Field("weaponAP").Property("text").SetValue($"AP: {payload.pierce}");
            menu.Field("weaponHE").Property("text").SetValue("HE: " + UnitConverter.YieldReading(payload.yield));
        }
    }

    // Each round sits in its seat until the pushers reach full extension, then leaves from where it sits, level with the
    // carrier, and its stowed copy hides in the same physics step.
    private static async UniTask Dispense(SubmunitionDispenser dispenser, Missile carrier, GameObject[] seats, WeaponInfo type,
        float ejectSpeed, float searchRange)
    {
        Unit? target = carrier.targetID.TryGetUnit(out Unit unit) && !unit.disabled ? unit
            : NearestKnownHostile(carrier, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees) ?? NearestKnownHostile(carrier, searchRange * 2f, 180f);
        if (target == null)
            return;
        Unit[] targets = Lrmc2Policy.AssignTargets(target, Lrmc2Policy.SpreadsRounds(carrier.definition.jsonKey) ?
            KnownHostilesInRange(carrier, SeatWeapon(seats[0], type).targetRequirements.maxRange) : new List<(Unit, float)>(), seats.Length);
        GameObject[] prefabs = new GameObject[seats.Length];
        Transform[] stowed = new Transform[seats.Length];
        for (int i = 0; i < seats.Length; i++)
        {
            prefabs[i] = SeatWeapon(seats[i], type).weaponPrefab;
            stowed[i] = StowRound(seats[i].transform, prefabs[i]);
        }
        if (seats.Length == 2 && Lrmc2Policy.RoundsCross(SideOf(carrier, stowed[0].position), SideOf(carrier, targets[0].transform.position),
                SideOf(carrier, stowed[1].position), SideOf(carrier, targets[1].transform.position)))
            (targets[0], targets[1]) = (targets[1], targets[0]);
        Lrmc2Animation? bay = Lrmc2Animation.OpenBay(carrier.transform);
        CancellationToken cancel = dispenser.destroyCancellationToken;
        await UniTask.WaitUntil(() => bay == null || !bay.enabled, PlayerLoopTiming.FixedUpdate);
        if (cancel.IsCancellationRequested || carrier.disabled)
            return;
        for (int i = 0; i < seats.Length; i++)
        {
            if (i > 0 && Lrmc2Policy.ReleasesInTandem(carrier.definition.jsonKey))
            {
                await UniTask.WaitForSeconds(Lrmc2Policy.TandemRoundInterval, delayTiming: PlayerLoopTiming.FixedUpdate);
                if (cancel.IsCancellationRequested || carrier.disabled)
                    return;
            }
            if (carrier.IsServer)
            {
                if ((targets[i] == null || targets[i].disabled) &&
                    !Lrmc2Policy.ReplaceDeadTarget(targets, i, KnownHostilesInRange(carrier, SeatWeapon(seats[0], type).targetRequirements.maxRange)))
                    break;
                Vector3 side = Vector3.Dot(stowed[i].position - carrier.transform.position, carrier.transform.right) > 0f ? carrier.transform.right : -carrier.transform.right;
                Vector3 velocity = carrier.rb.linearVelocity + side * ejectSpeed;
                Unit roundTarget = prefabs[i].GetComponent<IRSeeker>() != null ? InfraredTarget(carrier, stowed[i].position, targets[i]) : targets[i];
                Unit owner = carrier.owner != null ? carrier.owner : carrier;
                ReleasingRound = true;
                Missile round;
                try { round = NetworkSceneSingleton<Spawner>.i.SpawnMissile(prefabs[i], stowed[i].position, stowed[i].rotation, velocity, roundTarget, owner); }
                finally { ReleasingRound = false; }
                // A stock missile keeps crediting its launcher after the pilot ejects or the launcher is lost; so do the rounds.
                if (!carrier.ownerID.NotValid)
                    round.NetworkownerID = carrier.ownerID;
                // Missile.StartMissile moves the round to its owner's position plus this offset on the next physics step, after
                // the owner has flown that step: lead the offset by the step so the speed gap to the owner does not shift it.
                round.NetworkstartOffsetFromOwner += (velocity - (owner.rb != null ? owner.rb.linearVelocity : Vector3.zero)) * Time.fixedDeltaTime;
                Lrmc2Seeker.Log?.LogInfo($"{carrier.definition.unitName} release id={carrier.persistentID} round={i + 1}/{seats.Length} weapon={seats[i].name} " +
                    $"target={roundTarget.persistentID} type={roundTarget.unitName} name={roundTarget.UniqueName} range_m={Vector3.Distance(carrier.transform.position, roundTarget.transform.position):F0}");
            }
            seats[i].SetActive(false);
        }
        Lrmc2Animation.CloseBay(carrier.transform);
        await UniTask.WaitForSeconds(1);
        if (!cancel.IsCancellationRequested && !carrier.disabled && carrier.IsServer)
        {
            carrier.SetTarget(null);
            carrier.Networkdisabled = true;
            Object.Destroy(carrier.gameObject, 5f);
        }
    }

    // The round as it sits in its seat: the stock missile's own first-detail meshes, with none of its rigidbody, colliders,
    // scripts or effects. A seat marks where the round's aft end sits on its axis, so any stock round fits the same seat.
    private static Transform StowRound(Transform seat, GameObject prefab)
    {
        Transform round = new GameObject(prefab.name + " stowed").transform;
        round.SetParent(seat, false);
        Transform source = prefab.transform;
        Renderer[] shown = source.TryGetComponent(out LODGroup lods) && lods.lodCount > 0 ? lods.GetLODs()[0].renderers : source.GetComponentsInChildren<MeshRenderer>(true);
        float tail = 0f;
        foreach (Renderer renderer in shown)
        {
            if (renderer is not MeshRenderer || !renderer.enabled || !ActiveUnder(renderer.transform, source) ||
                !renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                continue;
            Matrix4x4 pose = source.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            GameObject part = new(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(round, false);
            part.transform.localPosition = pose.GetPosition();
            part.transform.localRotation = pose.rotation;
            part.transform.localScale = pose.lossyScale;
            part.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            part.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            Bounds bounds = filter.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
                tail = Mathf.Min(tail, pose.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1))).z);
        }
        round.localPosition = Vector3.back * tail;
        return round;
    }

    private static bool ActiveUnder(Transform part, Transform root)
    {
        for (; part != root; part = part.parent)
            if (!part.gameObject.activeSelf)
                return false;
        return root.gameObject.activeSelf;
    }

    // A seat named after a stock weapon mount key (AAM2_single, AAM1_single...) launches that mount's missile, so a carrier
    // variant mixes missile types by naming its seats; any other seat launches the dispenser's submunition type.
    private static WeaponInfo SeatWeapon(GameObject seat, WeaponInfo fallback) =>
        Encyclopedia.WeaponLookup != null && Encyclopedia.WeaponLookup.TryGetValue(seat.name, out WeaponMount mount) && mount.info != null &&
        mount.info.weaponPrefab != null ? mount.info : fallback;

    // Hostile aircraft in the release zone count as candidates for an IR round, each marked by whether the seeker it
    // spawns with at this seat could lock it.
    private static Unit InfraredTarget(Missile carrier, Vector3 seat, Unit target)
    {
        List<Unit> units = new();
        BattlefieldGrid.GetUnitsInRangeNonAlloc(carrier.GlobalPosition(), Lrmc2Policy.ReleaseRange, units);
        List<(Unit, float, bool)> others = new();
        foreach (Unit candidate in units)
        {
            if (candidate is not Aircraft || candidate == target || candidate.disabled || candidate.NetworkHQ == null || candidate.NetworkHQ == carrier.NetworkHQ)
                continue;
            Vector3 toward = candidate.GlobalPosition() - carrier.GlobalPosition();
            if (Lrmc2Policy.InZone(toward.magnitude, Vector3.Angle(carrier.transform.forward, toward), Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees))
                others.Add((candidate, toward.magnitude, InfraredLockable(carrier, seat, candidate)));
        }
        return Lrmc2Policy.InfraredTarget(target, InfraredLockable(carrier, seat, target), others);
    }

    private static bool InfraredLockable(Missile carrier, Vector3 seat, Unit unit) =>
        carrier.NetworkHQ!.TryGetKnownPosition(unit, out GlobalPosition known) &&
        Lrmc2Policy.InfraredLockable(unit.HasIRSignature(), FastMath.Distance(unit.GlobalPosition(), known), unit.LineOfSight(seat, 1000f));

    // The zone is measured to where a known hostile really is: its side's known position stays where it was last spotted,
    // so against a dead-reckoning carrier closing on a fighter that stale point falls outside the zone before the fighter does.
    public static Unit? NearestKnownHostile(Missile carrier, float range, float coneDegrees) =>
        NearestKnownHostile(carrier, range, coneDegrees, carrier.transform.forward);

    // The nearest hostile aircraft the carrier's side knows of inside a cone around axis.
    public static Unit? NearestKnownHostile(Missile carrier, float range, float coneDegrees, Vector3 axis)
    {
        if (carrier.NetworkHQ == null)
            return null;
        List<Unit> units = new();
        BattlefieldGrid.GetUnitsInRangeNonAlloc(carrier.GlobalPosition(), range, units);
        List<(Unit, float, float)> candidates = new();
        foreach (Unit candidate in units)
        {
            if (!IsTargetType(carrier, candidate) || candidate.disabled || candidate.NetworkHQ == null || candidate.NetworkHQ == carrier.NetworkHQ ||
                !carrier.NetworkHQ.TryGetKnownPosition(candidate, out _))
                continue;
            Vector3 toward = candidate.GlobalPosition() - carrier.GlobalPosition();
            candidates.Add((candidate, toward.magnitude, Vector3.Angle(axis, toward)));
        }
        return Lrmc2Policy.NearestInCone(candidates, range, coneDegrees);
    }

    private static bool IsTargetType(Missile carrier, Unit candidate) =>
        carrier.definition.jsonKey == Lrmc2Policy.GroundMissileKey ? candidate is GroundVehicle or Ship : candidate is Aircraft;

    private static float SideOf(Missile carrier, Vector3 position) => Vector3.Dot(position - carrier.transform.position, carrier.transform.right);

    // Hostiles of the carrier's target type its side tracks within range, with their real distance from it. The carrier's own
    // sight of them is not needed: low over land it seldom sees past the next crest, and each round acquires its target after
    // release.
    private static List<(Unit, float)> KnownHostilesInRange(Missile carrier, float range)
    {
        List<Unit> units = new();
        BattlefieldGrid.GetUnitsInRangeNonAlloc(carrier.GlobalPosition(), range, units);
        List<(Unit, float)> hostiles = new();
        foreach (Unit candidate in units)
        {
            if (!IsTargetType(carrier, candidate) || candidate.disabled || candidate.NetworkHQ == null || candidate.NetworkHQ == carrier.NetworkHQ ||
                !carrier.NetworkHQ.TryGetKnownPosition(candidate, out _))
                continue;
            float distance = FastMath.Distance(candidate.GlobalPosition(), carrier.GlobalPosition());
            if (distance <= range)
                hostiles.Add((candidate, distance));
        }
        return hostiles;
    }
}
