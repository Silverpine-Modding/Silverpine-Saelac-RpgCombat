using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using Newtonsoft.Json;
using UnityEngine;

namespace SilverpineRpgCombat;

internal sealed class ItemBattleOptions
{
    public string stance { get; set; }
    public string attackSound { get; set; }
}
internal static class CustomGear
{
    internal const string Loader = "renegadex.silverpine.customitemloader", Expansion = "renegadex.silverpine.attributeexpansion";
    private static Func<string, string, string> extension;
    private static Func<Item, string, float> modifier;
    private static readonly Dictionary<string, ItemBattleOptions> options = new(StringComparer.OrdinalIgnoreCase);
    internal static bool LoaderReady => extension != null;
    internal static bool ExpansionReady => modifier != null;

    internal static void Install()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Loader, out var info) || !info.Instance) return;
        var asm = info.Instance.GetType().Assembly;
        var json = asm.GetType("SilverpineMods.CustomItemLoader.CustomItemApi")?.GetMethod("GetItemExtensionJson");
        if (json != null) extension = (Func<string, string, string>)json.CreateDelegate(typeof(Func<string, string, string>));
        if (!Chainloader.PluginInfos.TryGetValue(Expansion, out var expansion) || !expansion.Instance) return;
        var field = asm.GetType("SilverpineMods.CustomItemLoader.CustomAttributeModifierApi")?.GetMethod("GetModifier");
        if (field != null) modifier = (Func<Item, string, float>)field.CreateDelegate(typeof(Func<Item, string, float>));
    }
    internal static ItemBattleOptions Options(Item item)
    {
        if (extension == null || item?.spriteName?.StartsWith("custom:", StringComparison.OrdinalIgnoreCase) != true) return null;
        if (!options.TryGetValue(item.spriteName, out var value))
        {
            try
            {
                var json = extension(item.spriteName, "rpgCombat");
                if (json != null) value = JsonConvert.DeserializeObject<ItemBattleOptions>(json);
            }
            catch (Exception ex) { Plugin.Log.LogWarning(item.spriteName + " combat options: " + ex.Message); }
            options[item.spriteName] = value;
        }
        return value;
    }
    internal static bool Stance(Item item, string stance) => string.Equals(Options(item)?.stance, stance, StringComparison.OrdinalIgnoreCase);
    internal static float Value(Item item, string field) => modifier?.Invoke(item, field) ?? 0;
    internal static bool Roll(float chance) => chance >= 1 || (chance > 0 && UnityEngine.Random.value < chance);
}

internal sealed class GearBonuses
{
    internal float Critical, Parry, Reflect, Potency, Regeneration, Speed;
    internal void ReadCompanion(object stats)
    {
        Critical = Fighter.Read(stats, "Crit", 0f);
        Parry = Fighter.Read(stats, "Parry", 0f);
        Reflect = Fighter.Read(stats, "Reflect", 0f);
        Potency = Fighter.Read(stats, "Potency", 1f);
        Regeneration = Fighter.Read(stats, "Regen", 0f);
        Speed = Fighter.Read(stats, "Speed", 0f);
    }
    internal void Read(IEnumerable<Item> worn)
    {
        Critical = Parry = Reflect = Potency = Regeneration = Speed = 0;
        float knowledge = 0;
        foreach (var item in worn)
        {
            if (item == null) continue;
            Critical += CustomGear.Value(item, "criticalStrikeChance");
            Parry += CustomGear.Value(item, "parryChance");
            Reflect += CustomGear.Value(item, "reflectionChance");
            Potency += CustomGear.Value(item, "potionPotencyMultiplier");
            Regeneration += CustomGear.Value(item, "healthRegenerationPerTurn");
            Speed += CustomGear.Value(item, "speedBonus");
            foreach (var component in Fighter.Components(item))
            {
                if (component is not ItemComponent_Enchantment magic) continue;
                switch (magic.enchantmentType)
                {
                    case ItemComponent_Enchantment.EnchantmentType.Precision: Critical += .05f; break;
                    case ItemComponent_Enchantment.EnchantmentType.Daring: Parry += .10f; break;
                    case ItemComponent_Enchantment.EnchantmentType.Reflection: Reflect += .10f; break;
                    case ItemComponent_Enchantment.EnchantmentType.Knowledge: knowledge += .5f; break;
                    case ItemComponent_Enchantment.EnchantmentType.Regeneration: Regeneration += .04f; break;
                }
            }
        }
        Potency = Math.Max(0, 1 + Potency) * (1 + knowledge);
    }
}
