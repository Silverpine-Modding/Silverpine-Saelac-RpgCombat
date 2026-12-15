using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SilverpineRpgCombat;

internal enum EnemyAction
{
    Strike, Projectile, Venom, Bubbles, ToxicBubbles, Screech, IceEruption, Shockwave, Sermon, MindRend, Ritual, PedestalPulse,
    Adhesion, Sear, AcidSplash, ColdCore, Siphon, Nightmare, Shatter, Leap, Scavenge, Dive, Whiteout, FrostFlurry,
    IronBulwark, FaultBurst, Constrict, Web, MireSurge, Afterglow, Offering, Judgment, Eclipse, HeavyBlow
}

internal sealed partial class Battle
{
    private static EnemyAction Signature(AbilitySet family) => family switch
    {
        AbilitySet.Ooze_Green => EnemyAction.Adhesion, AbilitySet.Ooze_Red => EnemyAction.Sear,
        AbilitySet.Ooze_Orange => EnemyAction.AcidSplash, AbilitySet.Ooze_Blue => EnemyAction.ColdCore,
        AbilitySet.Ooze_Purple => EnemyAction.Siphon, AbilitySet.Ooze_Black => EnemyAction.Nightmare,
        AbilitySet.Ooze_Frozen => EnemyAction.Shatter, AbilitySet.GiantFrog => EnemyAction.Leap,
        AbilitySet.GiantRat => EnemyAction.Scavenge, AbilitySet.GiantBat => EnemyAction.Dive,
        AbilitySet.Elemental_Ice => EnemyAction.Whiteout, AbilitySet.Elemental_Ice_Lesser => EnemyAction.FrostFlurry,
        AbilitySet.Golem_Iron => EnemyAction.IronBulwark, AbilitySet.Golem_Rock => EnemyAction.FaultBurst,
        AbilitySet.Serpent_Ice => EnemyAction.Constrict, AbilitySet.GiantSpider => EnemyAction.Web,
        AbilitySet.SwampFrog => EnemyAction.MireSurge, AbilitySet.Firefly => EnemyAction.Afterglow,
        AbilitySet.Cultist => EnemyAction.Offering, AbilitySet.Sentinel => EnemyAction.Judgment,
        AbilitySet.Avatar => EnemyAction.Eclipse, _ => EnemyAction.HeavyBlow
    };
    internal static EnemyAction Translate(Ability ability) => ability switch
    {
        Ability_Avatar => EnemyAction.Ritual, Ability_Sermon => EnemyAction.Sermon,
        Ability_HarmSanity => EnemyAction.MindRend, Ability_Ice => EnemyAction.IceEruption,
        Ability_Lines => EnemyAction.Shockwave, Ability_Screech => EnemyAction.Screech,
        Ability_ApplyStatusEffect => EnemyAction.Venom,
        Ability_SpawnStunBubbles => Fighter.Read(ability, "stunBubblePrefabName", "").Contains("toxic") ? EnemyAction.ToxicBubbles : EnemyAction.Bubbles,
        Ability_Projectile => EnemyAction.Projectile, Ability_BasicAttack => EnemyAction.Strike,
        _ => ability != null && (ability.range > 2 ||
            ability.GetType().FullName == "SilverpineMods.CustomEnemyLoader.CustomEnemyProjectileAbility") ? EnemyAction.Projectile : EnemyAction.Strike
    };
    internal static string ActionName(EnemyAction action, Ability style) => action switch
    {
        EnemyAction.Ritual => "Call to the Faceless", EnemyAction.PedestalPulse => "Sanity drain",
        EnemyAction.Venom => Fighter.Read<StatusEffect>(style, "statusEffect", null) is StatusEffect_FrostPoison ? "Frost venom" : "Venom",
        EnemyAction.Projectile => Fighter.Read<StatusEffect>(style, "statusEffect", null) switch {
            StatusEffect_Slowed => "Slowing glob", StatusEffect_Burning => "Fireball", StatusEffect_Stunned => "Frozen stinger", _ => "Stinger shot" },
        EnemyAction.Bubbles => "Stun bubbles", EnemyAction.ToxicBubbles => "Toxic bubbles", EnemyAction.IceEruption => "Ice eruption",
        EnemyAction.Shockwave => "Line shockwave", EnemyAction.MindRend => "Mind rend", EnemyAction.AcidSplash => "Acid splash",
        EnemyAction.ColdCore => "Cold core", EnemyAction.Leap => "Vaulting kick", EnemyAction.Scavenge => "Scavenger bite",
        EnemyAction.Dive => "Blindside dive", EnemyAction.IronBulwark => "Iron bulwark", EnemyAction.FrostFlurry => "Frost flurry",
        EnemyAction.FaultBurst => "Fault burst", EnemyAction.MireSurge => "Mire surge", EnemyAction.Offering => "Blood offering",
        EnemyAction.Eclipse => "Faceless eclipse", EnemyAction.HeavyBlow => "Heavy blow", _ => action.ToString()
    };
    private static bool Support(EnemyAction action) => action is EnemyAction.Ritual or EnemyAction.Sermon or EnemyAction.IronBulwark or EnemyAction.Offering;
    private static bool Area(EnemyAction action) => action is EnemyAction.Whiteout or EnemyAction.Eclipse or EnemyAction.IceEruption or EnemyAction.AcidSplash;
    internal static string IntentText(Fighter a) => a.IntentName + (Support(a.EnemyAction) ? "" :
        Area(a.EnemyAction) ? " → All" : a.EnemyAction == EnemyAction.Shockwave ? (a.Intent.Training.BackRow ? " → Back row" : " → Front row") : " → " + a.Intent.Name);

    private Ability ChooseAbility(Fighter actor)
    {
        var abilities = Fighter.Read<List<Ability>>(actor.Enemy, "abilities", null);
        if (abilities == null) return null;
        Ability basic = null, special = null;
        int basicUses = int.MaxValue, specialUses = int.MaxValue;
        foreach (var ability in abilities)
        {
            if (ability == null) continue;
            actor.AbilityUses.TryGetValue(ability, out int used);
            if (ability is Ability_BasicAttack)
            {
                if (used < basicUses) { basic = ability; basicUses = used; }
            }
            else if (used < specialUses && (!actor.AbilityReady.TryGetValue(ability, out int ready) || ready <= Round)
                && SkillCost.For(Translate(ability)).Affordable(actor))
            {
                if (used == 0) return ability;
                special = ability; specialUses = used;
            }
        }
        return special ?? basic;
    }
    private void PlanEnemy(Fighter actor)
    {
        var targets = actor.Foe ? Allies : Foes;
        int live = 0, front = 0;
        foreach (var target in targets)
            if (target.Alive) { live++; if (!target.Training.BackRow) front++; }
        if (live == 0) return;
        Ability style = null;
        EnemyAction action = Round % 3 == 0 ? Signature(Scaling.Family(actor.Enemy)) : EnemyAction.Strike;
        if (actor.PedestalOwner != null) action = EnemyAction.PedestalPulse;
        else if (Round % 3 != 0 || !SkillCost.For(action).Affordable(actor))
        {
            style = ChooseAbility(actor);
            action = Translate(style);
        }
        actor.IntentAbility = style;
        actor.EnemyAction = action;
        actor.HeavyIntent = Round % 3 == 0 && action != EnemyAction.Strike && !Support(action) || action is EnemyAction.IceEruption or EnemyAction.Shockwave;
        actor.RangedIntent = Area(action) || style?.range > 2 || action is EnemyAction.PedestalPulse or EnemyAction.Dive or EnemyAction.Projectile
            or EnemyAction.Web or EnemyAction.Afterglow or EnemyAction.FrostFlurry or EnemyAction.Leap;
        actor.IntentName = ActionName(action, style);
        if (Support(action)) { actor.Intent = actor; return; }
        bool frontOnly = !actor.RangedIntent && front > 0;
        int index = Random.Range(0, frontOnly ? front : live);
        foreach (var target in targets)
            if (target.Alive && (!frontOnly || !target.Training.BackRow) && index-- == 0) { actor.Intent = target; break; }
    }
    private void EnemyAttack(Fighter a, Fighter target)
    {
        var action = a.EnemyAction;
        var cost = SkillCost.For(action);
        if (!cost.Affordable(a)) { Cue = null; Message = a.Name + " lacks the resources for " + a.IntentName + "."; return; }
        cost.Pay(a);
        if (action == EnemyAction.Strike) { a.ChangeStamina(6); a.ChangeMana(3); }
        var style = a.IntentAbility;
        var friends = a.Foe ? Foes : Allies;
        var opponents = a.Foe ? Allies : Foes;
        if (style != null)
        {
            a.AbilityUses.TryGetValue(style, out int used); a.AbilityUses[style] = used + 1;
            if (style is not Ability_BasicAttack) a.AbilityReady[style] = Round + Mathf.Clamp(1 + (style.cooldown + 1) / 2, 2, 5);
        }
        Message = a.Name + " uses " + a.IntentName + ".";
        if (action == EnemyAction.Ritual) { RaisePedestal(a, friends); return; }
        if (action == EnemyAction.Sermon)
        {
            foreach (var ally in friends.Where(f => f.Alive)) ally.Rally = 1;
            Message += " Its side gains strength for the next strike."; return;
        }
        if (action == EnemyAction.Offering)
        {
            var wounded = friends.Where(f => f.Alive).OrderBy(f => f.HP / (float)f.MaxHP).First();
            if (wounded != a) a.SetHP(Math.Max(1, a.HP - Math.Max(1, a.MaxHP / 12)));
            wounded.SetHP(wounded.HP + Math.Max(1, wounded.MaxHP / 5)); wounded.Rally = 1;
            Message += " " + wounded.Name + " recovers and gains strength."; return;
        }
        if (action == EnemyAction.IronBulwark) { a.Guarding = a.Braced = true; a.Regen = 2; Message += " It braces and begins repairing."; return; }
        foreach (var sentry in opponents)
        {
            if (!sentry.AmbushReady || !sentry.Alive) continue;
            sentry.AmbushReady = false;
            Hit(a, sentry.Strike(null), source: sentry);
            Message += " " + sentry.Name + " ambushes " + a.Name + ".";
            if (!a.Alive) return;
            break;
        }
        if (!Area(action) && action != EnemyAction.Shockwave) { ResolveEnemyHit(a, target); return; }
        foreach (var victim in opponents)
        {
            if (!a.Alive) break;
            if (victim.Alive && (action != EnemyAction.Shockwave || victim.Training.BackRow == target.Training.BackRow))
                ResolveEnemyHit(a, victim);
        }
    }
    private void RaisePedestal(Fighter avatar, List<Fighter> side)
    {
        // Use prefab artwork only. A battle prop has no world AI, turn callbacks, loot or XP.
        side.RemoveAll(f => f.PedestalOwner == avatar && !f.Alive);
        if (side.Count(f => f.PedestalOwner == avatar) < 2)
        {
            var prefab = Resources.Load<GameObject>("Prefabs/prefab_avatar_pedestal");
            if (prefab)
            {
                int hp = 12 + avatar.Level;
                side.Add(new Fighter { Name = "Dread pedestal", Body = prefab, Art = prefab.GetSpriteRendererExtended()?.sprite,
                    Foe = avatar.Foe, Training = new Training(), Level = avatar.Level, HP = hp, MaxHP = hp, Speed = 1, PedestalOwner = avatar });
                Message += " A dread pedestal rises.";
            }
        }
        if (avatar.RitualCalls >= 2 || Enemy.allEnemies == null) return;
        Enemy answer = null;
        float nearest = 12 * 12;
        Vector2 origin = avatar.Body.transform.position;
        foreach (var e in Enemy.allEnemies)
        {
            if (!e || !e.isActiveAndEnabled) continue;
            float distance = ((Vector2)e.transform.position - origin).sqrMagnitude;
            if (distance > nearest || (answer && distance == nearest) || Plugin.Pacified(e) ||
                Fighter.Read(e, "passive", false) || !e.TryGetComponent<Damagable>(out var health) || health.HP <= 0 ||
                InBattle(Allies, e.gameObject) || InBattle(Foes, e.gameObject)) continue;
            if (!TurfCollider.CanPositionsSeeEachOtherAdvanced(avatar.Body.transform.GetVector2IntPosition(), e.transform.GetVector2IntPosition())) continue;
            nearest = distance; answer = e;
        }
        if (!answer) return;
        var reinforcement = Fighter.Create(answer.gameObject, avatar.Foe);
        side.Add(reinforcement); avatar.RitualCalls++;
        Message += " " + reinforcement.Name + " answers the call.";
    }
    private static bool InBattle(List<Fighter> side, GameObject body)
    {
        foreach (var f in side) if (f.Body == body) return true;
        return false;
    }
    private void ResolveEnemyHit(Fighter a, Fighter t)
    {
        var action = a.EnemyAction;
        if (!a.RangedIntent && t.SnaredBy?.Alive == true)
        { t.SnaredBy = null; Message += " A snare stops the attack."; return; }
        if (a.RangedIntent && t.Veil) { t.Veil = false; Message += " Steam shields " + t.Name + "."; return; }
        if (t.Hidden) { Message += " " + t.Name + " stays hidden."; return; }
        bool intercepted = t.Covering?.Alive == true;
        if (intercepted) t = t.Covering;
        var melee = t.Weapon?.GetItemComponent<ItemComponent_MeleeWeapon>();
        if (!a.RangedIntent && action != EnemyAction.Venom && action != EnemyAction.MindRend && melee != null &&
            CustomGear.Roll(Fighter.Read(melee, "parryChance", 0f) + t.Gear.Parry))
        { Message += " " + t.Name + " parries."; return; }
        var style = a.IntentAbility;
        int power = Math.Max(3, a.AttackPower);
        var type = Fighter.Read(style, "damageType", DamageType.Normal);
        if (style is Ability_BasicAttack or Ability_Projectile or Ability_Lines || action == EnemyAction.Projectile)
            power += style == null ? 0 : Random.Range(Math.Max(0, style.minPower), Math.Max(0, Math.Max(style.minPower, style.maxPower)) + 1) / 2;
        if (a.Enemy && a.Enemy.enraged) power += power / 2;
        int percent = 100;
        switch (action)
        {
            case EnemyAction.Ritual: return;
            case EnemyAction.PedestalPulse: case EnemyAction.MindRend:
                int loss = action == EnemyAction.PedestalPulse ? 1 : style is Ability_HarmSanity
                    ? Math.Max(0, Random.Range(style.minPower, Math.Max(style.minPower, style.maxPower) + 1)) : Random.Range(5, 16);
                if (t.Guarding) loss /= 2;
                if (t.DrainSanity != null) { t.DrainSanity(loss); Message += " " + t.Name + " loses " + loss + " sanity."; }
                else { t.ChangeStamina(-loss); t.Confused = 2; Message += " " + t.Name + " is disoriented."; }
                return;
            case EnemyAction.Screech: t.Confused = 2; Message += " " + t.Name + " is confused and deals less damage."; return;
            case EnemyAction.Venom: Inflict(t, Fighter.Read<StatusEffect>(style, "statusEffect", null)); Message += " " + t.Name + " is afflicted."; return;
            case EnemyAction.Projectile: Inflict(t, Fighter.Read<StatusEffect>(style, "statusEffect", null)); break;
            case EnemyAction.Bubbles: case EnemyAction.ToxicBubbles:
                t.Stun = 1; if (action == EnemyAction.ToxicBubbles) t.Poison = 2; percent = 40; break;
            case EnemyAction.IceEruption: case EnemyAction.Whiteout:
                t.Slow = action == EnemyAction.Whiteout ? 3 : 2; type = DamageType.Frost; percent = 70; break;
            case EnemyAction.Shockwave: percent = 85; break;
            case EnemyAction.Adhesion: t.Slow = 3; percent = 80; break;
            case EnemyAction.Sear: t.Burn = 2; type = DamageType.Fire; break;
            case EnemyAction.AcidSplash: t.Cracked = 2; percent = 55; break;
            case EnemyAction.ColdCore: type = DamageType.Frost; a.Guarding = true; break;
            case EnemyAction.Nightmare: t.Confused = 2; percent = 110; break;
            case EnemyAction.Shatter: percent = t.Slow > 0 || t.Stun > 0 ? 150 : 105; type = DamageType.Frost; break;
            case EnemyAction.Leap: percent = t.Training.BackRow ? 150 : 110; break;
            case EnemyAction.Scavenge: percent = t.HP * 2 < t.MaxHP ? 130 : 85; break;
            case EnemyAction.Dive: percent = t.Confused > 0 ? 150 : 100; break;
            case EnemyAction.FrostFlurry: t.Slow = 2; type = DamageType.Frost; percent = 110; break;
            case EnemyAction.FaultBurst: t.Cracked = 3; break;
            case EnemyAction.Constrict: percent = t.Poison > 0 ? 140 : 95; t.Slow = 2; break;
            case EnemyAction.Web: t.Slow = 3; percent = 45; break;
            case EnemyAction.MireSurge: t.Poison = 3; percent = 95; break;
            case EnemyAction.Afterglow: t.Confused = 2; percent = 80; break;
            case EnemyAction.Judgment: percent = t.Guarding ? 80 : 155; break;
            case EnemyAction.Eclipse: percent = 55 + 18 * (a.Foe ? Foes : Allies).Count(f => f.PedestalOwner == a && f.Alive); break;
            case EnemyAction.HeavyBlow: percent = 135; break;
        }
        int before = t.HP;
        Hit(t, power * percent / 100, type, a);
        int damage = before - t.HP;
        if (action is EnemyAction.Siphon or EnemyAction.Scavenge) a.SetHP(a.HP + Math.Max(1, damage / (action == EnemyAction.Siphon ? 2 : 3)));
        if (action is EnemyAction.Web or EnemyAction.Adhesion && t.Alive) t.Exposed = 1;
        Message += " " + t.Name + " takes " + damage + ".";
        if (damage > 0 && a.Alive && CustomGear.Roll(t.Gear.Reflect))
        { Hit(a, power * percent / 100, type, t); Message += " Reflected."; }
        if (a.Alive && t.Alive && (t.Counter || t.Braced) && (!a.RangedIntent || (intercepted && t.Counter)))
        { Hit(a, t.Strike(t.Weapon), source: t); Message += " " + t.Name + " counters."; }
    }
    private static void Inflict(Fighter target, StatusEffect effect)
    {
        switch (effect)
        {
            case StatusEffect_FrostPoison: target.Poison = target.Slow = 3; break;
            case StatusEffect_Poison: target.Poison = 3; break;
            case StatusEffect_Stunned: target.Stun = 1; break;
            case StatusEffect_Confused: target.Confused = 2; break;
            case StatusEffect_Burning: target.Burn = 2; break;
            case StatusEffect_Slowed: target.Slow = 2; break;
        }
    }
}
