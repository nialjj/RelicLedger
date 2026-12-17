// Exercise the real price hook with synthetic listeners. No user run or native shop is needed.
using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    private sealed class PriceRelic : RelicModel
    {
        public decimal Factor;
        public RelicSource Source = null!;
        public override RelicRarity Rarity => default;
        public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal originalPrice)
            => originalPrice * Factor;
    }

    private static bool MerchantSource(RelicModel relic, ref RelicSource? __result)
    {
        if (relic is not PriceRelic test) return true;
        __result = test.Source;
        return false;
    }

    private static void MerchantCases()
    {
        var ledger = new Ledger("purchases");
        var previous = Tracker.Current;
        var owner = Blank<Player>();
        MerchantEntry entry = Blank<MerchantPotionEntry>();
        Set(entry, "_player", owner);
        var half = Blank<PriceRelic>();
        half.Factor = 0.5m;
        half.Source = new RelicSource("0", "HALF", "Half price");
        var courier = Blank<PriceRelic>();
        courier.Factor = 0.8m;
        courier.Source = new RelicSource("0", "COURIER", "Courier");
        var run = DispatchProxy.Create<IRunState, SmokeStateProxy>();
        var sourceMethod = AccessTools.Method(typeof(Tracker), nameof(Tracker.Source));
        var prefix = AccessTools.Method(typeof(IntegrationSmoke), nameof(MerchantSource));
        var harmony = new Harmony("RelicLedger.integration-smoke");
        void Current(Ledger? value) => AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object?[] { value });
        void Invoke(string method, params object?[] args) => AccessTools.Method(typeof(MerchantGold), method).Invoke(null, args);
        decimal Quote(decimal price, params AbstractModel[] listeners)
        {
            ((SmokeStateProxy)(object)run).Listeners = listeners;
            return Hook.ModifyMerchantPrice(run, owner, entry, price);
        }
        void Attempt(Action checkout, bool ignoreCost = false)
        {
            object?[] args = { entry, ignoreCost, null };
            Invoke("Begin", args);
            try { checkout(); }
            finally { Invoke("Restore", null, args[2]); }
        }
        void Debit(int price, int walletChange)
        {
            Set(owner, "_gold", 500);
            object?[] args = { (decimal)price, owner, GoldLossType.Spent, null };
            Invoke("Charge", args);
            Set(owner, "_gold", 500 - walletChange);
            Invoke("VerifyDebit", owner, args[3]);
        }
        void Complete() => Invoke("Complete", owner, entry);
        void Purchase() { Quote(101, half, courier); Debit(40, 40); Complete(); }

        harmony.Patch(sourceMethod, prefix: new HarmonyMethod(prefix));
        try
        {
            Current(ledger);
            Check(Quote(101, half, courier) == 40.4m, "Preview price changed");
            Attempt(() => { Quote(101, half); Complete(); });
            Attempt(Purchase, ignoreCost: true);
            Attempt(() => { Quote(101, half); Debit(50, 50); });
            Attempt(() => { Quote(101, half); Debit(50, 49); Complete(); });
            Attempt(() => { Quote(101, half); Debit(51, 51); Complete(); });
            Attempt(() => { Quote(101, half); Debit(50, 50); Invoke("Complete", Blank<Player>(), entry); });
            Attempt(() => { Quote(101, half); Debit(50, 50); Current(new Ledger("reload")); Complete(); });
            Check(Tracker.Current!.Snapshot().Relics.Count == 0, "Stale purchase crossed a reload");
            Current(ledger);
            Check(ledger.Snapshot().Relics.Count == 0, "Preview, canceled or unverified debit credited");
            Attempt(() =>
            {
                Quote(101, half, courier);
                Check(Quote(101, half, courier) == 40.4m, "Checkout price changed");
                Debit(40, 40);
                Quote(250, half); // The Courier restocked this slot before the completed callback.
                Complete();
                Complete();
            });
            Check(Totals(ledger, half.Source).GoldSaved == 51 && Totals(ledger, courier.Source).GoldSaved == 10,
                "Stacked discounts failed integer rounding, restock or duplicate settlement");
            half.Factor = 1.25m;
            Attempt(() => { Quote(120, half); Debit(150, 150); Complete(); });
            Check(Totals(ledger, half.Source).GoldLost == 30, "Relic surcharge not recorded");
            Check(Totals(ledger, half.Source).PurchasePrice == 0 && Totals(ledger, courier.Source).PurchasePrice == 0,
                "Potion price attributed to the discount relic");

            // Buying a discount relic can change its own displayed Cost before
            // the purchase event. The only valid price is the amount debited.
            entry = Blank<MerchantRelicEntry>();
            Set(entry, "_player", owner);
            Set(entry, "<Model>k__BackingField", half);
            var owned = new System.Collections.Generic.List<RelicModel>();
            Set(owner, "_relics", owned);
            half.Factor = 0.5m;
            Attempt(() => { Quote(155); Debit(155, 155); Complete(); });
            Check(Totals(ledger, half.Source).PurchasePrice == 0, "Ungranted relic acquired a price");
            Attempt(() =>
            {
                Quote(155);
                Debit(155, 155);
                owned.Add(half);
                Quote(155, half);
                Set(entry, "<Model>k__BackingField", null!);
                Complete();
                Complete();
            });
            Check(Totals(ledger, half.Source).PurchasePrice == 155 && Totals(ledger, half.Source).GoldSaved == 51,
                "Changed quote, slot clearing or duplicate event altered purchase price");

            // Courier restock and nested grants must not redirect the payment.
            Set(entry, "<Model>k__BackingField", courier);
            owned.Add(courier);
            Attempt(() => { Quote(101, half); Debit(50, 50); Complete(); }, ignoreCost: true);
            Attempt(() => { Quote(101, half); Debit(50, 50); });
            Attempt(() => { Quote(101, half); Debit(50, 49); Complete(); });
            Check(Totals(ledger, courier.Source).PurchasePrice == 0, "Free or incomplete grant counted as a purchase");
            Attempt(() =>
            {
                Quote(101, half);
                Debit(50, 50);
                Set(entry, "<Model>k__BackingField", half);
                Complete();
            });
            Check(Totals(ledger, courier.Source).PurchasePrice == 50 && Totals(ledger, half.Source).PurchasePrice == 155,
                "Restocked item captured the original relic's discounted price");
            Check(Totals(ledger, half.Source).GoldSaved == 102, "Buying a discounted relic lost its separate savings");
            Check(ledger.Snapshot().Fights.Count == 0, "Merchant purchase created a combat");
            Console.WriteLine("PASS: merchant previews, failed or stale purchases, stacked discounts, restock, surcharge and relic prices.");
        }
        finally
        {
            Current(previous);
            harmony.Unpatch(sourceMethod, prefix);
        }
    }
}
