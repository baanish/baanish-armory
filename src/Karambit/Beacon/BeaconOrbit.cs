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
    internal const float SearchRange = 30000f;
    private const float SelectionRadius = 1250f;
    private const float SelectionHeight = 5250f;
    private const float SearchPass = 2300f;
    // Any higher and it cannot keep its speed in the orbit.
    private const float MaxAltitude = 11800f;
    // The tightest circle that still climbs well below 9 km. Thinner air needs the full orbit radius.
    private const float StandoffRadius = 2200f;
    private const float StandoffMargin = 250f;
    // Beyond this reach the laser cannot span a standoff circle, so waiting outside would only stop the marking.
    private const float StandoffReach = LaserRange - 2f * StandoffRadius - StandoffMargin;
    private const float Spacing = 1500f;
    private readonly List<TrackingInfo> contacts = new();
    private readonly List<Unit> nearest = new(TargetCount + 1);
    private readonly HashSet<Unit> playerTargets = new();
    private readonly HashSet<Unit> covered = new();
    private readonly List<BeaconOrbit> others = new();
    private readonly List<(GlobalPosition position, float reach)> sams = new();
    private BeaconDefense defense = null!;
    private readonly Dictionary<PersistentID, (float update, float shared)> sightings = new();
    private readonly Dictionary<PersistentID, float> searched = new();
    private GlobalPosition origin;
    private GlobalPosition center;
    private float radius = Radius;
    private float altitude = Altitude;
    private float orbitHeight = Altitude;
    private GlobalPosition? standoff;
    private Vector3? exit;
    private float exitHeight;
    private Vector3 spread;
    private float standoffRadius = StandoffRadius;
    private float lastMark;
    private float lastSolo;
    private int highSearchSeconds;
    private TrackingInfo? clue;
    private bool roaming;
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
        var radial = position - (standoff ?? center);
        radial.y = 0;
        if (radial.sqrMagnitude < 1f) radial = -aircraft.transform.right;
        var tangent = Vector3.Cross(Vector3.up, radial.normalized);
        var correction = Mathf.Clamp(((standoff != null ? standoffRadius : radius) - radial.magnitude) / 1500f, -1f, 1f);
        var heading = (tangent + radial.normalized * correction).normalized;
        if (standoff == null && !descending) heading = (heading + spread).normalized;
        if (descending)
        {
            heading.y = Mathf.Clamp((aircraft.speed - 215f) / 100f, -0.35f, 0f);
            controlInputs.throttle = Mathf.Clamp01((150f - aircraft.speed) * 0.05f);
        }
        else if (exit != null)
        {
            heading = exit.Value;
            // The hard turn lifts it. Coming back down to its height returns some of the speed the turn cost.
            heading.y = Mathf.Clamp(Mathf.Min((exitHeight - position.y) / 1000f, (aircraft.speed - 130f) / 100f), -0.25f, 0f);
            controlInputs.throttle = 1f;
        }
        else
        {
            float height = standoff != null ? orbitHeight : altitude;
            // Slower than this in thin air, a turn stalls it unless it gives up height for speed.
            float climb = aircraft.speed < 130f ? Mathf.Max((aircraft.speed - 130f) / 100f, -0.25f) : Mathf.Clamp((aircraft.speed - 150f) / 240f, 0f, 0.3f);
            float approach = selection != null ? 1000f : 3000f;
            heading.y = Mathf.Clamp((height - position.y) / approach, -0.25f, climb);
            controlInputs.throttle = position.y < height - 200f ? 1f : Mathf.Clamp01(0.7f + (220f - aircraft.speed) * 0.025f);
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
                standoff = null;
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
        others.Clear();
        spread = Vector3.zero;
        var right = Vector3.ProjectOnPlane(aircraft.transform.right, Vector3.up).normalized;
        foreach (var ally in UnitRegistry.allAircraft)
        {
            if (ally == null || ally == aircraft || ally.disabled || ally.NetworkHQ != hq) continue;
            if (ally.Player != null)
            {
                playerTargets.UnionWith(ally.weaponManager.GetTargetList());
                if (BeaconPlugin.HasKit(ally) && ally.GetLaserDesignator() != null)
                    covered.UnionWith(ally.GetLaserDesignator().GetLasedTargets());
            }
            else if (ally.pilots.Length > 0 && ally.pilots[0].currentState is BeaconOrbit orbit && ally.GetLaserDesignator() != null)
            {
                if (!orbit.Returning) others.Add(orbit);
                var apart = Vector3.ProjectOnPlane(aircraft.transform.position - ally.transform.position, Vector3.up);
                // In line behind each other, one goes left and the other right.
                float side = Vector3.Dot(apart, right);
                if (Mathf.Abs(side) < 50f) side = aircraft.GetInstanceID() < ally.GetInstanceID() ? 1f : -1f;
                spread += right * (Mathf.Sign(side) * Mathf.Clamp01(1f - apart.magnitude / Spacing));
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
        FindSams();
        clue = null;
        bool roamed = roaming;
        roaming = false;
        PlanOrbit(roamed);
        LeaveReach(aircraft.GlobalPosition());
        if (exit == null) StandOff(aircraft.GlobalPosition());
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

    private void PlanOrbit(bool roamed)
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
            if (now - lastMark >= 8f) Search(position, roamed);
            return;
        }
        lastMark = now;
        highSearchSeconds = 0;
        float ceiling = Altitude;
        var focus = center;
        foreach (var mark in nearest)
        {
            if (optics == null || !sightings.ContainsKey(mark.persistentID) || now - LastOutsideSighting(mark) < 10f) continue;
            var target = mark.GlobalPosition();
            if (ceiling == Altitude) focus = target;
            float range = Mathf.Min(optics.GetVisualRange(), mark.GetVisibility() * optics.GetVisualMagnification());
            float offset = Radius + 800f + Vector3.ProjectOnPlane(target - focus, Vector3.up).magnitude;
            offset = Mathf.Max(offset, Vector3.ProjectOnPlane(position - target, Vector3.up).magnitude);
            float height = Mathf.Sqrt(Mathf.Max(0f, range * range - offset * offset)) - 500f;
            ceiling = Mathf.Min(ceiling, target.y + Mathf.Max(3000f, height));
        }
        bool exposed = ceiling < Altitude && SamInRange(focus, ceiling, Radius);
        if (exposed && nearest.Exists(playerTargets.Contains))
        {
            ResumeOrbit();
            return;
        }
        if (ceiling < Altitude && !exposed)
        {
            center = focus;
            radius = Radius;
            lastSolo = now;
            altitude = SamInRange(position, ceiling, 0f) ? orbitHeight : ceiling;
            stateDisplayName = "Holding visual track";
        }
        else if (exposed || now - lastSolo >= 10f)
        {
            altitude = orbitHeight;
            stateDisplayName = "Laser orbit";
            foreach (var mark in nearest)
            {
                var target = mark.GlobalPosition();
                if ((target - position).sqrMagnitude < (LaserRange - 500f) * (LaserRange - 500f)) continue;
                var offset = Vector3.ProjectOnPlane(target - center, Vector3.up);
                float height = orbitHeight - target.y;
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
        altitude = orbitHeight;
        stateDisplayName = "Laser orbit";
    }

    /// <summary>Tracked enemies that can shoot at an aircraft this fast, and how high to orbit so that those nearby cannot reach it.</summary>
    private void FindSams()
    {
        sams.Clear();
        orbitHeight = Altitude;
        var hq = aircraft.NetworkHQ;
        var position = aircraft.GlobalPosition();
        foreach (var track in hq.trackingDatabase.Values)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == hq ||
                unit is not (GroundVehicle or Ship)) continue;
            float reach = 0f;
            foreach (var station in unit.weaponStations)
            {
                var weapon = station.WeaponInfo;
                if (weapon.missile && weapon.effectiveness.antiAir > 0f && weapon.targetRequirements.maxSpeed >= aircraft.speed)
                    reach = Mathf.Max(reach, weapon.targetRequirements.maxRange);
            }
            if (reach == 0f) continue;
            sams.Add((track.lastKnownPosition, reach));
            if (reach <= StandoffReach && (Flat(track.lastKnownPosition, center) - radius < reach || Flat(track.lastKnownPosition, position) < LaserRange))
                orbitHeight = Mathf.Clamp(track.lastKnownPosition.y + reach + 2f * StandoffMargin, orbitHeight, MaxAltitude);
        }
    }

    private static float Flat(GlobalPosition a, GlobalPosition b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private bool SamInRange(GlobalPosition target, float height, float orbitRadius)
    {
        foreach (var (position, reach) in sams)
        {
            float vertical = height - position.y;
            float horizontal = Mathf.Max(0f, Flat(position, target) - orbitRadius);
            if (horizontal * horizontal + vertical * vertical <= reach * reach) return true;
        }
        return false;
    }

    /// <summary>Another Beacon is heading for this contact, or marks something one orbit covers together with it.</summary>
    private bool Taken(TrackingInfo track) => others.Exists(other =>
        (other.clue ?? other.selection) is { } goal && Flat(goal.lastKnownPosition, track.lastKnownPosition) < Radius ||
        other.nearest.Exists(mark => mark != null && Flat(mark.GlobalPosition(), track.lastKnownPosition) < Radius));

    /// <summary>Inside a SAM's reach it flies level on the heading that spends the least time in any known SAM's reach, turn included.</summary>
    private void LeaveReach(GlobalPosition position)
    {
        bool Inside(GlobalPosition point, float margin, float longest)
        {
            foreach (var (sam, reach) in sams)
                if (reach <= longest && (sam - point).magnitude < reach + margin) return true;
            return false;
        }
        bool inside = Inside(position, exit != null ? StandoffMargin : 0f, StandoffReach);
        if (exit == null) exitHeight = position.y;
        exit = null;
        if (!inside) return;
        standoff = null;
        stateDisplayName = "Leaving SAM range";
        var course = Vector3.ProjectOnPlane(aircraft.rb.linearVelocity, Vector3.up);
        float speed = Mathf.Max(course.magnitude, 100f);
        float turn = 9.81f * Mathf.Tan(70f * Mathf.Deg2Rad) / speed;
        float best = float.MaxValue;
        for (int angle = 0; angle < 360; angle += 10)
        {
            var goal = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            var way = course.normalized;
            var point = position;
            float cost = Vector3.Angle(way, goal) / 360f;
            for (int second = 0; second < 90; second++)
            {
                way = Vector3.RotateTowards(way, goal, turn, 0f);
                point += way * speed;
                if (Inside(point, StandoffMargin, float.MaxValue)) cost++;
            }
            if (cost >= best) continue;
            best = cost;
            exit = goal;
        }
    }

    /// <summary>
    /// While it is too low to pass over a SAM, it circles just outside that SAM's reach, as near to its orbit as it can get, and climbs.
    /// The circle moves in as the height shrinks the SAM's reach. SAMs that outrange StandoffReach are ignored here.
    /// </summary>
    private void StandOff(GlobalPosition position)
    {
        float margin = standoff != null ? StandoffMargin : 0f;
        bool Clear(GlobalPosition point, float ring)
        {
            foreach (var (sam, samReach) in sams)
            {
                if (samReach > StandoffReach) continue;
                float reach = samReach + margin;
                float vertical = position.y - sam.y;
                if (Mathf.Abs(vertical) < reach && Mathf.Abs(Flat(sam, point) - ring) < Mathf.Sqrt(reach * reach - vertical * vertical)) return false;
            }
            return true;
        }
        bool Free(GlobalPosition point) => Clear(point, standoffRadius) &&
            !others.Exists(other => other.standoff is { } taken && Flat(taken, point) < 2f * StandoffRadius);
        GlobalPosition Toward(GlobalPosition from, GlobalPosition to, float distance) =>
            from + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(to - from, Vector3.up), distance);

        const float step = 250f;
        standoffRadius = Mathf.Lerp(StandoffRadius, Radius, (position.y - 7000f) / 2500f);
        var entry = Toward(center, position, radius);
        bool open = Clear(center, radius);
        for (float flown = 0f; open && flown < Flat(position, entry); flown += step)
            open = Clear(Toward(position, entry, flown), 0f);
        if (open)
        {
            standoff = null;
            return;
        }

        margin = StandoffMargin;
        var hold = standoff ?? position;
        if (!Free(hold))
        {
            hold = position;
            for (float distance = 0f; distance <= LaserRange * 2f && !Free(hold); distance += step)
                for (int heading = 0; heading < 360 && !Free(hold); heading += 30)
                    hold = position + Quaternion.Euler(0f, heading, 0f) * Vector3.forward * distance;
        }
        while (Flat(hold, center) > step && Free(Toward(hold, center, step))) hold = Toward(hold, center, step);
        standoff = hold;
        stateDisplayName = "Clear of SAMs";
    }

    private bool SearchSelection(GlobalPosition position)
    {
        var hq = aircraft.NetworkHQ;
        TrackingInfo? goal = null;
        float best = SearchRange;
        bool shared = true;
        foreach (var unit in playerTargets)
        {
            if (unit == null || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == hq ||
                unit is not (GroundVehicle or Ship or Building or Container) || covered.Contains(unit) || nearest.Contains(unit)) continue;
            var track = hq.GetTrackingData(unit.persistentID);
            if (track == null || (track.lastKnownPosition - origin).sqrMagnitude > SearchRange * SearchRange ||
                searched.TryGetValue(track.id, out float checkedAt) && checkedAt >= track.lastSpottedTime) continue;
            float distance = Vector3.ProjectOnPlane(track.lastKnownPosition - position, Vector3.up).magnitude;
            bool taken = Taken(track);
            if (distance >= SearchRange || (taken == shared ? distance >= best : taken)) continue;
            shared = taken;
            best = distance;
            goal = track;
        }
        if (goal == null) return false;
        var target = goal.lastKnownPosition;
        if (selection != goal) secondsOverSelection = 0;
        selection = goal;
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
                searched[goal.id] = goal.lastSpottedTime;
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

    private void Search(GlobalPosition position, bool roamed)
    {
        stateDisplayName = "Visual search";
        if (Mathf.Abs(aircraft.radarAlt - 6000f) < 500f) highSearchSeconds++;
        bool low = highSearchSeconds >= 20;
        float high = position.y - aircraft.radarAlt + 6000f;
        float pass = low ? high - 3000f : high;
        float best = SearchRange;
        foreach (var track in aircraft.NetworkHQ.trackingDatabase.Values)
        {
            if (track.Observed() || !track.TryGetUnit(out var unit) || unit.disabled || unit.NetworkHQ == aircraft.NetworkHQ ||
                unit is not (GroundVehicle or Ship or Container) || covered.Contains(unit)) continue;
            if (searched.TryGetValue(track.id, out float checkedAt) && checkedAt >= track.lastSpottedTime) continue;
            if ((track.lastKnownPosition - origin).sqrMagnitude > SearchRange * SearchRange) continue;
            float distance = Vector3.ProjectOnPlane(track.lastKnownPosition - position, Vector3.up).magnitude;
            if (distance < 4500f && (low && aircraft.radarAlt < 4000f || SamInRange(track.lastKnownPosition, pass, Radius)) ||
                distance < LaserRange && standoff != null && position.y > orbitHeight - 500f)
            {
                searched[track.id] = track.lastSpottedTime;
                continue;
            }
            if (distance >= best || Taken(track)) continue;
            best = distance;
            clue = track;
        }
        if (clue != null)
        {
            center = clue.lastKnownPosition;
            radius = Radius;
        }
        else
        {
            // Beacons with nothing to look for each start on a ring of their own.
            if (!roamed) radius = Radius * (1 + others.Count(other => other.roaming));
            roaming = true;
            center = origin;
            radius = radius >= 18000f ? Radius : radius + 30f;
        }
        bool Exposed(float height) => SamInRange(center, height, radius) || SamInRange(position, height, 0f);
        altitude = !Exposed(pass) ? pass : !Exposed(high) ? high : orbitHeight;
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
