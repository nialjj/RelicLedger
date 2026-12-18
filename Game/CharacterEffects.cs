using System;
using System.Linq;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat.History;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using RelicLedger.Core;

namespace RelicLedger.Game;

internal static class CharacterEffects
{
    private sealed record Summon(Player Player, RelicSource Source);
    private static readonly AsyncLocal<Summon?> ActiveSummon = new();
    private readonly record struct ForgeStart(RelicSource Source, SovereignBlade Blade, decimal Damage);

    internal static void Install(Harmony harmony)
    {
        HarmonyMethod Patch(string method) => new(typeof(CharacterEffects), method);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatHistory), nameof(CombatHistory.StarsModified)),
            postfix: Patch(nameof(StarsChanged)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ForgeCmd), "IncreaseSovereignBladeDamage"),
            prefix: Patch(nameof(BeforeForge)), postfix: Patch(nameof(AfterForge)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(OstyCmd), nameof(OstyCmd.Summon)),
            prefix: Patch(nameof(BeforeSummon)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CombatHistory), nameof(CombatHistory.Summoned)),
            postfix: Patch(nameof(Summoned)));

        // Generation is announced in CombatHistory *before* insertion. Check the
        // resulting pile after insertion but before EffectScopes clears ownership
        // for independent reactions to the new card.
        var generated = Patch(nameof(Generated));
        generated.priority = Priority.First;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.AfterCardGeneratedForCombat)),
            prefix: generated);
    }

    // The Stars setter writes the signed change after the gain veto and rounding.
    private static void StarsChanged(int amount, bool __runOriginal)
    {
        if (__runOriginal && amount > 0) Tracker.Record(EffectScopes.Current, Metric.Stars, amount);
    }

    // One Forge increases every eligible blade. Measure the change on one real
    // blade so having multiple copies cannot multiply the Forge amount.
    private static void BeforeForge(Player player, out ForgeStart? __state)
    {
        __state = null;
        if (EffectScopes.Current is not { } source) return;
        try
        {
            var blade = player.PlayerCombatState?.AllCards.OfType<SovereignBlade>().FirstOrDefault(c => !c.IsDupe);
            if (blade != null) __state = new ForgeStart(source, blade, blade.DynamicVars.Damage.BaseValue);
        }
        catch (Exception ex) { Tracker.Log("Forge observation failed: " + ex.Message); }
    }

    private static void AfterForge(ForgeStart? __state, bool __runOriginal)
    {
        if (!__runOriginal || __state is not { } before) return;
        try { Tracker.Record(before.Source, Metric.Forge, before.Blade.DynamicVars.Damage.BaseValue - before.Damage); }
        catch (Exception ex) { Tracker.Log("Forge observation failed: " + ex.Message); }
    }

    private static void BeforeSummon(Player summoner, out Summon? __state)
    {
        __state = ActiveSummon.Value;
        ActiveSummon.Value = EffectScopes.Current is { } relic ? new Summon(summoner, relic) : null;
    }

    private static Exception? Restore(Exception? __exception, Summon? __state)
    {
        ActiveSummon.Value = __state;
        return __exception;
    }

    // Both first summon and growth can use the heal command internally. Do
    // not count those same HP as player healing, or suppress unrelated heals.
    internal static bool InSummon(Creature target) =>
        ActiveSummon.Value is { } summon && target.PetOwner == summon.Player && EffectScopes.Current == summon.Source;

    private static void Summoned(int amount, Player player, bool __runOriginal)
    {
        if (__runOriginal && ActiveSummon.Value is { } summon && player == summon.Player)
            Tracker.Record(summon.Source, Metric.OstyHp, amount);
    }

    private static void Generated(CardModel card)
    {
        if (card is not Shiv || EffectScopes.Current is not { } source) return;
        try
        {
            if (card.Pile?.IsCombatPile == true) Tracker.Record(source, Metric.ShivsCreated, 1);
        }
        catch (Exception ex) { Tracker.Log("Shiv observation failed: " + ex.Message); }
    }
}
