using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using Silverpine.ModdingTools;
using UnityEngine;

[assembly: InternalsVisibleTo("SilverpineRpgCombat.Checks")]

namespace SilverpineRpgCombat;

[BepInPlugin(Id, "Silverpine RPG Combat", "0.3.0")]
[BepInDependency("Saelac.Silverpine.ModdingTools", "1.13.0")]
[BepInDependency(CustomGear.Loader, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(CustomGear.Expansion, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(PartyId, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("Saelac.Silverpine.MonsterDialogue", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.chris.arcanewands", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("renegadex.silverpine.customenemyloader", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Id = "silverpine.rpgcombat", PartyId = "silverpine.companionparty";
    internal static ManualLogSource Log;
    internal static Func<NeuralNPC, bool> Recruited = _ => false;
    internal static Action<Fighter> BindCompanion;
    internal static Func<NeuralNPC, bool> RestCompanion;
    internal static Action Surrender;
    internal static Func<Enemy, bool> Pacified = _ => false;
    internal static string Checkpoint;
    private void Awake()
    {
        Log = Logger;
        CustomGear.Install();
        BattleAudio.Install();
        var patches = new Harmony(Id);
        patches.PatchAll(typeof(Plugin).Assembly);
        ModSaveData.Register(Id, new ModSaveDataDefinition
        {
            Id = Id,
            Capture = Campaign.Capture,
            Restore = Campaign.Restore,
            Reset = Campaign.Reset
        });
        InventoryModTools.RegisterSession(Id, "RPG Combat", (_, s) =>
        {
            var host = CombatHost.Ensure();
            if (host) host.OpenSettings(null, s); else s.Close();
        }, order: 151);
        if (Chainloader.PluginInfos.TryGetValue(PartyId, out var party))
        {
            if (party.Metadata.Version >= new Version(0, 2, 11)) PartyAdapter.Install(patches);
            else Log.LogWarning("Battle orders require Companion Party 0.2.11 or newer. Update the companion plugin alongside RPG Combat.");
        }
        if (Chainloader.PluginInfos.TryGetValue("Saelac.Silverpine.MonsterDialogue", out var dialogue))
        {
            var runtime = dialogue.Instance.GetType().Assembly.GetType("MonsterDialogue.MonsterRuntime");
            var surrender = runtime?.GetMethod("Surrender", BindingFlags.Static | BindingFlags.NonPublic);
            var pacified = runtime?.GetMethod("Pacified", BindingFlags.Static | BindingFlags.NonPublic);
            if (surrender != null && pacified != null)
            {
                Surrender = (Action)Delegate.CreateDelegate(typeof(Action), surrender);
                Pacified = (Func<Enemy, bool>)Delegate.CreateDelegate(typeof(Func<Enemy, bool>), pacified);
            }
        }
        // Wands also spend durability and energy in their target callback.
        var wand = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "ArcaneWands")?.GetType("ArcaneWands.ItemComponent_MagicWand");
        if (wand != null && AccessTools.Method(wand, "OnTargetSelected") is MethodInfo cast)
            patches.Patch(cast, prefix: new HarmonyMethod(typeof(CombatHooks), nameof(CombatHooks.WandTarget)));
        Log.LogInfo("Silverpine RPG Combat ready.");
    }
}

internal static class CombatHooks
{
    internal static bool WandTarget(Targetable __0) => !__0 || !CombatHost.Contact(Player.Instance.gameObject, __0.gameObject);
}

[HarmonyPatch(typeof(Player), nameof(Player.Attack))]
internal static class MeleeContact
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(Player __instance, Damagable __0) =>
        !__0 || __instance.entityMover.Flying || !CombatHost.Contact(__instance.gameObject, __0.gameObject);
}

[HarmonyPatch(typeof(ItemComponent_MeleeWeapon), nameof(ItemComponent_MeleeWeapon.Attack))]
internal static class WeaponContact
{
    private static bool Prefix(Damagable __0) => !__0 || !CombatHost.Contact(Player.Instance.gameObject, __0.gameObject);
}

[HarmonyPatch(typeof(ItemComponent_RangedWeapon), nameof(ItemComponent_RangedWeapon.OnUse))]
internal static class RangedContact
{
    private static bool Prefix(ItemComponent_RangedWeapon __instance)
    {
        if (!CombatHost.Ready) return true;
        if (CombatHost.Busy) return false;
        var player = Player.Instance;
        string ammo = Fighter.Read<string>(__instance, "ammunitionItemName", null);
        if (player.statusEffectsTarget.HasStatusEffectOfType<StatusEffect_Confused>() || player.energy.Value < 20 ||
            player.worldInventory.inventory.GetItemByName(ammo)?.GetItemComponent<ItemComponent_Charges>()?.HasCharge() != true)
        {
            UpperNotificationUI.Instance.OneOff("The bow needs a clear aim, 20 energy and ammunition.");
            return false;
        }
        // Keep range and line of sight at target selection. The battle command consumes the shot.
        Targetable.StartTargetingMode(go => go.GetComponent<Enemy>() && TurfCollider.CanSeePlayer(go.transform)
            && Vector2.Distance(go.transform.position, Player.Instance.transform.position) < 6f,
            target => { if (target && CombatHost.Contact(player.gameObject, target.gameObject)) CombatHost.Ensure().OpeningBow = __instance.item; }, false);
        return false;
    }
}

[HarmonyPatch(typeof(Enemy), "OnPreProcessTurn")]
internal static class EnemyContact
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(Enemy __instance, bool ___passive, List<Ability> ___abilities)
    {
        if (CombatHost.Busy) return false;
        if (___passive || !CombatHost.Ready || ___abilities == null || Player.Instance.IsInvisible() ||
            !TurfCollider.CanSeePlayer(__instance.transform)) return true;
        var distance = Vector2.Distance(__instance.transform.position, Player.Instance.transform.position);
        if (!___abilities.Any(a => distance < a.range && Fighter.Read(a, "cooldownCounter", 0) <= 1)) return true;
        return !CombatHost.Contact(__instance.gameObject, Player.Instance.gameObject);
    }
}

[HarmonyPatch]
internal static class AbilityContact
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        var assemblies = Chainloader.PluginInfos.Values.Where(p => p.Instance).Select(p => p.Instance.GetType().Assembly)
            .Append(typeof(Ability).Assembly).Distinct();
        foreach (var assembly in assemblies)
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            foreach (var t in types.Where(t => t != null && !t.IsAbstract && t.IsSubclassOf(typeof(Ability))))
                if (AccessTools.DeclaredMethod(t, "UseOn") is MethodInfo method) yield return method;
        }
    }
    static bool Prefix(Ability __instance, GameObject __0) =>
        !CombatHost.Contact(Fighter.Read<GameObject>(__instance, "owner", null), __0);
}

[HarmonyPatch(typeof(Damagable), nameof(Damagable.TakeDamage))]
internal static class OtherAttack
{
    [HarmonyPriority(Priority.First)]
    static bool Prefix(Damagable __instance, GameObject __0, Damage __1) => __1 == null || __1.amount <= 0 ||
        EnemyDeath.Authorized(__0, __instance) || !CombatHost.Contact(__0, __instance.gameObject);
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code) =>
        Transpilers.MethodReplacer(code, AccessTools.Method(typeof(ActionQueue), nameof(ActionQueue.Enqueue)),
            AccessTools.Method(typeof(EnemyDeath), nameof(EnemyDeath.Dispatch)));
}

[HarmonyPatch(typeof(Player), "Update")]
internal static class HostPatch
{
    static bool Prefix(Player __instance) => !CombatHost.BlockWorldInput || __instance != Player.Instance;
}
[HarmonyPatch(typeof(Player), nameof(Player.IsInputBlocked))]
internal static class InputPatch { static void Postfix(ref bool __result) { if (CombatHost.BlockWorldInput) __result = true; } }

[HarmonyPatch(typeof(ActionQueue), nameof(ActionQueue.ProcessTurn))]
internal static class WaitForBattle
{
    static bool Prefix(ActionQueue __instance)
    {
        if (!CombatHost.Busy) return true;
        __instance.processTurnRequested = false;
        return false;
    }
}

[HarmonyPatch(typeof(SaveUI), nameof(SaveUI.IsSavingBlocked))]
internal static class NoBattleSave { static void Postfix(ref bool __result) { if (CombatHost.Busy) __result = true; } }

[HarmonyPatch(typeof(SaveUI), "Save")]
internal static class NoBattleAutosave { static bool Prefix() => !CombatHost.Busy; }

[HarmonyPatch(typeof(SerializationManager), nameof(SerializationManager.Load))]
internal static class LastLoad
{
    [HarmonyPriority(Priority.Last)]
    static void Postfix(string path) => Plugin.Checkpoint = path;
}
[HarmonyPatch(typeof(SerializationManager), nameof(SerializationManager.Save))]
internal static class LastSave
{
    static void Postfix(string path) => Plugin.Checkpoint = path;
}
[HarmonyPatch(typeof(DungeonTileGenerator), "GenerateRooms")]
internal static class GeneratedLayout
{
    static void Postfix(DungeonTileGenerator __instance, HashSet<Vector2Int> __result) => Scaling.Rooms(__instance, __result);
}
[HarmonyPatch(typeof(Enemy), "Start")]
internal static class SpawnRank
{
    static void Postfix(Enemy __instance) { if (!SerializationManager.loadingSave) Scaling.Level(__instance); }
}

[HarmonyPatch]
internal static class NativeEnemyRank
{
    private const string Key = Plugin.Id + ".rank";
    private static IEnumerable<MethodBase> TargetMethods() => new[] {
        AccessTools.Method(typeof(Enemy), nameof(Enemy.Serialize)),
        AccessTools.Method(typeof(Enemy), nameof(Enemy.Deserialize))
    };
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
    {
        // Both native methods have the storage instance on the stack just before reading/writing "fleeing".
        // Leave their Serialize/Deserialize calls intact for other mods adding their own keys.
        var callback = AccessTools.Method(typeof(NativeEnemyRank), __originalMethod.Name == nameof(Enemy.Serialize) ? nameof(Store) : nameof(Load));
        foreach (var op in code)
        {
            if (op.opcode == System.Reflection.Emit.OpCodes.Ldstr && (string)op.operand == "fleeing")
            {
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Dup).MoveLabelsFrom(op);
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, callback);
            }
            yield return op;
        }
    }
    private static void Store(VersionSafeStorage data, Enemy enemy)
    {
        var rank = Scaling.Record(enemy);
        using var writer = data.CreateBinaryWriter();
        writer.Write(rank.Seed); writer.Write(rank.Level); writer.Write(rank.NativeHP); writer.Write(rank.BattleHP);
        writer.Write(rank.Resources.ManaPoints); writer.Write(rank.Resources.LastMaxMana); writer.Write(rank.Resources.StaminaPoints);
        data.AddToStorage(Key, writer);
    }
    private static void Load(VersionSafeStorage data, Enemy enemy)
    {
        Scaling.Forget(enemy);
        if (data.TryCreateBinaryReader(Key, out var reader))
        {
            using (reader)
            {
                var rank = new EnemyRank {
                    Seed = reader.ReadInt32(), Level = reader.ReadInt32(), NativeHP = reader.ReadInt32(), BattleHP = reader.ReadInt32()
                };
                if (reader.BaseStream.Length - reader.BaseStream.Position >= 3 * sizeof(int))
                {
                    rank.Resources.ManaPoints = reader.ReadInt32();
                    rank.Resources.LastMaxMana = reader.ReadInt32();
                    rank.Resources.StaminaPoints = Mathf.Clamp(reader.ReadInt32(), 0, 100);
                }
                Scaling.LoadRecord(enemy, rank);
            }
        }
        else Scaling.RestoreEnemy(enemy);
    }
}
