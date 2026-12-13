using System.Collections;
using HarmonyLib;
using UnityEngine;

namespace SilverpineRpgCombat;

// Preserve the game's damage source, kill callbacks and loot without advancing the world turn queue.
internal static class EnemyDeath
{
    private static GameObject source;
    private static Damagable target;
    private static QueueAction pending;
    internal static bool Authorized(GameObject caller, Damagable victim) => target && victim == target && caller == source;
    internal static Coroutine Start(Fighter enemy)
    {
        var health = enemy.Health;
        if (!enemy.LastAttacker) return health.StartCoroutine(health.Kill());
        QueueAction action;
        try
        {
            target = health; source = enemy.LastAttacker;
            health.TakeDamage(source, new Damage(1, DamageType.True));
            action = pending;
        }
        finally { source = null; target = null; pending = null; }
        return health.StartCoroutine(action == null ? health.Kill() : Play(action));
    }
    internal static void Dispatch(ActionQueue queue, QueueAction action)
    {
        if (target && action.queuer == source && action.longAction != null && pending == null) pending = action;
        else queue.Enqueue(action);
    }
    private static IEnumerator Play(QueueAction action)
    {
        action.beforeCallback?.Invoke();
        action.action?.Invoke();
        yield return action.longAction;
        action.afterCallback?.Invoke();
    }
}
