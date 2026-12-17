using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>Attribute discounts and relic acquisition costs to completed, paid purchases only.</summary>
public static class MerchantGold
{
    private sealed class Purchase
    {
        public Purchase(MerchantEntry entry, Ledger ledger) { Entry = entry; Ledger = ledger; }
        public readonly MerchantEntry Entry;
        public readonly Ledger Ledger;
        public readonly List<(RelicModel Relic, decimal Saved)> Changes = new();
        public decimal Price;
        public RelicModel? BoughtRelic;
        public int AmountPaid;
        public int ExpectedBalance;
        public bool Charged;
        public bool Paid;
        public bool Settled;
    }

    // The async purchase can suspend during card selection. Its own execution
    // context keeps quotes separate from the shop UI and from other buyers.
    private static readonly AsyncLocal<Purchase?> Active = new();

    public static void Install(Harmony harmony)
    {
        HarmonyMethod Patch(string name) => new(typeof(MerchantGold), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(MerchantEntry), "OnTryPurchaseUnsynchronized"),
            prefix: Patch(nameof(Begin)), finalizer: Patch(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.ModifyMerchantPrice)),
            prefix: Patch(nameof(StartQuote)), transpiler: Patch(nameof(ObserveModifiers)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerCmd), nameof(PlayerCmd.LoseGold)),
            prefix: Patch(nameof(Charge)), postfix: Patch(nameof(VerifyDebit)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Hook), nameof(Hook.AfterItemPurchased)),
            prefix: Patch(nameof(Complete)));
    }

    private static void Begin(MerchantEntry __instance, bool ignoreCost, out Purchase? __state)
    {
        __state = Active.Value;
        Active.Value = !ignoreCost && Tracker.Current is { } ledger ? new Purchase(__instance, ledger) : null;
    }

    private static Exception? Restore(Exception? __exception, Purchase? __state)
    {
        Active.Value = __state;
        return __exception;
    }

    private static void StartQuote(MerchantEntry entry, decimal __3)
    {
        if (Active.Value is not { Charged: false } purchase || purchase.Entry != entry) return;
        // The game can query Cost repeatedly before checkout. The amount here
        // already includes built-in shop sales and other base-price adjustments.
        purchase.Changes.Clear();
        purchase.Price = __3;
    }

    private static IEnumerable<CodeInstruction> ObserveModifiers(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Callvirt && instruction.operand is MethodInfo method
                && method.DeclaringType == typeof(AbstractModel) && method.Name == nameof(AbstractModel.ModifyMerchantPrice))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.DeclaredMethod(typeof(MerchantGold), nameof(ObservePrice));
            }
            yield return instruction;
        }
    }

    private static decimal ObservePrice(AbstractModel model, Player player, MerchantEntry entry, decimal before)
    {
        var after = model.ModifyMerchantPrice(player, entry, before);
        if (Active.Value is { Charged: false } purchase && purchase.Entry == entry)
        {
            purchase.Price = after;
            // Cost truncates to whole gold. Marginal changes telescope, even
            // for an odd price discounted by both Membership Card and Courier.
            if (model is RelicModel relic && before != after)
            {
                var saved = decimal.Truncate(Math.Max(0, before)) - decimal.Truncate(Math.Max(0, after));
                if (saved != 0) purchase.Changes.Add((relic, saved));
            }
        }
        return after;
    }

    private static void Charge(decimal amount, Player player, GoldLossType goldLossType, out Purchase? __state)
    {
        __state = null;
        if (goldLossType != GoldLossType.Spent || Active.Value is not { Charged: false } purchase
            || purchase.Entry.Player != player) return;
        // A purchased relic may itself change Cost before AfterItemPurchased,
        // and Courier may replace the item. Freeze the quote at the actual debit.
        purchase.Charged = true;
        if (amount <= 0 || amount != decimal.Truncate(purchase.Price) || amount > player.Gold) return;
        // RelicCmd.Obtain assigns this same mutable model to the buyer. The slot
        // can already be empty or restocked by the time Complete runs.
        purchase.BoughtRelic = (purchase.Entry as MerchantRelicEntry)?.Model;
        purchase.AmountPaid = (int)amount;
        purchase.ExpectedBalance = player.Gold - purchase.AmountPaid;
        __state = purchase;
    }

    private static void VerifyDebit(Player player, Purchase? __state)
    {
        // In this beta LoseGold synchronously updates Gold and returns a completed task.
        if (__state != null) __state.Paid = player.Gold == __state.ExpectedBalance;
    }

    private static void Complete(Player player, MerchantEntry itemPurchased)
    {
        if (Active.Value is not { Paid: true, Settled: false } purchase
            || purchase.Entry != itemPurchased || itemPurchased.Player != player) return;
        purchase.Settled = true;
        lock (Tracker.Gate)
        {
            if (Tracker.Current != purchase.Ledger) return;
            if (purchase.BoughtRelic is { } bought && player.Relics.Any(r => ReferenceEquals(r, bought)))
                Tracker.Record(Tracker.Source(bought), Metric.PurchasePrice, purchase.AmountPaid);
            foreach (var (relic, saved) in purchase.Changes)
                Tracker.Record(Tracker.Source(relic), saved > 0 ? Metric.GoldSaved : Metric.GoldLost, Math.Abs(saved));
        }
    }
}
