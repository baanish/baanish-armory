using Baanish.Karambit;

int checks = 0;
void Equal<T>(T expected, T actual, string name)
{
    checks++;
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        Console.Error.WriteLine($"{name}: expected {expected}, received {actual}");
        Environment.Exit(1);
    }
}

Equal(304.8f, KarambitPolicy.GroundProfileMaximumAgl, "1000 ft AGL ground boundary is exactly 304.8 m");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 0f, 0f, 350f), "sea-level ground profile");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 304.799f, 0f, 350f), "missile below 1000 ft AGL remains ground");
Equal(GuidanceProfile.HighAltitude, KarambitPolicy.SelectProfile(false, false, false, 304.8f, 0f, 350f), "1000 ft AGL itself uses air");
Equal(GuidanceProfile.HighAltitude, KarambitPolicy.SelectProfile(false, false, false, 304.801f, 0f, 350f), "missile above 1000 ft AGL uses air");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 250f, 0f, 350f), "250 m AGL above mountain terrain stays ground regardless of MSL");
Equal(GuidanceProfile.Aircraft, KarambitPolicy.SelectProfile(true, false, false, 10f, 0f, 200f), "low aircraft always uses intercept lead");
Equal(GuidanceProfile.Aircraft, KarambitPolicy.SelectProfile(true, false, false, 1000f, -50f, 200f), "descending aircraft uses air");
Equal(GuidanceProfile.AntiAirMissile, KarambitPolicy.SelectProfile(false, true, false, 10f, 0f, 500f), "low incoming SAM uses air even while level");
Equal(GuidanceProfile.AntiAirMissile, KarambitPolicy.SelectProfile(false, true, false, 10f, -200f, 500f), "descending incoming SAM remains air");
Equal(GuidanceProfile.BallisticMissile, KarambitPolicy.SelectProfile(false, false, true, 10f, -1000f, 1200f), "terminal ballistic missile remains air below 1000 ft");
Equal(GuidanceProfile.BallisticMissile, KarambitPolicy.SelectProfile(false, false, true, 10f, 0f, 1200f), "ballistic role persists without observed climb");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, float.NaN, 0f, 350f), "unknown AGL keeps air lead");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, float.PositiveInfinity, 0f, 350f), "infinite AGL keeps air lead");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, -1f, 0f, 350f), "invalid negative AGL keeps air lead");
Equal(GuidanceProfile.AntiAirMissile, KarambitPolicy.SelectProfile(false, true, false, float.NaN, 0f, 350f), "authored SAM role overrides unknown AGL");
float climbBoundarySpeed = 5f / MathF.Sin(5f * MathF.PI / 180f);
Equal(5f, KarambitPolicy.LoftMinimumVerticalSpeed, "loft minimum climb speed is deliberately 5 m/s");
Equal(5f, KarambitPolicy.LoftMinimumClimbDegrees, "loft minimum climb angle is deliberately 5 degrees");
Equal(GuidanceProfile.Lofting, KarambitPolicy.SelectProfile(false, false, false, 10f, 5f, climbBoundarySpeed * 0.99f), "loft includes exactly 5 m/s with a climb angle safely above 5 degrees");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 10f, 4.999f, 50f), "steep climb below 5 m/s is terrain correction");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 10f, 5f, climbBoundarySpeed + 0.001f), "5 m/s climb below 5 degrees stays ground");
Equal(GuidanceProfile.Lofting, KarambitPolicy.SelectProfile(false, false, false, 10f, 5f, climbBoundarySpeed - 0.001f), "5 m/s climb above 5 degrees uses air");
Equal(GuidanceProfile.Lofting, KarambitPolicy.SelectProfile(false, false, false, 100f, 100f, 500f), "lofting surface missile below 1000 ft uses air");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, -100f, 500f), "descending surface missile below 1000 ft returns to ground");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, 100f, float.NaN), "invalid speed does not assert a loft");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, float.NaN, 500f), "invalid vertical speed does not assert a loft");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, 100f, 0f), "stationary speed does not assert a loft");

Equal(3.048f, KarambitPolicy.AimAltitude(0f, 12f, false), "10 ft cruise floor stays below 12 m sea-skimmer");
Equal(580f, KarambitPolicy.AimAltitude(300f, 600f, false), "ground-profile cruise stays below a low-AGL missile over high terrain");
Equal(3.048f, KarambitPolicy.AimAltitude(-50f, 12f, false), "10 ft sea floor");
Equal(3.048f, KarambitPolicy.AimAltitude(0f, 7.9248f, false), "10 ft cruise floor stays below 26 ft sea-skimmer");
Equal(103.048f, KarambitPolicy.AimAltitude(100f, 8f, false), "terrain clearance overrides low target cue");
Equal(600f, KarambitPolicy.TerrainLookAhead(10f, 10000f), "terrain scan keeps stock minimum 100 m/s and six seconds");
Equal(6000f, KarambitPolicy.TerrainLookAhead(1000f, 10000f), "terrain scan reaches six seconds ahead at cruise speed");
Equal(2000f, KarambitPolicy.TerrainLookAhead(1000f, 2000f), "terrain scan stops at the target instead of climbing for terrain behind it");
Equal(5f, KarambitPolicy.LaunchAngleDegrees, "mount launch angle is five degrees nose-down relative to aircraft");
Equal(-0.1f, KarambitPolicy.CruiseTrim(0f, -2f, 0f, 0.2f), "steady altitude bias trims the cruise aimpoint");
Equal(-2f, KarambitPolicy.CruiseTrim(-1.99f, -2f, 0f, 0.2f), "cruise trim is bounded to avoid windup");
Equal(0f, KarambitPolicy.CruiseTrim(0f, -50f, 0f, 0.2f), "initial descent does not accumulate altitude trim");
Equal(0f, KarambitPolicy.CruiseTrim(0f, -2f, -50f, 0.2f), "fast leveling does not accumulate altitude trim");
Equal(12f, KarambitPolicy.AimAltitude(0f, 12f, true), "terminal pursuit can reach sea-skimmer");
Equal(600f, KarambitPolicy.AimAltitude(0f, 600f, true), "terminal pursuit can climb to aircraft");

Equal(true, KarambitPolicy.InSeekerEnvelope(0f, 0f, 60f), "seeker accepts forward horizon");
Equal(true, KarambitPolicy.InSeekerEnvelope(-60f, -10f, 60f), "seeker lower-left corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(60f, -10f, 60f), "seeker lower-right corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(-60f, 60f, 60f), "seeker upper-left corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(60f, 60f, 60f), "seeker upper-right corner is inclusive");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, -10.001f, 60f), "seeker rejects below shallow downward coverage");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 60.001f, 60f), "seeker rejects above upward coverage");
Equal(false, KarambitPolicy.InSeekerEnvelope(-60.001f, 0f, 60f), "seeker rejects beyond left azimuth boundary");
Equal(false, KarambitPolicy.InSeekerEnvelope(60.001f, 0f, 60f), "seeker rejects beyond right azimuth boundary");
Equal(false, KarambitPolicy.InSeekerEnvelope(-180f, 0f, 60f), "seeker rejects rearward negative azimuth");
Equal(false, KarambitPolicy.InSeekerEnvelope(180f, 0f, 60f), "seeker rejects rearward positive azimuth");
Equal(false, KarambitPolicy.InSeekerEnvelope(float.NaN, 0f, 60f), "seeker rejects nonfinite azimuth");
Equal(false, KarambitPolicy.InSeekerEnvelope(float.PositiveInfinity, 0f, 60f), "seeker rejects positive infinite azimuth");
Equal(false, KarambitPolicy.InSeekerEnvelope(float.NegativeInfinity, 0f, 60f), "seeker rejects negative infinite azimuth");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, float.NaN, 60f), "seeker rejects nonfinite elevation");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, float.PositiveInfinity, 60f), "seeker rejects positive infinite elevation");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, float.NegativeInfinity, 60f), "seeker rejects negative infinite elevation");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 0f, float.NaN), "seeker rejects nonfinite azimuth limit");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 0f, float.PositiveInfinity), "seeker rejects positive infinite azimuth limit");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 0f, float.NegativeInfinity), "seeker rejects negative infinite azimuth limit");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 0f, -1f), "seeker rejects invalid negative azimuth limit");
Equal(true, KarambitPolicy.InSeekerEnvelope(0f, 0f, 0f), "zero azimuth limit accepts exact centerline");
Equal(false, KarambitPolicy.InSeekerEnvelope(0.001f, 0f, 0f), "zero azimuth limit rejects off-center return");

RadarCandidate[] candidates =
[
    new(10, true, true, 1500f * 1500f, 0.6f),
    new(11, true, true, 100f, 0.8f),
    new(12, false, true, 100f, 2f),
    new(13, true, false, 100f, 3f),
    new(14, true, true, 1500f * 1500f + 1f, 4f),
    new(15, true, true, 100f, float.NaN)
];
Equal(11u, KarambitPolicy.PickCandidate(candidates, 0.5f), "strongest detectable enemy airborne return");
Equal(10u, KarambitPolicy.PickCandidate([candidates[0]], 0.5f), "inclusive 1500 m cue boundary");
Equal(0u, KarambitPolicy.PickCandidate([new(16, true, true, 0f, 0.5f)], 0.5f), "min signal is not a lock");
Equal(17u, KarambitPolicy.PickCandidate([new(19, true, true, 1f, 1f), new(17, true, true, 1f, 1f)], 0.5f), "saturated return tie uses stable target id");
Equal(10u, KarambitPolicy.PickCandidate(candidates, 0.5f, 10), "detectable designation outranks stronger greedy return");
Equal(10u, KarambitPolicy.PickCandidate([candidates[1], candidates[0]], 0.5f, 10), "designation outranks a stronger return encountered first");
Equal(11u, KarambitPolicy.PickCandidate([new(0, true, true, 100f, 2f), candidates[1]], 0.5f, 0), "invalid designation falls back to strongest eligible return");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, 2f, alive: false), candidates[1]], 0.5f, 10), "dead designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, false, true, 100f, 2f), candidates[1]], 0.5f, 10), "friendly designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, false, 100f, 2f), candidates[1]], 0.5f, 10), "ground designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 1500f * 1500f + 1f, 2f), candidates[1]], 0.5f, 10), "designation outside cue falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, 0.5f), candidates[1]], 0.5f, 10), "undetectable designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, float.NaN), candidates[1]], 0.5f, 10), "nonfinite designation return falls back");
Equal(true, KarambitPolicy.KeepLock(true, 4f), "sticky lock held for exact four seconds");
Equal(false, KarambitPolicy.KeepLock(true, 4.001f), "lost lock permits reacquisition");
Equal(false, KarambitPolicy.KeepLock(false, 0f), "disabled or friendly target drops immediately");
Equal(0.60f, KarambitPolicy.JamTolerance, "weak radar jammer policy");
Equal(0.94f, KarambitPolicy.DecayJam(1f, 0.1f), "stock-shaped jammer decay with weaker tolerance");
Equal(0f, KarambitPolicy.DecayJam(0f, 0.1f), "jam floor");

static float Degrees(float pitch) => MathF.Round(pitch * 180f / MathF.PI, 3);
Equal(-45f, Degrees(KarambitPolicy.CruisePitch(609.6f, 0f, 455f, 0f, 10f, 12.5f)), "high launch commands immediate descent");
Equal(-21.533f, Degrees(KarambitPolicy.CruisePitch(400f, 0f, 830f, -120f, 10f, 12.5f)), "descent does not lift waypoint hundreds of metres");
Equal(4.532f, Degrees(KarambitPolicy.CruisePitch(70f, 0f, 850f, -200f, 10f, 12.5f)), "turn-radius envelope starts pull-up before floor");
Equal(6.465f, Degrees(KarambitPolicy.CruisePitch(15f, 0f, 800f, -100f, 10f, 12.5f)), "descending velocity starts pull-up before 10 ft floor");
Equal(-16.285f, Degrees(KarambitPolicy.CruisePitch(600f, 0f, 1200f, 0f, 10f, 5f)), "g-limit reduces descent envelope");
Equal(0f, Degrees(KarambitPolicy.CruisePitch(3.048f, 0f, 800f, 0f, 10f, 12.5f)), "10 ft cruise floor commands level flight");

static (float MinimumAltitude, float MaximumAltitude, float CaptureTime) SimulateCruiseCapture(float startingAltitude, float targetAltitude = 0f)
{
    const float dt = 0.02f;
    float altitude = startingAltitude, pitch = 0f, minimum = startingAltitude, maximum = startingAltitude, captureTime = 0f;
    for (int frame = 0; frame < 750; frame++)
    {
        float time = frame * dt;
        float speed = Math.Min(961f, 261f + 99f * time);
        if (time >= 0.5f)
        {
            float command = KarambitPolicy.CruisePitch(altitude, 0f, speed, speed * MathF.Sin(pitch), 10f, 12.5f, targetAltitude);
            float turnRate = Math.Min(10f * MathF.PI / 180f, 9.81f * 12.5f / speed);
            pitch += Math.Clamp(command - pitch, -turnRate * dt, turnRate * dt);
        }
        altitude += speed * MathF.Sin(pitch) * dt;
        minimum = Math.Min(minimum, altitude);
        maximum = Math.Max(maximum, altitude);
        if (captureTime == 0f && Math.Abs(altitude - KarambitPolicy.CruiseAltitude(0f, targetAltitude)) < 5f && Math.Abs(speed * MathF.Sin(pitch)) < 5f)
            captureTime = time;
    }
    return (minimum, maximum, captureTime);
}

// The 10 deg/s, 12.5 g model checks guidance with a synthetic speed ramp rather than Unity aerodynamics or motors.
// Platform math libraries move the simulated minimum by up to 1.5 cm. The floor check allows 30 cm.
const float floorMargin = 0.30f;
var lowLaunch = SimulateCruiseCapture(609.6f);
var highLaunch = SimulateCruiseCapture(1000f);
Equal(true, lowLaunch.MinimumAltitude >= 3.048f - floorMargin, $"609.6 m launch bounded-turn model holds the 10 ft cruise floor (minimum {lowLaunch.MinimumAltitude} m)");
Equal(true, lowLaunch.CaptureTime > 0f, "609.6 m launch bounded-turn model captures cruise altitude within 15 s");
Equal(true, highLaunch.MinimumAltitude >= 3.048f - floorMargin, $"1000 m launch bounded-turn model holds the 10 ft cruise floor (minimum {highLaunch.MinimumAltitude} m)");
Equal(true, highLaunch.CaptureTime > 0f, "1000 m launch bounded-turn model captures cruise altitude within 15 s");
Equal(24140.16f, Lrmc2Policy.WarningRange, "LRMC-2 warning starts at 15 statute miles");
Equal(true, Lrmc2Policy.WarningAllowed(24140f), "LRMC-2 inside 15 miles warns");
Equal(false, Lrmc2Policy.WarningAllowed(24141f), "LRMC-2 beyond 15 miles stays silent");
Equal(true, Lrmc2Policy.TrackPing(12000f), "LRMC-2 pings as targeting (red) inside 12 km");
Equal(false, Lrmc2Policy.TrackPing(12001f), "LRMC-2 pings as detecting (yellow) beyond 12 km");
Equal(8046.72f, Lrmc2Policy.ReleaseRange, "LRMC-2 releases at 5 statute miles");
Equal(100000f, Lrmc2Policy.AiLaunchRange, "AI shooters hold LRMC-2s until a target is inside 100 km");
Equal(Lrmc2GuidanceSource.Radar, Lrmc2Policy.GuidanceSource(true, true, false), "LRMC-2 guides on the shooter's radar over its side's datalink");
Equal(Lrmc2GuidanceSource.Radar, Lrmc2Policy.GuidanceSource(true, false, false), "LRMC-2 guides on the shooter's radar alone");
Equal(Lrmc2GuidanceSource.Datalink, Lrmc2Policy.GuidanceSource(false, true, false), "LRMC-2 guides on its side's datalink track when the shooter's radar has none");
Equal(Lrmc2GuidanceSource.DeadReckoning, Lrmc2Policy.GuidanceSource(false, false, false), "LRMC-2 dead-reckons only with neither track");
Equal(Lrmc2GuidanceSource.Radar, Lrmc2Policy.GuidanceSource(true, true, true), "A jammed LRMC-2 keeps the shooter's radar where it burns through");
Equal(Lrmc2GuidanceSource.DeadReckoning, Lrmc2Policy.GuidanceSource(false, true, true), "A jammed LRMC-2 never falls back on its side's datalink track");
Equal(true, Lrmc2Policy.InZone(8000f, 59f, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees), "untracked carrier: hostile 8 km out, 59 degrees off the nose is in the no-escape zone");
Equal(false, Lrmc2Policy.InZone(8000f, 61f, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees), "untracked carrier: hostile 61 degrees off the nose is outside the no-escape zone");
Equal(false, Lrmc2Policy.InZone(8100f, 0f, Lrmc2Policy.ReleaseRange, Lrmc2Policy.ReleaseConeDegrees), "untracked carrier: hostile dead ahead past 5 miles is outside the no-escape zone");
Equal(true, Lrmc2Policy.WithinRadarHorizon(8000f, 5000f, 500000f), "radar at 8,000 m sees a 5,000 m target 500 km out over the horizon");
Equal(false, Lrmc2Policy.WithinRadarHorizon(8000f, 5000f, 572000f), "radar at 8,000 m loses a 5,000 m target 572 km out below the horizon");
Equal(false, Lrmc2Policy.WithinRadarHorizon(-1f, 5000f, 1000f), "radar source below sea level sees nothing, as stock");
Equal(0.99f, Lrmc2Policy.JamAfterDecay(1f, 0.5f, 0.02f), "linked carrier decays a full jam at the stock rate");
Equal(0.0996f, Lrmc2Policy.JamAfterDecay(0.1f, 0f, 0.02f), "linked carrier decays a small jam at the stock floor rates");
Equal(0f, Lrmc2Policy.JamAfterDecay(0.001f, 1f, 1f), "jam decay stops at zero");
Equal(true, Lrmc2Policy.InZone(30000f, 15f, 40000f, Lrmc2Policy.RetargetConeDegrees), "hostile 15 degrees off the nose is inside the retarget cone");
Equal(false, Lrmc2Policy.InZone(30000f, 15.1f, 40000f, Lrmc2Policy.RetargetConeDegrees), "hostile past 15 degrees is outside the retarget cone");
Equal("B", Lrmc2Policy.NearestInCone(new[] { ("A", 9000f, 20f), ("B", 12000f, 10f), ("C", 15000f, 2f) }, 40000f, Lrmc2Policy.RetargetConeDegrees), "retarget takes the nearest hostile inside the cone, past a nearer one outside it");
Equal(null, Lrmc2Policy.NearestInCone(new[] { ("A", 9000f, 16f), ("B", 41000f, 0f) }, 40000f, Lrmc2Policy.RetargetConeDegrees), "retarget finds nothing when every hostile is outside the cone or range");
Equal(true, Lrmc2Policy.IsCarrier("baanish_lrmc2b") && Lrmc2Policy.IsCarrier("baanish_lrmc2") && !Lrmc2Policy.IsCarrier("baanish_karambit") && !Lrmc2Policy.IsCarrier(null), "both Interloper keys fly the carrier rules");
Equal(true, Lrmc2Policy.InfraredLockable(true, 500f, true), "an IR seeker locks a track 500 m off the target");
Equal(false, Lrmc2Policy.InfraredLockable(true, 500.1f, true), "an IR seeker does not lock a track more than 500 m off");
Equal(false, Lrmc2Policy.InfraredLockable(false, 0f, true), "an IR seeker does not lock a target with no IR signature");
Equal(false, Lrmc2Policy.InfraredLockable(true, 0f, false), "an IR seeker does not lock through terrain");
Equal("T", Lrmc2Policy.InfraredTarget("T", true, new[] { ("A", 100f, true) }), "the MMR-S3 follows the Scythe to a target it can lock");
Equal("B", Lrmc2Policy.InfraredTarget("T", false, new[] { ("A", 100f, false), ("C", 900f, true), ("B", 400f, true) }), "the MMR-S3 takes the nearest lockable hostile when it cannot lock the target");
Equal("T", Lrmc2Policy.InfraredTarget("T", false, new[] { ("A", 100f, false) }), "with nothing lockable the MMR-S3 stays on the target");
string Assigned(string designated, int rounds, params (string, float)[] others) => string.Join(",", Lrmc2Policy.AssignTargets(designated, others, rounds));
Equal("T,A", Assigned("T", 2, ("B", 2000f), ("A", 500f)), "the LRMC-2's second Scythe goes to the hostile nearest the carrier");
Equal("T,T", Assigned("T", 2), "with no other hostile both Scythes go to the carrier's target");
Equal("T,A", Assigned("T", 2, ("T", 100f), ("A", 500f), ("A", 500f)), "the target listed again, or a hostile listed twice, takes one slot");
Equal("T,A,B,T", Assigned("T", 4, ("B", 2000f), ("A", 500f)), "fewer targets than rounds go round robin");
Equal("T,A,B,C", Assigned("T", 4, ("C", 900f), ("A", 500f), ("B", 700f)), "four rounds with three other tracked hostiles go one to each, nearest first");
Equal("V1,V3,V2,V5", Assigned("V1", 4, ("V2", 3100f), ("V3", 2400f), ("V4", 5200f), ("V5", 3900f)), "the Trojan's four AGM-48s go to its target and the three nearest of four other tracked trucks");
Equal(true, Lrmc2Policy.InReleaseReach(8000f, 850f), "a target 8,045 m away across the ground is in release reach at any height");
Equal(false, Lrmc2Policy.InReleaseReach(8000f, 900f), "8,050 m across the ground is not");
Equal(true, Lrmc2Policy.SpreadsRounds("baanish_lrmc2") && !Lrmc2Policy.SpreadsRounds("baanish_lrmc2b") && !Lrmc2Policy.SpreadsRounds(null), "the Interloper spreads its rounds; the Assassin keeps both on its target");
Equal(true, Lrmc2Policy.RoundsCross(1f, -5f, -1f, 5f), "a right-bay round bound left and a left-bay round bound right cross");
Equal(false, Lrmc2Policy.RoundsCross(1f, 5f, -1f, -5f), "rounds bound for their own sides do not cross");
Equal(false, Lrmc2Policy.RoundsCross(1f, -5f, -1f, -5f), "two rounds bound for one side do not cross");
Equal("T,A,B,C", Assigned("T", 4, ("D", 4000f), ("B", 2000f), ("A", 500f), ("C", 3000f)), "LRMC-4G rounds go to its target, then the three hostiles nearest the carrier");
Equal("T,T,T,T", Assigned("T", 4), "a lone target takes every round");
Equal("T,A,B,C", Assigned("T", 4, ("A", 500f), ("A", 500f), ("T", 100f), ("B", 600f), ("C", 700f)), "a hostile listed twice, or the target listed again, takes one slot");
Equal(true, Lrmc2Policy.IsCarrier("baanish_lrmc4g") && Lrmc2Policy.IsCarrier("baanish_lrmc2") && !Lrmc2Policy.IsCarrier("baanish_karambit"), "both Interloper keys fly the carrier rules");
Equal(true, Lrmc2Policy.SpreadsRounds("baanish_lrmc4g"), "the LRMC-4G spreads its four AGM-48s");
Equal(true, Lrmc2Policy.IsCarrier("baanish_lrmc4s") && Lrmc2Policy.SpreadsRounds("baanish_lrmc4s"), "the LRMC-4S flies the carrier rules and spreads its four Karambits");
Equal(true, Lrmc2Policy.ReleasesInTandem("baanish_lrmc4s") && Lrmc2Policy.ReleasesInTandem("baanish_lrmc4g") && !Lrmc2Policy.ReleasesInTandem("baanish_lrmc2"), "the tandem-loaded carriers stagger their rounds; the Interloper does not");
Equal(9.81f * 5f / 300f, Lrmc2Policy.BodyRateLimit(10f, 5f, 300f), "LRMC-2 cruise: 5 g at 300 m/s holds pitch and yaw under 9.4 degrees per second");
Equal(10f * MathF.PI / 180f, Lrmc2Policy.BodyRateLimit(10f, 5f, 100f), "LRMC-2 at 100 m/s is held by its 10 degree per second turn rate");
var pusherExtension = ShoeExtensionKeys(Path.Combine(RepoRoot(), "unity/Assets/BaanishArmory/Lrmc2/Interloper.anim"));
float fullExtension = pusherExtension.Max(key => key.X);
Equal(Lrmc2Policy.PushersExtendedClipTime, pusherExtension.First(key => fullExtension - key.X < 1e-4f).Time, "rounds leave at the first Interloper clip key with the pushers fully extended");

static string Hung(string mount, string aircraft, int set) =>
    RazorPolicy.HangsInverted(mount, aircraft, set, out var shift) ? FormattableString.Invariant($"{shift.forward} forward, {shift.outboard} outboard") : "upright";
foreach (string mount in new[] { "baanish_lrmc2_single", "baanish_lrmc2b_single", "baanish_lrmc4g_single", "baanish_lrmc4s_single" })
{
    foreach ((string aircraft, int set) in new[] { ("Fighter1", 2), ("SmallFighter1", 3), ("EW1", 3), ("FastBomber1", 3), ("Aryx_F22E_StrikeRaptor", 9),
        ("Aryx_F16M_KingViper", 3), ("Aryx_CargoPlane1", 1), ("SuperBuccaneerS1A_Local", 1), ("A55BEvictor_Local", 4) })
        Equal("0.55 forward, 0 outboard", Hung(mount, aircraft, set), $"{mount} hangs upside down on {aircraft} set {set}");
    Equal("0.85 forward, 0 outboard", Hung(mount, "Multirole1", 4), $"{mount} clears the Ifrit's flap brake");
    Equal("0.55 forward, 0.02 outboard", Hung(mount, "Aryx_F22E_StrikeRaptor", 8), $"{mount} clears the F-22E's inner gear door");
    Equal("upright", Hung(mount, "Multirole1", 5), $"{mount} stays upright on a set that is not listed");
    Equal("upright", Hung(mount, "Darkreach", 1), $"{mount} stays upright on an aircraft that is not listed");
}
foreach (string mount in new[] { "baanish_praetor_lrmc2_16", "baanish_praetor_lrmc4g_16", "baanish_centurion_pack_armory_lrmc2_fwd",
    "baanish_centurion_pack_armory_lrmc4g_aft", "baanish_lrmc2_bay", "baanish_lrmc2_bayaft", "baanish_lrmc2_bayouter", "baanish_lrmc2_chimera", "baanish_karambit_4_external" })
    Equal("upright", Hung(mount, "Multirole1", 4), $"{mount} never hangs upside down");
Equal(0.064f, MathF.Round(RazorPolicy.HungHeight, 4), "a hung Razor's belly sits 60 mm below where its back would be");
Equal(-180f, RazorPolicy.PastUpright(0f), "a released Razor starts upside down");
Equal(-90f, MathF.Round(RazorPolicy.PastUpright(0.5f), 1), "and rolls at a steady 180 degrees per second until its wings open");
Equal(90f, MathF.Round(RazorPolicy.ModelRoll(0.5f, RazorPolicy.Side(3f)), 1), "on the right it turns back from +180 degrees, its top towards the right wingtip");
Equal(-90f, MathF.Round(RazorPolicy.ModelRoll(0.5f, RazorPolicy.Side(-3f)), 1), "on the left it mirrors that");
float[] roll = Enumerable.Range(0, 801).Select(i => RazorPolicy.PastUpright(i * 0.005f)).ToArray();
int peak = Array.IndexOf(roll, roll.Max());
Equal(1.00f, MathF.Round(Array.FindIndex(roll, a => a >= 0f) * 0.005f, 2), "Razor passes upright 1 s after the shove");
Equal(1.215f, MathF.Round(peak * 0.005f, 3), "Razor is furthest past upright just after 1.2 s");
Equal(21f, MathF.Round(roll[peak]), "Razor over-rotates by 21 degrees");
Equal(-2.3f, MathF.Round(roll.Skip(peak).Min(), 1), "then swings 2.3 degrees the other way");
Equal(true, Enumerable.Range(500, 300).All(i => MathF.Abs(roll[i]) < 0.1f), "and is level within 2.5 s");
const float StockC450Cost = 1.5f, StockScytheCost = 0.89f, StockAgm48Cost = 0.09f, StockMmrS3Cost = 0.36f, KarambitCost = 0.65f;
Equal(5.6f, MathF.Round(BaanishArmory.Editor.Lrmc2Stats.CarrierCost(StockC450Cost, KarambitCost, KarambitCost, KarambitCost, KarambitCost), 2), "the Saboteur costs two C450s and four Karambits ($5.60m)");
Equal(4.78f, MathF.Round(BaanishArmory.Editor.Lrmc2Stats.CarrierCost(StockC450Cost, StockScytheCost, StockScytheCost), 2), "the Interloper costs two C450s and two Scythes ($4.78m)");
Equal(3.36f, MathF.Round(BaanishArmory.Editor.Lrmc2Stats.CarrierCost(StockC450Cost, StockAgm48Cost, StockAgm48Cost, StockAgm48Cost, StockAgm48Cost), 2), "the Trojan costs two C450s and four AGM-48s ($3.36m)");
Equal(4.25f, MathF.Round(BaanishArmory.Editor.Lrmc2Stats.CarrierCost(StockC450Cost, StockScytheCost, StockMmrS3Cost), 2), "the Assassin costs two C450s, a Scythe and an MMR-S3 ($4.25m)");
Equal(180000f, BaanishArmory.Editor.Lrmc2Stats.CarrierRange(600f, 300f), "a carrier's 600 s burn at 300 m/s cruise shows as 180 km (97.2 nm)");
(float pierce, float yield) stockScythe = (400f, 19f), stockAgm48 = (1550f, 9f), stockMmrS3 = (400f, 11f);
Equal((800f, 38f), Lrmc2Policy.PayloadDamage(new[] { stockScythe, stockScythe }), "the Interloper's panel lists two Scythes' damage (AP 800, HE 38 kg)");
Equal((6200f, 36f), Lrmc2Policy.PayloadDamage(new[] { stockAgm48, stockAgm48, stockAgm48, stockAgm48 }), "the Trojan's panel lists four AGM-48s' damage (AP 6200, HE 36 kg)");
Equal((800f, 30f), Lrmc2Policy.PayloadDamage(new[] { stockScythe, stockMmrS3 }), "the Assassin's panel lists a Scythe's and an MMR-S3's damage (AP 800, HE 30 kg)");
Console.WriteLine($"PASS: {checks} Karambit and LRMC-2 profile, policy, seeker-envelope, target-selection, sticky-lock, jammer and bounded-turn model characterization checks.");

static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../.."));

// The pusher shoe's outward travel at each key of the Interloper clip, read from the Unity asset.
static List<(float Time, float X)> ShoeExtensionKeys(string clip)
{
    string[] lines = File.ReadAllLines(clip);
    int positions = Array.FindIndex(lines, line => line == "  m_PositionCurves:");
    int shoe = Array.FindIndex(lines, positions, line => line == "    path: PusherRFwd/PusherRFwdShoe");
    int start = Array.FindLastIndex(lines, shoe, line => line == "  - curve:");
    List<(float, float)> keys = new();
    for (int i = start; i < shoe; i++)
        if (lines[i].StartsWith("        time: "))
            keys.Add((float.Parse(lines[i][14..], System.Globalization.CultureInfo.InvariantCulture),
                float.Parse(lines[i + 1].Split("x: ")[1].Split(',')[0], System.Globalization.CultureInfo.InvariantCulture)));
    return keys;
}
