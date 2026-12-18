using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RelicLedger.Core;

/// <summary>Use the ratio of the totals, so one small grant cannot skew a whole run.</summary>
public readonly record struct ResourceUse(decimal Block, decimal Absorbed, decimal Offered, decimal Restored,
    decimal Spent, decimal Investment, decimal Returned)
{
    public decimal Unused => Math.Max(0, Block - Absorbed);
    public decimal Overheal => Math.Max(0, Offered - Restored);
    public decimal? BlockPercent => MetricTotals.Percent(Absorbed, Block);
    public decimal? HealPercent => MetricTotals.Percent(Restored, Offered);
    public decimal? Payback => MetricTotals.Percent(Returned, Investment);
    public decimal? Profit => Investment > 0 ? Returned - Investment : null;

    public static ResourceUse For(MetricTotals t, string id)
    {
        var entry = id[(id.LastIndexOf('.') + 1)..];
        var cash = t.PurchasePrice > 0 && (t.GoldGained > 0 || t.GoldSaved > 0 ||
            entry is "MEMBERSHIP_CARD" or "THE_COURIER" or "OLD_COIN" or "GOLDEN_PEARL" or "MAW_BANK"
                or "BOWLER_HAT" or "CURSED_PEARL" or "LUCKY_FYSH" or "SIGNET_RING" or "AMETHYST_AUBERGINE");
        return new ResourceUse(t.BlockGained, t.HealthSaved, t.HealingOffered, t.HealingMeasured,
            t.PurchasePrice, cash ? t.PurchasePrice : 0, cash ? t.NetGold : 0);
    }

    public static ResourceUse Combine(IEnumerable<ResourceUse> rows) =>
        rows.Aggregate(default(ResourceUse), (a, b) => new ResourceUse(
            a.Block + b.Block, a.Absorbed + b.Absorbed, a.Offered + b.Offered, a.Restored + b.Restored,
            a.Spent + b.Spent, a.Investment + b.Investment, a.Returned + b.Returned));

    public static string Percent(decimal? value) => value.HasValue
        ? value.Value.ToString("0.#", CultureInfo.InvariantCulture) + "%" : "–";
}

public sealed record Highlight(string Title, Metric Metric, decimal Total, string Leader,
    decimal Best, string? FightId, string? FightLabel, decimal FightTotal);

public static class RunAnalysis
{
    // Each category has its own units. Do not combine flat and bonus damage,
    // or rank one point of health against one card or gold piece.
    private static readonly (Metric Metric, string Title)[] Categories =
    {
        (Metric.Damage, "Damage"), (Metric.BonusDamage, "Bonus damage"),
        (Metric.HealthSaved, "HP saved"), (Metric.Healing, "HP healed"),
        (Metric.CardsDrawn, "Cards drawn"), (Metric.NetGold, "Net gold"),
        (Metric.Energy, "Energy gained"), (Metric.DamageReduced, "Damage reduced")
    };

    public static Highlight[] Highlights(LedgerSnapshot run, string owner = "")
    {
        bool Include(RelicSnapshot row) => owner.Length == 0 || row.Source.OwnerId == owner;
        var players = run.Relics.Select(r => r.Source.OwnerId).Distinct().OrderBy(s => s).ToArray();
        var rows = run.Relics.Where(Include).ToArray();
        // Keep individual elements and the per-orb subsets on the Mechanics page.
        var special = Mechanics.Present(rows).Where(m => m.Metric is not
            (>= Metric.OrbDamage and <= Metric.GlassChanneled))
            .Select(m => (m.Metric, Title: m.Metric switch
            {
                Metric.OrbsChanneled => "Orbs channeled", Metric.OrbsEvoked => "Orbs evoked", _ => m.Title
            }));
        return Categories.Concat(special).Select(category =>
        {
            decimal Amount(RelicSnapshot r) => r.Totals.Get(category.Metric);
            var best = rows.Select(Amount).DefaultIfEmpty(0m).Max();
            var leaders = rows.Where(r => best > 0 && Amount(r) == best).OrderBy(r => r.Source.DisplayName).ToArray();
            var name = leaders.FirstOrDefault()?.Source.DisplayName ?? "";
            if (leaders.Length > 0 && players.Length > 1 && owner.Length == 0)
                name += " · P" + (Array.IndexOf(players, leaders[0].Source.OwnerId) + 1);
            if (leaders.Length > 1) name += $" +{leaders.Length - 1} tied";
            // Only completed encounters can be best fights. Preserve the earliest tie.
            var peak = run.Fights.Where(f => f.Completed)
                .Select(f => (Fight: f, Total: f.Relics.Where(Include).Sum(Amount)))
                .Where(p => p.Total > 0).OrderByDescending(p => p.Total).FirstOrDefault();
            return new Highlight(category.Title, category.Metric, rows.Sum(Amount), name, Math.Max(0, best),
                peak.Fight?.Id, peak.Fight?.Label, peak.Total);
        }).ToArray();
    }
}
