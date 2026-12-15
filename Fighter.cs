using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat;

internal sealed class Fighter
{
    internal GameObject Body;
    internal GameObject LastAttacker;
    internal Enemy Enemy;
    internal NeuralNPC Npc;
    internal Damagable Health;
    internal bool Foe, PlayerControlled, Flip, Guarding, Braced, Hidden, AmbushReady, Veil, Interrupted, RangedIntent, HeavyIntent;
    internal int HP, MaxHP, Level, Speed, Bonus, Poison, Burn, Slow, Stun, Regen, Cracked, Exposed;
    internal Ability IntentAbility;
    internal int AttackPower, Confused, Rally;
    internal Fighter PedestalOwner;
    internal EnemyAction EnemyAction;
    internal readonly Dictionary<Move, int> ArtReady = new();
    internal readonly Dictionary<Ability, int> AbilityReady = new();
    internal readonly Dictionary<Ability, int> AbilityUses = new();
    internal int RitualCalls;
    internal Order NpcIntent;
    internal Action<int> DrainSanity;
    internal string IntentName;
    internal string Name;
    internal bool AssistOrder;
    internal bool Essential;
    internal Sprite Art;
    internal Training Training;
    private Profession profession;
    internal Profession Job => profession ?? Training.Job;
    internal Fighter Covering, SnaredBy, ForcedTarget, Intent;
    internal bool Counter;
    internal Item Weapon, Bow, Wand, PreferredBow;
    internal readonly GearBonuses Gear = new();
    internal Func<IEnumerable<Item>> Pack = () => Array.Empty<Item>();
    internal Func<IEnumerable<Item>> Worn = () => Array.Empty<Item>();
    internal Func<Item> Held = () => null;
    internal Func<object> CompanionStats;
    internal Func<Item, bool> Consume = _ => false;
    internal Action<Item> Wear = _ => { };
    internal Action<int> WriteHealth;
    internal Func<DamageType, int> Armor;
    internal Func<int> Energy, EnergyLimit;
    internal Action<int> WriteEnergy;
    internal Action<int, int, int> Nourish;
    internal int MaxMana => Enemy || PedestalOwner != null ? 20 + 2 * Level : Job.ManaAt(Level);
    internal int Mana => Training.CurrentMana(MaxMana);
    internal int MaxStamina => Math.Max(1, EnergyLimit?.Invoke() ?? 100);
    internal int Stamina => Mathf.Clamp(Energy?.Invoke() ?? Training.StaminaPoints, 0, MaxStamina);
    internal void ChangeMana(int change) => Training.ChangeMana(MaxMana, change);
    internal void ChangeStamina(int change)
    {
        int value = (int)Math.Max(0, Math.Min(MaxStamina, (long)Stamina + change));
        if (WriteEnergy != null) WriteEnergy(value);
        else Training.StaminaPoints = value;
    }
    internal bool Alive => Body && HP > 0 && (PedestalOwner == null || PedestalOwner.Alive);

    internal static Fighter Create(GameObject go, bool foe)
    {
        var f = new Fighter
        {
            Body = go,
            Enemy = go.GetComponent<Enemy>(),
            Npc = go.GetComponent<NeuralNPC>(),
            Health = go.GetComponent<Damagable>(),
            Foe = foe,
            PlayerControlled = go == Player.Instance.gameObject
        };
        var rank = f.Enemy ? Scaling.Record(f.Enemy) : null;
        f.Training = rank == null ? Campaign.Current.For(f.Npc) : rank.Resources ??= new Training();
        f.profession = f.Training.Job;
        f.Level = rank != null ? Math.Max(1, rank.Level) : f.Training.Level(f.Training.Active);
        var mover = go.GetComponent<EntityMover>();
        var renderer = go.GetSpriteRendererExtended();
        var side = mover ? (foe ? mover.rightSprite : mover.leftSprite) : null;
        f.Art = side ? side : mover && mover.nonDirectionalSprite ? mover.nonDirectionalSprite : renderer ? renderer.sprite : null;
        f.Flip = !side && foe && mover && mover.nonDirectionalSprite;
        f.Name = f.Npc ? f.Npc.GetFinalName() : f.PlayerControlled ? Player.Instance.playerName :
            (go.GetComponent<NPCVisibleObject>()?.GetNPCVisibleObjectDescription() ?? go.name.Replace("prefab_enemy_", "").Replace("(Clone)", "")).Trim();
        if (string.IsNullOrWhiteSpace(f.Name)) f.Name = f.PlayerControlled ? "Player" : go.name;
        if (f.Health)
        {
            var d = f.Health;
            int armorRoll = 0;
            f.MaxHP = d.MaxHP;
            if (f.Enemy) (f.MaxHP, f.AttackPower, armorRoll, f.Speed) = Scaling.Stats(f.Enemy, f.Level, d.MaxHP);
            f.HP = f.Enemy ? Scaling.Health(f.Enemy, d, f.MaxHP) : d.HP;
            f.WriteHealth = hp =>
            {
                if (!d) return;
                d.HP = !f.Enemy ? hp : hp <= 0 ? 0 : Math.Max(1, Mathf.CeilToInt(hp * (float)d.MaxHP / f.MaxHP));
                if (f.Enemy) Scaling.SetHealth(f.Enemy, d.HP, hp);
            };
            f.Armor = type => (d.armorValues != null && d.armorValues.TryGetValue(type, out int armor) ? armor : 0) +
                (type == DamageType.True ? 0 : armorRoll);
        }
        if (f.PlayerControlled)
        {
            var p = Player.Instance;
            f.Pack = () => p.worldInventory.inventory.items;
            f.Worn = () => p.equippedItems.Values;
            f.Held = () => p.equippedItems.TryGetValue(EquipmentSlotType.Weapon, out var item) ? item : null;
            f.Consume = i =>
            {
                if (!p.worldInventory.inventory.ContainsItem(i) || p.IsItemEquipped(i)) return false;
                p.worldInventory.inventory.RemoveItem(i); return true;
            };
            f.Wear = i => { var d = i?.GetItemComponent<ItemComponent_Durability>(); if (d != null && d.Durability > 0) d.Durability--; };
            f.DrainSanity = amount => p.sanity.Value -= amount;
            f.Energy = () => p.energy.Value; f.EnergyLimit = () => p.energy.max;
            f.WriteEnergy = value => p.energy.Value = value;
            f.Nourish = (food, water, sanity) =>
            {
                p.hunger.ChangeQuiet(-food); p.thirst.ChangeQuiet(-water); p.sanity.ChangeQuiet(sanity);
            };
        }
        if (f.Npc) Plugin.BindCompanion?.Invoke(f);
        if (!f.Enemy) f.ApplyProfession();
        if (!f.Enemy) f.RefreshGear();
        return f;
    }

    private void ApplyProfession()
    {
        var growth = Job.Growth;
        Speed = growth.SpeedAt(Level);
        AttackPower = 6 + Offense;
        var armor = Armor;
        Armor = type => (armor?.Invoke(type) ?? 0) + (type == DamageType.True ? 0 : growth.ArmorAt(Level));
        int nativeMax = MaxHP;
        if (nativeMax <= 0) return;
        int nativeHP = HP;
        var write = WriteHealth;
        MaxHP = Math.Max(1, growth.HealthAt(Level) + nativeMax - 100);
        var t = Training;
        float fraction = nativeHP / (float)nativeMax;
        if (nativeHP < nativeMax && t.BattleMax > 0 && t.WorldMax == nativeMax)
            fraction = t.BattleHP / (float)t.BattleMax + (nativeHP - t.WorldHP) / (float)nativeMax;
        HP = nativeHP <= 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(fraction * MaxHP), 1, MaxHP);
        // Store the two scales at the last actual wound or heal. Merely previewing or swapping professions cannot heal.
        WriteHealth = hp =>
        {
            int worldHP = hp == 0 ? 0 : Mathf.Clamp(Mathf.RoundToInt(hp * nativeMax / (float)MaxHP), 1, nativeMax);
            if (hp < MaxHP && nativeMax > 1) worldHP = Math.Min(nativeMax - 1, worldHP);
            t.BattleHP = hp; t.BattleMax = MaxHP; t.WorldHP = worldHP; t.WorldMax = nativeMax;
            write?.Invoke(worldHP);
        };
    }
    internal int Offense => Enemy ? Level * 2 : Job.Growth.AttackAt(Level);
    internal void SetHP(int hp)
    {
        HP = Mathf.Clamp(hp, 0, MaxHP);
        WriteHealth?.Invoke(HP);
    }
    internal static bool HasName(Item item, string word) => item?.name?.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
    internal void RefreshGear()
    {
        Weapon = Held();
        var stats = CompanionStats?.Invoke();
        if (stats == null) Gear.Read(Worn());
        else Gear.ReadCompanion(stats);
        Bow = Wand = null;
        Item firstBow = null;
        foreach (var item in Worn())
        {
            if (Wand == null && Magic(item) != null) Wand = item;
            ConsiderBow(item);
        }
        foreach (var item in Pack())
        {
            if (Bow != null && (PreferredBow == null || Bow == PreferredBow)) break;
            ConsiderBow(item);
        }
        Bow ??= firstBow;

        void ConsiderBow(Item item)
        {
            if (item == null || (Bow != null && item != PreferredBow) ||
                !item.TryGetItemComponent<ItemComponent_RangedWeapon>(out var ranged)) return;
            firstBow ??= item;
            if (FindAmmunition(Pack(), ranged) != null) Bow = item;
        }
    }
    internal static readonly AccessTools.FieldRef<Item, List<ItemComponent>> Components =
        AccessTools.FieldRefAccess<Item, List<ItemComponent>>("itemComponents");
    internal static ItemComponent Magic(Item item)
    {
        if (item == null) return null;
        foreach (var component in Components(item))
            if (component?.GetType().FullName == "ArcaneWands.ItemComponent_MagicWand") return component;
        return null;
    }
    internal bool HasShield => Worn().Any(i => HasName(i, "shield") || HasName(i, "buckler") || CustomGear.Stance(i, "Shield"));
    internal ItemComponent_Charges Ammunition() => FindAmmunition(Pack(), Bow?.GetItemComponent<ItemComponent_RangedWeapon>());
    internal static ItemComponent_Charges FindAmmunition(IEnumerable<Item> pack, ItemComponent_RangedWeapon ranged)
    {
        if (ranged == null) return null;
        var name = Read<string>(ranged, "ammunitionItemName", null);
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var item in pack)
            if (item?.name == name && item.TryGetItemComponent<ItemComponent_Charges>(out var charges) && charges.HasCharge()) return charges;
        return null;
    }
    private static readonly Dictionary<(Type, string), FieldInfo> fields = new();
    internal static T Read<T>(object obj, string field, T fallback)
    {
        if (obj == null) return fallback;
        var type = obj.GetType();
        if (!fields.TryGetValue((type, field), out var info))
        {
            for (var t = type; t != null && info == null; t = t.BaseType)
                info = t.GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            fields[(type, field)] = info;
        }
        return info?.GetValue(obj) is T value ? value : fallback;
    }
    internal void Eat(int food, int water, int sanity)
    {
        if (Nourish != null) Nourish(food, water, sanity);
        else { ChangeStamina(food); if (sanity > 0) ChangeMana(sanity); }
    }
    internal static bool Food(Item item) => item?.GetItemComponent<ItemComponent_Edible>() != null;
    internal int Medicine(Item item)
    {
        var potion = item?.GetItemComponent<ItemComponent_Potion>();
        if (potion != null && Read<List<AlchemyEffectType>>(potion, "alchemyEffectTypes", null)?.Contains(AlchemyEffectType.Healing) == true)
            return Math.Max(1, Mathf.RoundToInt(30 * Read(potion, "potency", 1f) * Gear.Potency));
        return Food(item) ? Math.Max(6, Read(item.GetItemComponent<ItemComponent_Edible>(), "hungerLoss", 10)) : 0;
    }
    internal IEnumerable<Move> Moves()
    {
        yield return Move.Attack; yield return Move.Guard;
        foreach (var skill in Job.Progression()) if (Level >= skill.level) yield return skill.move;
        if (HasShield) yield return Move.Cover;
        if (HasName(Weapon, "spear") || CustomGear.Stance(Weapon, "Spear")) yield return Move.Brace;
        if (Bow != null) yield return Move.Shoot;
        if (Wand != null) yield return Move.Cast;
        yield return Move.UseItem; yield return Move.HelpUp;
    }
    internal int Strike(Item item, bool ranged = false)
    {
        object tool = ranged ? item?.GetItemComponent<ItemComponent_RangedWeapon>() : item?.GetItemComponent<ItemComponent_MeleeWeapon>();
        int low = Read(tool, "minDamage", 7), high = Read(tool, "maxDamage", 11);
        float quality = tool is IQualityItemComponent gear ? 1 + .5f * (int)gear.Quality : 1;
        return Math.Max(1, Mathf.RoundToInt(UnityEngine.Random.Range(low, Math.Max(low, high) + 1) * quality) + Bonus + Offense);
    }
}

internal static class PartyAdapter
{
    internal static void Install(Harmony patches)
    {
        CompanionParty.CompanionBattleApi.Register(Request, n => CombatHost.Ensure()?.OpenSettings(n));
        Plugin.BindCompanion = Bind;
        Plugin.RestCompanion = Rest;
        var snack = AccessTools.Method(typeof(CompanionParty.Companion).Assembly.GetType("CompanionParty.Supplies"), "Snack");
        if (snack != null) patches.Patch(snack, prefix: new HarmonyMethod(typeof(PartyAdapter), nameof(BeforeMeal)),
            postfix: new HarmonyMethod(typeof(PartyAdapter), nameof(AfterMeal)));
        Plugin.Recruited = CompanionParty.PartyApi.IsRecruited;
        patches.Patch(AccessTools.Method(typeof(CompanionParty.PartyApi), nameof(CompanionParty.PartyApi.Recruit)),
            postfix: new HarmonyMethod(typeof(PartyAdapter), nameof(AfterRecruit)));
    }
    private static void AfterRecruit(NeuralNPC __0, bool __result)
    {
        if (__result) Campaign.Current.ActiveCompanions(__0);
    }
    private static bool Request(NeuralNPC npc, Enemy e, bool enemyInitiated)
    {
        if (enemyInitiated) return CombatHost.Contact(e.gameObject, npc.gameObject);
        if (Plugin.Recruited(npc) && (Campaign.Current.For(npc).Reserve || !Campaign.Current.ActiveCompanions().Contains(npc))) return true;
        return CombatHost.Contact(npc.gameObject, e.gameObject);
    }
    private static void BeforeMeal(CompanionParty.Companion __0, out int __state) => __state = __0.Sanity;
    private static void AfterMeal(CompanionParty.Companion __0, int __state)
    {
        var npc = Fighter.Read<NeuralNPC>(__0, "Actor", null);
        if (npc && __0.Sanity > __state) Campaign.Current.For(npc).RecoverMana(__0.Sanity - __state);
    }
    private static bool Rest(NeuralNPC npc)
    {
        var p = CompanionParty.CompanionBattleApi.Get(npc);
        if (p == null) return false;
        if (p.HP > 0 && p.HP < p.LastMaxHP) CompanionParty.CompanionBattleApi.SetHealth(p, p.HP + 1);
        p.Energy = (int)Math.Min(EnergyCapacity(p), (long)p.Energy + 2);
        p.Sanity = Math.Min(100, p.Sanity + 1);
        return true;
    }
    private static int EnergyCapacity(CompanionParty.Companion p) => Fighter.Read(Fighter.Read<object>(p, "CachedStats", null), "MaxEnergy", Math.Max(100, p.Energy));
    private static void Bind(Fighter f)
    {
        var p = CompanionParty.CompanionBattleApi.Get(f.Npc);
        if (p == null) return;
        f.Essential = true;
        f.HP = p.HP; f.MaxHP = Math.Max(1, p.LastMaxHP);
        f.AssistOrder = p.Order == "Assist";
        f.WriteHealth = hp => CompanionParty.CompanionBattleApi.SetHealth(p, hp);
        f.Held = () => CompanionParty.CompanionBattleApi.Weapon(p);
        f.Pack = () => p.Items.Where(e => e.Item != null).Select(e => e.Item);
        f.Worn = () => p.Items.Where(e => e.Slot != 0 && e.Item != null).Select(e => e.Item);
        f.Consume = item => CompanionParty.CompanionBattleApi.Consume(p, item);
        f.Wear = item => CompanionParty.CompanionBattleApi.Wear(p, item);
        f.Armor = type => CompanionParty.CompanionBattleApi.Armor(p, type);
        f.CompanionStats = () =>
        {
            // Ask the public API to refresh the cached equipment, learned skill and racial bonuses.
            f.Bonus = CompanionParty.CompanionBattleApi.AttackBonus(p);
            return Fighter.Read<object>(p, "CachedStats", null);
        };
        f.DrainSanity = amount => p.Sanity = Math.Max(0, p.Sanity - amount);
        f.Energy = () => p.Energy; f.EnergyLimit = () => EnergyCapacity(p);
        f.WriteEnergy = value => p.Energy = value;
        f.Nourish = (food, water, sanity) =>
        {
            f.ChangeStamina(food);
            int before = p.Sanity; p.Sanity = Mathf.Clamp(before + sanity, 0, 100);
            if (p.Sanity > before) f.ChangeMana(p.Sanity - before);
        };
    }
}
