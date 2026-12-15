using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Silverpine.ModdingTools;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SilverpineRpgCombat;

internal sealed class CombatHost : MonoBehaviour
{
    internal static CombatHost Instance;
    internal Battle Battle;
    internal BattleView View;
    private GameObject attacker, defender;
    private Item openingBow;
    private bool pending, finishing;
    private readonly HashSet<Enemy> escaped = new();
    private readonly List<GameObject> contacts = new();
    private ModToolSession session;
    internal bool Settings;
    internal bool Result => finishing;
    internal bool Playing { get; private set; }
    internal static bool Ready => Player.Instance && Player.Instance.damagable && ActionQueue.Instance &&
        DungeonGenerationManager.Instance && !SerializationManager.loadingSave && (!MainMenuUI.Instance || !MainMenuUI.Instance.IsOpen());
    internal static bool Busy => Instance && (Instance.pending || Instance.Battle != null);
    internal static bool BlockWorldInput => Busy || (Instance && Instance.Settings);
    internal static CombatHost Ensure()
    {
        if (!Player.Instance) return null;
        if (!Instance || Instance.gameObject != Player.Instance.gameObject)
            Instance = Player.Instance.GetComponent<CombatHost>() ?? Player.Instance.gameObject.AddComponent<CombatHost>();
        return Instance;
    }
    internal static void Reset() { if (Instance) { Instance.Close(); Instance.escaped.Clear(); } }
    private void OnDestroy() { Close(); if (Instance == this) Instance = null; }
    internal void Close()
    {
        StopAllCoroutines();
        Playing = pending = finishing = Settings = false; Battle = null; contacts.Clear();
        attacker = defender = null; openingBow = null;
        var old = session; session = null;
        if (View) View.Release();
        old?.Close();
    }
    internal void OpenSettings(NeuralNPC npc = null, ModToolSession owner = null)
    {
        if (Busy || !Ready) { owner?.Close(); return; }
        Close();
        Settings = true;
        session = owner;
        owner?.RegisterCancellation(Close);
        EnsureView(); View.Settings(npc);
        if (owner != null) owner.EscapeHandler = View.TryBack;
    }
    private void EnsureView() { if (!View) View = gameObject.AddComponent<BattleView>(); }
    private static bool Character(GameObject go) => go && (go == Player.Instance.gameObject || go.GetComponent<Enemy>() || go.GetComponent<NeuralNPC>());
    internal bool IsEscaped(Enemy enemy)
    {
        if (!escaped.Contains(enemy)) return false;
        if (enemy && enemy.isActiveAndEnabled && (enemy.transform.position - transform.position).sqrMagnitude <= 49 &&
            TurfCollider.CanSeePlayer(enemy.transform)) return true;
        escaped.Remove(enemy);
        return false;
    }
    internal static bool Contact(GameObject source, GameObject target, Item bow = null)
    {
        if (!source || !target || source == target || !Ready || !Character(source) || !Character(target)) return false;
        if (IsParty(source) && IsParty(target)) return true;
        var host = Ensure();
        var enemy = source.GetComponent<Enemy>() ?? target.GetComponent<Enemy>();
        if (enemy && (Plugin.Pacified(enemy) || !enemy.isActiveAndEnabled || enemy.GetComponent<Damagable>()?.HP <= 0)) return true;
        if (source == Player.Instance.gameObject && enemy) host.escaped.Remove(enemy);
        if (enemy && host.IsEscaped(enemy)) return true;
        if (host.Battle != null) return true;
        if (bow != null) host.openingBow = bow;
        if (host.pending) { host.AddContact(source); host.AddContact(target); return true; }
        if (host.Settings) host.Close();
        host.pending = true;
        host.attacker = source; host.defender = target;
        host.AddContact(source); host.AddContact(target);
        if (PauseMenuManager.Instance && PauseMenuManager.Instance.open) PauseMenuManager.Instance.Close();
        return true;
    }
    private void AddContact(GameObject go) { if (!contacts.Contains(go)) contacts.Add(go); }
    private void Update()
    {
        if (!pending && Battle == null && !Settings) return;
        if (!Ready) { Close(); return; }
        if (Settings && session == null && Input.GetKeyDown(KeyCode.Escape)) { if (!View.TryBack()) Close(); return; }
        if (pending && !ActionQueue.Instance.turnBeingProcessed)
        {
            try { Begin(); } catch (Exception ex) { Plugin.Log.LogError(ex); Close(); }
        }
    }
    private static bool Nearby(GameObject first, GameObject second, float radius)
    {
        if (!first || !second || !second.activeInHierarchy) return false;
        var a = first.transform.GetVector2IntPosition(); var b = second.transform.GetVector2IntPosition();
        return (a - b).sqrMagnitude <= radius * radius && (a == b || TurfCollider.CanPositionsSeeEachOtherAdvanced(a, b));
    }
    private static bool IsParty(GameObject go) => go == Player.Instance.gameObject ||
        (go.TryGetComponent<NeuralNPC>(out var npc) && Plugin.Recruited(npc));
    private void Begin()
    {
        if (!attacker || !defender || !attacker.activeInHierarchy || !defender.activeInHierarchy) { Close(); return; }
        var player = Player.Instance.gameObject;
        var primary = defender.GetComponent<Enemy>() ? defender : attacker.GetComponent<Enemy>() ? attacker :
            IsParty(attacker) ? defender : attacker;
        var partner = primary == attacker ? defender : attacker;
        var active = Campaign.Current.ActiveCompanions();
        bool spectator = !contacts.Any(go => go && (go == player || active.Contains(go.GetComponent<NeuralNPC>())));
        var allies = new List<GameObject>();
        if (spectator) allies.Add(partner);
        else
        {
            allies.Add(player);
            foreach (var npc in active)
                if (npc.gameObject != primary && (contacts.Contains(npc.gameObject) ||
                    (npc.isActiveAndEnabled && !npc.sleeping && Nearby(player, npc.gameObject, 7))))
                    allies.Add(npc.gameObject);
        }
        var foes = new List<GameObject> { primary };
        foreach (var go in contacts)
            if (go && go.activeInHierarchy && go.GetComponent<Enemy>() && !allies.Contains(go) && !foes.Contains(go)) foes.Add(go);
        if (primary.GetComponent<Enemy>() && Enemy.allEnemies != null)
        {
            var origin = primary.transform.GetVector2IntPosition();
            foreach (var e in Enemy.allEnemies)
            {
                if (!e || !e.isActiveAndEnabled) continue;
                var position = e.transform.GetVector2IntPosition();
                if ((position - origin).sqrMagnitude > 9 || foes.Contains(e.gameObject) || allies.Contains(e.gameObject) ||
                    IsEscaped(e) || Plugin.Pacified(e) || Fighter.Read(e, "passive", false) ||
                    !e.TryGetComponent<Damagable>(out var health) || health.HP <= 0) continue;
                if ((position == origin || TurfCollider.CanPositionsSeeEachOtherAdvanced(origin, position)) &&
                    Nearby(partner, e.gameObject, 6)) foes.Add(e.gameObject);
            }
        }
        var friends = allies.Select(g => Fighter.Create(g, false)).Where(f => f.MaxHP > 0).ToList();
        var rivals = foes.Select(g => Fighter.Create(g, true)).Where(f => f.Alive).ToList();
        if (!friends.Any(f => f.Alive) || rivals.Count == 0) { Close(); return; }
        var hero = friends.FirstOrDefault(f => f.PlayerControlled);
        if (hero != null) hero.PreferredBow = openingBow;
        openingBow = null;
        Battle = new Battle(friends, rivals, spectator);
        pending = false; contacts.Clear();
        if (spectator)
        {
            // Finish independent NPC encounters using exactly the same command resolver.
            for (int i = 0; i < 100 && !Battle.Won && !Battle.Lost; i++)
            {
                if (!Battle.Commit()) break;
                while (Battle.Step()) { }
                if (!Battle.Won && !Battle.Lost) Battle.EndRound();
            }
            DropFallen(); GrantVictory(); Close(); return;
        }
        EnsureView(); View.Planning();
    }
    internal void Commit()
    {
        if (Battle != null && !finishing && !Playing && Battle.Commit()) StartCoroutine(Resolve());
    }
    internal void Escape()
    {
        if (Battle == null || Battle.Resolving || finishing) return;
        if (Random.value < .72f) { End("Escaped", true); return; }
        Battle.Message = "The enemy cuts off the retreat.";
        if (Battle.Commit(true)) StartCoroutine(Resolve());
    }
    internal void YieldEncounter()
    {
        if (Battle == null || Battle.Resolving || finishing || Plugin.Surrender == null) return;
        Plugin.Surrender();
        if (Battle.Foes.Any(f => f.Enemy && Plugin.Pacified(f.Enemy))) End("Surrendered", true);
    }
    private IEnumerator Resolve()
    {
        // Unity stops a faulted coroutine without releasing the battle's input lock.
        var steps = ResolveSteps();
        while (true)
        {
            bool next;
            try { next = steps.MoveNext(); }
            catch (Exception ex)
            {
                Plugin.Log.LogError(ex);
                Close();
                yield break;
            }
            if (!next) yield break;
            yield return steps.Current;
        }
    }
    private IEnumerator ResolveSteps()
    {
        var battle = Battle;
        Playing = true;
        while (battle == Battle && battle.Step())
        {
            BattleAudio.Play(battle);
            View.Resolution();
            yield return new WaitForSecondsRealtime(.48f);
        }
        if (battle != Battle) yield break;
        if (!battle.Won && !battle.Lost) battle.EndRound();
        foreach (var completed in DropFallen()) yield return completed;
        if (battle != Battle) yield break;
        Playing = false;
        if (battle.Lost) End("Party defeated", false);
        else if (battle.Won) End("Victory", false);
        else View.Planning();
    }
    private Coroutine[] DropFallen()
    {
        var deaths = new List<Coroutine>();
        foreach (var f in Battle.Deaths)
            if (f.Body && f.Body.activeInHierarchy && f.Health && f.HP == 0) deaths.Add(EnemyDeath.Start(f));
        Battle.Deaths.Clear();
        return deaths.ToArray();
    }
    private int GrantVictory()
    {
        if (!Battle.Won || Battle.Lost) return 0;
        int xp = Battle.Foes.Where(f => f.PedestalOwner == null).Sum(f => 6 + 5 * f.Level);
        foreach (var f in Battle.Allies.Where(f => !f.Enemy)) f.Training.Award(xp);
        return xp;
    }
    private void End(string result, bool escape)
    {
        if (finishing) return;
        finishing = true;
        if (escape)
        {
            escaped.RemoveWhere(e => !e || !e.isActiveAndEnabled);
            foreach (var f in Battle.Foes) if (f.Enemy && f.Alive) escaped.Add(f.Enemy);
        }
        int xp = GrantVictory();
        // A player carried through victory or escape must leave the battle conscious.
        var hero = Battle.Allies.Find(f => f.PlayerControlled);
        if (!Battle.Lost && hero != null && !hero.Alive) hero.SetHP(1);
        Battle.Message = result + (xp > 0 ? "   +" + xp + " profession XP each" : "");
        View.Outcome();
    }
    internal bool CanReload => !string.IsNullOrEmpty(Plugin.Checkpoint) && File.Exists(Plugin.Checkpoint);
    internal void Finish()
    {
        if (!finishing || Battle == null) return;
        if (!Battle.Lost) { Close(); return; }
        if (Campaign.Current.ReloadOnDefeat && CanReload)
        {
            var path = Plugin.Checkpoint;
            var ui = SaveUI.Instance;
            var slots = Directory.Exists(Path.Combine(Application.persistentDataPath,"Saves")) ?
                (IEnumerable)AccessTools.Method(typeof(SaveUI), "GetSaveSlotDatas").Invoke(ui, null) : Array.Empty<object>();
            var slot = slots.Cast<object>().FirstOrDefault(x => Fighter.Read<string>(x, "fileName", null) == Path.GetFileNameWithoutExtension(path));
            if (slot != null)
            {
                Close(); ui.StartCoroutine((IEnumerator)AccessTools.Method(typeof(SaveUI), "Load").Invoke(ui, new object[] { slot })); return;
            }
            // Raw saves made by a mod may lack menu metadata. They remain valid game saves.
            try { SerializationManager.Load(path); Close(); return; }
            catch (Exception ex) { Plugin.Log.LogError(ex); if (Battle == null) return; }
        }
        foreach (var f in Battle.Allies)
            if (!f.Alive) f.SetHP(Math.Max(1, f.MaxHP / 2));
        Close();
        DefeatTravel.ReturnToTown();
    }
}

[HarmonyPatch(typeof(EntityMover), nameof(EntityMover.Teleport))]
internal static class DefeatTravel
{
    private static bool returning;
    internal static void ReturnToTown()
    {
        returning = true;
        try
        {
            var world = DungeonGenerationManager.Instance;
            if (world.playerInInstance && DungeonExit.Instance) world.LeaveDungeonInstance(DungeonExit.Instance.exitPosition);
            var town = new Vector2Int(12, 1);
            if (world.currentPlayerWorldTilePosition == Vector2Int.zero) Player.Instance.Teleport(Turfs.FindNearestFreeSpot(town));
            else world.EnterWorldTile(Vector2Int.zero, town);
            IFollowingPlayerNPCRoutineArgument.TeleportFollowingNPCsAroundPlayer();
        }
        finally { returning = false; }
    }
    // Leaving a dungeon can also teleport followers before the destination tile has finished loading.
    private static bool Prefix(EntityMover __instance)
    {
        if (!returning || !__instance.TryGetComponent<NeuralNPC>(out var npc)) return true;
        return npc.isActiveAndEnabled && !__instance.moving &&
            Turfs.TryGetTurfGameObjects(npc.transform.GetVector2IntPosition(), out var occupants) && occupants.Contains(npc.gameObject);
    }
}
