using System;
using System.Collections.Generic;
using System.Linq;

namespace SilverpineRpgCombat;

internal enum Aim { Enemy, Enemies, Ally, Allies, Fallen, AlliesIncludingFallen }

[Flags]
internal enum Effect
{
    Guard = 1 << 0,
    Interrupt = 1 << 1,
    Crack = 1 << 2,
    Counter = 1 << 3,
    Recover = 1 << 4,
    Slow = 1 << 5,
    Poison = 1 << 6,
    Expose = 1 << 7,
    InterruptHeavy = 1 << 8,
    Cleanse = 1 << 9,
    Revive = 1 << 10,
    Regen = 1 << 11,
    Burn = 1 << 12,
    Taunt = 1 << 13,
    Rally = 1 << 14,
    Exploit = 1 << 15,
    Quick = 1 << 16,
    Veil = 1 << 17,
    InterruptRanged = 1 << 18,
    Leech = 1 << 19,
    RallySelf = 1 << 20,
    Thermal = 1 << 21,
    RallyTeam = 1 << 22
}

internal sealed class ArtSkill
{
    internal readonly Move Move;
    internal readonly int Level, Power;
    internal readonly string Name, Description;
    internal readonly Aim Aim;
    internal readonly SkillCost Cost;
    internal readonly Effect Effects;
    internal ArtSkill(Move move, int level, string name, Aim aim, Effect effects, int power, SkillCost cost, string description)
    { Move = move; Level = level; Name = name; Aim = aim; Effects = effects; Power = power; Cost = cost; Description = description; }
    internal bool Has(Effect effect) => (Effects & effect) != 0;
    internal bool Friendly => Aim != Aim.Enemy && Aim != Aim.Enemies;
    internal bool Group => Aim is Aim.Allies or Aim.AlliesIncludingFallen or Aim.Enemies;
    internal int Priority => Has(Effect.Guard | Effect.Veil | Effect.Taunt) ? 300 :
        Has(Effect.Quick | Effect.Interrupt | Effect.InterruptHeavy | Effect.InterruptRanged | Effect.Rally) ? 200 : 0;
    internal static readonly Dictionary<Move, ArtSkill[]> Paths = new()
    {
        [Move.StandWatch] = new[] {
            new ArtSkill(Move.ShieldBell, 8, "Shield Bell", Aim.Allies, Effect.Guard, 0, new(10, 0),
                "Brace every ally against this round’s attacks."),
            new ArtSkill(Move.Arrest, 15, "Arrest", Aim.Enemy, Effect.Interrupt | Effect.Crack, 65, new(15, 0),
                "Break a foe’s stance and interrupt its next action."),
            new ArtSkill(Move.LastBastion, 25, "Last Bastion", Aim.Allies, Effect.Guard | Effect.Counter | Effect.Recover, 18, new(12, 10),
                "Guard the party, restore health, and counter melee hits.")
        },
        [Move.Snare] = new[] {
            new ArtSkill(Move.BarbedTrap, 8, "Barbed Trap", Aim.Enemy, Effect.Slow | Effect.Poison, 70, new(10, 0),
                "A poisoned barb slows one foe."),
            new ArtSkill(Move.QuarryMark, 15, "Quarry Mark", Aim.Enemy, Effect.Expose | Effect.Slow, 50, new(15, 0),
                "Slow a quarry and double the next hit against it."),
            new ArtSkill(Move.Deadfall, 25, "Deadfall", Aim.Enemies, Effect.Crack | Effect.InterruptHeavy, 110, new(22, 0),
                "Hit all foes and interrupt heavy attacks.")
        },
        [Move.Poultice] = new[] {
            new ArtSkill(Move.BitterTonic, 8, "Bitter Tonic", Aim.Ally, Effect.Cleanse | Effect.Recover, 25, new(10, 0),
                "Purge ailments and restore a quarter of maximum HP."),
            new ArtSkill(Move.NettleCloud, 15, "Nettle Cloud", Aim.Enemies, Effect.Poison | Effect.Slow, 30, new(9, 7),
                "Dust every foe with slowing, poisonous nettles."),
            new ArtSkill(Move.SecondSpring, 25, "Second Spring", Aim.Fallen, Effect.Revive | Effect.Regen, 75, new(0, 14),
                "Raise one ally at three quarters health with regeneration.")
        },
        [Move.BreakBread] = new[] {
            new ArtSkill(Move.HotCrust, 8, "Hot Crust", Aim.Enemy, Effect.Burn, 95, new(10, 0),
                "A searing crust burns a foe."),
            new ArtSkill(Move.ProofingTime, 15, "Proofing Time", Aim.Allies, Effect.Regen, 0, new(15, 0),
                "Give every standing ally three rounds of regeneration."),
            new ArtSkill(Move.HearthFeast, 25, "Hearth Feast", Aim.Allies, Effect.Recover | Effect.Cleanse, 33, new(12, 10),
                "Restore one third of the party’s HP and clear ailments.")
        },
        [Move.Provoke] = new[] {
            new ArtSkill(Move.LastCall, 8, "Last Call", Aim.Enemy, Effect.Taunt | Effect.Slow, 85, new(10, 0),
                "Draw a foe’s attack and slow it."),
            new ArtSkill(Move.HouseRound, 15, "House Round", Aim.Allies, Effect.Recover | Effect.Rally, 12, new(15, 0),
                "Mend the party and strengthen its next strikes."),
            new ArtSkill(Move.ClearTheRoom, 25, "Clear the Room", Aim.Enemies, Effect.Taunt | Effect.Crack, 80, new(22, 0),
                "Crack enemy defenses, draw their attacks, and brace.")
        },
        [Move.Appraise] = new[] {
            new ArtSkill(Move.HairlineFracture, 8, "Hairline Fracture", Aim.Enemy, Effect.Crack | Effect.Expose, 35, new(10, 0),
                "Weaken armor and reveal an opening."),
            new ArtSkill(Move.BuyLow, 15, "Buy Low", Aim.Ally, Effect.Recover | Effect.Rally, 24, new(15, 0),
                "Restore an ally’s HP and strengthen their next strike."),
            new ArtSkill(Move.Liquidation, 25, "Liquidation", Aim.Enemy, Effect.Exploit, 165, new(22, 0),
                "A powerful strike that deals extra damage to a cracked foe.")
        },
        [Move.Delivery] = new[] {
            new ArtSkill(Move.PriorityPost, 8, "Priority Post", Aim.Ally, Effect.Quick | Effect.Recover, 15, new(10, 0),
                "Mend an ally and move their pending order forward."),
            new ArtSkill(Move.ReturnToSender, 15, "Return to Sender", Aim.Ally, Effect.Veil | Effect.Counter | Effect.Guard, 0, new(15, 0),
                "Guard an ally, deflect a shot and counter melee hits."),
            new ArtSkill(Move.NightExpress, 25, "Night Express", Aim.Allies, Effect.Quick | Effect.Rally, 0, new(22, 0),
                "Advance party orders and strengthen their next strikes.")
        },
        [Move.SteamVeil] = new[] {
            new ArtSkill(Move.SteamJet, 8, "Steam Jet", Aim.Enemy, Effect.Burn | Effect.Crack, 80, new(6, 5),
                "Scald a foe and soften its armor."),
            new ArtSkill(Move.BathhouseMist, 15, "Bathhouse Mist", Aim.Allies, Effect.Veil, 0, new(0, 10),
                "Shield every ally against one ranged attack."),
            new ArtSkill(Move.BoilerRelease, 25, "Boiler Release", Aim.Enemies, Effect.Burn | Effect.InterruptRanged, 110, new(12, 10),
                "Scald the enemy group and interrupt ranged actions.")
        },
        [Move.ColdShock] = new[] {
            new ArtSkill(Move.IceBath, 8, "Ice Bath", Aim.Ally, Effect.Cleanse | Effect.Guard, 0, new(10, 0),
                "Clear ailments and brace an ally for the round."),
            new ArtSkill(Move.ColdSnap, 15, "Cold Snap", Aim.Enemies, Effect.Slow, 85, new(0, 10),
                "Chill all foes with a wave of frost."),
            new ArtSkill(Move.PolarRecovery, 25, "Polar Recovery", Aim.Fallen, Effect.Revive | Effect.Cleanse | Effect.Guard, 67, new(12, 10),
                "Raise an ally at two thirds health, cleanse and guard them.")
        },
        [Move.Stalk] = new[] {
            new ArtSkill(Move.BriarGrasp, 8, "Briar Grasp", Aim.Enemy, Effect.Poison | Effect.Crack, 80, new(6, 5),
                "Poison a foe and pull apart its armor."),
            new ArtSkill(Move.GroveShelter, 15, "Grove Shelter", Aim.Allies, Effect.Regen | Effect.Veil, 0, new(0, 10),
                "Shelter the party with regeneration and a ranged ward."),
            new ArtSkill(Move.WildHunt, 25, "Wild Hunt", Aim.Enemies, Effect.Leech, 105, new(0, 14),
                "Strike all foes and absorb a quarter of the damage.")
        },
        [Move.Sunder] = new[] {
            new ArtSkill(Move.Bellows, 8, "Bellows", Aim.Ally, Effect.Rally | Effect.Guard, 0, new(10, 0),
                "Strengthen an ally’s next strike and brace them."),
            new ArtSkill(Move.Quench, 15, "Quench", Aim.Enemy, Effect.Slow | Effect.Crack, 115, new(15, 0),
                "Cool and fracture a foe’s armor."),
            new ArtSkill(Move.AnvilChorus, 25, "Anvil Chorus", Aim.Enemies, Effect.Crack | Effect.RallySelf, 115, new(22, 0),
                "Crack all foes’ armor and strengthen your next strike.")
        },
        [Move.FaultLine] = new[] {
            new ArtSkill(Move.Rockfall, 8, "Rockfall", Aim.Enemy, Effect.InterruptHeavy | Effect.Crack, 110, new(10, 0),
                "Break armor and stop a heavy attack."),
            new ArtSkill(Move.Shoring, 15, "Shoring", Aim.Allies, Effect.Guard | Effect.Veil, 0, new(15, 0),
                "Brace the party and deflect one shot per ally."),
            new ArtSkill(Move.Motherlode, 25, "Motherlode", Aim.Enemies, Effect.Exploit, 125, new(12, 10),
                "Strike all enemies, with extra damage against cracked armor.")
        },
        [Move.ReelIn] = new[] {
            new ArtSkill(Move.CastNet, 8, "Cast Net", Aim.Enemies, Effect.Slow | Effect.InterruptRanged, 35, new(10, 0),
                "Slow the group and interrupt ranged actions."),
            new ArtSkill(Move.GaffHook, 15, "Gaff Hook", Aim.Enemy, Effect.Expose | Effect.InterruptRanged, 95, new(15, 0),
                "Spoil a shot and expose its user."),
            new ArtSkill(Move.Undertow, 25, "Undertow", Aim.Enemies, Effect.Slow | Effect.Leech, 95, new(12, 10),
                "Sweep all foes, slow them, and recover health.")
        },
        [Move.Triage] = new[] {
            new ArtSkill(Move.FieldDressing, 8, "Field Dressing", Aim.Ally, Effect.Recover | Effect.Regen, 33, new(10, 0),
                "Restore a third of an ally’s HP and stop ongoing losses with regeneration."),
            new ArtSkill(Move.Stabilize, 15, "Stabilize", Aim.Fallen, Effect.Revive | Effect.Guard, 50, new(15, 0),
                "Raise an ally at half health under guard."),
            new ArtSkill(Move.MassTriage, 25, "Mass Triage", Aim.AlliesIncludingFallen, Effect.Revive | Effect.Recover, 25, new(12, 10),
                "Bring downed allies back and heal survivors for a quarter of maximum HP.")
        },
        [Move.Kindle] = new[] {
            new ArtSkill(Move.CinderRing, 8, "Cinder Ring", Aim.Enemies, Effect.Burn, 70, new(0, 7),
                "Rain burning cinders over the enemy group."),
            new ArtSkill(Move.WinterSeal, 15, "Winter Seal", Aim.Enemy, Effect.Slow | Effect.Interrupt, 105, new(0, 10),
                "Seal a foe in frost and interrupt its action."),
            new ArtSkill(Move.ThermalShock, 25, "Thermal Shock", Aim.Enemy, Effect.Thermal, 165, new(0, 14),
                "Deal extra damage to a burning or slowed foe.")
        },
        [Move.Tempo] = new[] {
            new ArtSkill(Move.RestNote, 8, "Rest Note", Aim.Ally, Effect.Recover | Effect.Cleanse, 20, new(0, 7),
                "Clear ailments and restore an ally’s health."),
            new ArtSkill(Move.Counterpoint, 15, "Counterpoint", Aim.Allies, Effect.Counter | Effect.Guard, 0, new(9, 7),
                "The party braces and answers melee hits with counters."),
            new ArtSkill(Move.GrandFinale, 25, "Grand Finale", Aim.Enemies, Effect.RallyTeam, 120, new(12, 10),
                "Hit every foe and strengthen the party’s next strikes.")
        }
    };
    internal static readonly Dictionary<Move, ArtSkill> ByMove = Paths.Values.SelectMany(v => v).ToDictionary(s => s.Move);
}
