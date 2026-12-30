using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using UnityEngine;
using static UnityEngine.Object;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class BoatPlugin
{
    internal const string Key = "baanish_aan701";
    internal const string Agm = Key + "_agm";
    internal const string Sam = Key + "_sam";
    internal const string Jam = Key + "_jam";
    internal const string Nuclear = Key + "_nuclear";
    internal const string Bomb = "nuclearBomb1";

    [HarmonyPatch(typeof(Radar), "Radar_OnJam")]
    [HarmonyPostfix]
    private static void FollowBeam(Radar __instance, Unit.JamEventArgs e)
    {
        if (e.jammingUnit is Ship boat && boat && !boat.IsServer && boat.TryGetComponent<BoatJammer>(out var jammer))
            jammer.ObservePulse(__instance.GetAttachedUnit());
    }

    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new System.Type[0])]
    [HarmonyPrefix]
    private static void Register(Encyclopedia __instance)
    {
        if (__instance.otherUnits.Exists(x => x.jsonKey == Key)) return;
        var scout = __instance.vehicles.Find(x => x.jsonKey == "UGV1_SAM").unitPrefab;
        var donor = __instance.ships.Find(x => x.jsonKey == "PatrolBoat1");
        var sam = __instance.vehicles.Find(x => x.jsonKey == "AFV8_SAM").unitPrefab.transform.Find("turret/launcher");
        var hull = new Hull(scout.GetComponent<MeshRenderer>().sharedMaterial.shader, sam.GetComponent<MissileLauncher>());
        var holder = new GameObject("BoatPrefabs");
        holder.SetActive(false);
        holder.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(holder);
        BoatChutes.Build(scout.GetComponent<GroundVehicle>(), holder.transform);
        Add(Key, "USV-4 Sobek (Explosive)", 0x41410701, "Explosive boat with a 2 t warhead. Weaves toward the nearest known enemy ship and detonates on contact or as it passes close by.");
        Add(Agm, "USV-4 Sobek (AGM)", 0x41410702, "Carries eight AGM-48 missiles. Fires on surface targets tracked by friendly forces.");
        Add(Sam, "USV-4 Sobek (SAM)", 0x41410703, "Carries six IRM-S2 missiles. Defends against aircraft and incoming missiles out to 10 km.");
        Add(Jam, "USV-4 Sobek (Jammer)", 0x41410704, $"Jams one tracked enemy radar within {BoatJammer.Range / 1000f:g} km.");
        Add(Nuclear, "USV-4 Sobek (1.5kt)", 0x41410705, "Explosive boat with a 1.5 kt tactical nuclear warhead. Detonates on touching any enemy ship, or as it passes close by its target.");

        void Add(string key, string name, int hash, string role)
        {
            var definition = CreateBoat(donor, scout, hull, holder.transform, key, name, hash, role);
            __instance.otherUnits.Add(definition);
        }
    }

    private static ShipDefinition CreateBoat(ShipDefinition donor, GameObject scout, Hull hull, Transform holder,
        string key, string name, int hash, string role)
    {
        var boat = Instantiate(donor);
        boat.name = boat.jsonKey = key;
        boat.unitName = boat.code = name;
        boat.description = "Drop over open water. " + role + " The Hexhound of the sea: a cheap boat that carries whatever's in stock, and nobody has to feel bad about losing one.";
        boat.width = 2.1f;
        boat.length = 9.3f;
        boat.height = 1.806f;
        boat.spawnOffset = Vector3.up * 1.15f;
        boat.shipInfo = new ShipInfo { mass = key == Sam ? 7500 - 8 * 10 + 6 * 60 : 7500, topSpeed = 150 };
        boat.value = key switch
        {
            Jam => 15f,
            Agm => 10f,
            Sam => 10f,
            _ => 8f
        };
        boat.manpower = 0;
        boat.radarSize = 0.15f;
        boat.visibleRange = scout.GetComponent<Unit>().definition.visibleRange;
        var prefab = boat.unitPrefab = Instantiate(donor.unitPrefab, holder);
        prefab.name = key;
        hull.Install(prefab, key == Key ? "clean" : key.Substring(Key.Length + 1), scout.GetComponent<UnitPart>().GetArmorProperties(), boat.shipInfo.mass);
        prefab.GetComponent<NetworkIdentity>().PrefabHash = hash;
        var ship = prefab.GetComponent<Ship>();
        ship.definition = boat;
        ship.damageControlAvailable = 0;
        foreach (var wake in Traverse.Create(ship).Field("wakeParticles").GetValue<System.Array>())
        {
            var fields = Traverse.Create(wake);
            foreach (var field in new[] { "minSize", "maxSize", "minLife", "maxLife" })
                fields.Field(field).SetValue(fields.Field(field).GetValue<float>() * 0.2f);
        }
        DestroyImmediate(prefab.GetComponent<ShipAI>());
        if (key is Key or Nuclear) prefab.AddComponent<BoatPilot>();
        else prefab.AddComponent<MissileBoatPilot>();
        return boat;
    }

    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new System.Type[0])]
    [HarmonyPostfix]
    private static void ConfigureCargo()
    {
        Encyclopedia.Lookup[Nuclear].value = Encyclopedia.Lookup[Key].value + Encyclopedia.WeaponLookup[Bomb + "_internal"].info.costPerRound;
        var dock = Encyclopedia.Lookup["AssaultCarrier1"].unitPrefab.GetComponent<UnitStorage>();
        var types = Traverse.Create(dock).Field("deployableTypes").GetValue<List<UnitDefinition>>();
        foreach (var key in new[] { Key, Agm, Sam, Jam, Nuclear })
        {
            var boat = (ShipDefinition)Encyclopedia.Lookup[key];
            boat.mass = boat.shipInfo.mass;
            if (!types.Contains(boat)) types.Add(boat);
        }
    }
}
