using System;
using System.Collections.Generic;
using System.Linq;

namespace RelicLedger.Core;

/// <summary>Choose outcomes for the ledger without removing any recorded detail from a save.</summary>
public static class LedgerDisplay
{
    private static readonly Metric[] Primary =
    {
        Metric.Damage, Metric.BonusDamage, Metric.HealthSaved, Metric.BlockGained,
        Metric.DamageReduced, Metric.Healing, Metric.CardsDrawn, Metric.Energy,
        Metric.NetGold, Metric.GoldGained, Metric.GoldSaved, Metric.GoldLost
    };
    private static readonly Dictionary<Metric, Mechanic> Special = Mechanics.All.ToDictionary(m => m.Metric);

    public static Metric[] Effects(MetricTotals t, bool mechanics = false)
    {
        if (mechanics)
            return Mechanics.All.Where(m => t.Get(m.Metric) > 0).Select(m => m.Metric).ToArray();

        var flows = (t.GoldGained > 0 ? 1 : 0) + (t.GoldSaved > 0 ? 1 : 0) + (t.GoldLost > 0 ? 1 : 0);
        // Orb output is already counted in damage, block and energy. Its elemental
        // breakdown belongs in Mechanics. Flashes and generic power counts stay in inspect.
        return Primary.Where(m => t.Get(m) != 0 && (m != Metric.NetGold || flows > 1))
            .Concat(Mechanics.All.Where(m => m.Metric is not (>= Metric.OrbDamage and <= Metric.GlassChanneled)
                && t.Get(m.Metric) > 0).Select(m => m.Metric)).ToArray();
    }

    public static bool HasEfficiency(MetricTotals t) =>
        t.BlockGained > 0 || t.HealingOffered > 0 || t.PurchasePrice > 0;

    public static string Name(Metric m) => m switch
    {
        Metric.Damage => "Damage", Metric.BonusDamage => "Bonus damage",
        Metric.BlockGained => "Block gained", Metric.HealthSaved => "HP saved",
        Metric.DamageReduced => "Damage reduced", Metric.Healing => "HP healed",
        Metric.CardsDrawn => "Cards drawn", Metric.Energy => "Energy gained",
        Metric.NetGold => "Net gold", Metric.GoldGained => "Gold gained",
        Metric.GoldSaved => "Gold saved", Metric.GoldLost => "Gold lost",
        Metric.OrbsChanneled => "Orbs channeled", Metric.OrbsEvoked => "Orbs evoked",
        >= Metric.LightningChanneled and <= Metric.GlassChanneled => Special[m].Title + " orbs",
        _ => Special[m].Title
    };

    public static string Hint(Metric m) => m switch
    {
        Metric.Damage => "Enemy HP lost to relic effects, including their orbs.",
        Metric.BonusDamage => "Extra damage from relic modifiers and relic-granted powers.",
        Metric.HealthSaved => "Relic block that absorbed incoming damage.",
        Metric.BlockGained => "Block granted, including unused block.",
        Metric.DamageReduced => "Damage prevented by modifiers before the final HP loss.",
        Metric.Healing => "HP restored after the healing cap.",
        Metric.CardsDrawn => "Extra cards actually drawn.",
        Metric.Energy => "Energy received from relic effects.",
        Metric.NetGold => "Gains and discounts minus losses. Relic purchase prices are separate.",
        Metric.GoldGained => "Relic payouts and bonus gold received.",
        Metric.GoldSaved => "Shop discounts on completed purchases.",
        Metric.GoldLost => "Gold lost or blocked by relics.",
        _ => Special[m].Tooltip
    };
}
