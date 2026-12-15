using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat;

internal sealed class EnemyRank
{
    internal bool FromNative;
    internal Training Resources;
    public int Seed, Level, NativeHP = -1, BattleHP;
}

internal static class Scaling
{
    private static ConditionalWeakTable<Enemy, EnemyRank> ranks = new();
    private static readonly Vector2Int[] directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
    private static WorldTile cachedTile;
    private static Dictionary<Vector2Int, int> depths;
    private static int farthest;

    internal static void Reset() { ranks = new(); ClearMap(); }
    internal static void ClearMap() { cachedTile = null; depths = null; }
    internal static int Wilderness(Vector2Int tile, int variant) =>
        Math.Min(Training.MaxLevel, Math.Max(1, (Math.Abs(tile.x) + Math.Abs(tile.y)) * 2 - 1) + (variant & 1));
    internal static void Rooms(DungeonTileGenerator generator, HashSet<Vector2Int> rooms)
    {
        if (generator.worldTile == null || rooms == null) return;
        var coordinates = new int[rooms.Count * 2];
        int index = 0;
        foreach (var room in rooms) { coordinates[index++] = room.x; coordinates[index++] = room.y; }
        Campaign.Current.DungeonRooms[generator.worldTile.name] = coordinates;
        ClearMap();
    }
    private static Vector2Int Room(WorldTile tile, Vector2Int position)
    {
        Vector2Int delta = position - (tile.position * 100 - new Vector2Int(50, 50));
        return new Vector2Int(Mathf.RoundToInt(delta.x / 11f), Mathf.RoundToInt(delta.y / 11f));
    }
    private static void MapDepths(WorldTile tile, Vector2Int entrance)
    {
        var rooms = new HashSet<Vector2Int>();
        if (Campaign.Current.DungeonRooms.TryGetValue(tile.name, out var raw) && raw != null && raw.Length >= 2)
        {
            for (int i = 1; i < raw.Length; i += 2) rooms.Add(new Vector2Int(raw[i - 1], raw[i]));
        }
        else
        {
            // Old saves contain the generated room turfs but have no plugin record.
            foreach (var pos in Turfs.GetWorldTileTurfs(tile))
                if (Turfs.TryGetTurfComponent<MapZone>(pos, out _)) rooms.Add(Room(tile, pos));
        }
        var queue = new Queue<Vector2Int>();
        depths = new Dictionary<Vector2Int, int> { [entrance] = 0 };
        queue.Enqueue(entrance);
        farthest = 1;
        while (queue.Count > 0)
        {
            var room = queue.Dequeue();
            foreach (var dir in directions)
            {
                var next = room + dir;
                if (!rooms.Contains(next) || depths.ContainsKey(next)) continue;
                depths[next] = depths[room] + 1;
                farthest = Math.Max(farthest, depths[next]);
                queue.Enqueue(next);
            }
        }
        cachedTile = tile;
    }

    internal static AbilitySet Family(Enemy enemy) => Fighter.Read(enemy, "abilitySet", AbilitySet.None);
    internal static bool IsAvatar(Enemy enemy) => SerializationManager.GetPrefabName(enemy.gameObject) == "prefab_enemy_avatar";
    private static EnemyRank Rank(Enemy enemy)
    {
        var rank = ranks.GetValue(enemy, _ => new EnemyRank());
        if (rank.Seed == 0) rank.Seed = UnityEngine.Random.Range(1, int.MaxValue);
        return rank;
    }
    internal static int Level(Enemy enemy)
    {
        var rank = Rank(enemy);
        if (IsAvatar(enemy)) return rank.Level = Training.MaxLevel;
        if (rank.Level > 0) return rank.Level = Math.Min(Training.MaxLevel, rank.Level);
        var manager = DungeonGenerationManager.Instance;
        if (!manager || !manager.worldTiles.TryGetValue(manager.currentPlayerWorldTilePosition, out var tile)) return 1;
        var pos = enemy.transform.GetVector2IntPosition();
        if (tile.generator is DungeonTileGenerator)
            return DungeonExit.Instance ? rank.Level = DungeonLevel(tile, pos) : 1;
        return rank.Level = Wilderness(manager.GetPositionWorldTile(pos).position, pos.x ^ pos.y ^ manager.staticSeed);
    }
    internal static (int hp, int attack, int armor, int speed) Stats(Enemy enemy, int level, int nativeHP)
    {
        // A local PRNG makes every read reproduce the spawn's rolls without advancing Unity's RNG.
        var rng = new System.Random(Rank(enemy).Seed);
        var family = Family(enemy);
        bool armored = family is AbilitySet.Golem_Iron or AbilitySet.Golem_Rock or AbilitySet.Sentinel;
        bool swift = family is AbilitySet.GiantBat or AbilitySet.Firefly or AbilitySet.GiantRat or AbilitySet.Serpent_Ice;
        int startingHP = Mathf.Clamp(Mathf.RoundToInt(18 + 2.3f * Mathf.Sqrt(Math.Max(1, nativeHP))), 22, 74);
        bool avatar = IsAvatar(enemy);
        if (avatar) startingHP += 70;
        int baseHP = startingHP + (armored ? 8 : swift ? -4 : 0) + (level - 1) * (armored || avatar ? 7 : swift ? 4 : 5);
        int hp = Math.Max(1, Mathf.RoundToInt(baseHP * rng.Next(90, 111) / 100f));
        int power = 6 + 2 * level + (armored ? 2 : 0);
        int attack = Math.Max(1, Mathf.RoundToInt(power * rng.Next(88, 113) / 100f));
        int armor = rng.Next(0, 2 + level / 9) + (armored ? 2 : 0);
        int speed = 10 + Math.Min(20, level) + (swift ? 3 : armored ? -4 : 0) + rng.Next(-2, 3);
        return (hp, attack, armor, speed);
    }
    internal static int Health(Enemy enemy, Damagable health, int maximum)
    {
        float factor = maximum / (float)Math.Max(1, health.MaxHP);
        if (ranks.TryGetValue(enemy, out var rank) && rank.NativeHP >= 0)
            return health.HP == 0 ? 0 : Mathf.Clamp(rank.BattleHP + Mathf.RoundToInt((health.HP - rank.NativeHP) * factor), 1, maximum);
        return Mathf.CeilToInt(health.HP * factor);
    }
    internal static void SetHealth(Enemy enemy, int nativeHP, int battleHP)
    {
        if (ranks.TryGetValue(enemy, out var rank)) { rank.NativeHP = nativeHP; rank.BattleHP = battleHP; }
    }
    internal static int DungeonLevel(WorldTile tile, Vector2Int position)
    {
        if (cachedTile != tile) MapDepths(tile, Room(tile, DungeonExit.Instance.transform.GetVector2IntPosition()));
        depths.TryGetValue(Room(tile, position), out int depth);
        var band = Band(tile.generator is FloodedCavernsTileGenerator ? DungeonType.Cave :
            tile.generator is FrozenFortressTileGenerator ? DungeonType.Fortress : DungeonType.Temple);
        return band.low + Mathf.RoundToInt((band.high - band.low) * depth / (float)farthest);
    }
    internal static (string name, int low, int high) Band(DungeonType type) => type switch
    {
        DungeonType.Cave => ("Flooded Caverns", 5, 8),
        DungeonType.Fortress => ("Glacial Fortress", 9, 14),
        _ => ("Temple to a Faceless God", 17, 24)
    };
    internal static void Forget(Enemy enemy) => ranks.Remove(enemy);
    internal static EnemyRank Record(Enemy enemy)
    {
        Level(enemy); return Rank(enemy);
    }
    internal static void LoadRecord(Enemy enemy, EnemyRank rank)
    {
        Forget(enemy); rank.FromNative = true; ranks.Add(enemy, rank);
    }
    internal static void RestoreEnemy(Enemy enemy)
    {
        if (ranks.TryGetValue(enemy, out var saved) && saved.FromNative) return;
        Forget(enemy);
        if (Campaign.Current.SpawnLevels.TryGetValue(Key(enemy), out var rank) && rank != null)
            ranks.Add(enemy, new EnemyRank { Seed = rank.Seed, Level = rank.Level, NativeHP = rank.Seed == 0 ? -1 : rank.NativeHP, BattleHP = rank.BattleHP });
    }
    private static string Key(Enemy enemy)
    {
        var pos = enemy.transform.GetVector2IntPosition();
        return pos.x + "/" + pos.y + "/" + enemy.name.Replace("(Clone)", "").Trim();
    }
}
