using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Silverpine.ModdingTools;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SilverpineRpgCombat.Checks;

[BepInPlugin("silverpine.rpgcombat.checks","RPG combat checks","0.1.0")]
[BepInDependency(Plugin.Id)]
public sealed partial class Checks : BaseUnityPlugin
{
    private static readonly List<string> done = new();
    private static bool party, loader;
    private void Awake()
    {
        var marker=Path.Combine(Paths.GameRootPath,"rpg-test");
        if (!Application.isBatchMode || !File.Exists(marker)) return;
        party=File.ReadAllText(marker)=="party";
        loader=File.ReadAllText(marker)!="solo";
        SceneManager.sceneLoaded += Loaded;
    }
    private static void Loaded(Scene scene,LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= Loaded;
        new GameObject("RPG test").AddComponent<ChecksRunner>().StartCoroutine(Run());
    }
    private static void Check(bool value,string why)
    {
        if(!value) throw new Exception(why);
        done.Add(why);
    }
    private static IEnumerator Run()
    {
        var steps=Steps();
        while(true)
        {
            try { if(!steps.MoveNext()){done.Add("PASS");break;} }
            catch(Exception ex){done.Add(ex.ToString());break;}
            yield return steps.Current;
        }
        File.WriteAllLines(Path.Combine(Paths.GameRootPath,"rpg-results"),done);
        Application.Quit();
    }
    private static void Click(string button)
    {
        var b=UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b=>b.gameObject.name==button && b.isActiveAndEnabled && b.interactable);
        if(!b) throw new Exception("Missing active button "+button);
        b.onClick.Invoke();
    }
    private static Enemy EnemyAt(Player p, int hp)
    {
        var go=UnityEngine.Object.Instantiate(SerializationManager.GetPrefabFromName("prefab_enemy_giantrat"),p.transform.position+Vector3.right,Quaternion.identity);
        var d=go.GetComponent<Damagable>(); d.MaxHP=hp; d.HP=hp;
        return go.GetComponent<Enemy>();
    }
    private static IEnumerator Steps()
    {
        yield return null; yield return null;
        Check(Application.persistentDataPath.StartsWith(Paths.GameRootPath,StringComparison.OrdinalIgnoreCase),"isolated profile");
        var p=Player.Instance; MainMenuUI.Instance.Close();
        // The isolated scene skips character creation. Native Player.Serialize requires a character name.
        p.playerName = "RPG Tester";
        Check(CombatHost.Ready && (Plugin.BindCompanion!=null)==party,"expected optional integration");
        Check(Profession.All.Count(j=>j.Resident!=NPCName.None)==10 && Profession.All.Length==16,"ten resident and six generic classes");
        var customObject=new GameObject("Transient custom actor");
        customObject.SetActive(false);
        var identity=customObject.AddComponent<CustomNPCHandler>();
        identity.customContentName="RPG test courier";
        var custom=customObject.AddComponent<NeuralNPC>();
        Campaign.Current.For(custom).Active="Courier"; Campaign.Current.For(custom).Award(20);
        custom.npcName=NPCName.CustomNPCSlot2;
        Check(Campaign.Current.For(custom).Level("Courier")==2 && Campaign.Current.For(custom).Active=="Courier","custom profession follows character across NPC slots");
        UnityEngine.Object.Destroy(customObject);
        Check(Scaling.Wilderness(new Vector2Int(2,1),0)==5 && Scaling.Wilderness(new Vector2Int(3,-5),1)==16,"overworld distance bands");
        Check(InventoryModTools.TryOpen(Plugin.Id),"inventory opens RPG Combat");
        yield return null;
        Check(UnityEngine.Object.FindObjectsOfType<Button>().Any(b=>b.name=="Battle orders")==party,"battle orders follows optional integration");
        Click("Defeat settings"); Click("Reload last save");
        Check(Campaign.Current.ReloadOnDefeat,"defeat submenu updates active campaign");
        Click("Return to Silverpine"); Click("Back");
        if (party) { Click("Battle orders"); Click("Back"); }
        Click("Professions"); Click("Blacksmith  1"); Click("Choose profession");
        Check(CombatHost.Instance.View.TryBack() && !CombatHost.Instance.View.TryBack(),"Escape goes up one menu before closing");
        Click("Close");
        ProgressionChecks(); GrowthChecks(p);
        SkillResourceChecks(); RecoveryChecks(p);
        var gear = GearChecks(p); while (gear.MoveNext()) yield return gear.Current;
        var enemySteps = EnemyChecks(p);
        while (enemySteps.MoveNext()) yield return enemySteps.Current;
        var training=Campaign.Current.For(null);
        training.Award(60); training.Active="Field Medic";
        Check(training.Level("Blacksmith")==3 && training.Level("Field Medic")==1,"independent profession levels");
        var snapshot=Campaign.Capture(); Campaign.Reset(); Campaign.Restore(snapshot);
        Check(Campaign.Current.For(null).Level("Blacksmith")==3,"profession XP survives round trip");
        var enemy=EnemyAt(p,12);
        yield return null;
        var bow=ItemLibrary.GetItemByName("Bow",true);
        var quiver=ItemLibrary.GetItemByName("Quiver",true);
        var empty=ItemLibrary.GetItemByName("Quiver",true);
        while (empty.GetItemComponent<ItemComponent_Charges>().TakeCharge()) { }
        Check(Fighter.FindAmmunition(new[] { empty, quiver }, bow.GetItemComponent<ItemComponent_RangedWeapon>()) ==
            quiver.GetItemComponent<ItemComponent_Charges>(), "archery skips an empty quiver and finds the next charged stack");
        p.worldInventory.inventory.TryAddItem(bow);p.worldInventory.inventory.TryAddItem(quiver);
        if(party)
        {
            Recruit(p);
            var recruited=NeuralNPC.neuralNPCs[NPCName.Darian];
            FollowerTravelCheck(recruited);
            CompanionStatsCheck(recruited);
            CompanionRecoveryChecks(p, recruited);
            CombatHost.Ensure().OpenSettings(recruited);
            Click("Front row"); Check(Campaign.Current.For(recruited).BackRow,"recruit shortcut opens battle orders");
            Click("Back row"); Click("Close");
        }
        int hp=p.damagable.HP, energy=p.energy.Value;
        var d=enemy.GetComponent<Damagable>();
        p.Attack(d);
        Check(CombatHost.Busy && d.HP==d.MaxHP && p.energy.Value==energy,"overworld melee opens without damage or energy cost");
        yield return null; yield return null;
        var h=CombatHost.Instance;
        Check(h.Battle!=null && h.Battle.Round==1 && p.IsInputBlocked(),"battle owns input and opens on round one");
        Check(h.Battle.Allies.Count==(party?2:1),"eligible lineup");
        Check(h.Battle.Allies.All(f=>f.Art) && h.Battle.Foes.All(f=>f.Art),"native directional art");
        var hero=h.Battle.Allies.First(f=>f.PlayerControlled);
        var foe=h.Battle.Foes[0];
        MeasureRedraws(h.View);
        Click("Skills");
        Check(UnityEngine.Object.FindObjectsOfType<Button>().Any(b => b.name.StartsWith("Shoot\n") && b.interactable),
            "skills show a usable bow after a redraw");
        Click("Back");
        if(party && Environment.GetEnvironmentVariable("RPG_COMBAT_PREVIEW") is string preview && preview.Length>0)
            Preview.Capture(preview);
        Click("Guard");
        Check(h.Battle.Orders.Values.Any(o=>o.Move==Move.Guard),"command window accepts Guard");
        Check(h.Battle.Set(new Order(hero,Move.Shoot,foe)),"planned order can be revised to use the bow");
        var arrows=quiver.GetItemComponent<ItemComponent_Charges>();
        int beforeArrows=Fighter.Read(arrows,"charges",0);
        Check(beforeArrows>0 && p.energy.Value==energy,"planning reserves no arrows or energy");
        if(party)
        {
            var customAbility=AccessTools.TypeByName("SilverpineMods.CustomEnemyLoader.CustomEnemyProjectileAbility");
            Check(customAbility!=null && Harmony.GetPatchInfo(AccessTools.Method(customAbility,"UseOn")).Prefixes.Any(x=>x.owner==Plugin.Id),
                "custom monster projectile is intercepted before launch");
            var ally=h.Battle.Allies.Single(a=>a.Npc);
            Check(ally.Training.Active=="Town Warden","Darian fixed profession");
            h.Battle.Set(new Order(ally,Move.StandWatch,hero));
            var nativeAbility=new Ability_BasicAttack(0,95,95,"",DamageType.Normal);
            nativeAbility.SetOwner(enemy.gameObject); nativeAbility.UseOn(p.gameObject);
            Check(p.damagable.HP==hp && !h.Battle.Resolving,"enemy cannot bypass command selection");
            AllyOrderCheck(ally,hero);
            var rehearsal=new Battle(new List<Fighter>{hero,ally},new List<Fighter>{foe},false);
            hero.SetHP(0);
            rehearsal.Set(new Order(ally,Move.HelpUp,hero)); ally.Speed=40;
            rehearsal.Commit(); rehearsal.Step();
            Check(hero.Alive && Math.Abs(p.damagable.HP / (float)p.damagable.MaxHP - hero.HP / (float)hero.MaxHP) <= .02f,"a standing companion rescues the downed player");
            hero.SetHP(hp);
        }
        foe.SetHP(1);
        hero.Speed=40; // Make the bow the first damaging action regardless of the wild enemy's level.
        h.View.Planning(false);
        Click("Fight");
        float deadline=Time.realtimeSinceStartup+10;
        while (!h.Result && Time.realtimeSinceStartup<deadline) yield return null;
        Check(h.Result && h.Battle.Won && Campaign.Current.For(null).Experience("Field Medic")>0,"victory grants active profession XP");
        Check(Fighter.Read(arrows,"charges",0)==beforeArrows-1 && p.energy.Value==energy-20,"one bow action consumes exactly one shot");
        Click("Continue");
        Check(!CombatHost.Busy && p.damagable.HP>0,"battle releases input");
        yield return new WaitForSecondsRealtime(1.25f);
        Check(!enemy,"native enemy death completes");
        Campaign.Current.ReloadOnDefeat=true;
        var savedHero = Fighter.Create(p.gameObject, false);
        savedHero.ChangeMana(-3);
        int checkpointMana = savedHero.Mana, checkpointStamina = savedHero.Stamina;
        var saveMethod=AccessTools.Method(typeof(SaveUI),"Save");
        saveMethod.Invoke(SaveUI.Instance,new[]{ Enum.Parse(saveMethod.GetParameters()[0].ParameterType,"Quicksave") });
        Check(File.Exists(Plugin.Checkpoint) && File.Exists(ModSaveData.CompanionPath(Plugin.Checkpoint)),"native save and Modding Tools payload");
        int checkpointHp=p.damagable.HP;
        int checkpointXp=Campaign.Current.For(null).Experience("Field Medic");
        Campaign.Current.ReloadOnDefeat=false;
        var other=EnemyAt(p,100);
        yield return null;
        var ability=new Ability_BasicAttack(0,95,95,"",DamageType.Normal);
        ability.SetOwner(other.gameObject); ability.UseOn(p.gameObject);
        yield return null; yield return null;
        Check(CombatHost.Busy && !h.Battle.Resolving,"enemy-initiated encounter");
        foreach(var f in h.Battle.Allies) f.SetHP(1);
        var liveHero=h.Battle.Allies.First(f=>f.PlayerControlled);
        var rival=h.Battle.Foes[0];
        foreach(var f in h.Battle.Allies) h.Battle.Set(new Order(f,Move.Guard,f));
        if(party) h.Battle.Allies.Single(f=>f.Npc).SetHP(0);
        rival.Intent=liveHero;
        h.Commit();
        deadline=Time.realtimeSinceStartup+10;
        while (!h.Result && Time.realtimeSinceStartup<deadline) yield return null;
        Check(h.Result && h.Battle.Lost,"full wipe waits for the last standing ally");
        h.Finish();
        Check(!CombatHost.Busy && p.damagable.HP>0 && DungeonGenerationManager.Instance.currentPlayerWorldTilePosition==Vector2Int.zero,"return-to-town defeat");
        UnityEngine.Object.Destroy(other.gameObject);
        yield return null;
        Campaign.Current.ReloadOnDefeat=true;
        Campaign.Current.For(null).Award(250);
        other=EnemyAt(p,100);
        yield return null;
        p.Attack(other.GetComponent<Damagable>());
        yield return null; yield return null;
        foreach(var f in h.Battle.Allies)
        {
            h.Battle.Set(new Order(f,Move.Guard,f));
            f.SetHP(f.PlayerControlled?1:0);
        }
        h.Battle.Foes[0].Intent=h.Battle.Allies.First(f=>f.PlayerControlled);
        h.Commit();
        deadline=Time.realtimeSinceStartup+10;
        while (!h.Result && Time.realtimeSinceStartup<deadline) yield return null;
        Check(h.Result && h.CanReload,"reload available on wipe");
        h.Finish();
        deadline=Time.realtimeSinceStartup+25;
        while (Campaign.Current.For(null).Experience("Field Medic")!=checkpointXp && Time.realtimeSinceStartup<deadline) yield return null;
        Check(Campaign.Current.For(null).Experience("Field Medic")==checkpointXp && Player.Instance.damagable.HP==checkpointHp &&
            Campaign.Current.ReloadOnDefeat,"reload restores active save, HP, profession XP and defeat setting");
        var restoredHero = Fighter.Create(Player.Instance.gameObject, false);
        Check(restoredHero.Mana == checkpointMana && restoredHero.Stamina == checkpointStamina,
            $"a real quicksave and reload restores the player's mana ({restoredHero.Mana}/{checkpointMana}) and stamina ({restoredHero.Stamina}/{checkpointStamina})");
        yield return new WaitForSecondsRealtime(1.5f);
        if (party)
        {
            Check(Plugin.Surrender!=null,"Monster Dialogue handoff available");
            var lineupChecks = CheckPartyLimit(Player.Instance);
            while (lineupChecks.MoveNext()) yield return lineupChecks.Current;
            var target=EnemyAt(Player.Instance,100);
            yield return null;
            Player.Instance.Attack(target.GetComponent<Damagable>());
            yield return null; yield return null;
            var live=CombatHost.Instance;
            live.YieldEncounter();
            Check(live.Result && Plugin.Pacified(target),"surrender ends battle and pacifies the native enemy");
            live.Finish();
        }
        if (!loader)
        {
            var world=DungeonGenerationManager.Instance;
            foreach (var generator in new DungeonTileGenerator[]{new FloodedCavernsTileGenerator(),new FrozenFortressTileGenerator(),new SwampTempleTileGenerator()})
            {
                string dungeon=generator.GetType().Name;
                world.CreateDungeonInstance(dungeon,generator); world.EnterDungeonInstance(dungeon);
                yield return null; yield return null;
                var tile=world.GetCurrentPlayerWorldTile();
                int min=generator is FloodedCavernsTileGenerator?5:generator is FrozenFortressTileGenerator?9:17;
                int max=min==5?8:min==9?14:24;
                int[] rooms=Campaign.Current.DungeonRooms[tile.name];
                var ranks=new List<int>();
                for(int i=1;i<rooms.Length;i+=2)
                {
                    var position=tile.position*100-new Vector2Int(50,50)+11*new Vector2Int(rooms[i-1],rooms[i]);
                    ranks.Add(Scaling.DungeonLevel(tile,position));
                }
                Check(ranks.Min()==min && ranks.Max()==max,dungeon+" entrance-to-deepest range");
                world.LeaveDungeonInstance(new Vector2Int(12,1)); yield return null;
            }
        }
    }
    private static IEnumerator CheckPartyLimit(Player player)
    {
        var data = Campaign.Current;
        var original = data.ActiveCompanions().Single();
        var arrivals = NeuralNPC.neuralNPCs.Values.Where(n => n && n.isActiveAndEnabled && n != original &&
            n.GetComponent<NPCRoutineExecutor>()?.currentRoutine != null)
            .Distinct().OrderByDescending(Campaign.Key, StringComparer.Ordinal).Take(4).ToArray();
        Check(arrivals.Length == 4 && arrivals.All(CompanionParty.PartyApi.Recruit), "five NPCs can be recruited for the capped battle party");
        var roster = arrivals.Append(original).ToArray();
        foreach (var npc in roster) { npc.sleeping = false; npc.GetComponent<EntityMover>().Teleport(player.transform.GetVector2IntPosition()); }
        var expected = new HashSet<NeuralNPC> { original, arrivals[0], arrivals[1] };
        Check(expected.SetEquals(data.ActiveCompanions()) && arrivals.Skip(2).All(n => data.For(n).Reserve),
            "excess recruits enter reserve without displacing the active three");
        var host = CombatHost.Ensure();
        host.OpenSettings(arrivals[3]);
        Check(UnityEngine.Object.FindObjectsOfType<Button>().Any(b => b.name == "Add to lineup" && !b.interactable),
            "battle orders disables an addition when all companion slots are filled");
        Click("Close"); host.OpenSettings(arrivals[1]); Click("Move to reserve"); Click("Close");
        host.OpenSettings(arrivals[3]); Click("Add to lineup"); Click("Close");
        expected.Remove(arrivals[1]); expected.Add(arrivals[3]);
        string saved = Campaign.Capture(); Campaign.Reset(); Campaign.Restore(saved);
        Check(expected.SetEquals(Campaign.Current.ActiveCompanions()), "a reserve swap survives a campaign round trip");

        var enemies = Enumerable.Range(0, 5).Select(i => EnemyAt(player, 12)).ToArray();
        yield return null;
        // The reserve is contacted first; the player engages the same foe before the encounter opens.
        CombatHost.Contact(enemies[0].gameObject, arrivals[2].gameObject);
        player.Attack(enemies[0].GetComponent<Damagable>());
        yield return null; yield return null;
        Check(host.Battle != null && host.Battle.Allies.Count == 4 && host.Battle.Allies.Count(f => f.PlayerControlled) == 1 &&
            expected.SetEquals(host.Battle.Allies.Where(f => f.Npc).Select(f => f.Npc)) && host.Battle.Foes.Count >= 5,
            "a mixed-contact fight includes the player and three selected NPCs, with the full enemy group");
        host.Close();
        CombatHost.Contact(arrivals[3].gameObject, enemies[0].gameObject);
        yield return null; yield return null;
        Check(host.Battle != null && host.Battle.Allies.Count == 4 && expected.SetEquals(host.Battle.Allies.Where(f => f.Npc).Select(f => f.Npc)),
            "a companion-initiated encounter respects the same four-person lineup");
        host.Close();
        foreach (var extra in enemies.Skip(1)) UnityEngine.Object.Destroy(extra.gameObject);
        yield return null;
        Fighter.Create(enemies[0].gameObject, true).SetHP(1);
        var reserve = arrivals[2];
        var hero = Campaign.Current.For(null);
        int partyXp = hero.Experience(hero.Active);
        CombatHost.Contact(enemies[0].gameObject, reserve.gameObject);
        yield return null; yield return null;
        Check(!CombatHost.Busy && hero.Experience(hero.Active) == partyXp &&
            (!enemies[0] || enemies[0].GetComponent<Damagable>().HP == 0 || CompanionParty.CompanionBattleApi.Get(reserve).HP == 0),
            "a reserve defends independently without pulling the player into combat");
        foreach (var npc in roster) Campaign.Current.For(npc).Reserve = false;
        var legacy = Campaign.Capture(); Campaign.Reset(); Campaign.Restore(legacy);
        var converted = Campaign.Current.ActiveCompanions();
        Check(converted.SequenceEqual(roster.OrderBy(Campaign.Key, StringComparer.Ordinal).Take(3)) &&
            roster.Count(n => Campaign.Current.For(n).Reserve) == 2, "old oversized lineups move overflow to reserve deterministically");
        if (enemies[0]) UnityEngine.Object.Destroy(enemies[0].gameObject);
        yield return null;
    }
    private static void MeasureRedraws(BattleView view)
    {
        var canvas = GameObject.Find("RPG combat");
        view.Planning(false);
        var initial = canvas.GetComponentsInChildren<RectTransform>(true).Length;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) view.Planning(false);
        clock.Stop();
        int created = canvas.GetComponentsInChildren<RectTransform>(true).Length - initial;
        done.Add($"20 planning redraws took {clock.Elapsed.TotalMilliseconds:F1} ms and added {created} UI objects before end of frame");
        Check(created == 0, "redrawing the same battle reuses its controls");
    }
    private static void FollowerTravelCheck(NeuralNPC npc)
    {
        var returning = AccessTools.Field(typeof(DefeatTravel), "returning");
        var mover = npc.GetComponent<EntityMover>();
        var start = npc.transform.GetVector2IntPosition();
        if (!Turfs.TryGetTurfGameObjects(start, out var occupants) || !occupants.Contains(npc.gameObject))
            throw new Exception("Missing registered test follower");
        Turfs.UnRegister(npc.gameObject);
        try
        {
            returning.SetValue(null, true);
            mover.Teleport(start + Vector2Int.right);
            Check(npc.transform.GetVector2IntPosition() == start, "defeat travel leaves an unregistered follower in place");
        }
        finally
        {
            returning.SetValue(null, false);
            if (npc.transform.GetVector2IntPosition() == start) Turfs.Register(npc.gameObject);
        }
    }
    private static void CompanionStatsCheck(NeuralNPC npc)
    {
        var actor = Fighter.Create(npc.gameObject, false);
        var person = CompanionParty.CompanionBattleApi.Get(npc);
        var cached = Fighter.Read<object>(person, "CachedStats", null);
        var speed = AccessTools.Field(cached.GetType(), "Speed");
        float old = (float)speed.GetValue(cached);
        try
        {
            speed.SetValue(cached, .75f);
            actor.RefreshGear();
            Check(actor.Gear.Speed == .75f, "companion-wide bonuses reach RPG initiative once");
        }
        finally { speed.SetValue(cached, old); }
        var type = AccessTools.TypeByName("SilverpineMods.CustomEnemyLoader.CustomEnemyProjectileAbility");
        var projectile = (Ability)Activator.CreateInstance(type);
        projectile.range = 1.5f;
        Check(Battle.Translate(projectile) == EnemyAction.Projectile, "a short-range custom projectile retains its projectile effects");
    }
    private static void Recruit(Player player)
    {
        var n=NeuralNPC.neuralNPCs[NPCName.Darian];
        Check(CompanionParty.PartyApi.Recruit(n),"native recruitment");
        n.GetComponent<EntityMover>().Teleport(player.transform.GetVector2IntPosition());
    }
    private static void AllyOrderCheck(Fighter ally,Fighter hero)
    {
        var p=CompanionParty.CompanionBattleApi.Get(ally.Npc);
        int original=ally.HP; int worldHP=p.HP;
        ally.SetHP(0);Check(p.DownSince>=0 && p.HP==0,"companion knockdown uses party state");
        ally.SetHP(original);Check(p.DownSince<0 && Math.Abs(p.HP-worldHP)<=1,"companion revival writes through");
    }
}
public sealed class ChecksRunner : MonoBehaviour { }
