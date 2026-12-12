using System;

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

    // An ambush weapon: the target's missile warning stays silent until the carrier is inside 15 statute miles.
    public const float WarningRange = 24140.16f;

    // Without an accurately tracked live target, the Scythes leave inside 5 statute miles of a hostile within 60 degrees of
    // the nose, where they cannot be outrun. A tracked target keeps the stock release, which ignores where it is off the nose.
    public const float ReleaseRange = 8046.72f;
    public const float ReleaseConeDegrees = 60f;

    // With the datalink retarget option on, an untargeted carrier takes a known hostile inside this cone off its nose.
    public const float RetargetConeDegrees = 15f;

    // The carrier cruises at 300 m/s for 600 s, so its reach is set by the shooter's track rather than its fuel: an AI shooter
    // takes any target inside 100 km, past where its side usually tracks a fighter. A player can still fire from any range.
    public const float AiLaunchRange = 100000f;

    // A released round coasts this long on the stock motor delay before it lights, as off a trapeze: at the 3 m/s eject and
    // 1 g it is about 2.1 m out from the carrier's centreline and 0.8 m below it, well clear of the 0.83 m fin tips, so the
    // plume never washes over the carrier. Ignition still comes before the Scythe's 0.5 s guidance delay.
    public const float IgnitionDelaySeconds = 0.4f;

    // The time in the Interloper clip (art/source/lrmc2 RELEASE_S, rounded up to its 24 fps key) where the pushers reach
    // full extension and hold: the rounds leave the bay from there.
    public const float PushersExtendedClipTime = 5.625f;

    public const float StraightAimDistance = 20000f;

    // The carrier's kinematics only reach past its shooter's radar, so a target its side's datalink tracks counts as a lock: the
    // shooter's own radar first, then the side's track, and only with neither does it dead-reckon the last known motion.
    public static Lrmc2GuidanceSource GuidanceSource(bool radarTrack, bool datalinkTrack) =>
        radarTrack ? Lrmc2GuidanceSource.Radar : datalinkTrack ? Lrmc2GuidanceSource.Datalink : Lrmc2GuidanceSource.DeadReckoning;

    public static bool WarningAllowed(float distance) => distance <= WarningRange;

    // The stock SARH radar horizon: a source and target see each other while the distance between them is inside the sum of
    // their horizon distances on a 6,371 km Earth.
    public static bool WithinRadarHorizon(float sourceAltitude, float targetAltitude, float distance) =>
        (float)Math.Sqrt(12742000f * sourceAltitude) + (float)Math.Sqrt(12742000f * targetAltitude) > distance;

    // The stock SARH jam decay per tick, which runs on whatever source the carrier guides on so a jam it shrugs off on the
    // datalink no longer blinds the radar once it is back in view.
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
}
