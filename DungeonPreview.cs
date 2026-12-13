using HarmonyLib;

namespace SilverpineRpgCombat;

[HarmonyPatch(typeof(DungeonEntrance), nameof(DungeonEntrance.OnInteract))]
internal static class DungeonPreview
{
    internal static DungeonType? Current;
    static void Prefix(DungeonType ___dungeonType, out DungeonType? __state)
    {
        __state = Current;
        Current = ___dungeonType;
    }
    static void Finalizer(DungeonType? __state) => Current = __state;
}

[HarmonyPatch(typeof(DialogBox), nameof(DialogBox.DisplayTextNoDialog), typeof(string), typeof(DialogOption[]))]
internal static class EntranceText
{
    static void Prefix(ref string __0)
    {
        if (DungeonPreview.Current is not DungeonType type || __0 != "Do you wish to enter this dungeon?") return;
        var band = Scaling.Band(type);
        __0 = band.name + "   •   Enemies Lv. " + band.low + "–" + band.high + (type == DungeonType.Temple ? "   •   Avatar Lv. 25" : "") + "\n" + __0;
    }
}
