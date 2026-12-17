using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using RelicLedger.Core;
using RelicLedger.Game;

public static partial class IntegrationSmoke
{
    private static void EfficiencyCases()
    {
        var previous = Tracker.Current;
        var priorSource = Active.Value;
        var ledger = new Ledger("efficiency");
        var blood = new RelicSource("0", "BURNING_BLOOD", "Burning Blood");
        var anchor = new RelicSource("0", "ANCHOR", "Anchor");
        var ally = Blank<Creature>();
        Set(ally, "_maxHp", 10);
        Set(ally, "_currentHp", 10);
        Set(ally, "<Side>k__BackingField", (CombatSide)1);
        Set(ally, "<Player>k__BackingField", Blank<Player>());
        Set(ally, "_powers", new List<PowerModel>());
        var enemy = Blank<Creature>();
        Set(enemy, "_maxHp", 20);
        Set(enemy, "_currentHp", 5);
        Set(enemy, "<Side>k__BackingField", (CombatSide)2);
        Set(enemy, "_powers", new List<PowerModel>());
        var current = AccessTools.PropertySetter(typeof(Tracker), "Current");
        var block = AccessTools.PropertySetter(typeof(Creature), "Block");
        try
        {
            current.Invoke(null, new object[] { ledger });
            ledger.Record(blood, Metric.Healing, 8); // Simulate a pre-efficiency checkpoint.
            ledger.BeginFight("f1", "First fight");
            Active.Value = blood;
            Call(ally, "HealInternal", 6m);
            var full = Totals(ledger, blood);
            Check(full.HealingOffered == 6 && full.HealingMeasured == 0 && full.Healing == 8,
                "Full-health offer was missed or paired with legacy HP");

            Set(ally, "_currentHp", 8);
            Call(ally, "HealInternal", 6.9m);
            Check(ally.CurrentHp == 10 && Totals(ledger, blood).HealingMeasured == 2,
                "Partial overheal gained more than the two missing HP");
            Set(ally, "_currentHp", 5);
            Call(ally, "HealInternal", 2.25m);
            Call(ally, "HealInternal", 0.9m);
            Check(ally.CurrentHp == 7, "Whole HP truncation changed");
            Call(enemy, "HealInternal", 9m);
            try
            {
                Call(ally, "HealInternal", -30m);
                throw new Exception("Invalid HP change did not throw");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException) { }
            Active.Value = null;
            Call(ally, "HealInternal", 10m);
            var total = Totals(ledger, blood);
            Check(total.HealingOffered == 14 && total.HealingMeasured == 4 && total.Healing == 12,
                "Unrelated, fractional or failed healing changed the efficiency totals");

            Active.Value = anchor;
            block.Invoke(ally, new object[] { 10 });
            Call(ally, "DamageBlockInternal", 8m, (ValueProp)0, true);
            Check(ally.Block == 10 && Totals(ledger, anchor).HealthSaved == 0,
                "Preview consumed relic block");
            Call(ally, "DamageBlockInternal", 7m, (ValueProp)0, false);
            block.Invoke(ally, new object[] { 0 }); // Expire three unspent points.
            var shield = Totals(ledger, anchor);
            Check(shield.BlockGained == 10 && shield.HealthSaved == 7 && ally.Block == 0,
                "Unused block counted as HP saved");
            Console.WriteLine("PASS: full, capped and fractional healing, legacy totals, previews and unused block.");
        }
        finally
        {
            Active.Value = priorSource;
            current.Invoke(null, new object?[] { previous });
        }
    }
}
