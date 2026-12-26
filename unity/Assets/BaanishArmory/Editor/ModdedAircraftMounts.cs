using System;
using System.Collections.Generic;

namespace BaanishArmory.Editor
{
    // Hardpoint sets (by index) on other mods' aircraft that carry Armory mounts, by mount key. Each authored
    // OpAddWeaponToHardpoint lists these after its stock aircraft. Blueprinter logs a warning and skips an aircraft key
    // that is not loaded, so Armory loads without any of these mods. The stock-aircraft checks in the asset builds read
    // stock prefabs and do not cover these aircraft; docs/TESTING.md records their in-game check instead.
    internal static class ModdedAircraftMounts
    {
        private const string StrikeRaptor = "Aryx_F22E_StrikeRaptor";   // F-22E Strike Raptor
        private const string Ternion = "P_Trisurface1";                  // FS-3 Ternion
        private const string KingViper = "Aryx_F16M_KingViper";         // F-16M King Viper
        private const string Huntsman = "NukeOps_Huntsmen";             // FR-80 Huntsman
        private const string Cavalier = "Aryx_PropAttacker1";           // OA-27 Cavalier
        private const string Eclipse = "Aryx_Interceptor1";             // FS-41 Eclipse
        private const string Shrike = "Aryx_LightFighter1";             // F-99 Shrike
        private const string Agni = "1509_palafighter1";                // KR-33 Agni
        private const string Chimera = "Aryx_CargoPlane1";              // MC-260 Chimera
        private const string Knockout = "Aryx_LightHelicopter1";        // RAH-72 Knockout
        private const string SuperBuccaneer = "SuperBuccaneerS1A_Local"; // SB-3 Super Buccaneer, sets matched to 1.3.5
        private const string Evictor = "A55BEvictor_Local";             // A-55B Evictor, sets matched to 0.1.0
        private const string Vandal = "qs46";                           // QS-46 Vandal, sets matched to 1.4.0

        private static readonly (string aircraft, int[] sets)[] LrmcSingle =
        {
            (StrikeRaptor, new[] { 8, 9 }),     // Inner and Outer Wing Pylons
            (KingViper, new[] { 3 }),           // Mid Wing Pylons
            (Chimera, new[] { 1 }),             // Wing Pylons
            (SuperBuccaneer, new[] { 1 }),      // Inner Wing Pylons
            (Evictor, new[] { 4 }),             // Inner Wing Pylons
        };

        private static readonly Dictionary<string, (string aircraft, int[] sets)[]> ByMount = new Dictionary<string, (string, int[])[]>
        {
            ["baanish_karambit_6_internal"] = new[]
            {
                (StrikeRaptor, new[] { 2, 3 }), // Left and Right Bay
                (Ternion, new[] { 2, 3 }),      // Forward and Rear Weapon Bay
                (Huntsman, new[] { 3 }),        // Rear Bays
                (Eclipse, new[] { 2, 3 }),      // Forward and Rear Weapon Bay
                (Evictor, new[] { 0, 2 }),      // Forward and Combined Weapon Bays
            },
            ["baanish_karambit_4_internal"] = new[]
            {
                (StrikeRaptor, new[] { 4, 5 }), // Outer L and R Bay
                (Shrike, new[] { 1 }),          // Weapon Bay
            },
            ["baanish_karambit_2_internal"] = new[]
            {
                (StrikeRaptor, new[] { 6, 7 }), // Inner L and R Bay
                (Huntsman, new[] { 1 }),        // Heater Long
            },
            ["baanish_karambit_6_external"] = new[]
            {
                (Eclipse, new[] { 5, 6 }),      // Wing Glove Pylons, Wing Pylons
            },
            ["baanish_karambit_4_external"] = new[]
            {
                (Ternion, new[] { 6, 7 }),      // Inner and Middle Wing Pylons
                (KingViper, new[] { 3 }),       // Mid Wing Pylons
                (Eclipse, new[] { 5, 6 }),      // Wing Glove Pylons, Wing Pylons
                (Shrike, new[] { 4 }),          // Centreline Pylon
                (Agni, new[] { 2 }),            // Inner Wing Pylons
            },
            ["baanish_karambit_2_external"] = new[]
            {
                (Ternion, new[] { 6, 7, 8 }),   // Inner, Middle and Outer Wing Pylons
                (KingViper, new[] { 3 }),       // Mid Wing Pylons
                (Eclipse, new[] { 5, 6 }),      // Wing Glove Pylons, Wing Pylons
                (Shrike, new[] { 2, 3 }),       // Inner and Outer Wing Pylons
                (Agni, new[] { 2, 3, 5 }),      // Inner and Middle Wing Pylons, Wingtip
                (Evictor, new[] { 4, 5, 6, 7 }), // Inner, Middle, Outer Left and Outer Right Wing Pylons
                (Vandal, new[] { 8 }),          // Wing Pylons
            },
            ["baanish_agk4_lance_4pod"] = new[]
            {
                (Ternion, new[] { 6, 7, 8 }),   // Inner, Middle and Outer Wing Pylons
                (KingViper, new[] { 3 }),       // Mid Wing Pylons
                (Cavalier, new[] { 2, 3, 4, 5 }), // Inner and Outer Left and Right Pylons
                (Shrike, new[] { 2, 3 }),       // Inner and Outer Wing Pylons
                (Agni, new[] { 2, 3 }),         // Inner and Middle Wing Pylons
                (Knockout, new[] { 0, 1, 2, 3 }), // Inner and Outer Left and Right Pylons
                (SuperBuccaneer, new[] { 1, 2, 3, 4 }), // Inner, Middle, Outer Left and Outer Right Wing Pylons
                (Evictor, new[] { 3, 4, 5 }),   // Glove, Inner and Middle Wing Pylons
            },
            ["baanish_lrmc2_single"] = LrmcSingle,
            ["baanish_lrmc2b_single"] = LrmcSingle,
            ["baanish_lrmc4g_single"] = LrmcSingle,
            ["baanish_lrmc4s_single"] = LrmcSingle,
            ["baanish_ucav1_karambit6"] = new[]
            {
                (Chimera, new[] { 3, 8 }),      // Vertical Bay and Extended Wing Pylons
            },
            ["baanish_eyeball_xl_single"] = new[]
            {
                (Chimera, new[] { 1 }),         // Wing Pylons
            },
        };

        internal static (string aircraft, int[] sets)[] For(string mountKey) =>
            ByMount.TryGetValue(mountKey, out var hardpoints) ? hardpoints : Array.Empty<(string, int[])>();
    }
}
