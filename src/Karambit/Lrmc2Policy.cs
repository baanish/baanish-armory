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

    // The Scythes leave inside 5 statute miles of a hostile within 60 degrees of the nose, where they cannot be outrun.
    public const float ReleaseRange = 8046.72f;
    public const float ReleaseConeDegrees = 60f;

    // With the datalink retarget option on, an untargeted carrier takes a known hostile inside this cone off its nose.
    public const float RetargetConeDegrees = 15f;

    // The carrier cruises at 300 m/s for 600 s, so its reach is set by the shooter's track rather than its fuel: an AI shooter
    // takes any target inside 100 km, past where its side usually tracks a fighter. A player can still fire from any range.
    public const float AiLaunchRange = 100000f;

    public const float ScytheLaunchPitchDegrees = 4f;
    public const float StraightAimDistance = 20000f;

    // The carrier's kinematics only reach past its shooter's radar, so a target its side's datalink tracks counts as a lock: the
    // shooter's own radar first, then the side's track, and only with neither does it dead-reckon the last known motion.
    public static Lrmc2GuidanceSource GuidanceSource(bool radarTrack, bool datalinkTrack) =>
        radarTrack ? Lrmc2GuidanceSource.Radar : datalinkTrack ? Lrmc2GuidanceSource.Datalink : Lrmc2GuidanceSource.DeadReckoning;

    public static bool WarningAllowed(float distance) => distance <= WarningRange;

    public static bool InZone(float distance, float offNoseDegrees, float range, float coneDegrees) =>
        distance <= range && offNoseDegrees <= coneDegrees;
}
