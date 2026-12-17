using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.SavedMission;

namespace Baanish.Karambit;

// AI aircraft with StandardLoadouts only ever spawn with one of those presets, so Armory mounts on these airframes stay
// unused by the AI unless a preset carries them. Each Armory preset copies a stock preset and swaps the listed
// hardpoint sets to Armory mounts; the stock presets stay in the pool, which the game picks from uniformly.
// The VL-49 Tarantula also spawns from presets but has no Armory mount, so it gets none.
internal static class ArmoryAiPresets
{
    public static ManualLogSource? Log;

    private sealed class Preset
    {
        public readonly string Aircraft, Name, StockPreset;
        public readonly (int Set, string Mount)[] Swaps;

        public Preset(string aircraft, string name, string stockPreset, (int Set, string Mount)[] swaps)
        {
            Aircraft = aircraft;
            Name = name;
            StockPreset = stockPreset;
            Swaps = swaps;
        }
    }

    private static readonly Preset[] Presets =
    {
        new("CAS1", "Lance Rockets", "Kingpins", new[] { (2, "baanish_agk4_lance_4pod"), (3, "baanish_agk4_lance_4pod") }),
        new("UtilityHelo1", "Lance Gunship", "Gunship", new[] { (0, "baanish_agk4_lance_4pod"), (1, "baanish_agk4_lance_4pod") }),
        new("VTOLTrainer1", "Lance Strike", "Vanilla", new[] { (0, "baanish_agk4_lance_4pod") }),
        new("FastBomber1", "Trojan SEAD", "SEAD", new[] { (3, "baanish_lrmc4g_single") }),
        new("FastBomber1", "Interloper Truck", "Missile Truck", new[] { (3, "baanish_lrmc2_single") }),
        new("Darkreach", "Trojan Carriers", "Cruise Missiles", new[] { (1, "baanish_lrmc4g_bayaft"), (2, "baanish_lrmc4g_bay"), (3, "baanish_lrmc4g_bayouter") }),
    };

    [HarmonyPatch(typeof(AircraftParameters), nameof(AircraftParameters.GetRandomStandardLoadout))]
    private static class AddPresetsPatch
    {
        private static void Prefix(AircraftParameters __instance, AircraftDefinition definition)
        {
            if (__instance.StandardLoadouts == null)
                return;
            foreach (Preset preset in Presets)
            {
                if (preset.Aircraft != definition.jsonKey || __instance.StandardLoadouts.Any(loadout => loadout.Name == preset.Name))
                    continue;
                StandardLoadout? added = Build(preset, __instance.StandardLoadouts, definition.unitPrefab.GetComponent<Aircraft>().weaponManager, out string problem);
                if (added == null)
                {
                    Log?.LogWarning($"AI preset {preset.Name} not added to {preset.Aircraft}: {problem}");
                    continue;
                }
                __instance.StandardLoadouts = __instance.StandardLoadouts.Append(added).ToArray();
                Log?.LogInfo($"AI preset {preset.Name} added to {preset.Aircraft} from {preset.StockPreset}");
            }
        }
    }

    private static StandardLoadout? Build(Preset preset, StandardLoadout[] stock, WeaponManager weaponManager, out string problem)
    {
        StandardLoadout? source = stock.FirstOrDefault(loadout => loadout.Name == preset.StockPreset);
        if (source == null)
        {
            problem = $"stock preset {preset.StockPreset} not found";
            return null;
        }
        List<Loadout.Mount> mounts = source.loadout.Clone().mounts;
        foreach ((int set, string mountKey) in preset.Swaps)
        {
            WeaponMount? mount = set < weaponManager.hardpointSets.Length && set < mounts.Count
                ? weaponManager.hardpointSets[set].weaponOptions.FirstOrDefault(option => option != null && option.jsonKey == mountKey)
                : null;
            if (mount == null)
            {
                problem = $"{mountKey} is not registered on hardpoint set {set}";
                return null;
            }
            mounts[set] = new Loadout.Mount(mount);
        }
        problem = "";
        return new StandardLoadout { Name = preset.Name, FuelRatio = source.FuelRatio, loadout = new Loadout(mounts) };
    }
}
