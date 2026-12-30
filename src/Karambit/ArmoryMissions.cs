using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace Baanish.Karambit;

// The build embeds every Missions/<name>/<name>.json, and each one gets its own setting and place in the game's mission list.
[HarmonyPatch(typeof(MissionGroup.ResourceGroup), MethodType.Constructor, typeof(string), typeof(string))]
internal static class ArmoryMissions
{
    private const string Folder = "Missions/";
    private static ConfigEntry<bool>[] settings = Array.Empty<ConfigEntry<bool>>();

    internal static void Bind(ConfigFile config) =>
        settings = typeof(ArmoryMissions).Assembly.GetManifestResourceNames()
            .Where(resource => resource.StartsWith(Folder, StringComparison.Ordinal))
            .Select(resource => config.Bind("Missions", resource.Substring(Folder.Length), true, "Show this mission in the game's mission list. Restart the game after changing this."))
            .ToArray();

    // The game reads its built-in missions once, when it starts.
    private static void Postfix(MissionGroup.ResourceGroup __instance, string path, ref TextAsset[] ___assets, ref MissionKey[] ___names)
    {
        if (path != "Missions")
            return;
        TextAsset[] missions = settings.Where(setting => setting.Value).Select(setting => Load(setting.Definition.Key)).ToArray();
        ___assets = ___assets.Concat(missions).ToArray();
        ___names = ___names.Concat(missions.Select(mission => new MissionKey(mission.name, __instance))).ToArray();
    }

    private static TextAsset Load(string name)
    {
        using StreamReader reader = new(typeof(ArmoryMissions).Assembly.GetManifestResourceStream(Folder + name)!);
        return new TextAsset(reader.ReadToEnd()) { name = name };
    }
}
