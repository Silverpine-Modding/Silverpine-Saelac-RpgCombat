using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat.Checks;

public sealed partial class Checks
{
    private static Fighter Dummy(GameObject body, bool foe = false) => new Fighter {
        Body = body, Name = foe ? "Enemy" : "Ally", Foe = foe, Level = 25, Training = new Training(),
        MaxHP = 1000, HP = 400, AttackPower = 30, Speed = 0
    };

    private static void GrowthChecks(Player player)
    {
        var t = Campaign.Current.For(null);
        var hp = player.damagable.HP; var original = Campaign.Capture();
        t.Active = "Town Warden";
        var warden = Fighter.Create(player.gameObject, false);
        t.Active = "Hedge Mage"; var mage = Fighter.Create(player.gameObject, false);
        Check(warden.MaxHP == 72 + player.damagable.MaxHP - 100 && mage.MaxHP == warden.MaxHP - 24,
            "level-one role health preserves native health bonuses");
        warden.SetHP(warden.MaxHP / 2);
        mage = Fighter.Create(player.gameObject, false);
        Check(Math.Abs(mage.HP * 2 - mage.MaxHP) <= 1, "switching roles carries the current wound percentage");
        t.Award(6000); mage = Fighter.Create(player.gameObject, false);
        t.Active = "Town Warden"; t.Award(6000); warden = Fighter.Create(player.gameObject, false);
        Check(warden.MaxHP > mage.MaxHP && warden.Offense < mage.Offense && warden.Armor(DamageType.Normal) > mage.Armor(DamageType.Normal),
            "mastered protection trades damage for armor and health");
        Check(Profession.All.Select(p => p.Growth.Preview(25)).Distinct().Count() == 16, "all sixteen profession growth profiles differ");
        player.damagable.HP = hp; Campaign.Restore(original);
    }
    private static IEnumerator GearChecks(Player player)
    {
        Check(CustomGear.LoaderReady == loader && CustomGear.ExpansionReady == party, "optional item integrations match this installation");
        if (party) WandChecks();
        var body = new GameObject("Equipment rehearsal");
        var enemy = Dummy(body, true); var actor = Dummy(body);
        var sword = ItemLibrary.GetItemByName("Iron Sword", true);
        actor.Held = () => sword;
        var rehearsal = new Battle(new() { actor }, new() { enemy }, false);
        actor.Speed = 1000;
        rehearsal.Set(new(actor, Move.Attack, enemy)); rehearsal.Commit(); rehearsal.Step();
        var swing = BattleAudio.Play(rehearsal);
        Check(swing && swing.clip.name == BattleAudio.Sword && swing.outputAudioMixerGroup, "weapon swing reaches the native effects mixer");
        var monster = new Ability_BasicAttack(0,2,3,"sound_combat_attack_ooze",DamageType.Normal);
        rehearsal.EndRound(); enemy.IntentAbility = monster; rehearsal.Commit(true); rehearsal.Step();
        var sound = BattleAudio.Play(rehearsal);
        Check(sound && sound.clip.name == "sound_combat_attack_ooze", "enemy attack uses its configured sound");
        enemy.Stun = 1; rehearsal.EndRound(); rehearsal.Commit(true); rehearsal.Step();
        Check(!BattleAudio.Play(rehearsal), "interrupted action stays silent");
        if (!loader) { UnityEngine.Object.Destroy(body); yield break; }
        float deadline = Time.realtimeSinceStartup + 12;
        while (!ItemLibrary.Items.Any(i => i.name == "RPG Check Pike") && Time.realtimeSinceStartup < deadline) yield return null;
        var pike = ItemLibrary.GetItemByName("RPG Check Pike", true); var coat = ItemLibrary.GetItemByName("RPG Check Coat", true);
        Check(pike != null && coat != null, "registered real custom weapon and armor");
        int baseHP = Fighter.Create(player.gameObject, false).MaxHP;
        var worn = player.equippedItems.Values.ToList();
        player.worldInventory.inventory.TryAddItem(pike); player.worldInventory.inventory.TryAddItem(coat);
        // The batch scene has no generated player outfit. Exercise the same equip callbacks without rebuilding its avatar.
        void Equip(Item item)
        {
            var slot = item.GetEquipmentSlotType();
            if (player.equippedItems.TryGetValue(slot, out var old)) { player.equippedItems.Remove(slot); old.OnUnequipped(); }
            player.equippedItems[slot] = item; item.OnEquipped();
        }
        Equip(coat); Equip(pike);
        var fighter = Fighter.Create(player.gameObject, false);
        Check(fighter.MaxHP == baseHP + 12 && fighter.Moves().Contains(Move.Brace), "custom armor health and renamed weapon stance");
        var potion = ItemLibrary.GetItemByName("Weak Potion of Healing", true);
        int potency = Mathf.RoundToInt(30 * Fighter.Read(potion.GetItemComponent<ItemComponent_Potion>(), "potency", 1f) * (party ? 1.5f : 1));
        Check(fighter.Medicine(potion) == potency, "potion uses the acting wearer's potency");
        var victim = Dummy(body, true); fighter.Speed = 1000;
        var fight = new Battle(new() { fighter }, new() { victim }, false);
        var dur = pike.GetItemComponent<ItemComponent_Durability>(); float initial = dur.Durability;
        int beforeEnergy = player.energy.Value;
        fight.Set(new(fighter, Move.Attack, victim)); fight.Commit(); fight.Step();
        Check(400 - victim.HP == (20 + fighter.Offense) * (party ? 2 : 1) && (party ? initial : initial - 1) == dur.Durability &&
            player.energy.Value == beforeEnergy - 3, "custom melee overrides, criticals, wear and energy apply once");
        Check(BattleAudio.Play(fight)?.clip.name == "sound_combat_attack_bigpunch", "pack weapon cue plays through the effects mixer");
        if (party)
        {
            fight.Step(); Check(fight.Message.Contains("parries"), "expanded parry resolves against melee");
            fighter.SetHP(fighter.MaxHP / 2); int wounded = fighter.HP; fight.EndRound();
            Check(fighter.HP == wounded + 3 && fighter.Gear.Speed == 1, "expanded regeneration and speed reach the wearer");
            victim.EnemyAction = EnemyAction.Projectile; victim.RangedIntent = true;
            int hp = victim.HP; fight.Commit(true); fight.Step();
            Check(victim.HP < hp && fight.Message.Contains("Reflected"), "expanded reflection returns ranged damage once");
        }
        foreach (var item in new[] { pike, coat }) { player.equippedItems.Remove(item.GetEquipmentSlotType()); item.OnUnequipped(); }
        foreach (var old in worn) if (!player.IsItemEquipped(old)) Equip(old);
        player.worldInventory.inventory.RemoveItem(pike); player.worldInventory.inventory.RemoveItem(coat);
        player.damagable.HP = player.damagable.MaxHP; player.energy.Value = beforeEnergy;
        UnityEngine.Object.Destroy(body);
    }
    private static void WandChecks()
    {
        var original = ItemLibrary.Items.FirstOrDefault(i => Fighter.Magic(i) != null);
        Check(original != null, "Arcane Wands registered a real wand");
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        original.Serialize(writer);
        stream.Position = 0;
        using var reader = new BinaryReader(stream);
        var restored = new Item();
        restored.Deserialize(reader);
        var magic = Fighter.Magic(restored);
        Check(magic != null && magic.item == restored &&
            Fighter.Components(original).Select(c => c.GetType()).SequenceEqual(Fighter.Components(restored).Select(c => c.GetType())) &&
            Fighter.Read(magic, "minDamage", -1) == Fighter.Read(Fighter.Magic(original), "minDamage", -2),
            "wand spell, power and remaining item components survive native serialization");
        var body = new GameObject("Wand rehearsal");
        var mage = Dummy(body); mage.Speed = 1000;
        mage.Worn = () => new[] { restored };
        var foe = Dummy(body, true);
        var battle = new Battle(new() { mage }, new() { foe }, false);
        int mp = mage.Mana;
        Check(battle.Set(new(mage, Move.Cast, foe)) && battle.Commit() && battle.Step() && foe.HP < 400 && mage.Mana == mp - 5,
            "a restored wand can cast in RPG combat");
        UnityEngine.Object.Destroy(body);
    }
    private static void ProgressionChecks()
    {
        var body = new GameObject("Profession rehearsal");
        var seen = new HashSet<Move>();
        foreach (var job in Profession.All)
        {
            var actor = Dummy(body); actor.Training.Active = job.Name; actor.Speed = 1000;
            var skills = job.Progression().ToArray();
            if (!skills.Select(s => s.level).SequenceEqual(new[] { 1, 3, 8, 15, 25 })) throw new Exception("Unlock levels " + job.Name);
            foreach (var entry in skills)
            {
                actor.Level = entry.level - 1;
                if (actor.Moves().Contains(entry.move)) throw new Exception("Early unlock " + entry.move);
                actor.Level++;
                if (!actor.Moves().Contains(entry.move)) throw new Exception("Missing unlock " + entry.move);
                if (!ArtSkill.ByMove.TryGetValue(entry.move, out var art)) continue;
                if (!seen.Add(entry.move)) throw new Exception("Shared advanced art " + entry.move);
                var friend = Dummy(body); var foe = Dummy(body, true); var second = Dummy(body, true);
                if (art.Aim is Aim.Fallen or Aim.AlliesIncludingFallen) friend.SetHP(0);
                var battle = new Battle(new() { actor, friend }, new() { foe, second }, false);
                var target = art.Group ? actor : art.Friendly ? friend : foe;
                if (!battle.Set(new(actor, art.Move, target))) throw new Exception("Rejected " + art.Name);
                if (friend.Alive) battle.Set(new(friend, Move.Guard, friend));
                if (!battle.Commit() || !battle.Step() || battle.Acting != actor || !battle.Message.Contains(art.Name)) throw new Exception("Execution " + art.Name);
                if (!art.Friendly && (foe.HP >= 400 || (art.Group && second.HP >= 400))) throw new Exception("Damage " + art.Name);
                if (art.Has(Effect.Revive) && !friend.Alive) throw new Exception("Revival " + art.Name);
                if (art.Has(Effect.Guard) && !target.Guarding) throw new Exception("Protection " + art.Name);
                battle.EndRound();
                if (battle.Recovery(actor, art.Move) != (art.Level == 25 ? 2 : 1) || battle.Set(new(actor, art.Move, target)))
                    throw new Exception("Recovery " + art.Name);
            }
        }
        Check(seen.Count == 48, "48 distinct profession techniques resolve with correct unlocks, targets and recovery");
        var t = new Training(); t.Award(int.MaxValue);
        Check(t.Level(t.Active) == 25 && t.Experience(t.Active) == 6000, "profession mastery cap");
        t.XP[t.Active] = int.MaxValue; t.Award(20); t.Active = "Fisher";
        Check(t.Level("Town Warden") == 25 && t.Level("Fisher") == 1, "legacy excess XP and independent profession progress");
        UnityEngine.Object.Destroy(body);
    }
    private static byte[] SaveEnemy(Enemy e)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        e.Serialize(writer); return stream.ToArray();
    }
    private static void LoadEnemy(Enemy e, byte[] record)
    {
        using var reader = new BinaryReader(new MemoryStream(record)); e.Deserialize(reader);
    }
    private static void ContactChecks(Player player, Enemy enemy)
    {
        var abilities = AccessTools.Field(typeof(Enemy), "abilities");
        var original = abilities.GetValue(enemy);
        var attack = new Ability_BasicAttack(2, 2, 3, "", DamageType.Normal);
        attack.SetOwner(enemy.gameObject);
        abilities.SetValue(enemy, new List<Ability> { attack });
        var turn = AccessTools.Method(typeof(Enemy), "OnPreProcessTurn");
        int hp = player.damagable.HP;
        try
        {
            turn.Invoke(enemy, null); turn.Invoke(enemy, null);
            Check(!CombatHost.Busy, "an enemy on cooldown cannot start combat early");
            turn.Invoke(enemy, null);
            Check(CombatHost.Busy && player.damagable.HP == hp && !attack.IsOffCooldown(),
                "a ready native attack starts combat without dealing world damage and resets its cooldown");
        }
        finally
        {
            abilities.SetValue(enemy, original);
            CombatHost.Instance?.Close();
        }
    }
    private static void LegacyRankChecks(Enemy enemy)
    {
        var load = AccessTools.Method(typeof(NativeEnemyRank), "Load");
        void Read(VersionSafeStorage data) => load.Invoke(null, new object[] { data, enemy });
        Read(new VersionSafeStorage());
        var shortData = new VersionSafeStorage();
        using var shortWriter = shortData.CreateBinaryWriter();
        shortWriter.Write(7); shortData.AddToStorage(Plugin.Id + ".rank", shortWriter);
        Read(shortData);
        var oldData = new VersionSafeStorage();
        using var writer = oldData.CreateBinaryWriter();
        writer.Write(111); writer.Write(8); writer.Write(-1); writer.Write(0);
        oldData.AddToStorage(Plugin.Id + ".rank", writer);
        Read(oldData);
        var f = Fighter.Create(enemy.gameObject, true);
        Check(f.Level == 8 && Scaling.Record(enemy).Seed == 111 && f.Mana == f.MaxMana && f.Stamina == 100,
            "missing and truncated ranks load safely and four-field saves retain their roll with full resources");
        Scaling.Forget(enemy);
    }
    private static IEnumerator EnemyChecks(Player player)
    {
        var rat = EnemyAt(player, 100);
        var second = EnemyAt(player, 100);
        var avatar = UnityEngine.Object.Instantiate(SerializationManager.GetPrefabFromName("prefab_enemy_avatar"),
            player.transform.position, Quaternion.identity).GetComponent<Enemy>();
        yield return null;
        Check(Scaling.Level(avatar) == 25 && Scaling.Wilderness(new Vector2Int(90, 0), 0) == 25, "Avatar level 25 and wilderness ceiling");
        ContactChecks(player, avatar);
        LegacyRankChecks(second);
        var firstRoll = Fighter.Create(rat.gameObject, true);
        firstRoll.SetHP(firstRoll.MaxHP / 2);
        firstRoll.ChangeMana(-4); firstRoll.ChangeStamina(-12);
        var returned = Fighter.Create(rat.gameObject, true);
        Check((firstRoll.MaxHP, firstRoll.AttackPower, firstRoll.Speed, firstRoll.HP) ==
              (returned.MaxHP, returned.AttackPower, returned.Speed, returned.HP), "re-engagement preserves rolled stats and wounds");
        var bytes = SaveEnemy(rat); var otherBytes = SaveEnemy(second);
        var seed = Scaling.Record(rat).Seed; var otherSeed = Scaling.Record(second).Seed;
        Scaling.Forget(rat); Scaling.Forget(second);
        LoadEnemy(second, otherBytes); LoadEnemy(rat, bytes);
        var loaded = Fighter.Create(rat.gameObject, true);
        Check(returned.Mana == firstRoll.MaxMana - 4 && returned.Stamina == 88 &&
            loaded.Mana == returned.Mana && loaded.Stamina == returned.Stamina,
            "enemy mana and stamina carry through re-engagement and a native save");
        Check(seed != otherSeed && Scaling.Record(second).Seed == otherSeed && Scaling.Record(rat).Seed == seed &&
            Fighter.Create(rat.gameObject, true).HP == firstRoll.HP, "two co-located enemies retain independent rolls in native records");
        var types = (Dictionary<AbilitySet,List<Ability>>)AccessTools.Field(typeof(Enemy),"abilitySets").GetValue(null);
        var family = AccessTools.Field(typeof(Enemy), "abilitySet");
        var abilities = AccessTools.Field(typeof(Enemy), "abilities");
        var body = new GameObject("Enemy rehearsal");
        var signatures = new HashSet<EnemyAction>();
        foreach (var pair in types.Where(p => p.Key != AbilitySet.None && p.Key != AbilitySet.Avatar))
        {
            family.SetValue(rat, pair.Key); abilities.SetValue(rat, pair.Value);
            var hero = Dummy(body); var enemy = Fighter.Create(rat.gameObject, true);
            enemy.ChangeMana(enemy.MaxMana); enemy.ChangeStamina(enemy.MaxStamina);
            enemy.Speed = 1000;
            var battle = new Battle(new() { hero }, new() { enemy }, false);
            var used = new HashSet<Ability>();
            for (int i = 0; i < 12; i++)
            {
                if (battle.Round == 3) signatures.Add(enemy.EnemyAction);
                var intent = enemy.IntentAbility;
                battle.Commit(true); battle.Step();
                if (intent != null) used.Add(intent);
                if (!battle.Message.Contains(enemy.IntentName)) throw new Exception("Enemy action " + pair.Key + " / " + enemy.IntentName + ": " + battle.Message);
                hero.HP = hero.MaxHP; enemy.HP = enemy.MaxHP;
                battle.EndRound();
            }
            if (pair.Value.Any(a => a is not Ability_BasicAttack && !used.Contains(a))) throw new Exception("Skipped native ability " + pair.Key);
        }
        Check(signatures.Count == 20, "twenty ordinary enemy families execute distinct signatures and cycle through native specials");
        var rolls = new HashSet<(int hp,int attack,int armor,int speed)>();
        family.SetValue(rat, AbilitySet.GiantRat);
        for (int i = 1; i <= 32; i++)
        {
            Scaling.LoadRecord(rat, new EnemyRank { Seed = i, Level = 10 });
            var v = Scaling.Stats(rat, 10, 100); rolls.Add(v);
            if (v.hp < 66 || v.hp > 80 || v.attack < 23 || v.attack > 29 || v.armor < 0 || v.armor > 2 || v.speed < 21 || v.speed > 25)
                throw new Exception("Rat stat bounds " + v);
        }
        family.SetValue(rat, AbilitySet.Golem_Iron);
        var golem = Scaling.Stats(rat, 10, 100);
        Check(rolls.Count > 1 && golem.armor >= 2 && golem.speed <= 18 && golem.hp >= 101, "stat variance stays within family and level bounds");
        var boss = Fighter.Create(avatar.gameObject, true); boss.Speed = 1000;
        var defender = Dummy(body); defender.PlayerControlled = true; defender.DrainSanity = loss => player.sanity.Value -= loss;
        boss.ChangeMana(-boss.MaxMana); boss.ChangeStamina(-boss.MaxStamina);
        var depleted = new Battle(new() { defender }, new() { boss }, false);
        Check(boss.EnemyAction == EnemyAction.Strike && depleted.Commit(true) && depleted.Step() && boss.Mana == 3 && boss.Stamina == 6,
            "a depleted Avatar can make a basic strike and regain resources for later specials");
        boss.ChangeMana(boss.MaxMana); boss.ChangeStamina(boss.MaxStamina);
        var ritual = new Battle(new() { defender }, new() { boss }, false);
        Check(boss.EnemyAction == EnemyAction.Ritual && boss.Intent == boss, "Avatar telegraphs its native ritual");
        ritual.Commit(true); ritual.Step();
        var pedestal = ritual.Foes.Single(f => f.PedestalOwner == boss);
        Check(pedestal.Art && ritual.Foes.Any(f => f != boss && f.Enemy) && ritual.Targets(defender, Move.Attack).Contains(pedestal),
            "ritual raises a targetable native-art pedestal and calls an existing foe");
        ritual.EndRound();
        int sanity = player.sanity.Value;
        pedestal.Speed = 2000;
        ritual.Commit(true); ritual.Step();
        Check(ritual.Acting == pedestal && player.sanity.Value == sanity - 1, "pedestal drains native sanity on its next turn");
        player.sanity.Value = sanity;
        ritual.EndRound();
        Check(boss.EnemyAction == EnemyAction.Eclipse && Battle.IntentText(boss).Contains("All"), "Avatar telegraphs group eclipse");
        pedestal.SetHP(0);
        Check(!ritual.Targets(defender, Move.Attack).Contains(pedestal) && ritual.Deaths.Count == 0, "breaking pedestal clears it without a world kill");
        UnityEngine.Object.Destroy(body); UnityEngine.Object.Destroy(avatar.gameObject);
        UnityEngine.Object.Destroy(rat.gameObject); UnityEngine.Object.Destroy(second.gameObject);
        yield return null;
    }
}
