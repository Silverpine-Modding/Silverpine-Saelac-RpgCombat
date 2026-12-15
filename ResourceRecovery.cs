using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat;

[HarmonyPatch]
internal static class ResourceRecovery
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] {
        AccessTools.PropertySetter(typeof(Player.PlayerResource), nameof(Player.PlayerResource.Value)),
        AccessTools.Method(typeof(Player.PlayerResource), nameof(Player.PlayerResource.ChangeQuiet))
    };
    private static void Prefix(Player.PlayerResource __instance, out int __state) => __state = __instance.Value;
    private static void Postfix(Player.PlayerResource __instance, int __state)
    {
        var p = Player.Instance;
        if (!p || SerializationManager.loadingSave) return;
        int gain = __instance.Value - __state;
        if (__instance == p.sanity && gain > 0) Campaign.Current.For(null).RecoverMana(gain);
        else if (__instance == p.hunger && gain < 0) p.energy.ChangeQuiet(-gain);
    }
}

internal static class RestRecovery
{
    internal static bool Pulse => WorldInfoManager.Instance && WorldInfoManager.Instance.TotalTurnCount % 6 == 0;
    internal static int RestForSleep(Player.PlayerResource rest)
    {
        var p = Player.Instance;
        var t = Campaign.Current.For(null);
        int cap = t.Job.ManaAt(t.Level(t.Active));
        if (rest.Value < rest.max || p.damagable.HP < p.damagable.MaxHP || p.energy.Value < p.energy.max ||
            p.sanity.Value < p.sanity.max || t.CurrentMana(cap) < cap) return Math.Min(rest.Value, 95);
        return 100;
    }
    internal static void PlayerPulse()
    {
        var p = Player.Instance;
        if (p.damagable.HP > 0 && p.damagable.HP < p.damagable.MaxHP) p.damagable.HP++;
        if (p.rest.Value < p.rest.max) p.rest.ChangeQuiet(1);
        if (p.energy.Value < p.energy.max) p.energy.ChangeQuiet(2);
        if (p.sanity.Value < p.sanity.max) p.sanity.ChangeQuiet(1);
        else Campaign.Current.For(null).RecoverMana(1);
    }
}

[HarmonyPatch(typeof(StatusEffect_Sleeping), nameof(StatusEffect_Sleeping.OnPostProcessTurn))]
internal static class SleepingTurn
{
    private static void Prefix() { if (RestRecovery.Pulse) RestRecovery.PlayerPulse(); }
}

[HarmonyPatch(typeof(NeuralNPC), "OnPostProcessTurn")]
internal static class SleepingResident
{
    private static void Postfix(NeuralNPC __instance)
    {
        if ((!__instance.sleeping && Plugin.RestCompanion == null) || !RestRecovery.Pulse || !__instance.isActiveAndEnabled) return;
        var player = Player.Instance;
        if (!__instance.sleeping && !(player && (player.transform.position - __instance.transform.position).sqrMagnitude <= 49 &&
            player.statusEffectsTarget.HasStatusEffectOfType<StatusEffect_Sleeping>() && Plugin.Recruited(__instance))) return;
        var t = Campaign.Current.For(__instance);
        if (Plugin.RestCompanion?.Invoke(__instance) != true)
        {
            var health = __instance.GetComponent<Damagable>();
            if (health && health.HP > 0 && health.HP < health.MaxHP) health.HP++;
            t.StaminaPoints = Mathf.Clamp(t.StaminaPoints + 2, 0, 100);
        }
        t.RecoverMana(1);
    }
}

[HarmonyPatch]
internal static class RestedCheck
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(StatusEffect_Sleeping), nameof(StatusEffect_Sleeping.OnPostProcessTurn));
        foreach (var type in new[] { typeof(Bed) }.Concat(typeof(Bed).GetNestedTypes(AccessTools.all)))
            foreach (var method in AccessTools.GetDeclaredMethods(type).Where(m => m.Name.StartsWith("<OnInteract>", StringComparison.Ordinal)))
                yield return method;
    }
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var value = AccessTools.PropertyGetter(typeof(Player.PlayerResource), nameof(Player.PlayerResource.Value));
        for (int i = 1; i + 1 < code.Count; i++)
            if (code[i-1].LoadsField(AccessTools.Field(typeof(Player), nameof(Player.rest))) && code[i].Calls(value) &&
                (code[i+1].LoadsConstant(95) || code[i+1].LoadsConstant(100)))
            {
                code[i].opcode = OpCodes.Call;
                code[i].operand = AccessTools.Method(typeof(RestRecovery), nameof(RestRecovery.RestForSleep));
            }
        return code;
    }
}

[HarmonyPatch(typeof(StatusEffect_Sleeping), nameof(StatusEffect_Sleeping.Description), MethodType.Getter)]
internal static class SleepDescription
{
    private static void Postfix(ref string __result) => __result = "Sleeping restores health, mana, stamina, sanity and rest.";
}

[HarmonyPatch(typeof(PlayerAbility_SleepOnGround), "OnUse")]
internal static class GroundSleepText
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.opcode == OpCodes.Ldstr && (string)op.operand == "Sleeping on the ground will not restore sanity. Proceed?")
                op.operand = "Sleep on the ground until recovered?";
            yield return op;
        }
    }
}
