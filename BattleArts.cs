using System;
using System.Linq;
using UnityEngine;

namespace SilverpineRpgCombat;

internal sealed partial class Battle
{
    internal int Recovery(Fighter actor, Move move) =>
        actor.ArtReady.TryGetValue(move, out int ready) ? Math.Max(0, ready - Round) : 0;

    private void Advance(Fighter target)
    {
        int index = sequence.FindIndex(nextAction, o => o.Actor == target);
        if (index <= nextAction) return;
        var next = sequence[index]; sequence.RemoveAt(index); sequence.Insert(nextAction, next);
    }
    private void UseArt(Fighter actor, Fighter target, ArtSkill art)
    {
        actor.ArtReady[art.Move] = Round + (art.Level == Training.MaxLevel ? 3 : 2);
        var friends = actor.Foe ? Foes : Allies;
        var foes = actor.Foe ? Allies : Foes;
        var targets = art.Group ? (art.Friendly ? friends : foes)
            .Where(f => f.Body && (f.Alive || art.Aim == Aim.AlliesIncludingFallen)).ToArray() : new[] { target };
        int damage = 0, healing = 0;
        foreach (var f in targets)
        {
            if (!art.Friendly)
            {
                int power = Mathf.RoundToInt(actor.Strike(actor.Weapon) * art.Power / 100f);
                if ((art.Has(Effect.Exploit) && f.Cracked > 0) || (art.Has(Effect.Thermal) && (f.Burn > 0 || f.Slow > 0)))
                    power += power / 2;
                int before = f.HP;
                Hit(f, power, art.Has(Effect.Burn) ? DamageType.Fire : art.Move is Move.ColdSnap or Move.WinterSeal ? DamageType.Frost : DamageType.Normal, actor);
                damage += before - f.HP;
            }
            if (art.Friendly && (!f.Alive ? art.Has(Effect.Revive) : art.Has(Effect.Recover)))
            {
                int before = f.HP;
                f.SetHP(f.HP + Math.Max(1, f.MaxHP * art.Power / 100));
                healing += f.HP - before;
            }
            if (!f.Alive) continue;
            if (art.Has(Effect.Cleanse)) f.Stun = f.Poison = f.Slow = f.Burn = f.Confused = f.Cracked = f.Exposed = 0;
            if (art.Has(Effect.Slow)) f.Slow = 3;
            if (art.Has(Effect.Poison)) f.Poison = 3;
            if (art.Has(Effect.Crack)) f.Cracked = 3;
            if (art.Has(Effect.Expose)) f.Exposed = 1;
            if (art.Has(Effect.Regen)) f.Regen = 3;
            if (art.Has(Effect.Burn)) f.Burn = 3;
            if (art.Has(Effect.Guard)) f.Guarding = true;
            if (art.Has(Effect.Counter)) f.Counter = true;
            if (art.Has(Effect.Veil)) f.Veil = true;
            if (art.Has(Effect.Quick)) Advance(f);
            if (art.Has(Effect.Rally)) f.Rally = 1;
            if (art.Has(Effect.Taunt)) { f.ForcedTarget = actor; actor.Guarding = true; }
            if (art.Has(Effect.Interrupt) || (art.Has(Effect.InterruptHeavy) && f.HeavyIntent) ||
                (art.Has(Effect.InterruptRanged) && f.RangedIntent)) f.Interrupted = true;
        }
        if (art.Has(Effect.RallySelf)) actor.Rally = 1;
        if (art.Has(Effect.RallyTeam)) foreach (var f in friends.Where(f => f.Alive)) f.Rally = 1;
        if (art.Has(Effect.Leech)) actor.SetHP(actor.HP + damage / 4);
        Message = actor.Name + " uses " + art.Name + (art.Group ? " on the group." : " on " + target.Name + ".");
        if (damage > 0) Message += " " + damage + " damage.";
        if (healing > 0) Message += " " + healing + " HP restored.";
    }
}
