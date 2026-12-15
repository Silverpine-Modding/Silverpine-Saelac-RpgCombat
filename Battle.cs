using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SilverpineRpgCombat;

internal sealed class Order
{
    internal Fighter Actor, Target;
    internal Move Move;
    internal Item Item;
    internal Order(Fighter actor, Move move, Fighter target, Item item = null)
    { Actor = actor; Move = move; Target = target; Item = item; }
}

internal sealed partial class Battle
{
    internal readonly List<Fighter> Allies, Foes;
    internal readonly Dictionary<Fighter, Order> Orders = new();
    internal readonly List<Fighter> Deaths = new();
    internal readonly bool Spectator;
    internal int Round;
    internal Fighter Acting;
    internal string Message = "";
    internal string Cue, CustomCue;
    private List<Order> sequence;
    private int nextAction;
    internal bool Resolving => sequence != null;
    internal bool Won => !Foes.Exists(f => f.Alive);
    internal bool Lost => !Allies.Exists(f => f.Alive);
    internal Battle(List<Fighter> allies, List<Fighter> foes, bool spectator)
    { Allies = allies; Foes = foes; Spectator = spectator; Plan(); }
    internal IEnumerable<Fighter> Targets(Fighter actor, Move move)
    {
        if (Techniques.Self(move)) return new[] { actor };
        var team = actor.Foe == Techniques.Ally(move) ? Foes : Allies;
        return team.Where(f => f.Body && (Techniques.Revives(move) ? !f.Alive : f.Alive) &&
            (!(move is Move.Cover or Move.StandWatch or Move.Tempo) || f != actor));
    }
    internal IEnumerable<Item> Items(Fighter actor, Move move) => actor.Pack().Where(i => i != null &&
        actor.Medicine(i) > 0 && (move != Move.BreakBread || Fighter.Food(i)));
    internal void Plan()
    {
        sequence = null; nextAction = 0; Acting = null; Orders.Clear(); Manual.Clear(); Round++;
        foreach (var f in Allies.Concat(Foes))
        {
            if (!f.Alive) continue;
            if (!f.Enemy && f.PedestalOwner == null) f.RefreshGear();
            f.Guarding = f.Braced = f.Veil = f.Hidden = f.AmbushReady = f.Interrupted = f.Counter = false;
            f.Covering = f.SnaredBy = f.ForcedTarget = null;
        }
        foreach (var enemy in Foes.Concat(Allies.Where(f => f.Enemy || f.PedestalOwner != null)).Where(f => f.Alive))
        {
            if (enemy.Foe && enemy.Npc && !enemy.Enemy)
            {
                enemy.NpcIntent = Automatic(enemy); enemy.Intent = enemy.NpcIntent.Target;
                enemy.IntentName = Techniques.Name(enemy.NpcIntent.Move);
            }
            else PlanEnemy(enemy);
        }
        foreach (var f in Allies.Where(f => f.Alive && (Spectator || f.Training.Automatic || f.Enemy || f.PedestalOwner != null))) Orders[f] = f.Enemy || f.PedestalOwner != null ? new Order(f, Move.Attack, f.Intent) : Automatic(f);
    }
    internal Order Automatic(Fighter actor)
    {
        var side = actor.Foe ? Foes : Allies;
        var enemies = actor.Foe ? Allies : Foes;
        var ally = side.Where(a => a.Alive).OrderBy(a => a.HP / (float)a.MaxHP).FirstOrDefault();
        var fallen = Targets(actor, Move.HelpUp).FirstOrDefault();
        var skills = actor.Job.Progression().Where(s => s.level <= actor.Level && Ready(actor, s.move))
            .Select(s => s.move).Reverse().ToArray();
        if (fallen != null)
        {
            var revive = skills.FirstOrDefault(m => Techniques.Revives(m) || m == Move.MassTriage);
            return new(actor, revive == default ? Move.HelpUp : revive, revive == Move.MassTriage ? actor : fallen);
        }
        if (ally != null && ally.HP < ally.MaxHP * .55f)
        {
            foreach (var move in skills)
            {
                if (ArtSkill.ByMove.TryGetValue(move, out var art) && art.Friendly && art.Has(Effect.Recover))
                    return new(actor, move, art.Group ? actor : ally);
                if (move == Move.Poultice && ally.Regen == 0) return new(actor, move, ally);
            }
            if (actor.Training.AutoSupplies && Items(actor, Move.UseItem).FirstOrDefault() is Item supply)
                return new(actor, Move.UseItem, ally, supply);
        }
        var player = side.FirstOrDefault(a => a.PlayerControlled);
        var threatened = side.FirstOrDefault(f => f.Alive && f != actor && enemies.Any(e => e.Alive && e.Intent == f && e.HeavyIntent));
        if (threatened != null && skills.Contains(Move.StandWatch)) return new(actor, Move.StandWatch, threatened);
        if (actor.Npc && !actor.AssistOrder && actor.HasShield && Ready(actor, Move.Cover) && player != null && player.Alive && player != actor &&
            enemies.Any(e => e.Alive && e.Intent == player)) return new(actor, Move.Cover, player);
        var focus = player != null && Orders.TryGetValue(player, out var lead) && lead.Target?.Foe != actor.Foe && lead.Target?.Alive == true ? lead.Target : null;
        var target = focus ?? enemies.FirstOrDefault(f => f.Alive);
        foreach (var move in skills)
        {
            if (ArtSkill.ByMove.TryGetValue(move, out var art))
            {
                if (!art.Friendly && target != null) return new(actor, move, art.Group ? actor : target);
                if (threatened != null && art.Has(Effect.Guard | Effect.Veil)) return new(actor, move, art.Group ? actor : threatened);
            }
        }
        if (Round % 3 == 1 && target != null)
        {
            var opening = skills.FirstOrDefault(m => !Techniques.Ally(m) && !ArtSkill.ByMove.ContainsKey(m));
            if (opening != default) return new(actor, opening, target);
        }
        if (Round % 2 == 0 && skills.Length == 0 && (actor.Mana < actor.MaxMana || actor.Stamina < actor.MaxStamina))
            return new(actor, Move.Guard, actor);
        return new(actor, actor.Bow != null && Ready(actor, Move.Shoot) ? Move.Shoot : Move.Attack, target);
    }
    internal bool Ready(Fighter actor, Move move) => Recovery(actor, move) == 0 && SkillCost.For(move, actor).Affordable(actor) &&
        (move != Move.Shoot || actor.Ammunition() != null) && (move != Move.Cast || actor.Wand != null);
    internal bool Set(Order order)
    {
        if (Resolving || !Allies.Contains(order.Actor) || !order.Actor.Alive || !order.Actor.Moves().Contains(order.Move)
            || !Ready(order.Actor, order.Move) || !Targets(order.Actor, order.Move).Contains(order.Target)) return false;
        if (Techniques.UsesItem(order.Move) && !Items(order.Actor, order.Move).Contains(order.Item)) return false;
        Orders[order.Actor] = order;
        if (order.Actor.PlayerControlled)
            foreach (var follower in Allies.Where(f => f.Alive && f.AssistOrder && f.Training.Automatic && !Manual.Contains(f)))
                Orders[follower] = Automatic(follower);
        if (order.Actor.Npc) Manual.Add(order.Actor);
        return true;
    }
    private readonly HashSet<Fighter> Manual = new();
    internal bool Commit(bool fleeing = false)
    {
        if (Resolving || Won || Lost || (!fleeing && Allies.Any(f => f.Alive && !Orders.ContainsKey(f)))) return false;
        var actions = new List<Order>(Orders.Count + Foes.Count);
        if (!fleeing)
            foreach (var order in Orders.Values)
                if (order.Actor.Alive) actions.Add(order);
        foreach (var enemy in Foes)
            if (enemy.Alive) actions.Add(enemy.NpcIntent ?? new Order(enemy, Move.Attack, enemy.Intent));
        sequence = actions.OrderByDescending(o => Techniques.Priority(o.Move) + o.Actor.Speed + Mathf.RoundToInt(10 * Mathf.Clamp01(o.Actor.Gear.Speed)) - (o.Actor.Slow > 0 ? 6 : 0)).ToList();
        Manual.Clear();
        return true;
    }
    internal bool Step()
    {
        Cue = CustomCue = null;
        if (sequence == null || nextAction >= sequence.Count || Won || Lost) return false;
        var order = sequence[nextAction++];
        var a = Acting = order.Actor;
        if (!a.Alive) { Message = a.Name + " is down."; return true; }
        if (a.Stun > 0 || a.Interrupted)
        { a.Stun = Math.Max(0, a.Stun - 1); Message = a.Name + " loses the action."; return true; }
        var m = order.Move;
        var t = a.ForcedTarget?.Alive == true && a.Foe && !Support(a.EnemyAction) && !Techniques.Ally(m) && !Techniques.Self(m) ? a.ForcedTarget : order.Target;
        bool creature = a.Enemy || (a.Foe && !a.Npc) || a.PedestalOwner != null;
        bool groupAttack = creature && (Area(a.EnemyAction) || a.EnemyAction == EnemyAction.Shockwave);
        if (t == null || (!groupAttack && (Techniques.Revives(m) ? t.Alive || !t.Body : !t.Alive)))
        { Message = a.Name + "'s target is no longer available."; return true; }
        Message = a.Name + " uses " + Techniques.Name(m) + " on " + t.Name + ".";
        if (creature)
        {
            Cue = BattleAudio.EnemyCue(a); CustomCue = Fighter.Read<string>(a.IntentAbility, "soundName", null);
            EnemyAttack(a, t);
        }
        else
        {
            Cue = BattleAudio.PartyCue(a, m);
            Item sounding = m == Move.Shoot ? a.Bow : m == Move.Cast ? a.Wand : m == Move.Attack ? a.Weapon : null;
            CustomCue = CustomGear.Options(sounding)?.attackSound;
            Execute(a, m, t, order.Item);
        }
        return true;
    }
    private void Execute(Fighter a, Move m, Fighter t, Item item)
    {

        var cost = SkillCost.For(m, a);
        if (!cost.Affordable(a))
        {
            Cue = null; Message = a.Name + " needs " + cost.Label + " for " + Techniques.Name(m) + "."; return;
        }
        int heal = 0;
        if (Techniques.UsesItem(m))
        {
            heal = a.Medicine(item);
            if (heal <= 0 || !Items(a, m).Contains(item) || !a.Consume(item)) { Cue = null; Message = "That supply is gone."; return; }
        }
        if (m == Move.Shoot && (a.Bow == null || a.Ammunition()?.TakeCharge() != true))
        { Cue = null; Message = a.Name + " cannot fire."; return; }
        if (m == Move.Cast && Fighter.Magic(a.Wand) == null) { Cue = null; Message = a.Name + " cannot cast."; return; }
        cost.Pay(a);
        if (ArtSkill.ByMove.TryGetValue(m, out var art)) { UseArt(a, t, art); return; }
        switch (m)
        {
            case Move.Guard:
                a.Guarding = true; a.ChangeStamina(10); a.ChangeMana(4); break;
            case Move.Brace: a.Braced = a.Guarding = true; break;
            case Move.Cover:
            case Move.StandWatch:
                t.Covering = a; a.Guarding = true; a.Counter = m == Move.StandWatch; break;
            case Move.Provoke: t.ForcedTarget = a; a.Guarding = true; break;
            case Move.Snare: t.SnaredBy = a; break;
            case Move.Stalk: a.Hidden = a.AmbushReady = true; break;
            case Move.SteamVeil: t.Veil = true; break;
            case Move.ColdShock: t.Stun = t.Slow = 0; break;
            case Move.Tempo:
                Advance(t); break;
            case Move.Poultice: t.Poison = 0; t.Regen = 2; break;
            case Move.Appraise: t.Exposed = 1; break;
            case Move.HelpUp: case Move.Triage: t.SetHP(Math.Max(1, t.MaxHP / (m == Move.Triage ? 2 : 5))); break;
            case Move.UseItem:
            case Move.Delivery:
            case Move.BreakBread:
                Fighter other = null;
                if (m == Move.BreakBread)
                {
                    heal = Math.Max(1, heal * 2 / 3);
                    other = (a.Foe ? Foes : Allies).Where(f => f != t && f.Alive).OrderBy(f => f.HP / (float)f.MaxHP).FirstOrDefault();
                    other?.SetHP(other.HP + heal);
                }
                Feed(item, t, other); t.SetHP(t.HP + heal); break;
            case Move.Shoot:
                Strike(a, t, a.Bow, true); break;
            case Move.Sunder: t.Cracked = 3; Strike(a, t, a.Weapon); break;
            case Move.FaultLine: if (t.HeavyIntent) t.Interrupted = true; Strike(a, t, a.Weapon); break;
            case Move.ReelIn: if (t.RangedIntent) t.Interrupted = true; t.RangedIntent = false; Strike(a, t, a.Weapon); break;
            case Move.Cast:
                var wand = Fighter.Magic(a.Wand);
                var damageType = Fighter.Read(wand, "damageType", DamageType.Fire);
                string effect = Fighter.Read<object>(wand, "effectKind", null)?.ToString();
                if (effect == "Poison") t.Poison = 2;
                if (effect == "Stunned") t.Stun = 1;
                if (effect == "Slowed") t.Slow = 2;
                if (effect == "Burning") t.Burn = 2;
                Hit(t, Random.Range(Fighter.Read(wand, "minDamage", 8), Fighter.Read(wand, "maxDamage", 13) + 1) + a.Offense, damageType);
                a.Wear(a.Wand); break;
            case Move.Kindle:
            case Move.Frostbind:
                bool ice = m == Move.Frostbind;
                if (ice) t.Slow = 2;
                Hit(t, 12 + a.Offense, ice ? DamageType.Frost : DamageType.Fire); break;
            default:
                var melee = a.Weapon?.GetItemComponent<ItemComponent_MeleeWeapon>();
                int energy = Math.Max(0, Fighter.Read(melee, "energyCost", 5));
                bool tired = a.Stamina < energy;
                a.ChangeStamina(-energy);
                Strike(a, t, a.Weapon, false, tired); break;
        }
    }
    private static void Feed(Item item, Fighter target, Fighter other)
    {
        var edible = item?.GetItemComponent<ItemComponent_Edible>();
        if (edible == null) return;
        int food = Fighter.Read(edible, "hungerLoss", 0), water = Fighter.Read(edible, "thirstLoss", 0);
        int sanity = Fighter.Read(edible, "sanityGain", 0);
        if (other != null)
        {
            other.Eat(food / 2, water / 2, sanity / 2);
            food -= food / 2; water -= water / 2; sanity -= sanity / 2;
        }
        target.Eat(food, water, sanity);
        if ((target.PlayerControlled || other?.PlayerControlled == true) && Fighter.Read(edible, "wellFed", false))
            Player.Instance.statusEffectsTarget.AddStatusEffect(new StatusEffect_WellFed(), 1920, quiet: false);
    }
    private void Strike(Fighter a, Fighter t, Item item, bool ranged = false, bool tired = false)
    {
        int before = t.HP;
        int damage = Math.Max(1, a.Strike(item, ranged) / (tired ? 2 : 1));
        var melee = item?.GetItemComponent<ItemComponent_MeleeWeapon>();
        if (!ranged && melee != null && CustomGear.Roll(Fighter.Read(melee, "critChance", 0f) + a.Gear.Critical))
        { damage *= 2; Message += " Critical hit."; }
        Hit(t, damage);
        if (melee != null || (ranged && item != null)) a.Wear(item);
        Message += " " + (before - t.HP) + " damage.";
    }
    private void Hit(Fighter t, int amount, DamageType type = DamageType.Normal, Fighter source = null)
    {
        var attacker = source ?? Acting;
        if (attacker != null && attacker.Foe != t.Foe)
        {
            if (attacker.Confused > 0) amount = Math.Max(1, amount * 2 / 3);
            if (attacker.Rally > 0) { amount += Math.Max(1, amount / 2); attacker.Rally = 0; }
        }
        int defense = type == DamageType.True ? 0 : Math.Max(0, (t.Armor?.Invoke(type) ?? 0) - (t.Cracked > 0 ? 8 : 0));
        if (attacker != null && t.Exposed > 0) { amount *= 2; t.Exposed = 0; }
        if (type != DamageType.True && t.Cracked > 0) amount += Math.Max(1, amount / 4);
        amount = Math.Max(1, Mathf.CeilToInt(amount * Mathf.Pow(.5f, defense / 10f) * (t.Guarding ? .5f : 1f)));
        if (source != null || (Acting != null && Acting.Foe != t.Foe)) t.LastAttacker = (source ?? Acting).Body;
        t.SetHP(t.HP - amount);
        if (!t.Alive && t.Health && !t.PlayerControlled && !t.Essential && !Deaths.Contains(t)) Deaths.Add(t);
    }
    internal void EndRound()
    {
        Acting = null;
        foreach (var f in Allies.Concat(Foes).Where(f => f.Alive))
        {
            int healing = Mathf.FloorToInt(f.Gear.Regeneration);
            if (CustomGear.Roll(f.Gear.Regeneration - healing)) healing++;
            if (healing > 0 && f.HP < f.MaxHP) f.SetHP(f.HP + healing);
            if (f.Regen > 0) { f.SetHP(f.HP + Math.Max(4, f.MaxHP / 10)); f.Regen--; }
            if (f.Poison > 0) { f.Poison--; Hit(f, 3, DamageType.True); }
            if (f.Alive && f.Burn > 0) { f.Burn--; Hit(f, 4, DamageType.Fire); }
            f.Confused = Math.Max(0, f.Confused - 1);
            f.Cracked = Math.Max(0, f.Cracked - 1); f.Slow = Math.Max(0, f.Slow - 1);
        }
        if (!Won && !Lost) Plan();
    }
}
