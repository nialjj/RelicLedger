using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Measure awards and losses at the wallet, within the command that caused them.</summary>
public static class WalletGold
{
    private sealed class Payment
    {
        public readonly Ledger Ledger;
        public readonly Player Player;
        public readonly RelicSource? Source;
        public readonly bool Gain;
        public readonly decimal Requested;
        public readonly string? Fight;
        public readonly List<(RelicSource Source, decimal Extra)> Bonuses = new();
        public RelicSource? Blocker;
        public decimal Blocked;
        public bool Applied;
        public Payment(Ledger ledger, Player player, RelicSource? source, decimal amount, bool gain)
        {
            Ledger = ledger;
            Player = player;
            Source = source;
            Requested = decimal.Truncate(amount);
            Gain = gain;
            Fight = ledger.ActiveFightId;
        }
    }

    private sealed record RewardOrigin(Ledger Ledger, RelicSource Source);
    private static readonly ConditionalWeakTable<GoldReward, RewardOrigin> Awards = new();
    private static readonly AsyncLocal<RewardOrigin?> Selecting = new();
    private static readonly AsyncLocal<Payment?> Active = new();

    public static void Install(Harmony harmony)
    {
        HarmonyMethod Patch(string name) => new(typeof(WalletGold), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerCmd), nameof(PlayerCmd.GainGold)),
            prefix: Patch(nameof(BeginGain)), postfix: Patch(nameof(EndGain)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerCmd), nameof(PlayerCmd.LoseGold)),
            prefix: Patch(nameof(BeginLoss)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.PropertySetter(typeof(Player), nameof(Player.Gold)),
            prefix: Patch(nameof(BeforeWrite)), postfix: Patch(nameof(AfterWrite)));
        foreach (var type in new[] { typeof(BowlerHat), typeof(Ectoplasm) })
            harmony.Patch(AccessTools.DeclaredMethod(type, nameof(RelicModel.ModifyGoldGained)),
                postfix: Patch(nameof(Modifier)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(AmethystAubergine), nameof(RelicModel.TryModifyRewards)),
            prefix: Patch(nameof(BeforeRewards)), postfix: Patch(nameof(IdentifyReward)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GoldReward), "OnSelect"),
            prefix: Patch(nameof(SelectReward)), finalizer: Patch(nameof(RestoreReward)));
    }

    private static void BeginGain(decimal amount, Player player, bool wasStolenBack, out Payment? __state)
    {
        __state = Active.Value;
        Active.Value = null;
        if (Tracker.Current is not { } ledger || amount <= 0) return;
        var direct = wasStolenBack ? null : EffectScopes.Current;
        if (__state == null && Selecting.Value is { } origin && origin.Ledger == ledger && !wasStolenBack)
            direct ??= origin.Source;
        Active.Value = new Payment(ledger, player, direct, amount, true);
    }

    private static void BeginLoss(decimal amount, Player player, GoldLossType goldLossType, out Payment? __state)
    {
        __state = Active.Value;
        Active.Value = null;
        // A merchant charge can occur in a nested relic callback. Its price
        // belongs to the purchase, never to a relic's direct cost.
        if (goldLossType is GoldLossType.Spent or GoldLossType.Stolen || amount <= 0
            || EffectScopes.Current is not { } source || Tracker.Current is not { } ledger) return;
        Active.Value = new Payment(ledger, player, source, amount, false);
    }

    private static Exception? Restore(Exception? __exception, Payment? __state)
    {
        Active.Value = __state;
        return __exception;
    }

    private static void Modifier(RelicModel __instance, Player player, decimal amount, decimal __result)
    {
        if (Active.Value is not { Gain: true, Applied: false } payment || payment.Player != player
            || amount == __result || payment.Ledger != Tracker.Current) return;
        var delta = decimal.Truncate(__result) - decimal.Truncate(amount);
        if (delta == 0 || Tracker.Source(__instance) is not { } source) return;
        if (delta > 0) payment.Bonuses.Add((source, delta));
        else if (__instance is Ectoplasm && __result == 0)
        {
            payment.Blocker = source;
            payment.Blocked = -delta;
        }
    }

    private static void BeforeWrite(Player __instance, out int __state) => __state = __instance.Gold;

    private static void AfterWrite(Player __instance, int __state)
    {
        if (Active.Value is not { Applied: false } payment || payment.Player != __instance) return;
        decimal change = (decimal)__instance.Gold - __state;
        if (payment.Gain ? change <= 0 : change >= 0) return;
        lock (Tracker.Gate)
        {
            if (Tracker.Current != payment.Ledger || payment.Fight != payment.Ledger.ActiveFightId) return;
            payment.Applied = true;
            if (!payment.Gain)
            {
                Tracker.Record(payment.Source, Metric.GoldLost, Math.Min(-change, payment.Requested));
                return;
            }
            // Base payout belongs to the relic that issued it. Only whole extra
            // coins that actually arrived are available to a multiplier.
            var payout = Math.Min(change, payment.Requested);
            Tracker.Record(payment.Source, Metric.GoldGained, payout);
            var left = change - payout;
            foreach (var (source, extra) in payment.Bonuses)
            {
                var bonus = Math.Min(left, extra);
                Tracker.Record(source, Metric.GoldGained, bonus);
                left -= bonus;
            }
        }
    }

    private static void EndGain(Task __result)
    {
        // A gain reduced to zero never reaches the setter. Wait for successful
        // completion before counting denied income. Do not replace the game's task.
        if (Active.Value is { Blocker: not null, Applied: false } payment)
            _ = FinishBlocked(__result, payment);
    }

    private static async Task FinishBlocked(Task result, Payment payment)
    {
        try { await result; }
        catch { return; }
        lock (Tracker.Gate)
        {
            if (payment.Applied || Tracker.Current != payment.Ledger
                || payment.Fight != payment.Ledger.ActiveFightId) return;
            payment.Applied = true;
            Tracker.Record(payment.Blocker, Metric.GoldLost, payment.Blocked);
        }
    }

    // Amethyst Aubergine adds a separate reward. Generating or skipping that
    // reward must not count as income. Follow the exact object until claimed.
    private static void BeforeRewards(List<Reward> rewards, out int __state) => __state = rewards.Count;

    private static void IdentifyReward(AmethystAubergine __instance, List<Reward> rewards, int __state, bool __result)
    {
        if (!__result || rewards.Count <= __state || rewards[__state] is not GoldReward award
            || Tracker.Current is not { } ledger || Tracker.Source(__instance) is not { } source) return;
        Awards.GetValue(award, _ => new RewardOrigin(ledger, source));
    }

    private static void SelectReward(GoldReward __instance, out RewardOrigin? __state)
    {
        __state = Selecting.Value;
        Selecting.Value = Awards.TryGetValue(__instance, out var origin) ? origin : null;
    }

    private static Exception? RestoreReward(Exception? __exception, RewardOrigin? __state)
    {
        Selecting.Value = __state;
        return __exception;
    }
}
