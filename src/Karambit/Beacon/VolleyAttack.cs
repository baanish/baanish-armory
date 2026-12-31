using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Baanish.Beacon;

/// <summary>Host only. Points the stock combat AI at laser marks, one rocket each, and keeps the drone near its Beacon.</summary>
[HarmonyPatch]
internal sealed class VolleyAttack : MonoBehaviour
{
    private const float OtherMarkRange = 15000f;
    private const float HoldDistance = 6000f;
    private const float Height = 2500f;
    private const float TooClose = 5500f;
    private const float FarEnough = 7500f;
    private const float BreakAwaySeconds = 12f;
    private const float LineUpSeconds = 3f;
    private static readonly List<VolleyAttack> Drones = new();
    private static readonly ConditionalWeakTable<Unit, Shots> Fired = new();

    private static readonly AccessTools.FieldRef<FactionHQ, Dictionary<Unit, int>> LasedUnits = AccessTools.FieldRefAccess<FactionHQ, Dictionary<Unit, int>>("lasedUnits");

    internal Aircraft Drone = null!;
    internal Aircraft? Beacon { get; private set; }
    private readonly List<Unit> marks = new();
    private readonly List<Unit> salvo = new();
    private int ready;
    private float fireBy;
    private GlobalPosition aimPoint;
    private readonly HashSet<Unit> selected = new();
    private readonly List<Aircraft> beacons = new();
    private GlobalPosition breakAway;
    private float releasedAt;
    private bool opening;
    private bool turnedAway;
    private Vector3 escape;

    private sealed class Shots
    {
        internal int Count;
        internal float Until;
    }

    /// <summary>Turns aside and slightly down first: a new drone climbing straight ahead ran into the Mercator that dropped it.</summary>
    private void Start()
    {
        releasedAt = Time.timeSinceLevelLoad;
        var ahead = Drone.transform.forward;
        ahead.y = 0f;
        breakAway = Drone.GlobalPosition() + Quaternion.Euler(0f, 45f, 0f) * ahead.normalized * 6000f + Vector3.down * 600f;
    }

    /// <summary>A rocket is on its way, so the Beacon has to keep its mark until it lands.</summary>
    internal static bool Inbound(Unit target) => Fired.TryGetValue(target, out var shots) && Time.timeSinceLevelLoad < shots.Until;

    /// <summary>A player picks the next target while a rocket flies, so the Beacon has to know about that rocket too.</summary>
    internal static void KeepPlayerMark(Unit shooter, Unit target)
    {
        if (shooter is not Aircraft { Player: not null } || target == null) return;
        Fired.GetOrCreateValue(target).Until = Time.timeSinceLevelLoad + 5f + Vector3.Distance(target.transform.position, shooter.transform.position) / 450f;
    }

    private bool BreakingAway => Time.timeSinceLevelLoad - releasedAt < BreakAwaySeconds;
    private void OnEnable() => Drones.Add(this);
    private void OnDisable() => Drones.Remove(this);

    private static bool Orbiting(Aircraft? aircraft) =>
        aircraft != null && !aircraft.disabled && aircraft.pilots.Length > 0 &&
        aircraft.pilots[0].currentState is BeaconOrbit { Returning: false };

    private bool InReach(Aircraft beacon) =>
        (beacon.transform.position - Drone.transform.position).sqrMagnitude <= BeaconOrbit.SearchRange * BeaconOrbit.SearchRange;

    private bool Marking(Aircraft beacon) =>
        beacon.GetLaserDesignator() is { } laser && laser.GetLasedTargets().Exists(mark =>
            mark != null && !mark.disabled && mark.NetworkHQ != null && mark.NetworkHQ != Drone.NetworkHQ);

    private bool Shared(Aircraft beacon) =>
        Drones.Exists(other => other != this && !other.Drone.disabled && other.Beacon == beacon);

    /// <summary>An AI Beacon comes first. A player carrying the designator is the partner only when there is none.</summary>
    private void ChooseBeacon(bool marking = false)
    {
        bool keep = Orbiting(Beacon) && Beacon!.NetworkHQ == Drone.NetworkHQ && InReach(Beacon) && (!marking || Marking(Beacon));
        if (keep && !Shared(Beacon!)) return;
        Aircraft? best = null;
        Aircraft? player = null;
        bool bestFree = false;
        float nearest = float.MaxValue;
        beacons.Clear();
        foreach (var ally in UnitRegistry.allAircraft)
        {
            if (ally == null || ally.NetworkHQ != Drone.NetworkHQ || !InReach(ally) || marking && !Marking(ally)) continue;
            if (ally.Player != null && !ally.disabled && BeaconPlugin.HasKit(ally)) player = ally;
            if (!Orbiting(ally)) continue;
            beacons.Add(ally);
            bool free = !Shared(ally);
            float distance = (ally.transform.position - Drone.transform.position).sqrMagnitude;
            if (best != null && (free == bestFree ? distance >= nearest : bestFree)) continue;
            best = ally;
            bestFree = free;
            nearest = distance;
        }
        if (!keep || bestFree) Beacon = best != null ? best : player;
    }

    private (int shots, int group, int unselected, float distance) Rank(Unit mark) =>
        (Fired.TryGetValue(mark, out var shots) ? shots.Count : 0,
            Beacon != null && Beacon.GetLaserDesignator() is { } laser && laser.IsLased(mark) ? 0 : 1,
            selected.Contains(mark) ? 0 : 1, (mark.transform.position - Drone.transform.position).sqrMagnitude);

    /// <summary>Fresh marks before targets already shot at, then the partner's marks, then the player's selections, then the nearest.</summary>
    private void FindMarks()
    {
        ChooseBeacon();
        selected.Clear();
        foreach (var ally in UnitRegistry.allAircraft)
            if (ally != null && !ally.disabled && ally.Player != null && ally.NetworkHQ == Drone.NetworkHQ)
                selected.UnionWith(ally.weaponManager.GetTargetList());
        marks.Clear();
        foreach (var track in Drone.NetworkHQ.trackingDatabase.Values)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == Drone.NetworkHQ ||
                unit is not (GroundVehicle or Ship or Building or Container)) continue;
            if (!Drone.NetworkHQ.IsTargetLased(unit)) continue;
            if (Inbound(unit)) continue;
            var rank = Rank(unit);
            if (Beacon != null && rank.group == 1 && rank.distance > OtherMarkRange * OtherMarkRange) continue;
            marks.Add(unit);
        }
        marks.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
    }

    private CombatAI.TargetSearchResults Choose()
    {
        FindMarks();
        if (BreakingAway) return new(null, null, 0f, false, true);
        var station = Drone.weaponStations.Count > 0 ? Drone.weaponStations[0] : null;
        if (station == null || station.Ammo <= 0) return new(null, null, 0f, true, false);
        foreach (var mark in marks)
        {
            var result = CombatAI.AnalyzeTarget(station, Drone, Drone.NetworkHQ.GetTrackingData(mark.persistentID), out _, 0f, -1f, 100f);
            if (result.opportunity > 0f && Drone.NetworkHQ.IsTargetPositionAccurate(mark, 100f))
                return new(mark, station, result.opportunity, false, false);
        }
        return new(null, null, 0f, false, Beacon != null);
    }

    /// <summary>The partner has picked other targets, its laser is about to follow, and nobody else marks this one.</summary>
    private bool Leaving(Unit mark) =>
        Beacon != null && Beacon.GetLaserDesignator() is { } laser && laser.IsLased(mark) && !Beacon.weaponManager.GetTargetList().Contains(mark) &&
        LasedUnits(Drone.NetworkHQ).TryGetValue(mark, out int lasers) && lasers < 2;

    private bool LineUp(WeaponStation station, List<Unit> targets)
    {
        if (opening || targets.Count == 0 || targets.Count >= station.Ammo || targets.Count == marks.Count ||
            Beacon == null || Beacon.GetLaserDesignator() is not { } laser) return false;
        var limits = station.WeaponInfo.targetRequirements;
        var travel = Drone.rb.linearVelocity * LineUpSeconds;
        var end = Drone.transform.position + travel;
        var laserEnd = Beacon.transform.position + Beacon.rb.linearVelocity * LineUpSeconds;
        var turn = travel.magnitude / Drone.definition.aircraftParameters.turningRadius;
        Vector3 Project(Unit unit) => unit.transform.position + (unit.rb != null ? unit.rb.linearVelocity * LineUpSeconds : Vector3.zero);
        bool StaysMarked(Unit unit) => laser.IsLased(unit) && Vector3.Distance(Project(unit), laserEnd) <= BeaconOrbit.LaserRange &&
            unit.LineOfSight(laserEnd, 1000f) && unit.LineOfSight(end, 1000f);
        var center = Vector3.zero;
        foreach (var target in targets)
        {
            var delta = Project(target) - end;
            if (!StaysMarked(target) || delta.magnitude < limits.minRange || delta.magnitude > limits.maxRange) return false;
            center += delta.normalized;
        }
        salvo.AddRange(targets);
        ready = targets.Count;
        foreach (var mark in marks)
        {
            if (salvo.Count >= station.Ammo) break;
            if (targets.Contains(mark) || Leaving(mark) || !StaysMarked(mark)) continue;
            var delta = Project(mark) - end;
            if (delta.magnitude > limits.maxRange || delta.magnitude < limits.minRange) continue;
            var heading = Vector3.RotateTowards(Drone.transform.forward, (center + delta.normalized).normalized, turn, 0f);
            if (Vector3.Angle(delta, heading) > limits.minAlignment ||
                salvo.Exists(unit => Vector3.Angle(Project(unit) - end, heading) > limits.minAlignment)) continue;
            center += delta.normalized;
            salvo.Add(mark);
        }
        if (salvo.Count == ready || Threats(out _) <= TooClose + travel.magnitude)
        {
            salvo.Clear();
            return false;
        }
        aimPoint = Drone.GlobalPosition() + travel + center.normalized * limits.maxRange;
        fireBy = Time.timeSinceLevelLoad + LineUpSeconds;
        return true;
    }

    private bool StillTurning()
    {
        if (opening || Time.timeSinceLevelLoad + Time.fixedDeltaTime >= fireBy || Beacon == null) return false;
        var limits = Drone.weaponStations[0].WeaponInfo.targetRequirements;
        var nose = Drone.transform.forward;
        var nextNose = nose + Vector3.Cross(Drone.rb.angularVelocity, nose) * Time.fixedDeltaTime;
        bool waiting = false;
        for (int i = 0; i < salvo.Count; i++)
        {
            var mark = salvo[i];
            if (mark == null || mark.disabled || Inbound(mark) || !Drone.NetworkHQ.IsTargetLased(mark) || Leaving(mark)) return false;
            var delta = mark.transform.position - Drone.transform.position;
            if (i < ready && (Vector3.Angle(delta, nextNose) >= limits.minAlignment || delta.magnitude <= limits.minRange + Drone.speed * Time.fixedDeltaTime)) return false;
            if (delta.magnitude > limits.maxRange || Vector3.Angle(delta, nose) > limits.minAlignment) waiting = true;
        }
        return waiting;
    }

    private int Aim(Unit current, WeaponStation station, List<Unit> targets)
    {
        var rack = Drone.GetComponentInChildren<VolleyRack>();
        if (rack != null && !rack.Firing)
        {
            FindMarks();
            var limits = station.WeaponInfo.targetRequirements;
            foreach (var mark in marks)
            {
                if (targets.Count >= station.Ammo) break;
                if (Leaving(mark)) continue;
                var delta = mark.transform.position - Drone.transform.position;
                if (delta.magnitude > limits.maxRange || delta.magnitude < limits.minRange ||
                    Vector3.Angle(delta, Drone.transform.forward) > limits.minAlignment ||
                    !mark.LineOfSight(Drone.transform.position, 1000f)) continue;
                targets.Add(mark);
            }
            if (salvo.Count == 0 && LineUp(station, targets)) targets.Clear();
            else salvo.Clear();
            foreach (var mark in targets)
            {
                var shots = Fired.GetOrCreateValue(mark);
                shots.Count++;
                shots.Until = Time.timeSinceLevelLoad + 5f + Vector3.Distance(mark.transform.position, Drone.transform.position) / 450f;
            }
        }
        int count = targets.Count;
        if (count == 0) targets.Add(current);
        return count;
    }

    /// <summary>Distance to the nearest enemy vehicle or ship, and the level direction that leads away from all of them.</summary>
    private float Threats(out Vector3 away)
    {
        away = Vector3.zero;
        float nearest = float.MaxValue;
        foreach (var track in Drone.NetworkHQ.trackingDatabase.Values)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == Drone.NetworkHQ ||
                unit is not (GroundVehicle or Ship)) continue;
            var delta = Drone.GlobalPosition() - track.GetPosition();
            nearest = Mathf.Min(nearest, delta.magnitude);
            delta.y = 0f;
            away += delta / Mathf.Max(delta.sqrMagnitude, 1f);
        }
        return nearest;
    }

    private GlobalPosition HoldPoint(Airbase home)
    {
        if (BreakingAway) return breakAway;
        var point = Beacon.GlobalPosition();
        var back = (home != null ? home.center.GlobalPosition() : Drone.GlobalPosition()) - point;
        back.y = 0f;
        return point + Vector3.ClampMagnitude(back, HoldDistance);
    }

    [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.ChooseHQTarget))]
    [HarmonyPrefix]
    private static bool ChooseMark(Unit searcher, ref CombatAI.TargetSearchResults __result)
    {
        if (searcher.definition.jsonKey != VolleyDrone.Key || !searcher.TryGetComponent(out VolleyAttack attack)) return true;
        __result = attack.Choose();
        return false;
    }

    [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.LookForMissileTargets))]
    [HarmonyPrefix]
    private static bool OneRocketEach(Aircraft aircraft, Unit currentTarget, WeaponStation weaponStation, List<Unit> outTargets, ref int __result)
    {
        if (aircraft.definition.jsonKey != VolleyDrone.Key || !aircraft.TryGetComponent(out VolleyAttack attack)) return true;
        __result = attack.Aim(currentTarget, weaponStation, outTargets);
        return false;
    }

    [HarmonyPatch(typeof(AIPilotCombatModes), "AssessHQTargets")]
    [HarmonyPrefix]
    private static void MoveToNextMark(Aircraft ___aircraft, List<Missile> ___activeLaserGuidedMissiles, ref bool ___allowTargetAssessment)
    {
        if (___aircraft.definition.jsonKey == VolleyDrone.Key && ___activeLaserGuidedMissiles.Count == 0 && !Firing(___aircraft))
            ___allowTargetAssessment = !___aircraft.TryGetComponent(out VolleyAttack attack) || Time.timeSinceLevelLoad >= attack.fireBy;
    }

    [HarmonyPatch(typeof(AIPilotCombatModes), "NoTarget")]
    [HarmonyPostfix]
    private static void WaitNearBeacon(bool enterMode, bool checkMode, Aircraft ___aircraft, Airbase ___nearestAirbase,
        ref GlobalPosition ___destination, ref bool ___followTerrain)
    {
        if (!enterMode && !checkMode || ___aircraft.definition.jsonKey != VolleyDrone.Key || !___aircraft.TryGetComponent(out VolleyAttack attack) ||
            !attack.BreakingAway && (attack.Beacon == null || ___aircraft.weaponStations[0].Ammo <= 0)) return;
        ___destination = attack.HoldPoint(___nearestAirbase);
        ___followTerrain = !attack.BreakingAway;
    }

    /// <summary>The stock pilot never looks for work again once it heads home. This sends the drone back before its final turn when a partner in reach is marking a target. One with no marks would keep it circling at home.</summary>
    [HarmonyPatch(typeof(AIPilotLandingState), "LandingState_CheckMode")]
    [HarmonyPrefix]
    private static bool RejoinBeacon(Aircraft ___aircraft, Pilot ___pilot, int ___landingMode)
    {
        const int joiningPattern = 0;
        if (___aircraft.definition.jsonKey != VolleyDrone.Key || ___landingMode != joiningPattern || !___aircraft.TryGetComponent(out VolleyAttack attack) ||
            ___aircraft.weaponStations[0].Ammo <= 0 || ___aircraft.GetFuelLevel() < ___aircraft.GetAircraftParameters().lowFuelThreshold) return true;
        attack.ChooseBeacon(marking: true);
        if (attack.Beacon == null) return true;
        ___pilot.SwitchState(___pilot.AICombatState);
        return false;
    }

    /// <summary>The stock pilot sinks towards 100 m whenever it is slow. This holds the height it has until the speed is back.</summary>
    [HarmonyPatch(typeof(AIPilotCombatModes), nameof(AIPilotCombatModes.FixedUpdateState))]
    [HarmonyPrefix]
    private static void StayAboveGuns(Aircraft ___aircraft, ref float ___targetHeight)
    {
        if (___aircraft.definition.jsonKey != VolleyDrone.Key) return;
        bool slow = ___aircraft.speed < ___aircraft.definition.aircraftParameters.landingSpeed * 2f;
        ___targetHeight = slow ? Mathf.Min(___aircraft.radarAlt, Height) : Height;
    }

    private static bool Firing(Aircraft aircraft) => aircraft.GetComponentInChildren<VolleyRack>() is { Firing: true };

    /// <summary>The stock pilot would pick targets again, over the ones it just fired at, while the rack is still swinging out.</summary>
    [HarmonyPatch(typeof(AIPilotCombatModes), "UseLaserGuided")]
    [HarmonyPrefix]
    private static bool WaitForRack(Aircraft ___aircraft, Unit ___currentTarget, ref bool checkMode)
    {
        if (___aircraft.definition.jsonKey != VolleyDrone.Key || ___currentTarget == null) return true;
        if (Firing(___aircraft)) return false;
        if (___aircraft.TryGetComponent(out VolleyAttack attack) && attack.fireBy > 0f)
        {
            if (attack.StillTurning()) return false;
            attack.fireBy = 0f;
            checkMode = true;
        }
        return true;
    }

    /// <summary>The Beacon holds the mark, so the drone can turn away while rockets fly, and open the range before it dives at a close one.</summary>
    [HarmonyPatch(typeof(AIPilotCombatModes), "UseLaserGuided")]
    [HarmonyPostfix]
    private static void KeepDistance(bool checkMode, Aircraft ___aircraft, Unit ___currentTarget, List<Missile> ___activeLaserGuidedMissiles,
        ref GlobalPosition ___destination, ref bool ___followTerrain)
    {
        if (!checkMode || ___currentTarget == null || ___aircraft.definition.jsonKey != VolleyDrone.Key ||
            !___aircraft.TryGetComponent(out VolleyAttack attack)) return;
        // The stock pilot heads home once the first rocket is away, which throws the rest of the salvo wide.
        if (___aircraft.weaponManager.currentWeaponStation is { SalvoInProgress: true } || Firing(___aircraft))
        {
            ___destination = ___currentTarget.GlobalPosition();
            return;
        }
        float nearest = attack.Threats(out var away);
        attack.opening = nearest < (attack.opening ? FarEnough : TooClose);
        if (!attack.opening && ___activeLaserGuidedMissiles.Count == 0)
        {
            attack.turnedAway = false;
            if (attack.fireBy > 0f) ___destination = attack.aimPoint;
            // At this height a target within 8 km sits over 20 degrees below a level nose, and the stock pilot only dives under 20.
            var ahead = ___currentTarget.transform.position - ___aircraft.transform.position;
            if (Vector3.Angle(new Vector3(ahead.x, 0f, ahead.z), Vector3.ProjectOnPlane(___aircraft.transform.forward, Vector3.up)) < 20f) ___followTerrain = false;
            return;
        }
        // One heading per turn away: beside a long column the nearest vehicle keeps changing and the drone would circle.
        if (!attack.turnedAway) attack.escape = away.normalized;
        attack.turnedAway = true;
        ___destination = ___aircraft.GlobalPosition() + attack.escape * 5000f;
        ___followTerrain = true;
    }
}
