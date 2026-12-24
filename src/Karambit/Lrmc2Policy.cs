using System;
using System.Collections.Generic;

namespace Baanish.Karambit;

internal enum Lrmc2GuidanceSource
{
    Radar,
    Datalink,
    DeadReckoning,
}

// LRMC-2 Interloper flight rules, free of game types so the tests can pin them.
internal static class Lrmc2Policy
{
    public const string MissileKey = "baanish_lrmc2";

    // The LRMC-2B flies the same carrier with one Scythe and one MMR-S3 in its bays.
    public const string AssassinMissileKey = "baanish_lrmc2b";

    // The LRMC-4G flies the same carrier with four AGM-48s in its bays, each released at a different ground target.
    public const string GroundMissileKey = "baanish_lrmc4g";

    // The LRMC-4S flies the same carrier with four Karambits in its bays, each released at a different aircraft to make it defend.
    public const string SuppressionMissileKey = "baanish_lrmc4s";

    // How far a ground target may be from where its side last saw it and still count as tracked: the stock dispenser's
    // detection range, the same test it applies before opening on a target.
    public const float GroundTrackTolerance = 400f;

    // The four-round carriers' rounds leave this far apart. Released in one physics step they collide once they turn solid at
    // 0.25 s and start steering: a tandem pair sits nose to tail, and rounds from opposite bays cross on their way to different
    // targets. 0.3 s apart, each round has accelerated tens of metres clear before the next one turns.
    public const float TandemRoundInterval = 0.3f;

    public static bool IsCarrier(string? jsonKey) =>
        jsonKey == MissileKey || jsonKey == AssassinMissileKey || jsonKey == GroundMissileKey || jsonKey == SuppressionMissileKey;

    // The carriers that hold their rounds in tandem pairs, which release them TandemRoundInterval apart.
    public static bool ReleasesInTandem(string? jsonKey) => jsonKey == GroundMissileKey || jsonKey == SuppressionMissileKey;

    // An ambush weapon: the target's missile warning stays silent until the carrier is inside 15 statute miles.
    public const float WarningRange = 24140.16f;

    // Without an accurately tracked live target, the Scythes leave inside 5 statute miles of a hostile within 60 degrees of
    // the nose, where they cannot be outrun. A tracked target keeps the stock release, which ignores where it is off the nose.
    public const float ReleaseRange = 8046.72f;
    public const float ReleaseConeDegrees = 60f;

    // A tracked target is in release reach once it is within ReleaseRange across the ground, whatever its height.
    public static bool InReleaseReach(float dx, float dz) => dx * dx + dz * dz <= ReleaseRange * ReleaseRange;

    // A carrier that has lost its side's track releases only on a hostile inside ReleaseRange and ReleaseConeDegrees, which from
    // the deck no target more than 6,969 m up ever enters. Holding the carrier within this much of its target's height leaves margin.
    public const float MaxReleaseRise = 6000f;

    // The climb starts early enough for a target closing head-on at 180 m/s, on a slope the carrier's thrust can hold at 300 m/s.
    public const float ClimbStartSlope = 0.15f;

    // The cruise waypoint sits six seconds ahead, 1,800 m at 300 m/s: this far above the carrier it asks for a 14 degree climb.
    public const float MaxClimbLead = 450f;

    // The least height the cruise waypoint may have. For a target below MaxReleaseRise it is under the sea at any range, so the
    // terrain waypoint, never lower than the cruise height, stands and the carrier stays low.
    public static float ClimbHeight(float targetHeight, float ground, float carrierHeight) =>
        Math.Min(targetHeight - MaxReleaseRise - Math.Max(ground - ReleaseRange, 0f) * ClimbStartSlope, carrierHeight + MaxClimbLead);

    // The carrier body is inert, so the loadout panel lists its damage as the sum of the rounds it releases.
    public static (float pierce, float yield) PayloadDamage(IEnumerable<(float pierce, float yield)> rounds)
    {
        (float pierce, float yield) total = (0f, 0f);
        foreach ((float pierce, float yield) round in rounds)
            total = (total.pierce + round.pierce, total.yield + round.yield);
        return total;
    }

    // A carrier whose target is destroyed takes a known hostile inside this cone around the bearing to the wreck.
    public const float RetargetConeDegrees = 15f;

    // The nearest candidate inside range and the cone, by its angle off the cone's axis; null when none is.
    public static T? NearestInCone<T>(IEnumerable<(T unit, float distance, float offAxisDegrees)> candidates, float range, float coneDegrees) where T : class
    {
        T? nearest = null;
        float best = float.MaxValue;
        foreach ((T unit, float distance, float offAxisDegrees) in candidates)
            if (InZone(distance, offAxisDegrees, range, coneDegrees) && distance < best)
                (nearest, best) = (unit, distance);
        return nearest;
    }

    // The carrier cruises at 300 m/s for 600 s, so its reach is set by the shooter's track rather than its fuel: an AI shooter
    // takes any target inside 100 km, past where its side usually tracks a fighter. A player can still fire from any range.
    public const float AiLaunchRange = 100000f;

    // The time in the Interloper clip (art/source/lrmc2 RELEASE_S, rounded up to its 24 fps key) where the pushers reach
    // full extension and hold: the rounds leave the bay from there.
    public const float PushersExtendedClipTime = 5.625f;

    public const float StraightAimDistance = 20000f;

    // The carrier's kinematics only reach past its shooter's radar, so a target its side's datalink tracks counts as a lock: the
    // shooter's own radar first, then the side's track, and only with neither does it dead-reckon the last known motion. While
    // jammed it has the radar alone, which keeps its lock only where it burns through, as stock SARH does.
    public static Lrmc2GuidanceSource GuidanceSource(bool radarTrack, bool datalinkTrack, bool jammed) =>
        radarTrack ? Lrmc2GuidanceSource.Radar : datalinkTrack && !jammed ? Lrmc2GuidanceSource.Datalink : Lrmc2GuidanceSource.DeadReckoning;

    public static bool WarningAllowed(float distance) => distance <= WarningRange;

    // Inside this range, half again the release range, the carrier's radar warning pings read as targeting the player (red
    // lines); from the warning range in to here they read as detecting (yellow).
    public const float TrackPingRange = 12000f;

    public static bool TrackPing(float distance) => distance <= TrackPingRange;

    // The stock SARH radar horizon: a source and target see each other while the distance between them is inside the sum of
    // their horizon distances on a 6,371 km Earth.
    public static bool WithinRadarHorizon(float sourceAltitude, float targetAltitude, float distance) =>
        (float)Math.Sqrt(12742000f * sourceAltitude) + (float)Math.Sqrt(12742000f * targetAltitude) > distance;

    // The stock SARH jam decay per tick, which also runs while the carrier guides on the datalink, as stock runs it on every
    // locked tick.
    public static float JamAfterDecay(float jam, float tolerance, float deltaTime)
    {
        float decayed = jam - Math.Max(jam, 0.2f) * Math.Max(tolerance, 0.1f) * deltaTime;
        return decayed < 0f ? 0f : decayed > 1f ? 1f : decayed;
    }

    // The stock pitch and yaw rate limit in radians per second: the turn rate, or the rate that pulls gLimit at this speed.
    public static float BodyRateLimit(float maxTurnRateDegrees, float gLimit, float speed) =>
        Math.Min(maxTurnRateDegrees * MathF.PI / 180f, 9.81f * gLimit / Math.Max(speed, 1f));

    public static bool InZone(float distance, float offNoseDegrees, float range, float coneDegrees) =>
        distance <= range && offNoseDegrees <= coneDegrees;

    // The stock IR seeker only locks at launch (IRSeeker.Initialize): its target needs an IR signature, its side's known
    // position within 500 m of where it really is, and a clear line from the seeker. A round that misses any of them flies
    // blind and self-destructs, so an IR round keeps the carrier's target only if it can lock it.
    public const float InfraredLockKnownError = 500f;

    public static bool InfraredLockable(bool irSignature, float knownError, bool lineOfSight) =>
        irSignature && knownError <= InfraredLockKnownError && lineOfSight;

    // The carrier's target when the seeker can lock it, else the nearest lockable candidate, else the carrier's target.
    public static T InfraredTarget<T>(T designated, bool designatedLockable, IEnumerable<(T unit, float distance, bool lockable)> others) where T : class
    {
        if (designatedLockable)
            return designated;
        T? nearest = null;
        float best = float.MaxValue;
        foreach ((T unit, float distance, bool lockable) in others)
            if (lockable && distance < best)
            {
                best = distance;
                nearest = unit;
            }
        return nearest ?? designated;
    }

    // Which carriers spread their rounds over several targets (AssignTargets); any other keeps every round on its own target.
    public static bool SpreadsRounds(string? jsonKey) => jsonKey == MissileKey || jsonKey == GroundMissileKey || jsonKey == SuppressionMissileKey;

    // One target per round: the carrier's own target first, since the shooter picked it, then the other candidates nearest
    // the carrier first. With fewer targets than rounds the rounds go round robin over them, and a unit listed twice counts once.
    public static T[] AssignTargets<T>(T designated, IEnumerable<(T unit, float distance)> others, int rounds) where T : class
    {
        List<(T unit, float distance)> nearest = new(others);
        nearest.Sort((a, b) => a.distance.CompareTo(b.distance));
        List<T> picked = new() { designated };
        foreach ((T unit, _) in nearest)
            if (picked.Count < rounds && !picked.Contains(unit))
                picked.Add(unit);
        T[] targets = new T[rounds];
        for (int i = 0; i < rounds; i++)
            targets[i] = picked[i % picked.Count];
        return targets;
    }

    // Two rounds bound for targets on the far side from their own bays cross under the carrier once they steer, and collide;
    // swapped, each turns away from the other. Sides are signed distances to the carrier's right.
    public static bool RoundsCross(float seatSide0, float targetSide0, float seatSide1, float targetSide1) =>
        seatSide0 * targetSide0 < 0f && seatSide1 * targetSide1 < 0f && seatSide0 * seatSide1 < 0f;
}
