using System.Collections.Generic;
using System.Globalization;

namespace RelicLedger.Core;

/// <summary>Fight is null when the relic wasn't owned in the most recent encounter.</summary>
public readonly record struct RelicBreakdown(MetricTotals Run, MetricTotals? Fight, bool Live)
{
    public string? FightHeader => Fight == null ? null : Live ? "Fight" : "Last fight";
    private int GoldFlows => (Run.GoldGained > 0 ? 1 : 0) + (Run.GoldSaved > 0 ? 1 : 0)
        + (Run.GoldLost > 0 ? 1 : 0);

    // Details lists measured outcomes first. Power stacks and triggers are
    // useful on hover only when there is no outcome to display yet.
    public IEnumerable<(Metric Metric, string Label)> Highlights(string entry)
    {
        var shown = 0;
        var summarizeGold = GoldFlows > 1;
        foreach (var row in Details(entry))
        {
            // A single flow and its net would show the same amount twice.
            // When flows overlap, show their balance and keep the split on click.
            if (row.Metric == Metric.NetGold && !summarizeGold) continue;
            if (summarizeGold && row.Metric is Metric.GoldGained or Metric.GoldSaved or Metric.GoldLost) continue;
            if (row.Metric is >= Metric.LightningChanneled and <= Metric.GlassChanneled ||
                row.Metric is Metric.OrbDamage or Metric.OrbBlock or Metric.OrbEnergy) continue;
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
        if (Run.Damage > 0 || entry == "BRONZE_SCALES") yield return (Metric.Damage, Run.OrbDamage > 0 && Run.Damage == Run.OrbDamage ? "Orb damage" : "Damage");
        if (Run.BonusDamage > 0 || entry is "VAJRA" or "THE_BOOT" or "PAPER_PHROG") yield return (Metric.BonusDamage, "Bonus dmg");
        if (Run.HealthSaved > 0 || block) yield return (Metric.HealthSaved, "HP saved");
        if (block) yield return (Metric.BlockGained, Run.OrbBlock > 0 && Run.BlockGained == Run.OrbBlock ? "Orb block" : "Block gained");
        if (Run.DamageReduced > 0 || entry is "TUNGSTEN_ROD" or "PAPER_KRANE") yield return (Metric.DamageReduced, "Dmg reduced");
        if (Run.CardsDrawn > 0 || entry is "BAG_OF_PREPARATION" or "POCKETWATCH" or "GAME_PIECE") yield return (Metric.CardsDrawn, "Cards drawn");
        if (Run.Healing > 0 || entry is "BURNING_BLOOD" or "BLACK_BLOOD") yield return (Metric.Healing, "HP healed");
        if (Run.Energy > 0 || entry is "LANTERN" or "HAPPY_FLOWER" or "SEAL_OF_GOLD") yield return (Metric.Energy, Run.OrbEnergy > 0 && Run.Energy == Run.OrbEnergy ? "Orb energy" : "Energy");
        if (Run.GoldGained > 0 || entry is "OLD_COIN" or "GOLDEN_PEARL" or "MAW_BANK" or "BOWLER_HAT"
            or "CURSED_PEARL" or "LUCKY_FYSH" or "SIGNET_RING" or "AMETHYST_AUBERGINE")
            yield return (Metric.GoldGained, "Gold gained");
        if (Run.GoldSaved > 0 || entry is "MEMBERSHIP_CARD" or "THE_COURIER")
            yield return (Metric.GoldSaved, "Gold saved");
        if (Run.GoldLost > 0 || entry is "SEAL_OF_GOLD" or "ECTOPLASM" or "SILKEN_TRESS")
            yield return (Metric.GoldLost, entry == "ECTOPLASM" ? "Gold blocked" : "Gold lost");
        if (GoldFlows > 0) yield return (Metric.NetGold, "Net gold");
        foreach (var item in Mechanics.All)
        {
            if (Run.Get(item.Metric) <= 0 && !KeepZero(entry, item.Metric)) continue;
            // Orb output is included in the general columns. Use a single line
            // when all of this relic's output came from its orbs.
            if (item.Metric == Metric.OrbDamage && Run.OrbDamage == Run.Damage ||
                item.Metric == Metric.OrbBlock && Run.OrbBlock == Run.BlockGained ||
                item.Metric == Metric.OrbEnergy && Run.OrbEnergy == Run.Energy) continue;
            var label = item.Metric switch
            {
                Metric.OrbsChanneled => "Orbs channeled",
                Metric.OrbsEvoked => "Orbs evoked",
                Metric.LightningChanneled or Metric.FrostChanneled or Metric.DarkChanneled
                    or Metric.GlassChanneled or Metric.PlasmaChanneled => item.Title + " orbs",
                _ => item.Title
            };
            yield return (item.Metric, label);
        }
        if (Run.PowersApplied > 0) yield return (Metric.PowersApplied, "Power stacks");
        if (Run.Activations > 0) yield return (Metric.Activations, "Flashes");
    }

    // A newly acquired relic may be waiting for its first fight, or the player
    // may still be holding all the Aim granted so far.
    private static bool KeepZero(string entry, Metric metric) => entry switch
    {
        "DATA_DISK" => metric == Metric.Focus,
        "CRACKED_CORE" or "SYMBIOTIC_VIRUS" => metric == Metric.OrbsChanneled,
        "GOLD_PLATED_CABLES" => metric == Metric.OrbPassives,
        "RUNIC_CAPACITOR" => metric == Metric.OrbSlots,
        "SONG_BOW" => metric is Metric.Aim or Metric.AimSpent,
        "EXERCISE_MAT" => metric == Metric.Stretch,
        "TWINE" => metric == Metric.ArrowDislodges,
        "DIVINE_RIGHT" or "DIVINE_DESTINY" or "LUNAR_PASTRY" => metric == Metric.Stars,
        "FENCING_MANUAL" => metric == Metric.Forge,
        "BOUND_PHYLACTERY" or "PHYLACTERY_UNBOUND" => metric == Metric.OstyHp,
        "NINJA_SCROLL" => metric == Metric.ShivsCreated,
        _ => false
    };

    public static string Format(decimal amount) => amount switch
    {
        > 0 and < 0.01m => "<0.01",
        < 0 and > -0.01m => ">-0.01",
        _ => amount.ToString("0.##", CultureInfo.InvariantCulture)
    };
}
