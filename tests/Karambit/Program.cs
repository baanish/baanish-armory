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

Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 0f, 0f, 350f), "sea-level ground profile");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 304.799f, 0f, 350f), "missile below 1000 ft AGL remains ground");
Equal(GuidanceProfile.HighAltitude, KarambitPolicy.SelectProfile(false, false, false, 304.8f, 0f, 350f), "1000 ft AGL itself uses air");
Equal(GuidanceProfile.Aircraft, KarambitPolicy.SelectProfile(true, false, false, 10f, 0f, 200f), "low aircraft always uses intercept lead");
Equal(GuidanceProfile.AntiAirMissile, KarambitPolicy.SelectProfile(false, true, false, 10f, 0f, 500f), "low incoming SAM uses air even while level");
Equal(GuidanceProfile.BallisticMissile, KarambitPolicy.SelectProfile(false, false, true, 10f, -1000f, 1200f), "terminal ballistic missile remains air below 1000 ft");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, float.NaN, 0f, 350f), "unknown AGL keeps air lead");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, float.PositiveInfinity, 0f, 350f), "infinite AGL keeps air lead");
Equal(GuidanceProfile.UnknownAltitude, KarambitPolicy.SelectProfile(false, false, false, -1f, 0f, 350f), "invalid negative AGL keeps air lead");
float climbBoundarySpeed = 5f / MathF.Sin(5f * MathF.PI / 180f);
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 10f, 4.999f, 50f), "steep climb below 5 m/s is terrain correction");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 10f, 5f, climbBoundarySpeed + 0.001f), "5 m/s climb below 5 degrees stays ground");
Equal(GuidanceProfile.Lofting, KarambitPolicy.SelectProfile(false, false, false, 10f, 5f, climbBoundarySpeed - 0.001f), "5 m/s climb above 5 degrees uses air");
Equal(GuidanceProfile.Lofting, KarambitPolicy.SelectProfile(false, false, false, 100f, 100f, 500f), "lofting surface missile below 1000 ft uses air");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, -100f, 500f), "descending surface missile below 1000 ft returns to ground");
Equal(GuidanceProfile.Ground, KarambitPolicy.SelectProfile(false, false, false, 100f, 100f, 0f), "stationary speed does not assert a loft");

Equal(3.048f, KarambitPolicy.CruiseAltitude(0f, 12f), "10 ft cruise floor stays below 12 m sea-skimmer");
Equal(580f, KarambitPolicy.CruiseAltitude(300f, 600f), "ground-profile cruise stays below a low-AGL missile over high terrain");
Equal(3.048f, KarambitPolicy.CruiseAltitude(-50f, 12f), "10 ft sea floor");
Equal(103.048f, KarambitPolicy.CruiseAltitude(100f, 8f), "terrain clearance overrides low target cue");
Equal(600f, KarambitPolicy.TerrainLookAhead(10f, 10000f), "terrain scan keeps stock minimum 100 m/s and six seconds");
Equal(6000f, KarambitPolicy.TerrainLookAhead(1000f, 10000f), "terrain scan reaches six seconds ahead at cruise speed");
Equal(2000f, KarambitPolicy.TerrainLookAhead(1000f, 2000f), "terrain scan stops at the target instead of climbing for terrain behind it");
Equal(5f, KarambitPolicy.LaunchAngleDegrees, "mount launch angle is five degrees nose-down relative to aircraft");
Equal(-0.1f, KarambitPolicy.CruiseTrim(0f, -2f, 0f, 0.2f), "steady altitude bias trims the cruise aimpoint");
Equal(-2f, KarambitPolicy.CruiseTrim(-1.99f, -2f, 0f, 0.2f), "cruise trim is bounded to avoid windup");
Equal(0f, KarambitPolicy.CruiseTrim(0f, -50f, 0f, 0.2f), "initial descent does not accumulate altitude trim");
Equal(0f, KarambitPolicy.CruiseTrim(0f, -2f, -50f, 0.2f), "fast leveling does not accumulate altitude trim");

Equal(true, KarambitPolicy.InSeekerEnvelope(-60f, -10f, 60f), "seeker lower-left corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(60f, -10f, 60f), "seeker lower-right corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(-60f, 60f, 60f), "seeker upper-left corner is inclusive");
Equal(true, KarambitPolicy.InSeekerEnvelope(60f, 60f, 60f), "seeker upper-right corner is inclusive");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, -10.001f, 60f), "seeker rejects below shallow downward coverage");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 60.001f, 60f), "seeker rejects above upward coverage");
Equal(false, KarambitPolicy.InSeekerEnvelope(-60.001f, 0f, 60f), "seeker rejects beyond left azimuth boundary");
Equal(false, KarambitPolicy.InSeekerEnvelope(60.001f, 0f, 60f), "seeker rejects beyond right azimuth boundary");
Equal(false, KarambitPolicy.InSeekerEnvelope(0f, 0f, float.PositiveInfinity), "seeker rejects positive infinite azimuth limit");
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
Equal(17u, KarambitPolicy.PickCandidate([new(19, true, true, 1f, 1f), new(17, true, true, 1f, 1f)], 0.5f), "saturated return tie uses stable target id");
Equal(10u, KarambitPolicy.PickCandidate(candidates, 0.5f, 10), "detectable designation outranks stronger greedy return");
Equal(10u, KarambitPolicy.PickCandidate([candidates[1], candidates[0]], 0.5f, 10), "designation outranks a stronger return encountered first");
Equal(11u, KarambitPolicy.PickCandidate([new(0, true, true, 100f, 2f), candidates[1]], 0.5f, 0), "invalid designation falls back to strongest eligible return");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, 2f, alive: false), candidates[1]], 0.5f, 10), "dead designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, 0.5f), candidates[1]], 0.5f, 10), "undetectable designation falls back");
Equal(11u, KarambitPolicy.PickCandidate([new(10, true, true, 100f, float.NaN), candidates[1]], 0.5f, 10), "nonfinite designation return falls back");
Equal(true, KarambitPolicy.KeepLock(true, 4f), "sticky lock held for exact four seconds");
Equal(false, KarambitPolicy.KeepLock(true, 4.001f), "lost lock permits reacquisition");
Equal(false, KarambitPolicy.KeepLock(false, 0f), "disabled or friendly target drops immediately");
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
Equal(true, Lrmc2Policy.WarningAllowed(24140f), "LRMC-2 inside 15 miles warns");
Equal(false, Lrmc2Policy.WarningAllowed(24141f), "LRMC-2 beyond 15 miles stays silent");
Equal(true, Lrmc2Policy.TrackPing(12000f), "LRMC-2 pings as targeting (red) inside 12 km");
Equal(false, Lrmc2Policy.TrackPing(12001f), "LRMC-2 pings as detecting (yellow) beyond 12 km");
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
Equal(true, Lrmc2Policy.IsCarrier("baanish_lrmc2b") && Lrmc2Policy.IsCarrier("baanish_lrmc2") && Lrmc2Policy.IsCarrier("baanish_lrmc4g") && !Lrmc2Policy.IsCarrier("baanish_karambit") && !Lrmc2Policy.IsCarrier(null), "the Interloper, Assassin and Trojan keys fly the carrier rules");
Equal(true, Lrmc2Policy.InfraredLockable(true, 500f, true), "an IR seeker locks a track 500 m off the target");
Equal(false, Lrmc2Policy.InfraredLockable(true, 500.1f, true), "an IR seeker does not lock a track more than 500 m off");
Equal(false, Lrmc2Policy.InfraredLockable(false, 0f, true), "an IR seeker does not lock a target with no IR signature");
Equal(false, Lrmc2Policy.InfraredLockable(true, 0f, false), "an IR seeker does not lock through terrain");
Equal("T", Lrmc2Policy.InfraredTarget("T", true, new[] { ("A", 100f, true) }), "the MMR-S3 follows the Scythe to a target it can lock");
Equal("B", Lrmc2Policy.InfraredTarget("T", false, new[] { ("A", 100f, false), ("C", 900f, true), ("B", 400f, true) }), "the MMR-S3 takes the nearest lockable hostile when it cannot lock the target");
Equal("T", Lrmc2Policy.InfraredTarget("T", false, new[] { ("A", 100f, false) }), "with nothing lockable the MMR-S3 stays on the target");
string Assigned(string designated, int rounds, params (string, float)[] others) => string.Join(",", Lrmc2Policy.AssignTargets(designated, others, rounds));
Equal("T,T", Assigned("T", 2), "with no other hostile both Scythes go to the carrier's target");
Equal("T,A,B,T", Assigned("T", 4, ("B", 2000f), ("A", 500f)), "fewer targets than rounds go round robin");
Equal(true, Lrmc2Policy.InReleaseReach(8000f, 850f), "a target 8,045 m away across the ground is in release reach at any height");
Equal(false, Lrmc2Policy.InReleaseReach(8000f, 900f), "8,050 m across the ground is not");
Equal(true, Lrmc2Policy.SpreadsRounds("baanish_lrmc2") && !Lrmc2Policy.SpreadsRounds("baanish_lrmc2b") && !Lrmc2Policy.SpreadsRounds(null), "the Interloper spreads its rounds; the Assassin keeps both on its target");
Equal(true, Lrmc2Policy.RoundsCross(1f, -5f, -1f, 5f), "a right-bay round bound left and a left-bay round bound right cross");
Equal(false, Lrmc2Policy.RoundsCross(1f, 5f, -1f, -5f), "rounds bound for their own sides do not cross");
Equal(false, Lrmc2Policy.RoundsCross(1f, -5f, -1f, -5f), "two rounds bound for one side do not cross");
Equal("T,A,B,C", Assigned("T", 4, ("D", 4000f), ("B", 2000f), ("A", 500f), ("C", 3000f)), "LRMC-4G rounds go to its target, then the three hostiles nearest the carrier");
string Replaced(string picks, int deadRound, params (string, float)[] live)
{
    string[] targets = picks.Split(',');
    return Lrmc2Policy.ReplaceDeadTarget(targets, deadRound, live) ? string.Join(",", targets) : "none";
}
Equal("T,D,B,C", Replaced("T,A,B,C", 1, ("T", 100f), ("B", 200f), ("C", 300f), ("E", 900f), ("D", 800f)), "a target that dies while the bay opens gives way to the nearest hostile no other round has");
Equal("B,A,B,B", Replaced("T,A,B,T", 0, ("A", 500f), ("B", 200f)), "with no spare hostile its rounds go to the nearest live one");
Equal("A,A", Replaced("T,T", 0, ("A", 500f), ("B", 900f)), "both LRMC-2B rounds move to the same new target");
Equal("none", Replaced("T,T,T,T", 0), "with nothing left alive no round is released");
Equal("T,A,B,C", Assigned("T", 4, ("A", 500f), ("A", 500f), ("T", 100f), ("B", 600f), ("C", 700f)), "a hostile listed twice, or the target listed again, takes one slot");
Equal(true, Lrmc2Policy.SpreadsRounds("baanish_lrmc4g"), "the LRMC-4G spreads its four AGM-48s");
Equal(true, Lrmc2Policy.IsCarrier("baanish_lrmc4s") && Lrmc2Policy.SpreadsRounds("baanish_lrmc4s"), "the LRMC-4S flies the carrier rules and spreads its four Karambits");
Equal(true, Lrmc2Policy.ReleasesInTandem("baanish_lrmc4s") && Lrmc2Policy.ReleasesInTandem("baanish_lrmc4g") && !Lrmc2Policy.ReleasesInTandem("baanish_lrmc2"), "the tandem-loaded carriers stagger their rounds; the Interloper does not");
Equal(9.81f * 5f / 300f, Lrmc2Policy.BodyRateLimit(10f, 5f, 300f), "LRMC-2 cruise: 5 g at 300 m/s holds pitch and yaw under 9.4 degrees per second");
Equal(10f * MathF.PI / 180f, Lrmc2Policy.BodyRateLimit(10f, 5f, 100f), "LRMC-2 at 100 m/s is held by its 10 degree per second turn rate");
string[] interloper = File.ReadAllLines(Path.Combine(RepoRoot(), "unity/Assets/BaanishArmory/Lrmc2/Interloper.anim"));
var pusherExtension = ClipKeysX(interloper, "Position", "ShoesR");
float fullExtension = pusherExtension.Max(key => key.X);
Equal(Lrmc2Policy.PushersExtendedClipTime, pusherExtension.First(key => fullExtension - key.X < 1e-4f).Time, "rounds leave at the first Interloper clip key with the pushers fully extended");
foreach (string side in new[] { "R", "L" })
{
    var shoe = ClipKeysX(interloper, "Position", "Shoes" + side);
    float[] times = Enumerable.Range(0, 961).Select(i => i * 0.01f).ToArray();
    foreach (string arm in new[] { "Aft", "Fwd" })
    {
        float[][] stages = Enumerable.Range(0, 3).Select(k => ClipKeysX(interloper, "Scale", $"Stage{k}{arm}{side}")).Select(keys => times.Select(t => At(keys, t)).ToArray()).ToArray();
        float[] gaps = times.Select((t, i) => stages[2][i] - MathF.Abs(At(shoe, t))).ToArray();
        Equal(true, gaps.Max() - gaps.Min() < 1e-4f, $"the {arm} {side} pusher arm ends on its shoe through the whole push and pull-back, between keys too");
        Equal(true, stages[2].Max() - stages[2].Min() > 0.6f && times.Select((_, i) => MathF.Abs(stages[0][i] * 3f - stages[2][i]) + MathF.Abs(stages[1][i] * 1.5f - stages[2][i])).Max() < 2e-4f,
            $"the {arm} {side} pusher arm's three stages share the reach equally");
        float outward = side == "R" ? 1f : -1f;
        (float X, float Y, float Z) shoeRest = PartPosition("Shoes" + side);
        foreach (string level in new[] { "", "_LOD1", "_LOD2" })
            foreach (float t in new[] { 4.9f, 5.3f, Lrmc2Policy.PushersExtendedClipTime, 6.7f })
            {
                float shoeInner = At(shoe, t) * outward - PartEnd("Shoes" + side + level, 1f), shoeOuter = At(shoe, t) * outward + PartEnd("Shoes" + side + level, 1f);
                for (int k = 0; k < 3; k++)
                {
                    string stage = $"Stage{k}{arm}{side}";
                    (float X, float Y, float Z) root = PartPosition(stage);
                    float length = At(ClipKeysX(interloper, "Scale", stage), t);
                    float start = (root.X + length * PartEnd(stage + level, -outward)) * outward, end = (root.X + length * PartEnd(stage + level, outward)) * outward;
                    Equal((0.011f, shoeRest.Y, MathF.Round(shoeRest.Z + (arm == "Aft" ? -0.925f : 0.925f), 3)), (MathF.Round(start, 3), root.Y, MathF.Round(root.Z, 3)),
                        $"{stage}{level} starts on the keel, in line with its shoe, at {t} s");
                    Equal(true, end > start + 0.01f && (k < 2 ? end < shoeOuter : end > shoeInner - 1e-3f && end < shoeOuter + 1e-3f), $"{stage}{level} runs towards its shoe{(k < 2 ? "" : " and ends on it")} at {t} s");
                }
            }
    }
}
foreach (string door in new[] { "BayDoorRUpper", "BayDoorRLower", "BayDoorLUpper", "BayDoorLLower" })
{
    string[] clip = File.ReadAllLines(Path.Combine(RepoRoot(), "unity/Assets/BaanishArmory/Lrmc2/Interloper.anim"));
    int path = Array.FindIndex(clip, line => line == "    path: " + door);
    string[] keys = clip[Array.FindLastIndex(clip, path, line => line == "  - curve:")..path];
    string[] Field(string name) => keys.Where(line => line.StartsWith($"        {name}: ")).Select(line => line[(10 + name.Length)..]).ToArray();
    string[] pose = Field("value");
    Equal(true, float.Parse(Field("time")[1], System.Globalization.CultureInfo.InvariantCulture) >= 3.4f && pose[0] == pose[1] && pose[0] == pose[^1] &&
        new[] { Field("outSlope")[0], Field("inSlope")[1] }.All(slope => slope == "{x: 0, y: 0, z: 0, w: 0}"),
        $"{door} holds shut until the release opens it, and shuts fully after");
}
foreach ((string key, float cost, string name) in new[] { ("baanish_lrmc2", 5f, "Interloper"), ("baanish_lrmc2b", 4.75f, "Assassin"), ("baanish_lrmc4g", 4f, "Trojan"), ("baanish_lrmc4s", 6f, "Saboteur") })
{
    string definition = Path.Combine(RepoRoot(), "unity/Assets/Blueprinter/Mods/baanish-armory/lrmc", key + "_definition.asset");
    Equal(cost, AssetValue(definition, "value"), $"the {name} costs {cost} million dollars");
    Equal(0.01f, AssetValue(definition, "radarSize"), $"the {name} has a radar cross-section of 0.010");
}

Equal("8", string.Join(",", BaanishArmory.Editor.ModdedAircraftMounts.For("baanish_karambit_2_external").Single(h => h.aircraft == "qs46").sets),
    "the QS-46 Vandal carries a two-round Karambit rack on each wing root pylon");

static string Hung(string mount, string aircraft, int set, (float, float)? marker = null) =>
    RazorPolicy.HangsInverted(mount, aircraft, set, marker, out var shift) ? FormattableString.Invariant($"{shift.forward} forward, {shift.outboard} outboard") : "upright";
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
foreach (string key in new[] { "baanish_lrmc2", "baanish_lrmc2b", "baanish_lrmc4g", "baanish_lrmc4s" })
{
    // RazorHang.Hang places the hung model, and RazorFlip.Draw the first pose of the missile that spawns at the seat.
    (float mountedY, float mountedZ) = ModelPosition(key + "_single.prefab");
    (float flyingY, float flyingZ) = ModelPosition(key + ".prefab");
    (float seatY, float seatZ) = RazorPolicy.HungSeatMove((mountedY, mountedZ), (flyingY, flyingZ));
    float hungY = seatY + flyingY + RazorPolicy.HungModelRise, hungZ = seatZ + flyingZ;
    float firstY = seatY + flyingY + RazorPolicy.BalanceHeight * (1f - MathF.Cos(RazorPolicy.ModelRoll(0f, 1f) * MathF.PI / 180f));
    Equal(MathF.Round(hungY, 4), MathF.Round(firstY, 4), $"{key} is drawn at the same height on the pylon and in its first flight pose");
    Equal(MathF.Round(mountedY + RazorPolicy.HungHeight, 4), MathF.Round(hungY, 4), $"{key} hangs 60 mm below its upright place");
    Equal(MathF.Round(mountedZ, 4), MathF.Round(hungZ, 4), $"{key} hangs at its mount's own distance forward");
}
Equal(-180f, RazorPolicy.PastUpright(0f), "a released Razor starts upside down");
Equal(-90f, MathF.Round(RazorPolicy.PastUpright(0.5f), 1), "and rolls at a steady 180 degrees per second until its wings open");
Equal(90f, MathF.Round(RazorPolicy.ModelRoll(0.5f, RazorPolicy.Side(3f)), 1), "on the right it turns back from +180 degrees, its belly, uppermost while it hangs, towards the right wingtip");
Equal(-90f, MathF.Round(RazorPolicy.ModelRoll(0.5f, RazorPolicy.Side(-3f)), 1), "on the left it mirrors that");
Equal((1f, -1f), (RazorPolicy.LaunchSide((9f, -1f, -3f), (0f, 0f, -1f)), RazorPolicy.LaunchSide((9f, -1f, 3f), (0f, 0f, -1f))), "a Razor's side comes from where it left an aircraft flying east: right to the south, left to the north");
float[] roll = Enumerable.Range(0, 801).Select(i => RazorPolicy.PastUpright(i * 0.005f)).ToArray();
int peak = Array.IndexOf(roll, roll.Max());
Equal(1.00f, MathF.Round(Array.FindIndex(roll, a => a >= 0f) * 0.005f, 2), "Razor passes upright 1 s after the shove");
Equal(1.215f, MathF.Round(peak * 0.005f, 3), "Razor is furthest past upright just after 1.2 s");
Equal(21f, MathF.Round(roll[peak]), "Razor over-rotates by 21 degrees");
Equal(-2.3f, MathF.Round(roll.Skip(peak).Min(), 1), "then swings 2.3 degrees the other way");
Equal(true, Enumerable.Range(500, 300).All(i => MathF.Abs(roll[i]) < 0.1f), "and is level within 2.5 s");
Equal(180000f, BaanishArmory.Editor.Lrmc2Stats.CarrierRange(600f, 300f), "a carrier's 600 s burn at 300 m/s cruise shows as 180 km (97.2 nm)");
(float pierce, float yield) stockScythe = (400f, 19f), stockAgm48 = (1550f, 9f), stockMmrS3 = (400f, 11f);
Equal((6200f, 36f), Lrmc2Policy.PayloadDamage(new[] { stockAgm48, stockAgm48, stockAgm48, stockAgm48 }), "the Trojan's panel lists four AGM-48s' damage (AP 6200, HE 36 kg)");
Equal((800f, 30f), Lrmc2Policy.PayloadDamage(new[] { stockScythe, stockMmrS3 }), "the Assassin's panel lists a Scythe's and an MMR-S3's damage (AP 800, HE 30 kg)");
Console.WriteLine($"PASS: {checks} Karambit and LRMC-2 profile, policy, seeker-envelope, target-selection, sticky-lock, jammer and bounded-turn model characterization checks.");

static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../.."));

static float AssetValue(string asset, string field) => float.Parse(File.ReadLines(asset).Single(line => line.StartsWith("  " + field + ": "))[(field.Length + 4)..],
    System.Globalization.CultureInfo.InvariantCulture);

// Height and distance forward of the carrier model from its prefab's root object, in metres, read from the Unity asset.
Equal(("0.4 forward, 0.03 outboard", "0.85 forward, 0 outboard", "upright"),
    (Hung("baanish_lrmc2_single", "AnotherMod", 1, (0.4f, 0.03f)), Hung("baanish_lrmc2_single", "Multirole1", 4, (0.4f, 0.03f)), Hung("baanish_lrmc2_bay", "AnotherMod", 1, (0.4f, 0.03f))),
    "a hardpoint's marker hangs a single LRMC upside down with its own shift, but never moves a listed pylon or turns a bay mount");
static (float Y, float Z) ModelPosition(string prefab)
{
    string text = File.ReadAllText(Path.Combine(RepoRoot(), "unity/Assets/Blueprinter/Mods/baanish-armory/lrmc", prefab)).Replace("\r", "");
    float Number(string value) => float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    float Placed(string axis) => Number(System.Text.RegularExpressions.Regex.Matches(text, $@"propertyPath: m_LocalPosition\.{axis}\n\s+value: (\S+)").Single().Groups[1].Value);
    var scale = System.Text.RegularExpressions.Regex.Matches(text, @"m_LocalScale: \{x: \S+, y: (\S+), z: (\S+)\}(?:(?!\n---)[\s\S])*?m_Father: \{fileID: 0\}").Single();
    return (Placed("y") * Number(scale.Groups[1].Value), Placed("z") * Number(scale.Groups[2].Value));
}

// A part's position or scale along X at each key of a clip, and the slopes either side, read from the Unity asset.
static List<(float Time, float X, float In, float Out)> ClipKeysX(string[] lines, string kind, string part)
{
    int end = Array.IndexOf(lines, "    path: " + part, Array.IndexOf(lines, $"  m_{kind}Curves:"));
    int start = Array.FindLastIndex(lines, end, line => line == "  - curve:");
    float X(int line) => float.Parse(lines[line].Split("x: ")[1].Split(',')[0], System.Globalization.CultureInfo.InvariantCulture);
    List<(float, float, float, float)> keys = new();
    for (int i = start; i < end; i++)
        if (lines[i].StartsWith("        time: "))
            keys.Add((float.Parse(lines[i][14..], System.Globalization.CultureInfo.InvariantCulture), X(i + 1), X(i + 2), X(i + 3)));
    return keys;
}

// Where a part rests in the Interloper prefab, which holds for any channel its clip has no curve for.
static (float X, float Y, float Z) PartPosition(string part)
{
    string prefab = File.ReadAllText(Path.Combine(RepoRoot(), "unity/Assets/BaanishArmory/Lrmc2/baanish_lrmc2_interloper.prefab")).Replace("\r", "");
    string id = System.Text.RegularExpressions.Regex.Match(prefab, $@"--- !u!1 &(-?\d+)\n(?:(?!\n---)[\s\S])*?\n  m_Name: {part}\n").Groups[1].Value;
    var at = System.Text.RegularExpressions.Regex.Match(prefab, $@"\nTransform:\n(?:(?!\n---)[\s\S])*?m_GameObject: \{{fileID: {id}\}}(?:(?!\n---)[\s\S])*?m_LocalPosition: \{{x: (\S+), y: (\S+), z: (\S+)\}}");
    float Axis(int group) => float.Parse(at.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture);
    return (Axis(1), Axis(2), Axis(3));
}

// How far a part's mesh reaches along X from its own origin, on the given side.
static float PartEnd(string part, float side)
{
    string meshes = File.ReadAllText(Path.Combine(RepoRoot(), "unity/Assets/BaanishArmory/Lrmc2/baanish_lrmc2_interloper_mesh.asset")).Replace("\r", "");
    int mesh = meshes.IndexOf($"  m_Name: baanish_lrmc2_{part}\n");
    var bounds = System.Text.RegularExpressions.Regex.Match(meshes[meshes.IndexOf("\n  m_LocalAABB:", mesh)..], @"m_Center: \{x: ([^,]+),.*\n\s+m_Extent: \{x: ([^,]+),");
    return float.Parse(bounds.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + side * float.Parse(bounds.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
}

// The value Unity plays at time t: a cubic between the two keys around it.
static float At(List<(float Time, float X, float In, float Out)> keys, float t)
{
    int next = keys.FindIndex(key => key.Time > t);
    if (next <= 0)
        return next == 0 ? keys[0].X : keys[^1].X;
    var (a, b) = (keys[next - 1], keys[next]);
    float span = b.Time - a.Time, u = (t - a.Time) / span, v = 1f - u;
    return v * v * ((1f + 2f * u) * a.X + u * span * a.Out) + u * u * ((1f + 2f * v) * b.X - v * span * b.In);
}
