using System;
using System.Collections.Generic;
using System.Reflection;
using Baanish.Beacon;
using Baanish.Boats;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Baanish.Karambit;

[BepInPlugin(PluginGuid, "Armory", "0.9.0")]
[BepInDependency("com.nikkorap.blueprinter")]
public sealed class KarambitPlugin : BaseUnityPlugin
{
    public const string PluginGuid = "dev.baanish.karambit";
    private static readonly Dictionary<ARHSeeker, KarambitSeeker> Seekers = new();
    private static ManualLogSource log = null!;
    private static StockFields? stockFields;
    private static bool returningToStock;
    private readonly Harmony harmony = new(PluginGuid);

    // Blueprinter loads the bundle inside this DLL while BepInEx lists the plugin, even when Awake failed. Without their
    // code the carriers self-destruct beside the aircraft that launched them, so a failed start takes Armory off the list.
    private void Awake()
    {
        try
        {
            StartArmory();
        }
        catch (Exception e)
        {
            Chainloader.PluginInfos.Remove(PluginGuid);
            Logger.LogError($"Armory is switched off and none of its weapons will load, because it failed to start: {e}");
            harmony.UnpatchSelf();
        }
    }

    // Kept out of Awake so that a game type missing after an update fails this call, inside the try.
    private void StartArmory()
    {
        log = Logger;
        stockFields = StockFields.Resolve(out string missing);
        if (stockFields == null)
            Logger.LogWarning($"SAAM-18 Karambit flies on the stock radar seeker; game fields not found: {missing}");
        Lrmc2Seeker.Log = Logger;
        ArmoryAiPresets.Log = Logger;
        ArmoryMissions.Bind(Config);
        VolleyDrone.AiPairs = Config.Bind("AI", "MercatorDronePairs", true,
            "AI Mercators that would launch stock Hammerheads sometimes launch two Beacons and two Volleys instead. The host's setting counts.");
        var artilleryBeacons = Config.Bind("AI", "ArtilleryBeacons", true,
            "Each AI side buys and launches one Beacon from an airbase within 30 km of friendly artillery. Host only. Restart to apply.");
        AnnexDock.AnnexSobeks = Config.Bind("AI", "AnnexSobeks", true,
            $"Adds two AGM and two SAM Sobeks to each Annex in stock missions. In any mission, even on hold, the Annex launches its Sobeks when its side tracks an enemy corvette or larger ship within {AnnexDock.ShipLaunchRange / 1000} km. The host's setting counts.");
        ConfigEntry<bool> stockMissionBoats = Config.Bind("Deployment", "StockMissionBoats", true,
            "Let AI Mercators carry six drone boats instead of their usual drones on up to three coastal flights per side in stock missions. Host only. Restart to apply.");
        harmony.PatchAll(typeof(KarambitPlugin).Assembly);
        if (artilleryBeacons.Value)
            harmony.PatchAll(typeof(BeaconDeployment));
        if (stockMissionBoats.Value)
            harmony.PatchAll(typeof(BoatDeployment));
        Logger.LogInfo("SAAM-18 Karambit ready; key=baanish_karambit cue=1500m ground_below_agl=304.8m air=aircraft/anti_air/ballistic/loft cruise_clearance=3.048m terrain_lookahead=6s terminal=1250m jam_tolerance=0.60 lock_persistence=4s");
    }

    private void OnDestroy()
    {
        foreach (KarambitSeeker seeker in Seekers.Values)
            seeker.Unsubscribe();
        Seekers.Clear();
        harmony.UnpatchSelf();
    }

    [HarmonyPatch(typeof(ARHSeeker), nameof(ARHSeeker.Initialize))]
    private static class InitializePatch
    {
        private static bool Prefix(ARHSeeker __instance, Unit target, GlobalPosition aimpoint, Missile ___missile)
        {
            if (returningToStock || stockFields == null || ___missile.definition == null || ___missile.definition.jsonKey != KarambitPolicy.MissileKey)
                return true;
            if (!___missile.IsServer || !___missile.LocalSim)
                return false;
            if (Seekers.TryGetValue(__instance, out KarambitSeeker previous))
                previous.Unsubscribe();
            try
            {
                Seekers[__instance] = new KarambitSeeker(__instance, ___missile, target, aimpoint, stockFields);
            }
            catch (Exception e)
            {
                Seekers.Remove(__instance);
                log.LogError($"Karambit guidance failed to start id={___missile.persistentID}; stock seeker takes over: {e}");
                return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
    private static class KarambitMountPitchPatch
    {
        private static void Postfix(Hardpoint __instance, GameObject __result, Aircraft aircraft, Loadout.Mount mount)
        {
            WeaponMount weaponMount = mount.WeaponMount;
            if (__result == null || weaponMount.missileBay || !weaponMount.jsonKey.StartsWith("baanish_karambit_", StringComparison.Ordinal))
                return;
            __result.transform.rotation = aircraft.transform.rotation;
            foreach (MountedMissile seat in __result.GetComponentsInChildren<MountedMissile>())
                seat.transform.rotation = aircraft.transform.rotation * Quaternion.Euler(KarambitPolicy.LaunchAngleDegrees, 0f, 0f);
        }
    }

    [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnMissile), new[]
    {
        typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(Vector3), typeof(Unit), typeof(Unit)
    })]
    private static class KarambitLaunchPitchPatch
    {
        private static void Prefix(GameObject missile, Unit owner, ref Quaternion rotation)
        {
            // Native rail traversal finishes before spawning the free missile.
            if (owner is Aircraft aircraft && !Lrmc2Dispenser.ReleasingRound && missile.GetComponent<Missile>()?.definition?.jsonKey == KarambitPolicy.MissileKey)
                rotation = aircraft.transform.rotation * Quaternion.Euler(KarambitPolicy.LaunchAngleDegrees, 0f, 0f);
        }
    }

    // Every peer starts its copy of a missile here, the server from Spawner.SpawnMissile and each client when the spawn
    // reaches it, so each one unfolds the carrier it draws.
    [HarmonyPatch(typeof(Missile), "OnStartNetwork")]
    private static class Lrmc2UnfoldPatch
    {
        private static void Postfix(Missile __instance)
        {
            string? key = __instance.definition?.jsonKey;
            if (!Lrmc2Policy.IsCarrier(key))
                return;
            RazorHang? hang = RazorHang.JustLeft(__instance.owner, key, __instance.startOffsetFromOwner);
            if (hang != null)
                RazorFlip.Begin(__instance, hang);
            else
                Lrmc2Animation.Unfold(__instance.transform, RazorPolicy.UprightUnfoldDelay, 1f);
        }
    }

    [HarmonyPatch(typeof(ARHSeeker), nameof(ARHSeeker.Seek))]
    private static class SeekPatch
    {
        private static bool Prefix(ARHSeeker __instance)
        {
            if (!Seekers.TryGetValue(__instance, out KarambitSeeker seeker))
                return true;
            if (seeker.Missile.IsServer && seeker.Missile.LocalSim && !seeker.Missile.disabled)
            {
                try
                {
                    seeker.Seek();
                }
                catch (Exception e)
                {
                    log.LogError($"Karambit guidance failed id={seeker.Missile.persistentID}; stock seeker takes over: {e}");
                    seeker.ReturnToStock();
                }
            }
            return false;
        }
    }

    // Private game fields Karambit reads at launch. A game update that renames one leaves Karambit on stock guidance.
    private sealed class StockFields
    {
        public FieldInfo TrackingAngle = null!, ActivationRange = null!, MaxLead = null!, MinimumSpeed = null!;
        public FieldInfo ArmDelay = null!, GuidanceDelay = null!, TurnRate = null!, GLimit = null!;

        public static StockFields? Resolve(out string missing)
        {
            List<string> absent = new();
            FieldInfo Find(Type type, string name)
            {
                FieldInfo? field = AccessTools.DeclaredField(type, name);
                if (field == null || field.FieldType != typeof(float))
                    absent.Add($"{type.Name}.{name}");
                return field!;
            }
            StockFields fields = new()
            {
                TrackingAngle = Find(typeof(ARHSeeker), "maxTrackingAngle"),
                ActivationRange = Find(typeof(ARHSeeker), "terminalRange"),
                MaxLead = Find(typeof(ARHSeeker), "maxLead"),
                MinimumSpeed = Find(typeof(ARHSeeker), "selfDestructAtSpeed"),
                ArmDelay = Find(typeof(ARHSeeker), "armDelay"),
                GuidanceDelay = Find(typeof(ARHSeeker), "guidanceDelay"),
                TurnRate = Find(typeof(Missile), "maxTurnRate"),
                GLimit = Find(typeof(Missile), "gLimit"),
            };
            missing = string.Join(", ", absent);
            return absent.Count == 0 ? fields : null;
        }
    }

    // The stock radar seeker cannot fly under sea-skimmers or outlive a salvo's kills; docs/DESIGN.md lists why.
    private sealed class KarambitSeeker
    {
        public readonly Missile Missile;
        private readonly ARHSeeker seeker;
        private readonly RadarParams radar;
        private readonly Unit? designated;
        private readonly float trackingAngle, activationRange, maxLead, minimumSpeed, turnRate, gLimit, armDelay, guidanceDelay;
        private readonly List<RadarCandidate> candidates = new();
        private Unit? locked;
        private GlobalPosition cue, knownPosition;
        private Vector3 cueVelocity, knownVelocity;
        private float nextCueUpdate, nextRadarCheck, nextSlowCheck, nextTerrainCheck;
        private float terrainAheadHeight;
        private bool terrainBlocked;
        private GuidanceProfile profile = GuidanceProfile.UnknownAltitude;
        private float targetAltitudeAgl;
        private float cruiseTrim, previousCruiseGoal;
        private float lastReturnTime, jam, signal, nearestApproach = float.MaxValue, jammedSince = float.PositiveInfinity;
        private bool armed, guidance, terminal, wasJammed, beaten;

        public KarambitSeeker(ARHSeeker seeker, Missile missile, Unit? target, GlobalPosition aimpoint, StockFields fields)
        {
            this.seeker = seeker;
            Missile = missile;
            designated = target;
            radar = seeker.GetRadarParams();
            trackingAngle = (float)fields.TrackingAngle.GetValue(seeker);
            activationRange = (float)fields.ActivationRange.GetValue(seeker);
            maxLead = (float)fields.MaxLead.GetValue(seeker);
            minimumSpeed = (float)fields.MinimumSpeed.GetValue(seeker);
            turnRate = (float)fields.TurnRate.GetValue(missile);
            gLimit = (float)fields.GLimit.GetValue(missile);
            armDelay = (float)fields.ArmDelay.GetValue(seeker);
            guidanceDelay = (float)fields.GuidanceDelay.GetValue(seeker);
            cue = aimpoint;
            UpdateCue(seed: true);
            knownPosition = cue;
            Missile.NetworkseekerMode = Missile.SeekerMode.passive;
            Missile.onJam += OnJam;
            Missile.onDisableUnit += OnDisabled;
            log.LogInfo($"Karambit launch id={Missile.persistentID} designated={target?.persistentID.ToString() ?? "none"} cue={cue}");
        }

        public void Unsubscribe()
        {
            Missile.onJam -= OnJam;
            Missile.onDisableUnit -= OnDisabled;
            if (locked != null)
                locked.onAddRadarChaff -= OnChaff;
        }

        public void ReturnToStock()
        {
            Unsubscribe();
            Seekers.Remove(seeker);
            Unit? target = UnitRegistry.TryGetUnit(Missile.targetID, out Unit current) ? current : designated;
            returningToStock = true;
            try
            {
                seeker.Initialize(target, Missile.GlobalPosition());
            }
            finally
            {
                returningToStock = false;
            }
        }

        private void OnDisabled(Unit unit)
        {
            log.LogInfo($"Karambit ended id={Missile.persistentID} target={locked?.persistentID.ToString() ?? "none"} closest_m={(nearestApproach == float.MaxValue ? -1f : nearestApproach):F1} alt_m={Missile.GlobalPosition().y:F1}");
            Unsubscribe();
            Seekers.Remove(seeker);
        }

        private string TargetEligibility(Unit? target)
        {
            if (target == null)
                return "no_target";
            if (target.disabled)
                return "disabled";
            if (target.NetworkHQ == null || Missile.NetworkHQ == null)
                return "no_hq";
            if (target.NetworkHQ == Missile.NetworkHQ)
                return "friendly";
            if (target.rb == null || target.rb.isKinematic)
                return "no_dynamic_body";
            if (target is Aircraft aircraft)
                return aircraft.IsLanded() ? "landed" : "eligible";
            if (target is not Missile missile)
                return "not_aircraft_or_missile";
            if (!missile.IsTangible())
                return "not_tangible";
            return target.GlobalPosition().y > 0f ? "eligible" : "below_sea_level";
        }

        private bool EnemyAirborne(Unit? target) => TargetEligibility(target) == "eligible";

        private void UpdateCue(bool seed = false)
        {
            if (designated != null && !designated.disabled && Missile.NetworkHQ != null)
            {
                bool tracked = Missile.NetworkHQ.IsTargetBeingTracked(designated);
                if ((seed || tracked) && Missile.NetworkHQ.TryGetKnownPosition(designated, out GlobalPosition position))
                {
                    cue = position;
                    if (tracked)
                        cueVelocity = designated.rb != null ? designated.rb.linearVelocity : Vector3.zero;
                }
            }
            nextCueUpdate = Time.timeSinceLevelLoad + 1f;
        }

        private void OnJam(Unit.JamEventArgs args)
        {
            if (args.jammingUnit != null && SeekerCovers(args.jammingUnit.GlobalPosition() - Missile.GlobalPosition()))
                jam += args.jamAmount;
        }

        private void OnChaff(RadarChaff chaff)
        {
            if (locked == null || Missile.seekerMode != Missile.SeekerMode.activeLock)
                return;
            float range = (locked.GlobalPosition() - Missile.GlobalPosition()).magnitude;
            Vector3 line = (locked.transform.position - Missile.transform.position).normalized;
            Vector3 chaffLine = (locked.transform.position - chaff.transform.position).normalized;
            jam += Mathf.Clamp01(1f - range / radar.maxRange) * Mathf.Clamp01(1f - Mathf.Abs(Vector3.Dot(line, chaffLine))) / (1f + KarambitPolicy.JamTolerance);
        }

        // Jamming hides a target only when its echo would be seen without it. Terrain, range and clutter don't count.
        private float RadarReturn(Unit target, out bool jammed)
        {
            jammed = false;
            if (!EnemyAirborne(target))
                return 0f;
            if (target is not IRadarReturn radarReturn)
                return 0f;
            if (jam > KarambitPolicy.JamTolerance)
            {
                jammed = true;
                return 0f;
            }
            GlobalPosition source = Missile.GlobalPosition();
            GlobalPosition destination = target.GlobalPosition();
            Vector3 relative = destination - source;
            float range = relative.magnitude;
            float horizon = Mathf.Sqrt(12742000f * Mathf.Max(source.y, 0f));
            float targetHorizon = Mathf.Sqrt(12742000f * Mathf.Max(destination.y, 0f));
            if (range > radar.maxRange)
                return 0f;
            if (range > horizon + targetHorizon)
                return 0f;
            if (!SeekerCovers(relative))
                return 0f;
            if (!TargetCalc.LineOfSight(Missile.transform, target.transform, 10f))
                return 0f;
            target.CheckRadarAlt();
            float altitude = Mathf.Max(target.radarAlt, 0.1f);
            relative.y = 0f;
            float horizontalRange = relative.magnitude;
            float clutter = target.maxRadius * target.maxRadius * 2f / (altitude * altitude);
            if (horizontalRange < horizon && destination.y < source.y * (1f - horizontalRange / horizon))
                clutter += Mathf.Min(range, 1000f) * (source.y - destination.y) / Mathf.Max(range * altitude, 0.1f);
            range = Mathf.Max(range, 0.1f);
            float measured = radarReturn.GetRadarReturn(Missile.transform.position, null, Missile, range, clutter, radar, triggerWarning: true);
            jammed = measured <= radar.minSignal && radar.GetSignalStrength((target.transform.position - Missile.transform.position).normalized,
                range, target.rb, target.RCS, clutter, 0f) > radar.minSignal;
            return measured;
        }

        // A round fired at an aircraft and jammed off it must not lock it again or jump to its wingman. It has no target and
        // holds its heading until it self-destructs: steering for the aircraft's predicted course could still hit it.
        private void GiveUp()
        {
            beaten = true;
            Missile.SetTarget(null);
            Missile.SetProxyFuse(null, null);
            cue = Missile.GlobalPosition() + Missile.rb.linearVelocity.normalized * 100000f;
            cueVelocity = Vector3.zero;
            log.LogInfo($"Karambit beaten_by_jamming id={Missile.persistentID} designated={designated!.persistentID}");
        }

        private bool SeekerCovers(Vector3 direction)
        {
            Vector3 local = Missile.transform.InverseTransformDirection(direction);
            float azimuth = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float elevation = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            return direction.sqrMagnitude > 0f && KarambitPolicy.InSeekerEnvelope(azimuth, elevation, trackingAngle);
        }

        private void CheckRadar(float now)
        {
            nextRadarCheck = now + 0.5f;
            if (locked != null && designated != null && locked != designated && EnemyAirborne(designated) &&
                (designated.GlobalPosition() - cue).sqrMagnitude <= KarambitPolicy.CueRadius * KarambitPolicy.CueRadius)
            {
                float designatedSignal = RadarReturn(designated, out _);
                // Sticky fallback locks yield to the original cue when its target becomes detectable again.
                if (designatedSignal > radar.minSignal)
                {
                    LockTarget(designated, designatedSignal, now);
                    return;
                }
            }
            if (locked != null)
            {
                signal = RadarReturn(locked, out bool jammed);
                if (signal > radar.minSignal)
                {
                    jammedSince = float.PositiveInfinity;
                    lastReturnTime = now;
                    knownPosition = locked.GlobalPosition();
                    knownVelocity = locked.rb.linearVelocity;
                    Missile.NetworkseekerMode = Missile.SeekerMode.activeLock;
                    return;
                }
                Missile.NetworkseekerMode = Missile.SeekerMode.activeSearch;
                if (jammed && designated is Aircraft)
                    jammedSince = Mathf.Min(jammedSince, now);
                if (KarambitPolicy.KeepLock(EnemyAirborne(locked), now - lastReturnTime))
                    return;
                log.LogInfo($"Karambit lost_lock id={Missile.persistentID} target={locked.persistentID} jam={jam:F2}");
                locked.onAddRadarChaff -= OnChaff;
                locked = null;
                terminal = false;
                Missile.SetTarget(null);
                Missile.SetProxyFuse(null, null);
                if (jammedSince <= now)
                {
                    GiveUp();
                    return;
                }
            }
            if ((cue - Missile.GlobalPosition()).magnitude > activationRange)
                return;
            Missile.NetworkseekerMode = Missile.SeekerMode.activeSearch;
            candidates.Clear();
            foreach (Unit target in UnitRegistry.allUnits)
            {
                if (!EnemyAirborne(target))
                    continue;
                float cueDistanceSquared = (target.GlobalPosition() - cue).sqrMagnitude;
                bool firedAt = target is Aircraft && target == designated;
                if (!firedAt && cueDistanceSquared > KarambitPolicy.CueRadius * KarambitPolicy.CueRadius)
                    continue;
                float measured = RadarReturn(target, out bool jammed);
                if (firedAt && measured > radar.minSignal)
                    jammedSince = float.PositiveInfinity;
                else if (firedAt && jammed)
                    jammedSince = Mathf.Min(jammedSince, now);
                candidates.Add(new RadarCandidate(target.persistentID.Id, true, true, cueDistanceSquared, measured));
            }
            if (jammedSince <= now)
            {
                if (now - jammedSince > KarambitPolicy.LockPersistence)
                    GiveUp();
                return;
            }
            uint selected = KarambitPolicy.PickCandidate(candidates, radar.minSignal, designated?.persistentID.Id ?? 0u);
            if (selected == 0 || !UnitRegistry.TryGetUnit(new PersistentID { Id = selected }, out Unit acquired))
                return;
            LockTarget(acquired, candidates.Find(candidate => candidate.TargetId == selected).Signal, now);
        }

        private void LockTarget(Unit acquired, float measuredSignal, float now)
        {
            if (locked != null)
            {
                locked.onAddRadarChaff -= OnChaff;
                if (locked != acquired)
                    terminal = false;
            }
            locked = acquired;
            lastReturnTime = now;
            jammedSince = float.PositiveInfinity;
            knownPosition = acquired.GlobalPosition();
            knownVelocity = acquired.rb.linearVelocity;
            signal = measuredSignal;
            acquired.onAddRadarChaff += OnChaff;
            Missile.SetTarget(acquired);
            if (seeker.proximityFuse)
                Missile.SetProxyFuse(acquired.GetRandomPart().transform, acquired.rb);
            Missile.NetworkseekerMode = Missile.SeekerMode.activeLock;
            log.LogInfo($"Karambit lock id={Missile.persistentID} target={acquired.persistentID} source={(acquired == designated ? "designated" : "greedy")} type={acquired.definition.jsonKey} signal={signal:F3} range_m={(knownPosition - Missile.GlobalPosition()).magnitude:F1}");
        }

        public void Seek()
        {
            float now = Time.timeSinceLevelLoad;
            float dt = Time.fixedDeltaTime;
            cue += cueVelocity * dt;
            knownPosition += knownVelocity * dt;
            if (!beaten && now >= nextCueUpdate)
                UpdateCue();
            jam = KarambitPolicy.DecayJam(jam, dt);
            bool isJammed = jam > KarambitPolicy.JamTolerance;
            if (wasJammed != isJammed)
            {
                log.LogInfo($"Karambit jam id={Missile.persistentID} blocked={isJammed} accumulation={jam:F2}");
                wasJammed = isJammed;
            }
            if (!armed && Missile.timeSinceSpawn > armDelay)
            {
                armed = true;
                Missile.Arm();
                Missile.SetTangible(true);
            }
            if (!guidance && Missile.timeSinceSpawn > guidanceDelay)
            {
                guidance = true;
                Missile.DeployFins();
            }
            if (!guidance)
            {
                Missile.SetAimpoint(Missile.GlobalPosition() + Missile.transform.forward * 10000f, Vector3.zero);
                return;
            }
            if (!beaten && now >= nextRadarCheck)
                CheckRadar(now);
            if (locked == null)
            {
                knownPosition = cue;
                knownVelocity = cueVelocity;
            }
            float range = (knownPosition - Missile.GlobalPosition()).magnitude;
            if (locked != null)
                nearestApproach = Mathf.Min(nearestApproach, (locked.GlobalPosition() - Missile.GlobalPosition()).magnitude);
            bool nextTerminal = locked != null && (terminal || range <= KarambitPolicy.TerminalRange);
            if (nextTerminal != terminal)
            {
                terminal = nextTerminal;
                log.LogInfo($"Karambit profile id={Missile.persistentID} phase={(terminal ? "terminal" : "cruise")} alt_m={Missile.GlobalPosition().y:F1} range_m={range:F1}");
            }
            GlobalPosition aimpoint = knownPosition + TargetCalc.GetLeadVectorWithAccel(knownPosition, Missile.GlobalPosition(), knownVelocity, Missile.rb.linearVelocity, Vector3.zero, maxLead);
            Vector3 direction = aimpoint - Missile.GlobalPosition();
            direction.y = 0f;
            if (now >= nextTerrainCheck)
            {
                nextTerrainCheck = now + 0.1f;
                Unit? guidanceTarget = locked != null ? locked : designated != null ? designated : null;
                targetAltitudeAgl = knownPosition.y - SurfaceHeight(knownPosition);
                if (locked != null && now - lastReturnTime <= 0.5f)
                {
                    locked.CheckRadarAlt();
                    targetAltitudeAgl = Mathf.Max(locked.radarAlt + knownPosition.y - locked.GlobalPosition().y, 0f);
                }
                GuidanceProfile nextProfile = KarambitPolicy.SelectProfile(guidanceTarget is Aircraft,
                    guidanceTarget is Missile && guidanceTarget.definition.roleIdentity.antiAir > 0f,
                    guidanceTarget is Missile && guidanceTarget.GetComponent<BallisticMissileGuidance>() != null,
                    targetAltitudeAgl, knownVelocity.y, knownVelocity.magnitude);
                if (nextProfile != profile)
                {
                    profile = nextProfile;
                    cruiseTrim = 0f;
                    log.LogInfo($"Karambit guidance_profile id={Missile.persistentID} target={guidanceTarget?.persistentID.ToString() ?? "none"} profile={(profile == GuidanceProfile.Ground ? "ground" : "air")} reason={profile} target_agl_m={targetAltitudeAgl:F1} target_vertical_speed_mps={knownVelocity.y:F1}");
                }
                terrainAheadHeight = SurfaceHeight(Missile.GlobalPosition());
                Vector3 heading = Vector3.RotateTowards(new Vector3(Missile.rb.linearVelocity.x, 0f, Missile.rb.linearVelocity.z).normalized,
                    direction.normalized, 10f * Mathf.Deg2Rad, 0f);
                GlobalPosition terrainAhead = Missile.GlobalPosition() + heading * KarambitPolicy.TerrainLookAhead(Missile.speed, direction.magnitude);
                int samples = Mathf.Max(1, Mathf.CeilToInt((terrainAhead - Missile.GlobalPosition()).magnitude / 500f));
                for (int sample = 1; sample <= samples; sample++)
                    terrainAheadHeight = Mathf.Max(terrainAheadHeight, SurfaceHeight(Missile.GlobalPosition() +
                        (terrainAhead - Missile.GlobalPosition()) * ((float)sample / samples)));
                Vector3 from = Missile.transform.position - Vector3.up * 2f;
                Vector3 to = terrainAhead.ToLocalPosition();
                to.y = Datum.LocalSeaY + (profile == GuidanceProfile.Ground && !terminal
                    ? KarambitPolicy.CruiseAltitude(terrainAheadHeight, knownPosition.y)
                    : Mathf.Max(aimpoint.y, terrainAheadHeight + KarambitPolicy.CruiseClearance));
                terrainBlocked = Physics.Linecast(from, to, out RaycastHit obstacle, TerrainMask);
                if (terrainBlocked)
                    terrainAheadHeight = Mathf.Max(terrainAheadHeight, ObstacleHeight(obstacle, heading));
                // Probe the bounded descent too: a level ray and spaced height samples can miss narrow obstacles.
                float speed = Mathf.Max(Missile.speed, 100f);
                float pitch = Mathf.Asin(Mathf.Clamp(Missile.rb.linearVelocity.y / speed, -1f, 1f));
                float pitchRate = Mathf.Min(turnRate * Mathf.Deg2Rad, 9.81f * gLimit / speed);
                Vector3 predicted = Missile.transform.position;
                float remaining = KarambitPolicy.TerrainLookAhead(speed, direction.magnitude);
                for (int segment = 0; segment < 24 && remaining > 0f; segment++)
                {
                    float step = Mathf.Min(0.25f, remaining / speed);
                    Vector3 remainingAim = aimpoint.ToLocalPosition() - predicted;
                    float desiredPitch = terminal || profile != GuidanceProfile.Ground
                        ? Mathf.Atan2(remainingAim.y, new Vector2(remainingAim.x, remainingAim.z).magnitude)
                        : KarambitPolicy.CruisePitch(predicted.y - Datum.LocalSeaY, terrainAheadHeight,
                            speed, Mathf.Sin(pitch) * speed, turnRate, gLimit, knownPosition.y);
                    float nextPitch = Mathf.MoveTowards(pitch, desiredPitch, pitchRate * step);
                    float midpointPitch = (pitch + nextPitch) * 0.5f;
                    Vector3 next = predicted + (heading * Mathf.Cos(midpointPitch) + Vector3.up * Mathf.Sin(midpointPitch)) * (speed * step);
                    pitch = nextPitch;
                    if (Physics.Linecast(predicted - Vector3.up * 2f, next - Vector3.up * 2f, out obstacle, TerrainMask))
                    {
                        terrainBlocked = true;
                        terrainAheadHeight = Mathf.Max(terrainAheadHeight, ObstacleHeight(obstacle, heading));
                        break;
                    }
                    predicted = next;
                    remaining -= speed * step;
                }
            }
            if (!terminal && profile == GuidanceProfile.Ground)
            {
                float lookAhead = Mathf.Min(direction.magnitude, Mathf.Max(Missile.speed * 0.5f, 200f));
                aimpoint = Missile.GlobalPosition() + direction.normalized * lookAhead;
                float pitch = KarambitPolicy.CruisePitch(Missile.GlobalPosition().y, terrainAheadHeight, Missile.speed, Missile.rb.linearVelocity.y, turnRate, gLimit, knownPosition.y);
                float cruiseGoal = KarambitPolicy.CruiseAltitude(terrainAheadHeight, knownPosition.y);
                if (Mathf.Abs(cruiseGoal - previousCruiseGoal) > 0.1f)
                    cruiseTrim = 0f;
                previousCruiseGoal = cruiseGoal;
                cruiseTrim = KarambitPolicy.CruiseTrim(cruiseTrim, cruiseGoal - Missile.GlobalPosition().y, Missile.rb.linearVelocity.y, dt);
                float leadTime = lookAhead / Mathf.Max(Missile.speed, 1f);
                aimpoint.y = Missile.GlobalPosition().y + Mathf.Tan(pitch) * lookAhead + 4.905f * leadTime * leadTime + cruiseTrim;
            }
            else if (terrainBlocked || Missile.GlobalPosition().y < terrainAheadHeight + KarambitPolicy.CruiseClearance)
            {
                float pitch = KarambitPolicy.CruisePitch(Missile.GlobalPosition().y, terrainAheadHeight, Missile.speed, Missile.rb.linearVelocity.y, turnRate, gLimit);
                float lookAhead = Mathf.Min(direction.magnitude, Mathf.Max(Missile.speed * 0.5f, 200f));
                float leadTime = lookAhead / Mathf.Max(Missile.speed, 1f);
                float safeAltitude = Missile.GlobalPosition().y + Mathf.Tan(pitch) * lookAhead + 4.905f * leadTime * leadTime;
                if (safeAltitude > aimpoint.y)
                {
                    aimpoint = Missile.GlobalPosition() + direction.normalized * lookAhead;
                    aimpoint.y = safeAltitude;
                }
            }
            Missile.SetAimpoint(aimpoint, knownVelocity);
            if (now >= nextSlowCheck)
            {
                nextSlowCheck = now + 1f;
                if (Missile.timeSinceSpawn > 120f ||
                    (Missile.timeSinceSpawn > 10f || !Missile.EngineOn() && Missile.timeSinceSpawn > 2f) &&
                    (Missile.speed < minimumSpeed || Missile.LosingGround() || Missile.MissedTarget()))
                {
                    log.LogInfo($"Karambit self_destruct id={Missile.persistentID} age_s={Missile.timeSinceSpawn:F1} speed_mps={Missile.speed:F1}");
                    Missile.Detonate(Missile.rb.linearVelocity, hitArmor: false, hitTerrain: false);
                }
            }
        }

        private static readonly int TerrainMask = (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.ExclusionZonesMask;

        private static float ObstacleHeight(RaycastHit obstacle, Vector3 heading) => obstacle.collider is TerrainCollider
            ? SurfaceHeight((obstacle.point + heading).ToGlobalPosition())
            : Mathf.Max(obstacle.collider.bounds.max.y - Datum.LocalSeaY, 0f);

        private static float SurfaceHeight(GlobalPosition position)
        {
            Vector3 local = position.ToLocalPosition();
            local.y = Datum.LocalSeaY;
            return Physics.Linecast(local + Vector3.up * 5000f, local - Vector3.up * 5000f, out RaycastHit hit,
                TerrainMask) ? Mathf.Max(hit.point.y - Datum.LocalSeaY, 0f) : 0f;
        }
    }
}
