using System;

namespace SilverpineRpgCombat;

internal readonly struct SkillCost
{
    internal readonly int SP, MP;
    internal SkillCost(int stamina, int mana) { SP = stamina; MP = mana; }

    internal string Label => SP == 0 ? (MP == 0 ? "" : MP + " MP") : SP + " SP" + (MP == 0 ? "" : " + " + MP + " MP");
    internal bool Affordable(Fighter f) => (SP == 0 || f.Stamina >= SP) && (MP == 0 || f.Mana >= MP);
    internal void Pay(Fighter f)
    {
        if (SP > 0) f.ChangeStamina(-SP);
        if (MP > 0) f.ChangeMana(-MP);
    }

    internal static SkillCost For(Move move, Fighter f = null)
    {
        if (ArtSkill.ByMove.TryGetValue(move, out var art)) return art.Cost;
        return move switch
        {
            Move.Attack or Move.Guard or Move.HelpUp or Move.UseItem => default,
            Move.Cover or Move.Brace or Move.StandWatch or Move.Appraise => new(6, 0),
            Move.Snare or Move.Provoke or Move.Sunder or Move.FaultLine or Move.ReelIn => new(8, 0),
            Move.Delivery or Move.BreakBread or Move.Poultice => new(5, 0),
            Move.Kindle or Move.Frostbind or Move.SteamVeil => new(0, 5),
            Move.Stalk or Move.ColdShock or Move.Tempo => new(4, 3),
            Move.Triage => new(8, 3),
            Move.Shoot => new(20, 0),
            Move.Cast => new(Math.Max(0, Fighter.Read(Fighter.Magic(f?.Wand), "energyCost", 8)), 5),
            _ => throw new ArgumentOutOfRangeException(nameof(move), move, "Missing skill cost.")
        };
    }
    internal static SkillCost For(EnemyAction action) => action switch
    {
        EnemyAction.Strike or EnemyAction.PedestalPulse => default,
        EnemyAction.Ritual or EnemyAction.Eclipse => new(0, 14),
        EnemyAction.IceEruption or EnemyAction.Sermon or EnemyAction.MindRend or EnemyAction.Nightmare
            or EnemyAction.Whiteout or EnemyAction.ColdCore or EnemyAction.Afterglow => new(0, 6),
        EnemyAction.ToxicBubbles or EnemyAction.Bubbles or EnemyAction.FrostFlurry or EnemyAction.Siphon
            or EnemyAction.Offering or EnemyAction.Sear or EnemyAction.Shatter => new(5, 4),
        _ => new(8, 0)
    };
}
