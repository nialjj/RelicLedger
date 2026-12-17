using System.Collections.Generic;
using System.Globalization;

namespace RelicLedger.Core;

/// <summary>Fight is null when the relic wasn't owned in the most recent encounter.</summary>
public readonly record struct RelicBreakdown(MetricTotals Run, MetricTotals? Fight, bool Live)
{
    public string? FightHeader => Fight == null ? null : Live ? "Fight" : "Last fight";

    // Details lists measured outcomes first. Power stacks and triggers are
    // useful on hover only when there is no outcome to display yet.
    public IEnumerable<(Metric Metric, string Label)> Highlights(string entry)
    {
        var shown = 0;
        foreach (var row in Details(entry))
        {
            if (row.Metric is Metric.PowersApplied or Metric.Activations)
            {
                if (shown == 0) yield return row;
                yield break;
            }
            yield return row;
            if (++shown == 2) yield break;
        }
    }

    // Keep useful zeroes visible. An Anchor with unused block has saved zero HP.
    // Select on run totals so effects from previous fights remain visible in a new one.
    public IEnumerable<(Metric Metric, string Label)> Details(string entry)
    {
        var block = Run.BlockGained > 0 || entry is "ANCHOR" or "ORICHALCUM" or "HORN_CLEAT" or "CAPTAINS_WHEEL";
        if (Run.Damage > 0 || entry == "BRONZE_SCALES") yield return (Metric.Damage, "Damage");
        if (Run.BonusDamage > 0 || entry is "VAJRA" or "THE_BOOT" or "PAPER_PHROG") yield return (Metric.BonusDamage, "Bonus dmg");
        if (Run.HealthSaved > 0 || block) yield return (Metric.HealthSaved, "HP saved");
        if (block) yield return (Metric.BlockGained, "Block gained");
        if (Run.DamageReduced > 0 || entry is "TUNGSTEN_ROD" or "PAPER_KRANE") yield return (Metric.DamageReduced, "Dmg reduced");
        if (Run.CardsDrawn > 0 || entry is "BAG_OF_PREPARATION" or "POCKETWATCH" or "GAME_PIECE") yield return (Metric.CardsDrawn, "Cards drawn");
        if (Run.Healing > 0 || entry is "BURNING_BLOOD" or "BLACK_BLOOD") yield return (Metric.Healing, "HP healed");
        if (Run.Energy > 0 || entry is "LANTERN" or "HAPPY_FLOWER") yield return (Metric.Energy, "Energy");
        if (Run.PowersApplied > 0) yield return (Metric.PowersApplied, "Power stacks");
        if (Run.Activations > 0) yield return (Metric.Activations, "Triggers");
    }

    public static string Format(decimal amount) =>
        amount is > 0 and < 0.01m ? "<0.01" : amount.ToString("0.##", CultureInfo.InvariantCulture);
}
