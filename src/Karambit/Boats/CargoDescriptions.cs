using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using static Baanish.Boats.BoatPlugin;

namespace Baanish.Boats;

[HarmonyPatch]
internal static class CargoDescriptions
{
    private static string? stock, shown;

    [HarmonyPatch(typeof(CargoManagerUI), "DisplayNumAvailable")]
    [HarmonyPostfix]
    private static void ShowDescription(CargoManagerUI __instance, List<UnitDefinition> ___availableUnitList, TMP_Dropdown ___unitSelector)
    {
        var menu = __instance.GetComponentInParent<AircraftSelectionMenu>();
        if (!menu || ___availableUnitList.Count == 0) return;
        var box = Traverse.Create(menu).Field("info").GetValue<TMP_Text>();
        if (box.text != shown) stock = box.text;
        var picked = ___availableUnitList[___unitSelector.value];
        shown = box.text = picked.jsonKey is Key or Agm or Sam or Jam or Nuclear ? picked.description : stock;
    }
}
