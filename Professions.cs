using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace SilverpineRpgCombat;

internal enum Move
{
    Attack, Guard, HelpUp, UseItem, Cover, Brace, Shoot, Cast, StandWatch, Snare, Poultice,
    BreakBread, Provoke, Appraise, Delivery, SteamVeil, ColdShock, Stalk, Sunder, FaultLine,
    ReelIn, Triage, Kindle, Frostbind, Tempo,
    ShieldBell, Arrest, LastBastion,
    BarbedTrap, QuarryMark, Deadfall,
    BitterTonic, NettleCloud, SecondSpring,
    HotCrust, ProofingTime, HearthFeast,
    LastCall, HouseRound, ClearTheRoom,
    HairlineFracture, BuyLow, Liquidation,
    PriorityPost, ReturnToSender, NightExpress,
    SteamJet, BathhouseMist, BoilerRelease,
    IceBath, ColdSnap, PolarRecovery,
    BriarGrasp, GroveShelter, WildHunt,
    Bellows, Quench, AnvilChorus,
    Rockfall, Shoring, Motherlode,
    CastNet, GaffHook, Undertow,
    FieldDressing, Stabilize, MassTriage,
    CinderRing, WinterSeal, ThermalShock,
    RestNote, Counterpoint, GrandFinale
}

internal static class Techniques
{
    internal static string Name(Move move) => move switch
    {
        Move.StandWatch => "Stand Watch",
        Move.Snare => "Lay Snare",
        Move.BreakBread => "Break Bread",
        Move.Provoke => "Take It Outside",
        Move.Appraise => "Spot a Flaw",
        Move.Delivery => "Express Delivery",
        Move.SteamVeil => "Steam Veil",
        Move.ColdShock => "Cold Shock",
        Move.FaultLine => "Fault Line",
        Move.ReelIn => "Reel In",
        Move.Tempo => "Pick Up the Tempo",
        Move.HelpUp => "Help Up",
        Move.UseItem => "Item",
        _ => ArtSkill.ByMove.TryGetValue(move, out var skill) ? skill.Name : move.ToString()
    };
    internal static bool Ally(Move m) => m is Move.Guard or Move.HelpUp or Move.UseItem or Move.Cover or Move.Brace
        or Move.StandWatch or Move.Snare or Move.Poultice or Move.BreakBread or Move.Delivery or Move.SteamVeil
        or Move.ColdShock or Move.Triage or Move.Tempo or Move.Stalk || (ArtSkill.ByMove.TryGetValue(m, out var art) && art.Friendly);
    internal static bool Self(Move m) => m is Move.Guard or Move.Brace or Move.Stalk || (ArtSkill.ByMove.TryGetValue(m, out var art) && art.Group);
    internal static bool Revives(Move m) => m is Move.HelpUp or Move.Triage || (ArtSkill.ByMove.TryGetValue(m, out var art) && art.Aim == Aim.Fallen);
    internal static bool UsesItem(Move m) => m is Move.UseItem or Move.Delivery or Move.BreakBread;
    internal static int Priority(Move m) => m switch
    {
        Move.Guard or Move.StandWatch or Move.Cover or Move.Snare or Move.Brace or Move.Stalk or Move.SteamVeil or Move.Provoke => 300,
        Move.Delivery or Move.Tempo or Move.ColdShock or Move.FaultLine or Move.ReelIn => 200,
        _ => ArtSkill.ByMove.TryGetValue(m, out var art) ? art.Priority : 0
    };
}


internal sealed class Growth
{
    internal readonly int BaseHP;
    internal readonly float Health, Attack, Defense, Speed;
    internal Growth(int baseHP, float health, float attack, float defense, float speed)
    { BaseHP = baseHP; Health = health; Attack = attack; Defense = defense; Speed = speed; }
    internal int Gain(int level, float rate) => Mathf.RoundToInt((level - 1) * rate);
    internal int HealthAt(int level) => BaseHP + Gain(level, Health);
    internal int AttackAt(int level) => Mathf.RoundToInt(Attack * 1.5f) + Gain(level, Attack);
    internal int ArmorAt(int level) => Mathf.RoundToInt(Defense * 6) + Gain(level, Defense);
    internal int SpeedAt(int level) => 8 + Mathf.RoundToInt(Speed * 3) + Gain(level, Speed);
    internal string Preview(int level) => "Base HP " + HealthAt(level) + "    Attack +" + AttackAt(level) +
        "    Armor +" + ArmorAt(level) + "    Speed " + SpeedAt(level);
}

internal sealed class Profession
{
    internal readonly string Name, Description;
    internal readonly Move Skill;
    internal readonly NPCName Resident;
    internal readonly Growth Growth;
    private Profession(string name, Move skill, string description, Growth growth, NPCName resident = NPCName.None)
    { Name = name; Skill = skill; Description = description; Growth = growth; Resident = resident; }

    internal static readonly Profession[] All = {
        new("Town Warden", Move.StandWatch, "Intercept a hit aimed at an ally and strike back.", new(72, 7.5f, 1.3f, 0.36f, 0.5f), NPCName.Darian),
        new("Trail Hunter", Move.Snare, "Trap the first enemy that rushes a chosen ally.", new(55, 4.5f, 2.8f, 0.12f, 1.25f), NPCName.Orson),
        new("Herbalist", Move.Poultice, "Cleanse poison and heal an ally over two rounds.", new(54, 4.8f, 1.7f, 0.16f, 0.9f), NPCName.Rosalyn),
        new("Field Baker", Move.BreakBread, "Split one food item between two wounded allies.", new(65, 6f, 1.8f, 0.2f, 0.7f), NPCName.Hayden),
        new("Barkeep", Move.Provoke, "Draw one foe's attack and brace for it.", new(68, 6.5f, 2.1f, 0.24f, 0.65f), NPCName.Gareth),
        new("Appraiser", Move.Appraise, "Expose a weakness for the next ally to strike.", new(52, 4.2f, 2.35f, 0.13f, 1.05f), NPCName.Aldric),
        new("Courier", Move.Delivery, "Deliver a healing item before ordinary actions.", new(53, 4.1f, 2f, 0.1f, 1.65f), NPCName.Mirel),
        new("Steam Tender", Move.SteamVeil, "Conceal an ally from the next ranged attack.", new(61, 5.4f, 2.05f, 0.23f, 0.85f), NPCName.Celandine),
        new("Cold Plunge Attendant", Move.ColdShock, "Clear stun and slow before an ally acts.", new(62, 5.7f, 1.85f, 0.27f, 0.8f), NPCName.Oriana),
        new("Forest Spirit", Move.Stalk, "Hide for the round and ambush the next attacker.", new(57, 4.7f, 2.6f, 0.14f, 1.15f), NPCName.Acacia),
        new("Blacksmith", Move.Sunder, "Crack a foe's armor for two rounds.", new(69, 6.4f, 2.55f, 0.26f, 0.55f)),
        new("Miner", Move.FaultLine, "Interrupt a foe preparing a heavy attack.", new(66, 6.2f, 2.75f, 0.19f, 0.58f)),
        new("Fisher", Move.ReelIn, "Pull a ranged foe forward and spoil its shot.", new(59, 5.1f, 2.3f, 0.15f, 1.1f)),
        new("Field Medic", Move.Triage, "Revive an ally with a stronger heal than Help Up.", new(58, 5.3f, 1.55f, 0.18f, 0.95f)),
        new("Hedge Mage", Move.Kindle, "Deal fire damage to one foe.", new(48, 3.8f, 3.35f, 0.07f, 1f)),
        new("Minstrel", Move.Tempo, "Bring an ally's queued action forward.", new(54, 4.4f, 1.95f, 0.12f, 1.4f))
    };
    private static readonly Dictionary<string, Profession> ByName = All.ToDictionary(p => p.Name, StringComparer.Ordinal);
    private static readonly Dictionary<NPCName, Profession> Residents = All.Where(p => p.Resident != NPCName.None).ToDictionary(p => p.Resident);
    internal static Profession Find(string name) => name != null && ByName.TryGetValue(name, out var job) ? job : All[0];
    internal static Profession ForResident(NPCName name) => Residents.TryGetValue(name, out var job) ? job : null;
    internal IEnumerable<(int level, Move move, string description)> Progression()
    {
        yield return (1, Skill, Description);
        var second = All.FirstOrDefault(p => p.Skill == Advanced);
        yield return (3, Advanced, second?.Description ?? "Strike with frost and slow a foe.");
        foreach (var art in ArtSkill.Paths[Skill]) yield return (art.Level, art.Move, art.Description);
    }
    internal int ManaAt(int level) => Skill switch
    {
        Move.Kindle or Move.Stalk or Move.SteamVeil => 30 + 2 * (level - 1),
        Move.Poultice or Move.ColdShock or Move.Triage or Move.Tempo => 22 + 2 * (level - 1),
        _ => 16 + level - 1
    };
    internal Move Advanced => Skill switch
    {
        Move.StandWatch => Move.Provoke,
        Move.Snare => Move.ReelIn,
        Move.Poultice => Move.Triage,
        Move.BreakBread => Move.Poultice,
        Move.Provoke => Move.StandWatch,
        Move.Appraise => Move.Tempo,
        Move.Delivery => Move.ColdShock,
        Move.SteamVeil => Move.Poultice,
        Move.ColdShock => Move.SteamVeil,
        Move.Stalk => Move.Snare,
        Move.Sunder => Move.FaultLine,
        Move.FaultLine => Move.Sunder,
        Move.ReelIn => Move.Snare,
        Move.Triage => Move.ColdShock,
        Move.Kindle => Move.Frostbind,
        _ => Move.Delivery
    };
}

internal sealed class Training
{
    public string Active = "Town Warden";
    public Dictionary<string, int> XP = new();
    public int BattleHP, BattleMax, WorldHP, WorldMax;
    public int ManaPoints, LastMaxMana, StaminaPoints = 100;
    internal int CurrentMana(int capacity) => LastMaxMana <= 0 ? capacity :
        (int)((long)Mathf.Clamp(ManaPoints, 0, LastMaxMana) * capacity / LastMaxMana);
    internal void ChangeMana(int capacity, int change)
    {
        int current = CurrentMana(capacity);
        int next = (int)Math.Max(0, Math.Min(capacity, (long)current + change));
        if (next == current) return;
        ManaPoints = next; LastMaxMana = capacity;
    }
    internal void RecoverMana(int amount) => ChangeMana(Job.ManaAt(Level(Active)), amount);
    public bool Automatic, BackRow, Reserve, AutoSupplies;
    [JsonIgnore] internal Profession Job => Profession.Find(Active);
    internal const int MaxLevel = 25;
    internal int Experience(string job) => XP.TryGetValue(job, out var xp) ? Mathf.Clamp(xp, 0, Threshold(MaxLevel)) : 0;
    internal static int Threshold(int level) => 10 * (level - 1) * level;
    internal int Level(string job)
    {
        int level = 1, xp = Experience(job);
        while (level < MaxLevel && xp >= Threshold(level + 1)) level++;
        return level;
    }
    internal void Award(int amount)
    {
        int xp = Experience(Active);
        if (amount > 0 && xp < Threshold(MaxLevel)) XP[Active] = (int)Math.Min(Threshold(MaxLevel), (long)xp + amount);
    }
}

internal sealed class Campaign
{
    internal const int CompanionSlots = 3;
    internal static Campaign Current = new();
    public Dictionary<string, Training> People = new();
    public bool ReloadOnDefeat;
    public Dictionary<string, int[]> DungeonRooms = new();
    public Dictionary<string, EnemyRank> SpawnLevels = new();
    internal static string Key(NeuralNPC npc)
    {
        if (!npc) return "player";
        var custom = npc.GetComponent<CustomNPCHandler>();
        return custom ? "custom:" + custom.customContentName : "native:" + npc.npcName;
    }
    internal Training For(NeuralNPC npc)
    {
        string key = Key(npc);
        if (!People.TryGetValue(key, out var t)) People[key] = t = new Training();
        var fixedJob = npc && key.StartsWith("native:", StringComparison.Ordinal) ? Profession.ForResident(npc.npcName) : null;
        t.Active = fixedJob?.Name ?? Profession.Find(t.Active).Name;
        return t;
    }
    internal List<NeuralNPC> ActiveCompanions(NeuralNPC newRecruit = null)
    {
        var active = new List<NeuralNPC>(CompanionSlots);
        if (Plugin.BindCompanion == null || NeuralNPC.neuralNPCs == null) return active;
        var recruits = NeuralNPC.neuralNPCs.Values.Where(n => n && Plugin.Recruited(n)).Distinct()
            .OrderBy(n => n == newRecruit).ThenBy(Key, StringComparer.Ordinal);
        foreach (var npc in recruits)
        {
            var training = For(npc);
            if (training.Reserve) continue;
            if (active.Count < CompanionSlots) active.Add(npc);
            else training.Reserve = true;
        }
        return active;
    }
    internal static string Capture() => JsonConvert.SerializeObject(Current);
    internal static void Reset()
    {
        CombatHost.Reset();
        Scaling.Reset();
        Plugin.Checkpoint = null;
        Current = new();
    }
    internal static void Restore(string json)
    {
        var data = JsonConvert.DeserializeObject<Campaign>(json);
        if (data?.People == null || data.People.Values.Any(t => t?.XP == null)) throw new FormatException("Invalid RPG combat save data.");
        data.DungeonRooms ??= new();
        data.SpawnLevels ??= new();
        Scaling.ClearMap();
        Current = data;
        if (Enemy.allEnemies != null)
            foreach (var enemy in Enemy.allEnemies.Where(e => e && e.isActiveAndEnabled)) Scaling.RestoreEnemy(enemy);
    }
}
