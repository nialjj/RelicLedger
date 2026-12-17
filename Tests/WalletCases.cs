using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Players;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    // Simulate command boundaries around the actual patched wallet setter.
    private static void WalletCases()
    {
        var previous = Tracker.Current;
        var priorSource = Active.Value;
        var ledger = new Ledger("wallet");
        var payer = Blank<Player>();
        var other = Blank<Player>();
        var source = new RelicSource("0", "TEST.GOLD", "Test payout");
        var setter = AccessTools.PropertySetter(typeof(Player), nameof(Player.Gold));
        void Write(Player player, int amount) => setter.Invoke(player, new object[] { amount });
        void Current(Ledger? value) => AccessTools.PropertySetter(typeof(Tracker), "Current").Invoke(null, new object?[] { value });
        void Invoke(string name, params object?[] values) =>
            AccessTools.DeclaredMethod(typeof(WalletGold), name).Invoke(null, values);
        void Command(decimal amount, object flag, Action apply)
        {
            object?[] args = { amount, payer, flag, null };
            Invoke(flag is bool ? "BeginGain" : "BeginLoss", args);
            try { apply(); }
            finally { Invoke("Restore", null, args[3]); }
        }
        try
        {
            Current(ledger);
            ledger.BeginFight("fight", "Test");
            Active.Value = source;
            Write(payer, 2);
            Command(10, GoldLossType.Spent, () => Write(payer, 0));
            Command(4, true, () => Write(payer, 4));
            Command(1, GoldLossType.Stolen, () => Write(payer, 3));
            Command(100, false, () => Write(other, 100));
            Check(ledger.Snapshot().Relics.Count == 0, "Setup, spending, theft, recovery or other player attributed");

            Command(50, GoldLossType.Lost, () => Write(payer, 0));
            Check(Totals(ledger, source).GoldLost == 3, "Debit must be capped at the wallet change");
            Command(7.75m, false, () =>
            {
                // A nested command without a source must restore the outer command.
                Active.Value = null;
                Command(10, false, () => Write(payer, 10));
                Write(payer, 17);
                Write(payer, 18);
            });
            Check(Totals(ledger, source).GoldGained == 7, "Nested, truncated or repeated write miscounted");
            Active.Value = source;
            Command(4, false, () =>
            {
                Current(new Ledger("reloaded"));
                Write(payer, 22);
                Check(Tracker.Current!.Snapshot().Relics.Count == 0, "Stale gold crossed reload");
            });
            Current(ledger);
            Command(5, false, () => { ledger.EndFight(); Write(payer, 27); });
            Check(Totals(ledger, source).NetGold == 4, "A delayed write crossed fights");
            Console.WriteLine("PASS: real wallet mutations, capped losses, spending, theft, nested awards and stale commands.");
        }
        finally
        {
            Current(previous);
            Active.Value = priorSource;
        }
    }
}
