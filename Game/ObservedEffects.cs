using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>
/// Observe resolved changes at the game's mutation methods. Prefixes only take
/// snapshots; no observer changes a game argument, result, or exception.
/// </summary>
internal static class ObservedEffects
{
    [ThreadStatic] private static Dictionary<Creature, int>? _damagingBlock;

    private readonly record struct DeltaState(int Before, RelicSource? Source);
    private readonly record struct HpState(int Before, bool DryRun, RelicSource? Source);

    public static void Install(Harmony harmony)
    {
        Patch(harmony, typeof(Creature), "HealInternal", new[] { typeof(decimal) },
            nameof(HpPrefix), nameof(HealPostfix));
        Patch(harmony, typeof(Creature), "LoseHpInternal", new[] { typeof(decimal), typeof(bool) },
            nameof(LoseHpPrefix), nameof(LoseHpPostfix));
        Patch(harmony, typeof(Creature), "set_Block", new[] { typeof(int) },
            nameof(BlockPrefix), nameof(BlockPostfix));
        Patch(harmony, typeof(Creature), "DamageBlockInternal", new[] { typeof(decimal), typeof(ValueProp), typeof(bool) },
            nameof(DamageBlockPrefix), finalizer: nameof(DamageBlockFinalizer));
        Patch(harmony, typeof(PlayerCombatState), "GainEnergy", new[] { typeof(decimal) },
            nameof(EnergyPrefix), nameof(EnergyPostfix));
        // The parameterless Flash overload delegates to this one. Patching both
        // would count one activation twice.
        Patch(harmony, typeof(RelicModel), "Flash", new[] { typeof(IEnumerable<Creature>) },
            postfix: nameof(FlashPostfix));
        Patch(harmony, typeof(PowerModel), "SetAmount", new[] { typeof(int), typeof(bool) },
            nameof(PowerPrefix), nameof(PowerPostfix));
        Tracker.Log("Installed 7 resolved-effect observers (HP, block, energy, activations, and powers).");
    }

    private static void Patch(Harmony harmony, Type type, string name, Type[] parameters,
        string? prefix = null, string? postfix = null, string? finalizer = null)
    {
        var original = AccessTools.DeclaredMethod(type, name, parameters)
            ?? throw new MissingMethodException(type.FullName, name);
        harmony.Patch(original,
            prefix: prefix is null ? null : new HarmonyMethod(typeof(ObservedEffects), prefix),
            postfix: postfix is null ? null : new HarmonyMethod(typeof(ObservedEffects), postfix),
            finalizer: finalizer is null ? null : new HarmonyMethod(typeof(ObservedEffects), finalizer));
    }

    private static bool IsAllied(Creature creature) => creature.Player is not null || creature.PetOwner is not null;

    internal static string CreatureKey(Creature creature)
    {
        if (creature.Player is not null) return "player:" + creature.Player.NetId.ToString(CultureInfo.InvariantCulture);
        var combat = creature.CombatId?.ToString(CultureInfo.InvariantCulture)
            ?? "ref-" + RuntimeHelpers.GetHashCode(creature).ToString(CultureInfo.InvariantCulture);
        if (creature.PetOwner is not null)
            return "pet:" + creature.PetOwner.NetId.ToString(CultureInfo.InvariantCulture) + ":" + combat;
        return "enemy:" + combat;
    }

    private static void HpPrefix(Creature __instance, out DeltaState __state) =>
        __state = new(__instance.CurrentHp, EffectScopes.Current);

    private static void HealPostfix(Creature __instance, decimal amount, DeltaState __state, bool __runOriginal) => Observe(() =>
    {
        if (!__runOriginal || !IsAllied(__instance) || CharacterEffects.InSummon(__instance)) return;
        // HealInternal receives the full offer, even at max HP. The game
        // truncates the resulting HP to whole points after capping it.
        var offered = decimal.Truncate(amount);
        if (offered <= 0) return;
        var gained = Math.Clamp((decimal)__instance.CurrentHp - __state.Before, 0m, offered);
        var source = __state.Source ?? RestHealing.TakeBonus(__instance, amount, ref offered, ref gained);
        if (source is null) return;
        lock (Tracker.Gate)
        {
            Tracker.Record(source, Metric.HealingOffered, offered);
            Tracker.Record(source, Metric.Healing, gained);
            // Older checkpoints know restored HP but have no corresponding
            // offers. Only pair HP measured here with this denominator.
            Tracker.Record(source, Metric.HealingMeasured, gained);
        }
    });

    private static void LoseHpPrefix(Creature __instance, bool dryRun, out HpState __state) =>
        __state = new(__instance.CurrentHp, dryRun, EffectScopes.Current);

    private static void LoseHpPostfix(Creature __instance, HpState __state) => Observe(() =>
    {
        if (__state.DryRun || !__instance.IsEnemy || __state.Source is null) return;
        var lost = __state.Before - __instance.CurrentHp;
        if (lost > 0)
        {
            Tracker.Record(__state.Source, Metric.Damage, lost);
            if (EffectScopes.CurrentOrb == __state.Source) Tracker.Record(__state.Source, Metric.OrbDamage, lost);
        }
    });

    private static void BlockPrefix(Creature __instance, out DeltaState __state) =>
        __state = new(__instance.Block, EffectScopes.Current);

    private static void BlockPostfix(Creature __instance, DeltaState __state) => Observe(() =>
    {
        if (!IsAllied(__instance)) return;
        var delta = __instance.Block - __state.Before;
        if (delta == 0) return;
        lock (Tracker.Gate)
        {
            var ledger = Tracker.Current;
            if (ledger is null) return;
            var key = CreatureKey(__instance);
            // Restoring a combat or another mod may leave some initial block
            // unattributed. Add only the missing amount before this mutation.
            ledger.ReconcileBlock(key, __state.Before);
            if (delta > 0)
            {
                EventPatches.RecordBlockGain(__instance, delta, __state.Source);
                if (EffectScopes.CurrentOrb is { } orb && orb == __state.Source)
                    Tracker.Record(orb, Metric.OrbBlock, delta);
            }
            else if (_damagingBlock is not null && _damagingBlock.TryGetValue(__instance, out var depth) && depth > 0)
                ledger.ConsumeBlock(key, -delta);
            else
                ledger.DiscardBlock(key, -delta);
        }
    });

    private static void DamageBlockPrefix(Creature __instance, bool dryRun, out bool __state)
    {
        __state = false;
        if (dryRun) return;
        Observe(() =>
        {
            _damagingBlock ??= new();
            _damagingBlock.TryGetValue(__instance, out var depth);
            _damagingBlock[__instance] = depth + 1;
        });
        __state = _damagingBlock is not null && _damagingBlock.ContainsKey(__instance);
    }

    private static Exception? DamageBlockFinalizer(Creature __instance, bool __state, Exception? __exception)
    {
        if (__state) Observe(() =>
        {
            if (_damagingBlock is null || !_damagingBlock.TryGetValue(__instance, out var depth)) return;
            if (depth <= 1) _damagingBlock.Remove(__instance);
            else _damagingBlock[__instance] = depth - 1;
        });
        return __exception;
    }

    private static void EnergyPrefix(PlayerCombatState __instance, out DeltaState __state) =>
        __state = new(__instance.Energy, EffectScopes.Current);

    private static void EnergyPostfix(PlayerCombatState __instance, DeltaState __state) => Observe(() =>
    {
        if (__state.Source is null) return;
        var gained = __instance.Energy - __state.Before;
        if (gained > 0)
        {
            Tracker.Record(__state.Source, Metric.Energy, gained);
            if (EffectScopes.CurrentOrb == __state.Source) Tracker.Record(__state.Source, Metric.OrbEnergy, gained);
        }
    });

    private static void FlashPostfix(RelicModel __instance) => Observe(() =>
    {
        var source = Tracker.Source(__instance);
        if (source is not null) Tracker.Record(source, Metric.Activations, 1);
    });

    private static void PowerPrefix(PowerModel __instance, out DeltaState __state) =>
        __state = new(__instance.Amount, EffectScopes.Current);

    private static void PowerPostfix(PowerModel __instance, DeltaState __state) => Observe(() =>
        EventPatches.ObservePower(__instance, __state.Before, __instance.Amount, __state.Source));

    private static void Observe(Action observation)
    {
        try { observation(); }
        catch (Exception ex) { Tracker.Log("Effect observation failed: " + ex); }
    }
}
