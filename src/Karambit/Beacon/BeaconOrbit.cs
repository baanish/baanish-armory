using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Baanish.Beacon;

internal sealed class BeaconOrbit : PilotBaseState
{
    internal const int TargetCount = 3;
    internal const float LaserRange = 15000f;
    private const float Radius = 3200f;
    private const float Altitude = 11200f;
    private const float SearchRange = 30000f;
    private const float SelectionRadius = 1250f;
    private const float SelectionHeight = 5250f;
    private const float SearchPass = 2300f;
    private readonly List<TrackingInfo> contacts = new();
    private readonly List<Unit> nearest = new(TargetCount + 1);
    private readonly HashSet<Unit> playerTargets = new();
    private readonly HashSet<Unit> covered = new();
    private BeaconDefense defense = null!;
    private readonly Dictionary<PersistentID, (float update, float shared)> sightings = new();
    private readonly Dictionary<PersistentID, float> searched = new();
    private GlobalPosition origin;
    private GlobalPosition center;
    private float radius = Radius;
    private float altitude = Altitude;
    private float lastMark;
    private float lastSolo;
    private int highSearchSeconds;
    private TrackingInfo? selection;
    private int secondsOverSelection;
    private float lastShot;
    private bool descending;
    internal bool Returning => descending;

    public override void EnterState(Pilot pilot)
    {
        this.pilot = pilot;
        Initialize(pilot);
        if (!aircraft.TryGetComponent(out defense))
        {
            defense = aircraft.gameObject.AddComponent<BeaconDefense>();
            defense.Drone = aircraft;
        }
        stateDisplayName = "Laser orbit";
        origin = center = aircraft.GlobalPosition() + Vector3.ProjectOnPlane(aircraft.transform.right, Vector3.up).normalized * Radius;
        aircraft.EOTS.onDetectTarget += Observe;
        lastMark = Time.timeSinceLevelLoad;
        pilot.On1sCheck += Scan;
    }

    public override void LeaveState()
    {
        pilot.On1sCheck -= Scan;
        if (aircraft.EOTS != null) aircraft.EOTS.onDetectTarget -= Observe;
        aircraft.weaponManager.ClearTargetList();
    }

    public override void UpdateState(Pilot pilot) { }

    public override void FixedUpdateState(Pilot pilot)
    {
        var position = aircraft.GlobalPosition();
        var radial = position - center;
        radial.y = 0;
        if (radial.sqrMagnitude < 1f) radial = -aircraft.transform.right;
        var tangent = Vector3.Cross(Vector3.up, radial.normalized);
        var correction = Mathf.Clamp((radius - radial.magnitude) / 1500f, -1f, 1f);
        var heading = (tangent + radial.normalized * correction).normalized;
        if (descending)
        {
            heading.y = Mathf.Clamp((aircraft.speed - 215f) / 100f, -0.35f, 0f);
            controlInputs.throttle = Mathf.Clamp01((150f - aircraft.speed) * 0.05f);
        }
        else
        {
            float climb = Mathf.Clamp((aircraft.speed - 150f) / 240f, 0f, 0.3f);
            float approach = selection != null ? 1000f : 3000f;
            heading.y = Mathf.Clamp((altitude - position.y) / approach, -0.25f, climb);
            controlInputs.throttle = position.y < altitude - 200f ? 1f : Mathf.Clamp01(0.7f + (220f - aircraft.speed) * 0.025f);
        }
        bool notching = defense.Notch != Vector3.zero;
        if (notching) heading = defense.Notch;
        aircraft.autopilot.AutoAim(position + heading * 3000f, true, false, false, 1f, notching ? 85f : 70f, false, 300f, Vector3.zero);
    }

    private void Scan()
    {
        var hq = aircraft.NetworkHQ;
        if (!fuelChecker.HasEnoughFuel())
        {
            var home = hq.GetNearestAirbase(aircraft.transform.position, new RunwayQuery
            {
                RunwayType = RunwayQueryType.Landing,
                MinSize = aircraft.GetAircraftParameters().takeoffDistance,
                LandingSpeed = aircraft.GetAircraftParameters().takeoffSpeed,
                TailHook = aircraft.weaponManager.HasTailHook()
            });
            if (home != null)
            {
                var offset = aircraft.transform.position - home.center.position;
                if (offset.y < 1500f || Vector3.ProjectOnPlane(offset, Vector3.up).magnitude > offset.y * 4f + 5000f)
                {
                    pilot.SwitchState(pilot.AILandingState);
                    return;
                }
                if (!descending) aircraft.weaponManager.ClearTargetList();
                descending = true;
                radius = Radius;
                stateDisplayName = "Descending to base";
                center = home.center.GlobalPosition();
                return;
            }
            descending = false;
            stateDisplayName = "Laser orbit";
        }
        playerTargets.Clear();
        covered.Clear();
        foreach (var ally in UnitRegistry.allAircraft)
        {
            if (ally == null || ally == aircraft || ally.disabled || ally.NetworkHQ != hq) continue;
            if (ally.Player != null)
            {
                playerTargets.UnionWith(ally.weaponManager.GetTargetList());
                if (BeaconPlugin.HasKit(ally) && ally.GetLaserDesignator() != null)
                    covered.UnionWith(ally.GetLaserDesignator().GetLasedTargets());
            }
            else if (ally.pilots.Length > 0 && ally.pilots[0].currentState is BeaconOrbit && ally.GetLaserDesignator() != null)
            {
                covered.UnionWith(ally.weaponManager.GetTargetList());
                covered.UnionWith(ally.GetLaserDesignator().GetLasedTargets());
            }
        }
        var origin = aircraft.transform;
        (int priority, float distance) Rank(Unit target) =>
            (VolleyAttack.Inbound(target) ? -1 : playerTargets.Contains(target) ? 0 : target is Building ? 2 : 1, (target.transform.position - origin.position).sqrMagnitude);
        hq.GetTargetsWithinRange(contacts, origin, LaserRange, true);
        nearest.Clear();
        foreach (var track in contacts)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled) continue;
            if (unit is Building ? !hq.IsTargetPositionAccurate(unit, 10f) : !hq.IsTargetBeingTracked(unit)) continue;
            if (unit is Aircraft other)
            {
                Defend(other, other.transform.position - origin.position);
                continue;
            }
            if (unit is not (GroundVehicle or Ship or Building or Container) || covered.Contains(unit)) continue;
            var rank = Rank(unit);
            int index = 0;
            while (index < nearest.Count && Rank(nearest[index]).CompareTo(rank) <= 0)
                ++index;
            if (index == TargetCount) continue;
            nearest.Insert(index, unit);
            if (nearest.Count > TargetCount) nearest.RemoveAt(TargetCount);
        }
        PlanOrbit();
        var manager = aircraft.weaponManager;
        var list = manager.GetTargetList();
        if (list.SequenceEqual(nearest)) return;
        list.Clear();
        list.AddRange(nearest);
        manager.TargetListChanged();
    }

    private void Observe(Unit unit)
    {
        if (unit is not (GroundVehicle or Ship or Container)) return;
        var shared = sightings.ContainsKey(unit.persistentID) ? LastOutsideSighting(unit) : float.NegativeInfinity;
        sightings[unit.persistentID] = (Time.timeSinceLevelLoad, shared);
    }

    private float LastOutsideSighting(Unit mark)
    {
        var id = mark.persistentID;
        var previous = sightings[id];
        var track = aircraft.NetworkHQ.GetTrackingData(id);
        if (track == null || track.lastSpottedTime <= previous.update) return previous.shared;
        float update = track.lastSpottedTime;
        float shared = update <= previous.update + 2f ? update : previous.shared;
        sightings[id] = (update, shared);
        return shared;
    }

    private void PlanOrbit()
    {
        float now = Time.timeSinceLevelLoad;
        var position = aircraft.GlobalPosition();
        if (playerTargets.Count > 0 && !nearest.Exists(VolleyAttack.Inbound) &&
            (nearest.Count < TargetCount || !nearest.TrueForAll(playerTargets.Contains)) &&
            SearchSelection(position)) return;
        if (selection != null) ResumeOrbit();
        var optics = aircraft.EOTS;
        if (!nearest.Any(mark => mark is not Building || playerTargets.Contains(mark)) &&
            (optics == null || !optics.detectedTargets.Exists(unit => unit != null && !unit.disabled &&
                unit.NetworkHQ != null && unit is GroundVehicle or Ship or Container)))
        {
            if (now - lastMark >= 8f) Search(position);
            return;
        }
        lastMark = now;
        highSearchSeconds = 0;
        float ceiling = Altitude;
        foreach (var mark in nearest)
        {
            if (optics == null || !sightings.ContainsKey(mark.persistentID) || now - LastOutsideSighting(mark) < 10f) continue;
            var target = mark.GlobalPosition();
            if (ceiling == Altitude) center = target;
            float range = Mathf.Min(optics.GetVisualRange(), mark.GetVisibility() * optics.GetVisualMagnification());
            float offset = Radius + 800f + Vector3.ProjectOnPlane(target - center, Vector3.up).magnitude;
            offset = Mathf.Max(offset, Vector3.ProjectOnPlane(position - target, Vector3.up).magnitude);
            float height = Mathf.Sqrt(Mathf.Max(0f, range * range - offset * offset)) - 500f;
            ceiling = Mathf.Min(ceiling, target.y + Mathf.Max(3000f, height));
        }
        if (ceiling < Altitude && playerTargets.Count > 0 && nearest.Exists(playerTargets.Contains) && SamInRange(center, ceiling, Radius))
        {
            ResumeOrbit();
            return;
        }
        if (ceiling < Altitude)
        {
            radius = Radius;
            lastSolo = now;
            altitude = ceiling;
            stateDisplayName = "Holding visual track";
        }
        else if (now - lastSolo >= 10f)
        {
            altitude = Altitude;
            stateDisplayName = "Laser orbit";
            foreach (var mark in nearest)
            {
                var target = mark.GlobalPosition();
                if ((target - position).sqrMagnitude < (LaserRange - 500f) * (LaserRange - 500f)) continue;
                var offset = Vector3.ProjectOnPlane(target - center, Vector3.up);
                float height = Altitude - target.y;
                float reach = Mathf.Sqrt(Mathf.Max(0f, LaserRange * LaserRange - height * height));
                if (offset.magnitude + radius <= reach) continue;
                radius = Radius;
                center = target - Vector3.ClampMagnitude(offset, Mathf.Max(0f, reach - Radius - 500f));
                break;
            }
        }
    }

    private void ResumeOrbit()
    {
        selection = null;
        center = origin;
        radius = Radius;
        altitude = Altitude;
        stateDisplayName = "Laser orbit";
    }

    private bool SamInRange(GlobalPosition target, float height, float orbitRadius)
    {
        var hq = aircraft.NetworkHQ;
        foreach (var track in hq.trackingDatabase.Values)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == hq ||
                unit is not (GroundVehicle or Ship)) continue;
            foreach (var station in unit.weaponStations)
            {
                var weapon = station.WeaponInfo;
                if (!weapon.missile || weapon.effectiveness.antiAir <= 0f) continue;
                float reach = weapon.targetRequirements.maxRange;
                float vertical = Mathf.Abs(height - track.lastKnownPosition.y);
                if (vertical > reach) continue;
                float distance = Vector3.ProjectOnPlane(track.lastKnownPosition - target, Vector3.up).magnitude;
                float horizontal = Mathf.Max(0f, distance - orbitRadius);
                if (horizontal * horizontal + vertical * vertical <= reach * reach) return true;
            }
        }
        return false;
    }

    private bool SearchSelection(GlobalPosition position)
    {
        var hq = aircraft.NetworkHQ;
        TrackingInfo? clue = null;
        float best = SearchRange;
        foreach (var unit in playerTargets)
        {
            if (unit == null || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == hq ||
                unit is not (GroundVehicle or Ship or Building or Container) || covered.Contains(unit) || nearest.Contains(unit)) continue;
            var track = hq.GetTrackingData(unit.persistentID);
            if (track == null || (track.lastKnownPosition - origin).sqrMagnitude > SearchRange * SearchRange ||
                searched.TryGetValue(track.id, out float checkedAt) && checkedAt >= track.lastSpottedTime) continue;
            float distance = Vector3.ProjectOnPlane(track.lastKnownPosition - position, Vector3.up).magnitude;
            if (distance >= best) continue;
            best = distance;
            clue = track;
        }
        if (clue == null) return false;
        var target = clue.lastKnownPosition;
        if (selection != clue) secondsOverSelection = 0;
        selection = clue;
        float height = target.y + SelectionHeight;
        if (SamInRange(target, height, SelectionRadius))
        {
            ResumeOrbit();
            return true;
        }
        if (best < SearchPass && position.y < height + 500f) secondsOverSelection++;
        if (secondsOverSelection >= 20)
        {
            height = target.y + 3000f;
            if (SamInRange(target, height, SelectionRadius) || best < SearchPass && position.y < height + 1000f)
            {
                searched[clue.id] = clue.lastSpottedTime;
                ResumeOrbit();
                return true;
            }
        }
        center = target;
        radius = SelectionRadius;
        altitude = height;
        stateDisplayName = "Visual search";
        return true;
    }

    private void Search(GlobalPosition position)
    {
        stateDisplayName = "Visual search";
        if (Mathf.Abs(aircraft.radarAlt - 6000f) < 500f) highSearchSeconds++;
        bool low = highSearchSeconds >= 20;
        altitude = position.y - aircraft.radarAlt + (low ? 3000f : 6000f);
        float best = SearchRange;
        TrackingInfo? clue = null;
        foreach (var track in aircraft.NetworkHQ.trackingDatabase.Values)
        {
            if (track.Observed() || !track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == aircraft.NetworkHQ ||
                unit is not (GroundVehicle or Ship or Container) || covered.Contains(unit)) continue;
            if (searched.TryGetValue(track.id, out float checkedAt) && checkedAt >= track.lastSpottedTime) continue;
            if ((track.lastKnownPosition - origin).sqrMagnitude > SearchRange * SearchRange) continue;
            float distance = Vector3.ProjectOnPlane(track.lastKnownPosition - position, Vector3.up).magnitude;
            if (low && aircraft.radarAlt < 4000f && distance < 4500f)
            {
                searched[track.id] = track.lastSpottedTime;
                continue;
            }
            if (distance >= best) continue;
            best = distance;
            clue = track;
        }
        if (clue != null)
        {
            center = clue.lastKnownPosition;
            radius = Radius;
            return;
        }
        center = origin;
        radius = radius >= 18000f ? Radius : radius + 30f;
    }

    private void Defend(Aircraft threat, Vector3 delta)
    {
        var station = aircraft.weaponManager.currentWeaponStation;
        if (station == null || !station.Ready() || station.SafetyIsOn(aircraft) || Time.time - lastShot < 3f) return;
        var limits = station.WeaponInfo.targetRequirements;
        if (delta.magnitude > 4500f || delta.magnitude < limits.minRange ||
            Vector3.Angle(aircraft.transform.forward, delta) > limits.minAlignment ||
            !threat.weaponManager.CheckIsTarget(aircraft)) return;
        station.LaunchMount(aircraft, threat, threat.GlobalPosition());
        lastShot = Time.time;
    }
}
