using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using Silverpine.ModdingTools;
using UnityEngine;

namespace SilverpineRpgCombat;

internal static class BattleAudio
{
    private delegate bool FindClip(string key, out AudioClip clip);
    private static FindClip enemyClip;
    private static readonly Dictionary<string, AudioClip> native = new();
    internal const string Sword = "sound_combat_attack_sword", Punch = "sound_combat_attack_punch", Ice = "sound_combat_attack_iceimpact",
        Fire = "sound_combat_attack_sizzle", Arrow = "sound_combat_attack_arrow", Pop = "sound_combat_ability_pop",
        Mind = "sound_combat_attack_whispers", Rock = "sound_interaction_rockcrumble", Potion = "sound_misc_potion";
    internal static void Install()
    {
        if (!Chainloader.PluginInfos.TryGetValue("renegadex.silverpine.customenemyloader", out var info) || !info.Instance) return;
        var audio = info.Instance.GetType().Assembly.GetType("SilverpineMods.CustomEnemyLoader.CustomEnemyAudio");
        var find = audio?.GetMethod("TryGet", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        if (find != null) enemyClip = (FindClip)find.CreateDelegate(typeof(FindClip));
    }
    internal static string EnemyCue(Fighter actor) => actor.EnemyAction switch
    {
        EnemyAction.Ritual or EnemyAction.Eclipse or EnemyAction.PedestalPulse or EnemyAction.MindRend or EnemyAction.Nightmare => Mind,
        EnemyAction.Sermon or EnemyAction.Offering => "sound_combat_ability_sermon",
        EnemyAction.Screech or EnemyAction.Dive => "sound_combat_ability_screech",
        EnemyAction.IceEruption or EnemyAction.ColdCore or EnemyAction.Shatter or EnemyAction.Whiteout or EnemyAction.FrostFlurry => Ice,
        EnemyAction.Bubbles or EnemyAction.ToxicBubbles or EnemyAction.Afterglow => Pop,
        EnemyAction.Sear or EnemyAction.MireSurge => Fire,
        EnemyAction.Shockwave or EnemyAction.IronBulwark or EnemyAction.FaultBurst => Rock,
        EnemyAction.Venom or EnemyAction.Web or EnemyAction.Siphon or EnemyAction.AcidSplash or EnemyAction.Adhesion => "sound_combat_attack_ooze",
        EnemyAction.Projectile => Arrow,
        _ => Punch
    };
    internal static string PartyCue(Fighter actor, Move move) => move switch
    {
        Move.Shoot or Move.Snare or Move.CastNet or Move.BarbedTrap or Move.GaffHook => Arrow,
        Move.ColdShock or Move.ColdSnap or Move.WinterSeal or Move.Frostbind or Move.IceBath or Move.PolarRecovery => Ice,
        Move.Cast => Fighter.Read(Fighter.Magic(actor.Wand), "damageType", DamageType.Fire) == DamageType.Frost ? Ice : Fire,
        Move.Kindle or Move.ThermalShock or Move.CinderRing or Move.SteamVeil or Move.SteamJet or Move.BoilerRelease or Move.HotCrust => Fire,
        Move.UseItem or Move.Delivery or Move.Poultice or Move.Triage or Move.HelpUp or Move.BreakBread => Potion,
        Move.FaultLine or Move.Deadfall or Move.Rockfall or Move.Motherlode or Move.AnvilChorus => Rock,
        _ when ArtSkill.ByMove.TryGetValue(move, out var art) && art.Friendly => art.Has(Effect.Recover | Effect.Revive | Effect.Regen) ? Potion : Pop,
        Move.Guard or Move.Cover or Move.Brace or Move.StandWatch or Move.Tempo or Move.Appraise => Pop,
        _ => actor.Weapon?.GetItemComponent<ItemComponent_MeleeWeapon>() != null ? Sword : Punch
    };
    private static AudioClip Resolve(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (ModAudio.TryGetClip(key, out var clip) && clip) return clip;
        if (enemyClip != null && enemyClip(key, out clip) && clip) return clip;
        if (!native.TryGetValue(key, out clip) || (!ReferenceEquals(clip, null) && !clip))
            native[key] = clip = Resources.Load<AudioClip>("SFX/" + key);
        return clip;
    }
    internal static AudioSource Play(Battle battle)
    {
        if (battle.Spectator || !AudioPlayer.Instance || battle.Cue == null) return null;
        var clip = Resolve(battle.CustomCue) ?? Resolve(battle.Cue);
        return clip ? AudioPlayer.Instance.PlayAudio(clip, false, .55f) : null;
    }
}
