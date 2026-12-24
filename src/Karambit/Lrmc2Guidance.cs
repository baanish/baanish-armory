using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Baanish.Karambit;

// The target's missile warning holds an LRMC-2 back until it is inside 15 miles. Every client runs this on its own
// warning list, and AI pilots evade from the same list, so they stay unaware until then too.
[HarmonyPatch(typeof(MissileWarning), "Update")]
internal static class Lrmc2WarningDelay
{
    private static void Prefix(MissileWarning __instance, List<Missile> ___unknownMissiles, Aircraft? ___aircraft, out List<Missile>? __state)
    {
        __state = null;
        if (___aircraft == null || ___aircraft.disabled)
            return;
        for (int i = ___unknownMissiles.Count - 1; i >= 0; i--)
        {
            Missile missile = ___unknownMissiles[i];
            if (missile == null || missile.disabled || missile.definition == null || !Lrmc2Policy.IsCarrier(missile.definition.jsonKey) ||
                Lrmc2Policy.WarningAllowed(Vector3.Distance(missile.transform.position, __instance.transform.position)))
                continue;
            (__state ??= new List<Missile>()).Add(missile);
            ___unknownMissiles.RemoveAt(i);
        }
    }

    private static void Postfix(MissileWarning __instance, List<Missile> ___unknownMissiles, List<Missile>? __state)
    {
        if (__state == null)
            return;
        ___unknownMissiles.AddRange(__state);
        __instance.enabled = true;
    }
}

// Stock SARH dead-reckons on the last known velocity once its lock lapses, but never locks again, and self-destructs
// with no target. The LRMC-2 guides on its side's datalink track while the launcher's radar has none, relocks when the
// radar tracks its target again. A jam leaves it the radar alone, so it loses its lock as stock SARH does, and a carrier
// whose lock lapses while jammed stays on stock SARH's lost track for good. When its target is destroyed it takes the
// nearest hostile aircraft its side tracks within 15 degrees of the bearing to the wreck; with none, or with no target from
// launch, it holds the heading and altitude it had when it first lacked a target.
[HarmonyPatch(typeof(SARHSeeker), nameof(SARHSeeker.Seek))]
internal static class Lrmc2Seeker
{
    public static ManualLogSource? Log;
    private static readonly ConditionalWeakTable<Missile, StraightCourse> Courses = new();
    private static readonly ConditionalWeakTable<Missile, StrongBox<Lrmc2GuidanceSource>> Sources = new();
    private static readonly ConditionalWeakTable<Missile, object> JammedOff = new();
    private static readonly ConditionalWeakTable<Missile, StrongBox<float>> Pings = new();
    private static readonly MethodInfo TrackingStrength = AccessTools.Method(typeof(SARHSeeker), "GetTrackingStrength");
    private static readonly MethodInfo OnJam = AccessTools.Method(typeof(SARHSeeker), "SARHSeeker_OnJam");
    private static readonly MethodInfo OnChaff = AccessTools.Method(typeof(SARHSeeker), "SARHSeeker_OnChaff");
    private static readonly MethodInfo SendTargetInfo = AccessTools.Method(typeof(SARHSeeker), "SendTargetInfo");
    private static readonly AccessTools.FieldRef<SARHSeeker, float> JamAccumulation = AccessTools.FieldRefAccess<SARHSeeker, float>("jamAccumulation");
    private static readonly AccessTools.FieldRef<SARHSeeker, float> JamTolerance = AccessTools.FieldRefAccess<SARHSeeker, float>("jamTolerance");
    private static readonly AccessTools.FieldRef<Missile, float> FinArea = AccessTools.FieldRefAccess<Missile, float>("finArea");
    private static readonly AccessTools.FieldRef<Missile, float> CurrentFinArea = AccessTools.FieldRefAccess<Missile, float>("currentFinArea");
    private static readonly AccessTools.FieldRef<Missile, GlobalPosition> AimPoint = AccessTools.FieldRefAccess<Missile, GlobalPosition>("aimPoint");
    private static readonly ConditionalWeakTable<Missile, CruiseLeg> Legs = new();

    private sealed class CruiseLeg
    {
        public GlobalPosition Waypoint;
        public float Time = float.NegativeInfinity;
    }

    private sealed class StraightCourse
    {
        private readonly Vector3 heading;
        private readonly float altitude;

        public StraightCourse(Missile missile)
        {
            Vector3 forward = missile.transform.forward;
            forward.y = 0f;
            heading = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
            altitude = missile.GlobalPosition().y;
        }

        public GlobalPosition Aim(Missile missile)
        {
            GlobalPosition aim = missile.GlobalPosition() + heading * Lrmc2Policy.StraightAimDistance;
            aim.y = altitude;
            return aim;
        }
    }

    private static bool Prefix(SARHSeeker __instance, Missile ___missile, ref Unit? ___targetUnit, ref Transform? ___targetTransform,
        Radar? ___radarSource, Transform? ___radarSourcePoint, RadarParams ___radarParams, float ___armDelay, bool ___guidance, ref GlobalPosition ___knownPos,
        ref Vector3 ___knownVel, ref Vector3 ___knownAccel)
    {
        if (___missile.definition == null || !Lrmc2Policy.IsCarrier(___missile.definition.jsonKey))
            return true;
        if (___targetUnit == null || ___targetUnit.disabled)
        {
            // The missile keeps a destroyed target's id, and a jam-lost carrier never relocks. The pick is tried once, at the loss:
            // clearing the id leaves a carrier with nothing in the cone on its straight course.
            GlobalPosition wreck = ___targetUnit != null ? ___targetUnit.GlobalPosition() : ___knownPos;
            bool destroyed = ___missile.targetID.IsValid && !JammedOff.TryGetValue(___missile, out _);
            if (destroyed)
                ___missile.SetTarget(null);
            if (destroyed && Lrmc2Dispenser.NearestKnownHostile(___missile, ___radarParams.maxRange, Lrmc2Policy.RetargetConeDegrees,
                    wreck - ___missile.GlobalPosition()) is Unit picked &&
                ___missile.NetworkHQ.TryGetKnownPosition(picked, out GlobalPosition known))
            {
                Log?.LogInfo($"LRMC-2 retarget id={___missile.persistentID} target={picked.persistentID} flight_s={___missile.timeSinceSpawn:F1} range_m={Vector3.Distance(___missile.transform.position, picked.transform.position):F0}");
                ___targetUnit = picked;
                ___knownPos = known;
                ___knownVel = picked.rb != null ? picked.rb.linearVelocity : Vector3.zero;
                picked.onAddRadarChaff += (Action<RadarChaff>)OnChaff.CreateDelegate(typeof(Action<RadarChaff>), __instance);
                Track(__instance, ___missile, picked, ref ___targetTransform);
                return true;
            }
            if (!___missile.IsArmed() && ___missile.timeSinceSpawn > ___armDelay)
                ___missile.Arm();
            ___missile.SetAimpoint(Courses.GetValue(___missile, missile => new StraightCourse(missile)).Aim(___missile), Vector3.zero);
            return false;
        }
        // Stock reads the radar source before checking it, so with the launcher gone the carrier drops its radar target.
        if (___radarSourcePoint == null)
            ___targetTransform = null;
        if (JammedOff.TryGetValue(___missile, out _))
            return true;
        // Stock SARH loses its lock to the target's own ECM, a jamming pod on the launcher's radar or a jam on the seeker,
        // through the tracking strength; while any of them is on, the side's datalink track stands in for none of it.
        bool jammed = JamAccumulation(__instance) > JamTolerance(__instance) || (___radarSource != null && ___radarSource.IsJammed()) ||
            (___targetUnit is IRadarReturn echo && echo.GetECMIntensity() > 0f);
        if (jammed && ___targetTransform == null)
        {
            JammedOff.Add(___missile, new object());
            Log?.LogInfo($"LRMC-2 lock lost id={___missile.persistentID} target={___targetUnit.persistentID} jammed flight_s={___missile.timeSinceSpawn:F1}");
            return true;
        }
        // Stock's probe clears the missile's target when the radar's sight is blocked; restoring it on the datalink would
        // lock the target again every probe and stack a warning entry each time, so a blocked sight skips the probe.
        bool radarTrack = ___radarSourcePoint != null && RadarSees(___radarSourcePoint, ___targetUnit) &&
            (float)TrackingStrength.Invoke(__instance, new object[] { ___targetUnit }) >= ___radarParams.minSignal;
        // A ground target still where its side last saw it needs no fresh track: the LRMC-4G keeps it rather than dropping
        // it two seconds after launch and opening on whatever hostile it passes first.
        bool datalinkTrack = ___missile.NetworkHQ != null && (___missile.NetworkHQ.IsTargetBeingTracked(___targetUnit) ||
            ___missile.definition.jsonKey == Lrmc2Policy.GroundMissileKey && ___missile.NetworkHQ.IsTargetPositionAccurate(___targetUnit, Lrmc2Policy.GroundTrackTolerance));
        Lrmc2GuidanceSource source = Lrmc2Policy.GuidanceSource(radarTrack, datalinkTrack, jammed);
        ReportSource(___missile, ___targetUnit, source);
        if (source == Lrmc2GuidanceSource.Radar)
        {
            if (___targetTransform == null)
                Track(__instance, ___missile, ___targetUnit, ref ___targetTransform);
            return true;
        }
        if (source != Lrmc2GuidanceSource.Datalink || !___guidance || !___missile.NetworkHQ!.TryGetKnownPosition(___targetUnit, out GlobalPosition linked))
            return true;
        if (!___missile.IsArmed() && ___missile.timeSinceSpawn > ___armDelay)
            ___missile.Arm();
        JamAccumulation(__instance) = Lrmc2Policy.JamAfterDecay(JamAccumulation(__instance), JamTolerance(__instance), Time.deltaTime);
        ___missile.SetTarget(___targetUnit);
        // A missile still in its passive launch mode only warns inside 5 km, so a linked carrier shows as locked, like a radar one.
        if (___missile.seekerMode != Missile.SeekerMode.activeLock)
            ___missile.NetworkseekerMode = Missile.SeekerMode.activeLock;
        ___knownPos = linked;
        ___knownVel = ___targetUnit.rb != null ? ___targetUnit.rb.linearVelocity : Vector3.zero;
        ___knownAccel = Vector3.zero;
        SendTargetInfo.Invoke(__instance, null);
        return false;
    }

    private static void ReportSource(Missile missile, Unit target, Lrmc2GuidanceSource source)
    {
        if (!Sources.TryGetValue(missile, out StrongBox<Lrmc2GuidanceSource> last))
            Sources.Add(missile, new StrongBox<Lrmc2GuidanceSource>(source));
        else if (last.Value != source)
            last.Value = source;
        else
            return;
        Log?.LogInfo($"LRMC-2 guidance id={missile.persistentID} target={target.persistentID} source={source} flight_s={missile.timeSinceSpawn:F1} range_m={Vector3.Distance(missile.transform.position, target.transform.position):F0}");
    }

    // Missile.DeployFins never takes effect on the carrier: its folding-fin unfold runs through an RPC that does not
    // invoke on the host, so it flies on the tenth of its fin area a missile spawns with. It then needs a large angle of
    // attack to hold itself up, sinks over a long chase and goes far too fast once untargeted. Full fin area restores lift.
    private static void Postfix(Missile ___missile, Unit? ___targetUnit, GlobalPosition ___knownPos)
    {
        if (___missile.definition == null || !Lrmc2Policy.IsCarrier(___missile.definition.jsonKey))
            return;
        CurrentFinArea(___missile) = FinArea(___missile);
        FlyCruiseLeg(___missile, ___targetUnit, ___knownPos);
        PingTarget(___missile, ___targetUnit);
    }

    // The carrier pings its target through the stock radar warning call once a second from the warning range in, lock or no
    // lock, so a target that has jammed the lock still sees it coming on its warning receiver and map (Lrmc2RadarPing).
    private static void PingTarget(Missile missile, Unit? target)
    {
        if (target is not Aircraft aircraft || aircraft.disabled ||
            !Lrmc2Policy.WarningAllowed(Vector3.Distance(missile.transform.position, aircraft.transform.position)))
            return;
        StrongBox<float> last = Pings.GetValue(missile, _ => new StrongBox<float>(float.NegativeInfinity));
        if (Time.timeSinceLevelLoad - last.Value < 1f)
            return;
        last.Value = Time.timeSinceLevelLoad;
        aircraft.RpcGetRadarWarning(missile);
    }

    // The carrier is the ALM-C450 airframe and keeps the C450's cruise seeker beside the SARH seeker that rides the shooter's
    // radar. Right through release it flies the C450's own sea-skimming and terrain-following waypoint toward where SARH
    // aims (OpticalSeekerCruiseMissile.TerrainWaypoint), refreshed every half second as the C450 refreshes it: low, it is
    // harder to see and to evade. Only a target too high to release at from there raises the waypoint (Lrmc2Policy.ClimbHeight).
    private static void FlyCruiseLeg(Missile missile, Unit? target, GlobalPosition known)
    {
        GlobalPosition aim = AimPoint(missile);
        if (!missile.TryGetComponent(out OpticalSeekerCruiseMissile cruise))
            return;
        CruiseLeg leg = Legs.GetValue(missile, _ => new CruiseLeg());
        if (Time.timeSinceLevelLoad - leg.Time >= 0.5f)
        {
            missile.UpdateRadarAlt();
            leg.Waypoint = cruise.TerrainWaypoint(aim);
            if (target != null && !target.disabled)
            {
                GlobalPosition from = missile.GlobalPosition();
                float ground = new Vector2(known.x - from.x, known.z - from.z).magnitude;
                leg.Waypoint.y = Mathf.Max(leg.Waypoint.y, Lrmc2Policy.ClimbHeight(known.y, ground, from.y));
            }
            leg.Time = Time.timeSinceLevelLoad;
        }
        missile.SetAimpoint(leg.Waypoint, Vector3.zero);
    }

    private static bool RadarSees(Transform source, Unit target)
    {
        GlobalPosition from = source.GlobalPosition();
        GlobalPosition to = target.GlobalPosition();
        return Lrmc2Policy.WithinRadarHorizon(from.y, to.y, FastMath.Distance(from, to)) && TargetCalc.LineOfSight(source, target.transform, 10f);
    }

    private static void Track(SARHSeeker seeker, Missile missile, Unit target, ref Transform? targetTransform)
    {
        targetTransform = target.GetRandomPart();
        missile.SetTarget(target);
        var onJam = (Action<Unit.JamEventArgs>)OnJam.CreateDelegate(typeof(Action<Unit.JamEventArgs>), seeker);
        missile.onJam -= onJam;
        missile.onJam += onJam;
        if (seeker.proximityFuse && targetTransform != null)
            missile.SetProxyFuse(targetTransform, target.rb);
    }
}

// Stock colours a ping by what the emitter's radar sees, and the carrier only rides its launcher's radar, so each client
// colours the carrier's pings by range instead: detecting (yellow) beyond Lrmc2Policy.TrackPingRange, targeting (red) inside it.
[HarmonyPatch(typeof(Aircraft), "UserCode_RpcGetRadarWarning_-1586111906")]
internal static class Lrmc2RadarPing
{
    private static readonly AccessTools.FieldRef<Aircraft, Action<Aircraft.OnRadarWarning>?> OnRadarWarning =
        AccessTools.FieldRefAccess<Aircraft, Action<Aircraft.OnRadarWarning>?>("onRadarWarning");

    private static bool Prefix(Aircraft __instance, Unit emitter)
    {
        if (emitter is not Missile missile || missile.definition == null || !Lrmc2Policy.IsCarrier(missile.definition.jsonKey))
            return true;
        OnRadarWarning(__instance)?.Invoke(new Aircraft.OnRadarWarning
        {
            emitter = emitter,
            radar = emitter.radar as Radar,
            detected = true,
            isTarget = Lrmc2Policy.TrackPing(Vector3.Distance(emitter.transform.position, __instance.transform.position)),
        });
        return false;
    }
}

// Stock Missile.ApplyAero trims any steering torque that would carry a pitch or yaw rate past the turn limit, but it signs
// the trim by the torque, not by the rate. A rate already past the limit (a roll in a limit-rate turn swings rate between
// the axes, and the limit falls as speed rises) then grows instead of shrinking, about doubling each physics step until the
// carrier tumbles, bleeds its speed and sinks. Holding the carrier's pitch and yaw rates to the limit before the trim keeps
// it in the case stock handles correctly.
// The EW-25 Medusa's radar is created before its aircraft is attached (Radar.Awake skips its setup without one), so its
// list of guided missiles is never made. No stock SARH missile launches from the Medusa, but a carrier does, and
// SARHSeeker.Initialize then throws in AddGuidedMissile before it takes its target and its jam and disable hooks.
[HarmonyPatch(typeof(Radar), nameof(Radar.AddGuidedMissile))]
internal static class Lrmc2GuidedMissileList
{
    private static void Prefix(Missile missile, ref List<Missile>? ___guidedMissiles)
    {
        if (___guidedMissiles == null && missile != null && missile.definition != null && Lrmc2Policy.IsCarrier(missile.definition.jsonKey))
            ___guidedMissiles = new List<Missile>();
    }
}

[HarmonyPatch(typeof(Missile), "ApplyAero")]
internal static class Lrmc2RateLimit
{
    private static readonly AccessTools.FieldRef<Missile, Vector3> LocalAngularVel = AccessTools.FieldRefAccess<Missile, Vector3>("localAngularVel");
    private static readonly AccessTools.FieldRef<Missile, float> MaxTurnRate = AccessTools.FieldRefAccess<Missile, float>("maxTurnRate");
    private static readonly AccessTools.FieldRef<Missile, float> GLimit = AccessTools.FieldRefAccess<Missile, float>("gLimit");

    private static void Prefix(Missile __instance)
    {
        if (__instance.definition == null || !Lrmc2Policy.IsCarrier(__instance.definition.jsonKey))
            return;
        float limit = Lrmc2Policy.BodyRateLimit(MaxTurnRate(__instance), GLimit(__instance), __instance.speed);
        ref Vector3 rate = ref LocalAngularVel(__instance);
        if (Mathf.Abs(rate.x) <= limit && Mathf.Abs(rate.y) <= limit)
            return;
        rate = new Vector3(Mathf.Clamp(rate.x, -limit, limit), Mathf.Clamp(rate.y, -limit, limit), rate.z);
        __instance.rb.angularVelocity = __instance.transform.TransformVector(rate);
    }
}
