using System;
using System.Collections.Generic;

namespace Baanish.Karambit;

// Where a Razor (the LRMC carriers' airframe) hangs upside down, and how it rolls upright after release, free of game
// types so the tests can pin them. Distances are metres in the body's own frame: X right, Y up, Z forward from the tail.
internal static class RazorPolicy
{
    private const float BodyTop = 0.400f;
    private const float FoldedBottom = -0.276f;
    private const float AdapterHeight = 0.060f;

    // Upside down, a point at height y sits at HungHeight - y: the folded belly goes where the back was, less the adapter.
    public const float HungHeight = BodyTop + FoldedBottom - AdapterHeight;

    // The body's balance point, which the roll turns about: that of a solid body of this shape.
    public const float BalanceHeight = 0.029f;
    public const float BalanceForward = 2.26f;

    // How far the balance point of the hung body sits above that of the upright one.
    public const float HungBalanceRise = HungHeight - 2f * BalanceHeight;

    // How far the seat moves from its upright place. The missile spawns where the seat is, so the seat takes up the
    // difference between where the mount and the flying missile draw the model.
    public static (float up, float forward) HungSeatMove((float up, float forward) mounted, (float up, float forward) flying) =>
        (mounted.up - flying.up + HungBalanceRise, mounted.forward - flying.forward);

    // How far the model sits above its place in the flying missile while upside down about the balance point.
    public const float HungModelRise = 2f * BalanceHeight;

    // One shove from the pylon gives the carrier its drop, its outward speed (m/s) and its roll (degrees per second).
    public const float DropSpeed = 1.45f;
    public const float OutwardSpeed = 0.75f;
    private const float RollRate = 180f;

    // The carrier passes upright here (s after the shove). Until then its steering is off and its fins count as folded.
    public const float UprightTime = 1f;

    // The wings leave their pocket at UnfoldStart in the clip, and swing out from WingSwingStart to WingSwingEnd.
    public const float UnfoldStart = 0.84f;
    public const float UnfoldEnd = 3f;
    private const float WingSwingStart = 1f;
    private const float WingSwingEnd = 2.5f;

    public const float FlipUnfoldDelay = 0.72f;
    public const float FlipUnfoldSpeed = 2f;
    public const float UprightUnfoldDelay = 0.6f;

    // The opening wings brake the roll and level the carrier. Both gains were picked for the look, not worked out from
    // the wing area.
    private const float LevellingGain = 80f;
    private const float DampingGain = 10f;
    private const float RollStep = 0.005f;
    public const float RollEnd = 4f;
    private static readonly float[] Roll = SimulateRoll();

    private static readonly string[] HungMounts =
    {
        "baanish_lrmc2_single", "baanish_lrmc2b_single", "baanish_lrmc4g_single", "baanish_lrmc4s_single",
    };

    // Metres forward of the mount's own station, and outboard. The Ifrit needs more to clear its flap brake, and the
    // F-22E's inner pylon moves outboard to clear the open main gear door.
    private static readonly Dictionary<(string aircraft, int set), (float forward, float outboard)> HungPylons = new()
    {
        [("Multirole1", 4)] = (0.85f, 0f),
        [("Fighter1", 2)] = (0.55f, 0f),
        [("SmallFighter1", 3)] = (0.55f, 0f),
        [("EW1", 3)] = (0.55f, 0f),
        [("FastBomber1", 3)] = (0.55f, 0f),
        [("Aryx_F22E_StrikeRaptor", 8)] = (0.55f, 0.02f),
        [("Aryx_F22E_StrikeRaptor", 9)] = (0.55f, 0f),
        [("Aryx_F16M_KingViper", 3)] = (0.55f, 0f),
        [("Aryx_CargoPlane1", 1)] = (0.55f, 0f),
        [("SuperBuccaneerS1A_Local", 1)] = (0.55f, 0f),
        [("A55BEvictor_Local", 4)] = (0.55f, 0f),
    };

    // An aircraft mod hangs a Razor upside down on its own hardpoint with a child of this name: its local z is the shift
    // forward and its local x the shift outboard, positive outward on both sides.
    public const string HangMarker = "ArmoryRazorHang";

    // Any other mount or hardpoint, such as a bay or another mod's rack, carries and launches it upright.
    public static bool HangsInverted(string? mountKey, string? aircraftKey, int set, (float forward, float outboard)? marker, out (float forward, float outboard) shift)
    {
        shift = default;
        if (Array.IndexOf(HungMounts, mountKey) < 0)
            return false;
        if (aircraftKey != null && HungPylons.TryGetValue((aircraftKey, set), out shift))
            return true;
        shift = marker ?? default;
        return marker != null;
    }

    // 1 on the aircraft's right, -1 on its left.
    public static float Side(float right) => right >= 0f ? 1f : -1f;

    // The side a missile left from: its offset from the aircraft, sent by the server, against the aircraft's right wing. A
    // joined player's game can empty the other pylon, so the emptied seat does not tell.
    public static float LaunchSide((float x, float y, float z) offset, (float x, float y, float z) right) =>
        Side(offset.x * right.x + offset.y * right.y + offset.z * right.z);

    // Degrees about the body's forward axis, t seconds after the shove. The side that is uppermost while
    // it hangs, the belly, turns outward, towards the wingtip.
    public static float ModelRoll(float t, float side) => -side * PastUpright(t);

    // -180 upside down, 0 upright, positive past it.
    public static float PastUpright(float t)
    {
        float at = Math.Max(t, 0f) / RollStep;
        int i = (int)at;
        return t >= RollEnd || i + 1 >= Roll.Length ? 0f : Roll[i] + (Roll[i + 1] - Roll[i]) * (at - i);
    }

    // Worked out once in fixed steps, so every player's game draws the same roll whatever its frame rate.
    private static float[] SimulateRoll()
    {
        float[] roll = new float[(int)Math.Round(RollEnd / RollStep) + 1];
        float past = -180f, rate = RollRate;
        for (int i = 0; i < roll.Length; i++)
        {
            roll[i] = past;
            float wings = WingsOpen(i * RollStep);
            rate -= wings * (LevellingGain * Math.Clamp(past, -45f, 45f) + DampingGain * rate) * RollStep;
            past += rate * RollStep;
        }
        return roll;
    }

    // The share of the wings' swing done t seconds after the shove.
    private static float WingsOpen(float t)
    {
        float clip = UnfoldStart + (t - FlipUnfoldDelay) * FlipUnfoldSpeed;
        float x = Math.Clamp((clip - WingSwingStart) / (WingSwingEnd - WingSwingStart), 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
