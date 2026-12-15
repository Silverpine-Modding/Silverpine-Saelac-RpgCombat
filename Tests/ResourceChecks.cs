using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat.Checks;

public sealed partial class Checks
{
    private static Item Ration() => new("Test ration", "pastry", "", 3, ItemCategory.Food, ItemSound.None, 0,
        new ItemComponent_Edible(8, 4, 3));

    private static void SkillResourceChecks()
    {
        var body = new GameObject("Resource rehearsal");
        var caster = Dummy(body); caster.Training.Active = "Hedge Mage"; caster.Speed = 1000;
        var first = Dummy(body, true); var second = Dummy(body, true);
        var battle = new Battle(new() { caster }, new() { first, second }, false);
        Check(Profession.All.All(job => job.Progression().All(s => {
            var cost = SkillCost.For(s.move);
            return cost.MP + cost.SP > 0 && cost.MP <= job.ManaAt(s.level) && cost.SP <= 100;
        })), "all profession skills have affordable costs at their unlock levels");
        int full = caster.Mana;
        Check(battle.Set(new(caster, Move.Kindle, first)) && battle.Set(new(caster, Move.CinderRing, caster)) &&
            battle.Commit() && caster.Mana == full, "planning, revising and committing leave resources available until execution");
        battle.Step();
        Check(first.HP < 400 && second.HP < 400 && caster.Mana == full - 7 && caster.Stamina == 100,
            "one group spell hits both enemies and costs seven mana once");
        battle.EndRound();
        battle.Set(new(caster, Move.Kindle, first)); battle.Commit();
        first.SetHP(0); battle.Step();
        Check(caster.Mana == full - 7 && battle.Cue == null, "a lost target costs no mana");
        battle.EndRound();
        battle.Set(new(caster, Move.Kindle, second)); battle.Commit(); caster.Stun = 1; battle.Step();
        Check(caster.Mana == full - 7, "an interrupted spell costs no mana");
        caster.Training.Active = "Forest Spirit";
        caster.ChangeMana(-1000); caster.ChangeStamina(-1000);
        battle.EndRound();
        caster.ChangeMana(3); caster.ChangeStamina(3);
        Check(!battle.Set(new(caster, Move.Stalk, caster)), "a hybrid skill needs sufficient stamina");
        caster.ChangeStamina(1); caster.ChangeMana(-1);
        Check(!battle.Set(new(caster, Move.Stalk, caster)), "a hybrid skill also needs sufficient mana");
        caster.ChangeMana(1); battle.Set(new(caster, Move.Stalk, caster)); battle.Commit(); battle.Step();
        Check(caster.Hidden && caster.Mana == 0 && caster.Stamina == 0, "a hybrid skill can spend the last point of both pools");
        int before = second.HP, casterHP = caster.HP;
        Check(battle.Step() && second.HP < before && caster.HP == casterHP && caster.Hidden && !caster.AmbushReady,
            "Stalk ambushes a direct attacker while protecting a solo caster");
        battle.EndRound();
        Check(battle.Ready(caster, battle.Automatic(caster).Move), "automatic orders select an affordable move");
        battle.Set(new(caster, Move.Guard, caster)); battle.Commit(); battle.Step();
        Check(caster.Mana == 4 && caster.Stamina == 10 && caster.Guarding, "Guard restores four mana and ten stamina");
        battle.EndRound();
        caster.Training.Active = "Field Baker";
        var ration = Ration(); caster.Pack = () => new[] { ration };
        Check(battle.Set(new(caster, Move.BreakBread, caster, ration)) && battle.Commit() && battle.Step() && caster.Stamina == 10,
            "a missing meal leaves the baker's stamina untouched");
        var partner = Dummy(body);
        var enemy = Dummy(body, true);
        var volley = new Battle(new() { caster, partner }, new() { enemy }, false);
        enemy.EnemyAction = EnemyAction.Whiteout; enemy.Intent = partner;
        volley.Commit(true); partner.SetHP(0);
        Check(volley.Step() && caster.HP < casterHP && partner.HP == 0,
            "a group attack still hits surviving targets when the original target goes down");
        var surprise = Dummy(body, true);
        var extra = Dummy(body, true);
        var stalker = Dummy(body); stalker.Training.Active = "Forest Spirit";
        var hide = new Battle(new() { stalker }, new() { surprise, extra }, false);
        hide.Set(new(stalker, Move.Stalk, stalker)); hide.Commit();
        while (hide.Step()) { }
        Check(stalker.HP == 400 && (surprise.HP < 400) != (extra.HP < 400),
            "Stalk protects for the entire round but ambushes only once");
        var unarmed = Dummy(body); unarmed.Speed = 500;
        int wear = 0; unarmed.Wear = _ => wear++;
        unarmed.Held = () => ration; unarmed.Worn = () => new[] { ration };
        ration.name = "Wand-shaped pastry";
        var punch = new Battle(new() { unarmed }, new() { extra }, false);
        punch.Set(new(unarmed, Move.Attack, extra)); punch.Commit(); punch.Step();
        Check(unarmed.Wand == null && wear == 0 && extra.HP < 400, "unarmed attacks leave unrelated held items intact and names alone do not unlock Cast");
        var minstrel = Dummy(body); minstrel.Training.Active = "Minstrel";
        var slow = Dummy(body); slow.Speed = 1;
        var fast = Dummy(body, true); fast.Speed = 30;
        var queue = new Battle(new() { minstrel, slow }, new() { fast }, false);
        queue.Set(new(minstrel, Move.Tempo, slow)); queue.Set(new(slow, Move.Attack, fast));
        Check(queue.Commit() && !queue.Commit() && queue.Step() && queue.Acting == minstrel &&
            queue.Step() && queue.Acting == slow && queue.Step() && queue.Acting == fast && !queue.Step(),
            "Tempo moves an order ahead of a faster enemy and each order executes once");
        var fisher = Dummy(body); fisher.Training.Active = "Fisher";
        var shot = new Battle(new() { fisher }, new() { fast }, false);
        fast.RangedIntent = true;
        shot.Set(new(fisher, Move.ReelIn, fast)); shot.Commit(); shot.Step(); shot.Step();
        Check(fisher.HP == 400 && fast.Interrupted && shot.Cue == null, "Reel In interrupts a faster ranged attacker before its shot");
        fast.Poison = fast.Exposed = fast.Cracked = 1;
        int beforePoison = fast.HP;
        shot.EndRound();
        Check(beforePoison - fast.HP == 3 && fast.Exposed == 1, "poison leaves a marked weakness available for the next attack");
        UnityEngine.Object.Destroy(body);
    }

    private static void CompanionRecoveryChecks(Player player, NeuralNPC npc)
    {
        var ally = Fighter.Create(npc.gameObject, false);
        var person = CompanionParty.CompanionBattleApi.Get(npc);
        int energy = person.Energy, sanity = person.Sanity, hp = person.HP, lastMeal = person.LastMeal, mana = ally.Mana;
        bool sleeping = npc.sleeping;
        var world = WorldInfoManager.Instance; int turn = world.TotalTurnCount;
        var setTurn = AccessTools.PropertySetter(typeof(WorldInfoManager), nameof(world.TotalTurnCount));
        try
        {
            var ration = Ration(); player.worldInventory.inventory.TryAddItem(ration);
            var personType = person.GetType();
            AccessTools.Method(personType, "Accept").Invoke(person, new object[] { ration, false });
            ally.ChangeMana(-1000); person.Energy = 10; person.Sanity = 99; person.LastMeal = -2000; npc.sleeping = false;
            var snack = AccessTools.Method(personType.Assembly.GetType("CompanionParty.Supplies"), "Snack");
            snack.Invoke(null, new object[] { person, false });
            Check(ally.Mana == 1 && person.Energy == 18 && person.Sanity == 100,
                "a recruit's real snack restores stamina and grants mana for the effective sanity gain");
            setTurn.Invoke(world, new object[] { turn - turn % 6 });
            npc.sleeping = true; person.Sanity = 95; person.HP = person.LastMaxHP - 3;
            AccessTools.Method(typeof(NeuralNPC), "OnPostProcessTurn").Invoke(npc, null);
            Check(ally.Mana == 2 && person.Energy == 20 && person.Sanity == 96 && person.HP == person.LastMaxHP - 2,
                "a sleeping recruit regenerates their own HP, stamina, sanity and mana");
        }
        finally
        {
            setTurn.Invoke(world, new object[] { turn }); npc.sleeping = sleeping;
            person.Energy = energy; person.Sanity = sanity; person.HP = hp; person.LastMeal = lastMeal;
            ally.ChangeMana(mana - ally.Mana);
        }
    }

    private static void RecoveryChecks(Player player)
    {
        string original = Campaign.Capture();
        int hp = player.damagable.HP, sanity = player.sanity.Value, energy = player.energy.Value;
        int hunger = player.hunger.Value, thirst = player.thirst.Value, rest = player.rest.Value;
        var world = WorldInfoManager.Instance;
        var setTurn = AccessTools.PropertySetter(typeof(WorldInfoManager), nameof(world.TotalTurnCount));
        int turn = world.TotalTurnCount;
        try
        {
            var hero = Fighter.Create(player.gameObject, false);
            var legacy = new Training();
            Check(legacy.CurrentMana(30) == 30 && legacy.StaminaPoints == 100, "characters from older saves start with full combat resources");
            player.energy.ChangeQuiet(10 - player.energy.Value);
            player.sanity.ChangeQuiet(player.sanity.max - 2 - player.sanity.Value);
            hero.ChangeMana(-hero.MaxMana);
            player.sanity.Value += 8; player.sanity.ChangeQuiet(5);
            Check(hero.Mana == 2 && hero.Stamina == 10, "sanity recovery grants only the mana actually recovered");
            player.sanity.ChangeQuiet(-4); player.sanity.ChangeQuiet(3);
            Check(hero.Mana == 5, "quiet sanity recovery grants mana and sanity loss leaves it unchanged");
            player.hunger.ChangeQuiet(3 - player.hunger.Value); player.thirst.ChangeQuiet(10 - player.thirst.Value);
            player.energy.ChangeQuiet(10 - player.energy.Value);
            var meal = Ration(); player.worldInventory.inventory.TryAddItem(meal);
            var body = new GameObject("Food rehearsal");
            var enemy = Dummy(body, true); hero.Speed = 1000;
            var battle = new Battle(new() { hero }, new() { enemy }, false);
            Check(battle.Set(new(hero, Move.UseItem, hero, meal)) && battle.Commit() && battle.Step() &&
                player.hunger.Value == 0 && player.thirst.Value == 6 && hero.Stamina == 13 && hero.Mana == 6 &&
                !player.worldInventory.inventory.ContainsItem(meal), "eating in battle restores hunger, thirst and the corresponding effective stamina and mana once");
            player.hunger.Value += 5; player.hunger.Value -= 3;
            Check(hero.Stamina == 16, "overworld hunger relief restores stamina and increasing hunger never spends it");
            UnityEngine.Object.Destroy(body);
            var saved = Campaign.Capture(); Campaign.Restore(saved);
            var t = Campaign.Current.For(null);
            int max = t.Job.ManaAt(t.Level(t.Active));
            Check(t.CurrentMana(max) == 6, "the player's remaining mana survives a campaign round trip");
            t.Active = "Hedge Mage";
            Check(t.CurrentMana(30) == 6 * 30 / max, "profession changes carry the same fraction of mana");
            t.Active = "Blacksmith";
            setTurn.Invoke(world, new object[] { turn - turn % 6 });
            player.damagable.HP = player.damagable.MaxHP - 4;
            player.rest.ChangeQuiet(player.rest.max - 4 - player.rest.Value);
            player.energy.ChangeQuiet(player.energy.max - 5 - player.energy.Value);
            player.sanity.ChangeQuiet(player.sanity.max - 2 - player.sanity.Value);
            int food = player.hunger.Value, water = player.thirst.Value, mp = t.CurrentMana(max);
            new StatusEffect_Sleeping(false).OnPostProcessTurn();
            Check(player.damagable.HP >= player.damagable.MaxHP - 3 && player.rest.Value >= player.rest.max - 3 &&
                player.energy.Value == player.energy.max - 3 && player.sanity.Value == player.sanity.max - 1 &&
                t.CurrentMana(max) == mp + 1 && player.hunger.Value == food && player.thirst.Value == water,
                "ground sleep recovers HP, rest, stamina, sanity and mana while preserving hunger and thirst");
            player.sanity.ChangeQuiet(1);
            player.rest.ChangeQuiet(player.rest.max); player.energy.ChangeQuiet(player.energy.max);
            player.damagable.HP = player.damagable.MaxHP;
            t.ChangeMana(max, -1000); t.ChangeMana(max, max - 1);
            bool waiting = RestRecovery.RestForSleep(player.rest) <= 95;
            new StatusEffect_Sleeping(true).OnPostProcessTurn();
            Check(waiting && RestRecovery.RestForSleep(player.rest) == 100 && t.CurrentMana(max) == max &&
                player.hunger.Value == food && player.thirst.Value == water, "bed sleep restores the last mana point even at full sanity and rest");
            var checkRest = AccessTools.Method(typeof(RestRecovery), nameof(RestRecovery.RestForSleep));
            var patched = Harmony.GetAllPatchedMethods().Where(m => m.DeclaringType == typeof(Bed) || m.DeclaringType?.DeclaringType == typeof(Bed));
            var inspect = typeof(PatchProcessor).GetMethods().Single(m => m.Name == "GetCurrentInstructions" && m.GetParameters()[1].ParameterType == typeof(int));
            bool ChecksRest(System.Reflection.MethodBase m) =>
                ((System.Collections.Generic.IEnumerable<CodeInstruction>)inspect.Invoke(null, new object[] { m, int.MaxValue, null })).Any(op => op.Calls(checkRest));
            Check(patched.Any(ChecksRest) && ChecksRest(AccessTools.Method(typeof(StatusEffect_Sleeping), nameof(StatusEffect_Sleeping.OnPostProcessTurn))),
                "the native Until Rested entry and wake-up checks both consider all recoverable stats");
        }
        finally
        {
            setTurn.Invoke(world, new object[] { turn });
            player.damagable.HP = hp; player.hunger.ChangeQuiet(hunger - player.hunger.Value);
            player.thirst.ChangeQuiet(thirst - player.thirst.Value); player.sanity.ChangeQuiet(sanity - player.sanity.Value);
            player.rest.ChangeQuiet(rest - player.rest.Value); player.energy.ChangeQuiet(energy - player.energy.Value);
            Campaign.Restore(original);
        }
    }
}
