using System.Collections.Generic;
using HarmonyLib;

namespace Baanish.Karambit;

// The game AI weighs a station's worth against a target by the weapon's effectiveness times the carrying aircraft's own
// role, and a Darkreach's role has no anti-air at all, so it never picks an aircraft for anything in its bays. An LRMC-2
// is an air-to-air weapon whatever carries it, so its worth comes from its own effectiveness alone. The AI only shoots one
// at a target inside the carrier's reach.
[HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.CalcOpportunityThreat))]
internal static class Lrmc2Targeting
{
    private static void Postfix(ref OpportunityThreat __result, WeaponStation __instance, UnitDefinition definition)
    {
        if (!IsLrmc2(__instance.WeaponInfo))
            return;
        __result = new OpportunityThreat(definition.GetOpportunity(__instance.WeaponInfo.effectiveness), __result.threat);
    }

    [HarmonyPatch(typeof(AIPilotCombatModes), "UseMissiles")]
    private static class LaunchRange
    {
        private static bool Prefix(bool checkMode, float ___targetDist, WeaponInfo ___currentWeaponInfo) =>
            checkMode || !IsLrmc2(___currentWeaponInfo) || ___targetDist <= Lrmc2Policy.AiLaunchRange;
    }

    // A salvo also takes hostiles bunched around the aimed target, each held to the same reach.
    [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.LookForMissileTargets))]
    private static class SalvoRange
    {
        private static void Postfix(ref int __result, Aircraft aircraft, WeaponStation weaponStation, List<Unit> outTargets)
        {
            if (!IsLrmc2(weaponStation.WeaponInfo))
                return;
            outTargets.RemoveAll(unit => !aircraft.NetworkHQ.TryGetKnownPosition(unit, out var known) ||
                FastMath.Distance(aircraft.GlobalPosition(), known) > Lrmc2Policy.AiLaunchRange);
            if (outTargets.Count == 0)
                __result = 0;
        }
    }

    private static bool IsLrmc2(WeaponInfo info) =>
        info?.weaponPrefab != null && info.weaponPrefab.GetComponent<Missile>()?.definition?.jsonKey == Lrmc2Policy.MissileKey;
}
