using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption;
using NuclearOption.Networking;
using NuclearOption.NetworkTransforms;
using TMPro;
using UnityEngine;

namespace Baanish.Boats;

[HarmonyPatch]
public abstract class DropPilot : ShipAI
{
    protected CargoDeploymentSystem? rig;
    protected float launched = float.NegativeInfinity;
    protected Turret? launcher;
    protected GlobalPosition? plotted;
    private System.Array? wake;
    private bool leavingDock;

    protected override void Awake()
    {
        ship = GetComponent<Ship>();
        keel = transform.Find("keel");
        launcher = GetComponentInChildren<Turret>();
        base.Awake();
        ship.OnLaunch += LeaveDock;
        if (!enabled && GameManager.gameState != GameState.Encyclopedia)
            ship.onInitialize += () => StartCoroutine(ObserveRemote());
    }

    private void LeaveDock()
    {
        launched = Time.time;
        leavingDock = true;
        state = ShipAIState.launching;
        GetComponent<Hydrofoil>().enabled = false;
        if (launcher) launcher.SetStowed(true);
        ship.onDisableUnit += FinishLaunch;
        StartCoroutine(ClearRail());
    }

    private IEnumerator ClearRail()
    {
        inputs.throttle = .5f;
        inputs.steering = 0;
        yield return new WaitForSeconds(7);
        if (ship.disabled) yield break;
        GetComponent<Hydrofoil>().enabled = true;
        inputs.steering = ship.persistentID.Id % 2 == 0 ? .5f : -.5f;
        yield return new WaitForSeconds(3);
        if (!ship.disabled) FinishLaunch(ship);
    }

    private void FinishLaunch(Unit unit)
    {
        ship.onDisableUnit -= FinishLaunch;
        leavingDock = false;
        if (launcher) launcher.SetStowed(false);
    }

    private System.Collections.IEnumerator ObserveRemote()
    {
        var foils = GetComponent<Hydrofoil>();
        var smoother = Traverse.Create(GetComponent<ShipNetworkTransform>().networkSmoother);
        smoother.Field("rotationTeleportThreshold").SetValue(0f);
        if (WaterManager.GetHeightAboveWater(transform.position, 5) <= 5)
        {
            foils.enabled = true;
            yield break;
        }
        SuspendWake();
        var threshold = smoother.Field("positionTeleportThreshold");
        float normal = threshold.GetValue<float>();
        threshold.SetValue(0f);
        yield return BoatChutes.ShowRemote(ship);
        RestoreWake();
        launched = Time.time;
        foils.enabled = !ship.disabled;
        yield return new WaitForSeconds(4);
        threshold.SetValue(normal);
    }

    private float Prediction => wake != null
        ? Mathf.InverseLerp(10, 60, WaterManager.GetHeightAboveWater(transform.position, 1))
        : Mathf.InverseLerp(2, 4, Time.time - launched);

    [HarmonyPatch(typeof(ShipNetworkTransform), nameof(ShipNetworkTransform.VisualUpdate))]
    [HarmonyPrefix]
    private static void LimitPrediction(ShipNetworkTransform __instance, ref VisualUpdateTime visualTime, out float __state)
    {
        __state = visualTime.maxExtrapolateAge;
        if (__instance.Ship.unitAI is DropPilot { Prediction: < 1 } pilot)
            visualTime.maxExtrapolateAge = Mathf.Min(__state, .5f * pilot.Prediction);
    }

    [HarmonyPatch(typeof(ShipNetworkTransform), nameof(ShipNetworkTransform.VisualUpdate))]
    [HarmonyPostfix]
    private static void RestorePrediction(ref VisualUpdateTime visualTime, float __state) =>
        visualTime.maxExtrapolateAge = __state;

    [HarmonyPatch(typeof(UnitDebug), "Update")]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.First)]
    private static void ShowState(ShipAI ___shipAI, TMP_Text ___state)
    {
        if (___shipAI is DropPilot pilot) ___state.text = $"{pilot.VisibleState}";
    }

    private float moved;
    protected bool Moving => Time.time - (moved = ship.speed > 2 ? Time.time : moved) < 1;

    private ShipAIState VisibleState => wake != null ? ShipAIState.landing :
        Attacking ? ShipAIState.attacking :
        Time.time - launched < 8 ? ShipAIState.launching :
        Moving ? ShipAIState.navigating : ShipAIState.holding;

    protected override void Initialize()
    {
        base.Initialize();
        if (leavingDock) return;
        if (WaterManager.GetHeightAboveWater(transform.position, 5) <= 5)
        {
            GetComponent<Hydrofoil>().enabled = true;
            return;
        }
        state = ShipAIState.landing;
        if (launcher) launcher.SetStowed(true);
        ship.rb.freezeRotation = true;
        SuspendWake();
        rig = BoatChutes.Deploy(ship);
    }

    private void SuspendWake()
    {
        var particles = Traverse.Create(ship).Field("wakeParticles");
        wake = particles.GetValue<System.Array>();
        particles.SetValue(System.Array.CreateInstance(wake.GetType().GetElementType(), 0));
    }

    private void RestoreWake()
    {
        Traverse.Create(ship).Field("wakeParticles").SetValue(wake);
        wake = null;
    }

    protected virtual void FixedUpdate()
    {
        if (wake == null) return;
        if (!rig)
        {
            wake = null;
            ship.rb.freezeRotation = false;
            if (!ship.disabled) ship.DisableUnit();
            return;
        }
        if (WaterManager.GetHeightAboveWater(transform.position, 1) > 0.8f) return;
        Destroy(rig.gameObject);
        RestoreWake();
        ship.rb.freezeRotation = false;
        launched = Time.time;
        state = ShipAIState.launching;
        GetComponent<Hydrofoil>().enabled = true;
        if (launcher) launcher.SetStowed(false);
    }

    protected abstract bool Engaging { get; }
    protected abstract bool Attacking { get; }
    protected abstract bool CanAttack(Unit unit, TrackingInfo track, float distance);
    private ShipAIState ObservedState => Engaging ? ShipAIState.attacking :
        ship.speed > 2 ? ShipAIState.navigating : ShipAIState.holding;

    protected override void SetDestination(GlobalPosition point)
    {
        plotted = point;
        base.SetDestination(point);
        if (NetworkSceneSingleton<LevelInfo>.i.seaLanes?.roads.Count is not > 0)
            pathfinder.Shortcut(destination);
    }

    protected override void ChooseTarget()
    {
        if (rig || ship.disabled || !ship.NetworkHQ || Time.time - lastTargetAssessTime < 1) return;
        lastTargetAssessTime = Time.time;
        currentTarget = null;
        float nearest = float.MaxValue;
        foreach (var track in ship.NetworkHQ.trackingDatabase.Values)
        {
            if (!track.TryGetUnit(out var unit) || unit.disabled ||
                !unit.NetworkHQ || unit.NetworkHQ == ship.NetworkHQ) continue;
            float distance = FastMath.Distance(ship.GlobalPosition(), track.GetPosition());
            if (distance >= nearest || !CanAttack(unit, track, distance)) continue;
            nearest = distance;
            currentTarget = unit;
        }
    }

    protected override void Steer()
    {
        if (rig || ship.disabled || leavingDock || Time.time - launched < 2) return;
        if (commandedDestination)
        {
            Navigate();
            return;
        }
        float speed = Vector3.Dot(ship.rb.linearVelocity, transform.forward);
        if (!ship.holdPosition && currentTarget && !currentTarget.disabled &&
            ship.NetworkHQ.TryGetKnownPosition(currentTarget, out var position) && Approach(position))
        {
            inputs.throttle = Mathf.Min(inputs.throttle, Mathf.Lerp(.4f, 1, speed / 10));
            return;
        }
        inputs.steering = 0;
        inputs.throttle = speed > 10 ? 0 : Mathf.Clamp(-speed * .1f, -1, 1);
        state = ObservedState;
    }

    protected abstract bool Approach(GlobalPosition position);

    protected void Navigate()
    {
        base.Steer();
        float speed = Vector3.Dot(ship.rb.linearVelocity, transform.forward);
        float limit = Mathf.Lerp(1, .24f, Mathf.InverseLerp(12, 35, speed));
        inputs.steering = Mathf.Clamp(inputs.steering, -limit, limit);
        if (inputs.throttle < 0 && speed > 10)
            inputs.throttle = 0;
    }
}

public sealed class MissileBoatPilot : DropPilot
{
    private BoatJammer? jammer;
    private WeaponStation station = null!;
    private const float CirclingSpeed = 4, CirclingLead = 20;
    private static readonly List<MissileBoatPilot> Jammers = new();
    private bool closing, circling, retreating, blocked, empty;
    private float turn = 1, steady;
    private int airborne;
    private Transform tubes = null!;

    protected override void Awake()
    {
        base.Awake();
        jammer = GetComponent<BoatJammer>();
        if (jammer) Jammers.Add(this);
        tubes = transform.Find("bridge/tubes");
        var deck = tubes ? tubes : transform.Find("bridge/vls");
        if (!deck) return;
        station = launcher!.GetWeaponStations()[0];
        ship.onRegisterMissile += missile =>
        {
            airborne++;
            missile.onDisableUnit += _ => airborne--;
            if (station.Ammo == 0) empty = true;
        };
        if (tubes)
        {
            SetUpEjection();
            return;
        }
        void ShowLoadedCells()
        {
            int fired = deck.childCount - station.GetAmmoLoaded();
            for (int i = 0; i < deck.childCount; i++)
                deck.GetChild(i).gameObject.SetActive(i >= fired);
        }
        station.OnUpdated += ShowLoadedCells;
        ShowLoadedCells();
    }

    internal int SelectTube(Unit target)
    {
        int first = target && Vector3.Dot(target.transform.position - transform.position, transform.forward) < 0 ? 3 : 0;
        for (int i = 0; i < tubes.childCount; i++)
        {
            int index = (first + i) % tubes.childCount;
            if (tubes.GetChild(index).gameObject.activeSelf) return index;
        }
        return first;
    }

    private void SetUpEjection()
    {
        var fields = Traverse.Create(station.Weapons[0]);
        var gas = fields.Field("launchParticles").GetValue<ParticleSystem>();
        fields.Field("launchSound").SetValue(null);
        fields.Field("launchParticles").SetValue(null);
        var main = gas.main;
        main.startSize = .58f;
        main.startLifetime = .35f;
        main.startSpeed = 2f;
        var shape = gas.shape;
        shape.radius = .1f;
        shape.angle = 25f;
        var fired = new List<int>(tubes.childCount);
        void ShowCovers()
        {
            int missing = tubes.childCount - station.GetAmmoLoaded() - fired.Count;
            for (int i = 0; i < tubes.childCount; i++)
            {
                bool covered = !fired.Contains(i);
                if (covered && missing > 0)
                {
                    covered = false;
                    missing--;
                }
                tubes.GetChild(i).gameObject.SetActive(covered);
            }
        }
        station.OnUpdated += () =>
        {
            int spent = tubes.childCount - station.GetAmmoLoaded();
            if (spent < fired.Count) fired.RemoveRange(spent, fired.Count - spent);
            ShowCovers();
        };
        ShowCovers();
        ship.onRegisterMissile += missile =>
        {
            bool forward = Vector3.Dot(missile.transform.forward, transform.forward) > 0;
            float side = Vector3.Dot(missile.startOffsetFromOwner, missile.transform.right);
            int slot = Mathf.Clamp(Mathf.RoundToInt(side / .24f), -1, 1);
            int index = forward ? 1 + slot : 4 - slot;
            fired.Add(index);
            ShowCovers();
            var motor = Traverse.Create(missile).Field("motors").GetValue<System.Array>().GetValue(0);
            Traverse.Create(motor).Field("delayTimer").SetValue(.16f);
            foreach (var trail in missile.GetComponentsInChildren<TrailEmitter>()) trail.StopTrail();
            gas.transform.SetPositionAndRotation(tubes.GetChild(index).position, missile.transform.rotation);
            gas.Emit(10);
            if (!missile.LocalSim) return;
            BoatTargets.Eject(missile);
            if (!forward && missile.targetID.TryGetUnit(out var target) &&
                Vector3.Dot(target.transform.position - transform.position, transform.forward) > 0)
                missile.StartCoroutine(ClimbOver(missile, target));
        };
    }

    private static IEnumerator ClimbOver(Missile missile, Unit target)
    {
        var step = new WaitForFixedUpdate();
        var inherited = missile.owner.rb.linearVelocity;
        while (!missile.EngineOn())
        {
            yield return step;
            if (missile.disabled || !missile.LocalSim || !target) yield break;
        }
        var launch = missile.rb.rotation;
        var vertical = Quaternion.FromToRotation(launch * Vector3.forward, Vector3.up) * launch;
        var aim = (target.transform.position - missile.transform.position).normalized;
        var exit = Vector3.RotateTowards(Vector3.up, aim, 87f * Mathf.Deg2Rad, 0);
        var finish = Quaternion.FromToRotation(Vector3.up, exit) * vertical;
        float start = missile.timeSinceSpawn;
        const float duration = .56f;
        while (missile.timeSinceSpawn < start + duration)
        {
            yield return step;
            if (missile.disabled || !missile.LocalSim) yield break;
            float t = Mathf.SmoothStep(0, 1, (missile.timeSinceSpawn - start) / duration);
            var rotation = t < .5f ? Quaternion.Slerp(launch, vertical, 2 * t)
                : Quaternion.Slerp(vertical, finish, 2 * t - 1);
            var body = missile.rb;
            body.rotation = rotation;
            body.angularVelocity = Vector3.zero;
            body.linearVelocity = inherited + rotation * Vector3.forward * (body.linearVelocity - inherited).magnitude;
        }
    }

    protected override bool Engaging => jammer ? jammer.Transmitting :
        airborne > 0 || launcher && launcher.GetTarget() && station.Ammo > 0 &&
        FastMath.InRange(ship.GlobalPosition(), launcher.GetTarget().GlobalPosition(), station.WeaponInfo.targetRequirements.maxRange);

    protected override bool Attacking => jammer ? jammer.Transmitting : airborne > 0;

    protected override bool CanAttack(Unit unit, TrackingInfo track, float distance)
    {
        if (jammer) return jammer.Eligible(unit) && (!jammer.Held || unit == jammer.Held);
        return launcher && station.Ammo > 0 && ship.NetworkHQ.IsTargetPositionAccurate(unit, 10) &&
            CombatAI.AnalyzeTarget(station, ship, track, out _, 0, distance, 100).opportunity > 0;
    }

    protected override void Steer()
    {
        if (empty && airborne == 0 && !ship.disabled)
        {
            ship.DisableUnit();
            return;
        }
        base.Steer();
    }

    protected override bool Approach(GlobalPosition position)
    {
        if (jammer && jammer.Held == currentTarget) position = currentTarget.GlobalPosition();
        float range = jammer ? BoatJammer.Standoff + 200 : station.WeaponInfo.targetRequirements.maxRange;
        float distance = FastMath.Distance(ship.GlobalPosition(), position);
        circling = jammer && currentTarget is Ship && currentTarget.speed < CirclingSpeed + (circling ? 1 : -1) &&
            distance < (circling ? BoatJammer.Range : range);
        retreating = jammer && currentTarget is Ship && !circling && distance < BoatJammer.Standoff - (retreating ? 0 : 200) &&
            Vector3.Dot(currentTarget.rb.linearVelocity, transform.position - currentTarget.transform.position) > 0;
        closing = distance > range - (closing ? 200 : 0);
        if (!circling || Crowded(position) || ship.speed > 3 && jammer!.Transmitting) steady = Time.time;
        if (circling && Time.time - steady > 15)
        {
            turn = -turn;
            steady = Time.time;
        }
        if (!circling && !retreating && !closing || empty || circling && Crowded(position)) return false;
        var course = position;
        if (circling)
            course += Quaternion.Euler(0, Bearing(position) + turn * CirclingLead, 0) * Vector3.forward *
                (BoatJammer.Standoff / Mathf.Cos(CirclingLead * Mathf.Deg2Rad));
        else if (retreating)
            course += Quaternion.Euler(0, Bearing(position), 0) * Vector3.forward * (BoatJammer.Range + 500);
        if (!plotted.HasValue || !FastMath.InRange(plotted.Value, course, 150))
        {
            SetDestination(course);
            if (circling || retreating) pathfinder.Shortcut(destination);
        }
        var origin = transform.position;
        origin.y = Datum.LocalSeaY - 5;
        float ahead = (blocked ? 240 : 180) + ship.speed * 13;
        var forward = circling || retreating ? course - ship.GlobalPosition() : transform.forward;
        forward.y = 0;
        bool arrived = FastMath.InRange(ship.GlobalPosition(), destination, ahead);
        blocked = arrived || Physics.Raycast(origin, forward, ahead, PhysicsLayers.StaticsMask);
        if (arrived || blocked && (circling || retreating)) return false;
        if (blocked)
        {
            // Only the bow faces land, so turn on the spot until the way out is clear.
            state = ShipAIState.navigating;
            Navigate();
            float speed = Vector3.Dot(ship.rb.linearVelocity, transform.forward);
            inputs.throttle = speed > 10 ? 0 : -speed * .1f;
            return true;
        }
        state = Engaging && !circling && !retreating ? ShipAIState.attacking : ShipAIState.navigating;
        Navigate();
        return true;
    }

    private float Bearing(GlobalPosition center)
    {
        var offset = ship.GlobalPosition() - center;
        return Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
    }

    private bool Crowded(GlobalPosition center)
    {
        Jammers.RemoveAll(other => !other);
        int count = 1;
        float gap = 360;
        foreach (var other in Jammers)
        {
            if (other == this || other.ship.disabled || !other.circling || other.currentTarget != currentTarget) continue;
            count++;
            if (other.turn == turn) gap = Mathf.Min(gap, Mathf.Repeat(turn * (other.Bearing(center) - Bearing(center)), 360));
        }
        return gap < 360f / count - 5;
    }
}

[HarmonyPatch]
public sealed class BoatPilot : DropPilot
{
    private const float SinkingBuoyancy = .65f;
    private const float FuseRange = 10;
    private float weaveDegrees = 24;
    internal Ship? assigned;
    private Unit? warnedTarget;
    private GameObject? circle;
    private bool nuclear, rounding;
    private float surveyed;

    protected override void Awake()
    {
        base.Awake();
        nuclear = ship.definition.jsonKey == BoatPlugin.Nuclear;
        if (nuclear) ship.onDisableUnit += _ => ClearWarning();
        else ship.onRegisterMissile += SetExplosiveWarhead;
    }

    private static void SetExplosiveWarhead(Missile bomb)
    {
        if (bomb.definition.jsonKey != "bomb500") return;
        var donor = Encyclopedia.Lookup["bomb_demolition"].unitPrefab.GetComponent<Missile>();
        var effect = Traverse.Create(donor).Field("warhead").Field("armorEffect").GetValue<GameObject>();
        var missile = Traverse.Create(bomb);
        missile.Field("blastYield").SetValue(2000f);
        var warhead = missile.Field("warhead");
        warhead.Field("armorEffect").SetValue(effect);
        warhead.Field("underwaterEffect").SetValue(effect);
    }

    protected override void Steer()
    {
        base.Steer();
        if (!nuclear || ship.disabled || !ship.NetworkHQ) return;
        bool attacking = state == ShipAIState.attacking && !rig && !commandedDestination && !ship.holdPosition &&
            currentTarget && !currentTarget.disabled && ship.NetworkHQ.trackingDatabase.ContainsKey(currentTarget.persistentID);
        if (warnedTarget is not null && (!attacking || currentTarget != warnedTarget))
        {
            ship.NetworkHQ.RpcExclusionZone(new ExclusionZone(ship, default, 0));
            ClearWarning();
        }
        if (!attacking || warnedTarget) return;
        var track = ship.NetworkHQ.trackingDatabase[currentTarget!.persistentID];
        var position = track.GetPosition();
        var delta = position - ship.GlobalPosition();
        var velocity = track.Observed() ? currentTarget.rb.linearVelocity : Vector3.zero;
        float closing = ship.GetTopSpeed() / 3.6f - Vector3.Dot(velocity, delta.normalized);
        if (closing <= 0 || delta.magnitude > closing * 82) return;
        var center = position + velocity * (delta.magnitude / closing);
        float yield = Encyclopedia.Lookup[BoatPlugin.Bomb].unitPrefab.GetComponent<Missile>().GetYield();
        float radius = Mathf.Pow(yield, .3333f) * 26;
        warnedTarget = currentTarget;
        ship.NetworkHQ.AddExclusionZone(ship, center, radius);
        var zones = ship.NetworkHQ.GetExclusionZones();
        if (!zones.Exists(z => z.sourceId == ship.persistentID))
            zones.Add(new ExclusionZone(ship, center, radius));
    }

    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.DisplayExclusionZone))]
    [HarmonyPostfix]
    private static void RememberCircle(DynamicMap __instance, ExclusionZone exclusionZone)
    {
        if (!exclusionZone.sourceId.TryGetUnit(out var source) || !source.TryGetComponent<BoatPilot>(out var pilot) || !pilot.nuclear) return;
        var layer = __instance.iconLayer.transform;
        pilot.circle = layer.GetChild(layer.childCount - 1).gameObject;
        if (source.disabled) pilot.ClearWarning();
    }

    [HarmonyPatch(typeof(FactionHQ), "RegisterExclusionZone")]
    [HarmonyPrefix]
    private static bool CancelWarning(ExclusionZone exclusionZone)
    {
        if (exclusionZone.radius != 0 || !exclusionZone.sourceId.TryGetUnit(out var source) ||
            !source.TryGetComponent<BoatPilot>(out var pilot) || !pilot.nuclear) return true;
        pilot.ClearWarning();
        return false;
    }

    private void ClearWarning()
    {
        warnedTarget = null;
        if (circle) Destroy(circle);
        if (ship.NetworkHQ) ship.NetworkHQ.GetExclusionZones().RemoveAll(z => z.sourceId == ship.persistentID);
    }

    protected override void ChooseTarget()
    {
        base.ChooseTarget();
        if (assigned && !IsSinking(assigned) && ship.NetworkHQ && ship.NetworkHQ.TryGetKnownPosition(assigned, out _))
            currentTarget = assigned;
    }

    protected override bool Engaging => ship.speed > 2;

    protected override bool Attacking
    {
        get
        {
            if (!Moving || Time.time - launched < 8) return false;
            var origin = transform.position;
            origin.y = Datum.LocalSeaY - 5;
            foreach (var unit in UnitRegistry.allUnits)
            {
                if (unit is not Ship target || !target || target.disabled || !target.NetworkHQ || target.NetworkHQ == ship.NetworkHQ) continue;
                var goal = target.transform.position;
                goal.y = origin.y;
                if ((goal - origin).sqrMagnitude < 5000 * 5000 && Vector3.Angle(transform.forward, goal - origin) < 45 &&
                    !Physics.Linecast(origin, goal, PhysicsLayers.StaticsMask)) return true;
            }
            return false;
        }
    }

    protected override bool CanAttack(Unit unit, TrackingInfo track, float distance) => unit is Ship target && !IsSinking(target);

    internal static bool IsSinking(Ship target)
    {
        float left = 0, full = 0;
        foreach (var part in target.parts)
        {
            left += part.leakToDisplacement;
            full += part.originalDisplacement;
        }
        return target.disabled || left < full * SinkingBuoyancy;
    }

    protected override bool Approach(GlobalPosition position)
    {
        var offset = position - ship.GlobalPosition();
        if (ship.NetworkHQ.trackingDatabase.TryGetValue(currentTarget.persistentID, out var track) && track.Observed())
            offset += Lead(offset, currentTarget.rb.linearVelocity);
        offset.y = 0;
        if (Time.time - surveyed >= 1)
        {
            surveyed = Time.time;
            bool blocked = LandAhead(offset);
            if (blocked && !rounding) plotted = null;
            rounding = blocked;
        }
        if (rounding)
        {
            if (!plotted.HasValue || !FastMath.InRange(plotted.Value, position, 500))
            {
                pathfinder.ClearDestination();
                SetDestination(position);
            }
            state = ShipAIState.navigating;
            Navigate();
            return true;
        }
        state = ShipAIState.attacking;
        float swing = Mathf.InverseLerp(460, 920, offset.magnitude);
        float phase = Time.time * .43f + ship.persistentID.Id * 2.4f;
        float weave = weaveDegrees * Mathf.Sin(phase) * swing;
        float angle = TargetCalc.GetAngleOnAxis(transform.forward, offset, Vector3.up);
        inputs.throttle = Mathf.InverseLerp(80, 30, Mathf.Abs(angle));
        var course = offset.normalized;
        var right = Vector3.Cross(Vector3.up, course);
        BattlefieldGrid.GetUnitsInRangeNonAlloc(ship.GlobalPosition(), 240, unitsInObstacleRange);
        foreach (var unit in unitsInObstacleRange)
        {
            if (unit is not Ship other || !other || other == ship || other.NetworkHQ != ship.NetworkHQ) continue;
            var delta = other.transform.position - transform.position;
            float ahead = Vector3.Dot(delta, course);
            float side = Vector3.Dot(delta, right);
            if (ahead <= 0 || ahead > 240 || Mathf.Abs(side) > 55 || delta.y > 60) continue;
            if (ahead < 60 || other.speed < 5 && ahead < 150)
            {
                if (Mathf.Abs(side) >= 20) continue;
                weave = -Mathf.Sign(side) * 25;
            }
            float closingSpeed = Vector3.Dot(ship.rb.linearVelocity - other.rb.linearVelocity, course);
            float gap = ahead - 8 * Mathf.Max(0, closingSpeed);
            inputs.throttle = Mathf.Min(inputs.throttle, Mathf.InverseLerp(40, 50 + ship.speed * 2, gap));
        }
        float gain = Mathf.Lerp(.16f, .08f, swing);
        float limit = ship.speed > 20 && (inputs.throttle < .9f || transform.up.y < .99f) ? .24f : 1;
        inputs.steering = Mathf.Clamp(-(angle + weave) * gain + ship.rb.angularVelocity.y * 2, -limit, limit);
        return true;
    }

    private Vector3 Lead(Vector3 offset, Vector3 velocity)
    {
        float speed = Mathf.Max(ship.speed, 25), time = 0;
        for (int i = 0; i < 4; i++)
            time = Mathf.Min((offset + velocity * time).magnitude / speed, 30);
        return velocity * time;
    }

    private bool LandAhead(Vector3 offset)
    {
        if (NetworkSceneSingleton<LevelInfo>.i.seaLanes?.roads.Count is not > 0) return false;
        var origin = transform.position;
        origin.y = Datum.LocalSeaY - 5;
        var course = offset.normalized;
        if (Physics.Raycast(origin, course, offset.magnitude, PhysicsLayers.StaticsMask)) return true;
        float open = offset.magnitude - 460;
        if (open <= 0) return false;
        var size = new Vector3(rounding ? 130 : 90, 1, 1);
        var facing = Quaternion.LookRotation(course);
        return Physics.CheckBox(origin, size, facing, PhysicsLayers.StaticsMask) ||
            Physics.BoxCast(origin, size, course, facing, open, PhysicsLayers.StaticsMask);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!ship.IsServer || ship.disabled || rig || !collision.rigidbody ||
            !collision.rigidbody.TryGetComponent<ShipPart>(out var part) || part.parentUnit is not Ship other || !other || other.disabled ||
            !other.NetworkHQ || other.NetworkHQ == ship.NetworkHQ) return;
        if (nuclear && (commandedDestination || ship.holdPosition)) return;
        var contact = collision.GetContact(0);
        Explode(contact.point, contact.normal, other);
    }

    protected override void FixedUpdate()
    {
        base.FixedUpdate();
        if (!ship.IsServer || ship.disabled || rig || Time.time - launched < 8 || commandedDestination || ship.holdPosition ||
            currentTarget is not Ship target || !target || target.disabled || nuclear && warnedTarget != target ||
            !FastMath.InRange(ship.GlobalPosition(), target.GlobalPosition(), target.maxRadius + 30)) return;
        float nearest = FuseRange;
        Vector3 hull = default, bow = default, approach = default;
        foreach (var part in target.parts)
        {
            if (!part || !part.TryGetComponent<Collider>(out var shape) || !shape.enabled) continue;
            var point = shape.ClosestPoint(transform.position);
            foreach (var section in ship.parts)
            {
                if (!section || section.IsDetached() || !section.TryGetComponent<Collider>(out var side)) continue;
                var edge = side.ClosestPoint(point);
                float gap = Vector3.Distance(edge, point);
                if (gap >= nearest) continue;
                nearest = gap;
                hull = point;
                bow = edge;
                approach = ship.rb.linearVelocity - part.rb.linearVelocity;
            }
        }
        if (nearest < FuseRange && Vector3.Dot(approach, hull - bow) <= 0) Explode(bow, (bow - hull).normalized, target);
    }

    private void Explode(Vector3 point, Vector3 normal, Ship other)
    {
        var bomb = NetworkSceneSingleton<Spawner>.i.SpawnMissile(Encyclopedia.Lookup[nuclear ? BoatPlugin.Bomb : "bomb500"].unitPrefab,
            point + normal * 0.25f, transform.rotation, ship.rb.linearVelocity, nuclear ? null : other, ship);
        bomb.Arm();
        bomb.Detonate(normal, hitArmor: true, hitTerrain: false);
        ship.DisableUnit();
    }
}
