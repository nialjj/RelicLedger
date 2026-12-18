using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace RelicLedger.Core;

public sealed record Mechanic(Metric Metric, string Title, string Tooltip);

public static class Mechanics
{
    // Keep the same metric order on the character page, in details and on archived runs.
    public static readonly IReadOnlyList<Mechanic> All = Array.AsReadOnly(new Mechanic[]
    {
        new(Metric.Focus, "Focus", "Focus granted by relics, including gains that offset negative Focus."),
        new(Metric.FocusLost, "Focus lost", "Focus removed directly by relics."),
        new(Metric.Aim, "Aim", "Aim granted by relics."),
        new(Metric.AimSpent, "Aim spent", "Relic share of Aim consumed by arrow attacks."),
        new(Metric.Stretch, "Stretch", "Stretch stacks granted by relics."),
        new(Metric.ArrowDislodges, "Dislodges", "Arrow dislodges that triggered a relic."),
        new(Metric.OrbsChanneled, "Channeled", "Orbs successfully channeled by relics."),
        new(Metric.OrbsEvoked, "Evoked", "Successful evocations of orbs channeled by relics."),
        new(Metric.OrbSlots, "Orb slots", "Additional slots actually granted."),
        new(Metric.OrbPassives, "Orb passives", "Passive triggers from relic orbs or extra relic triggers."),
        new(Metric.OrbDamage, "Orb damage", "Enemy HP removed by these orbs. Included in Damage."),
        new(Metric.OrbBlock, "Orb block", "Block from these orbs. Included in Block."),
        new(Metric.OrbEnergy, "Orb energy", "Energy from these orbs. Included in Energy."),
        new(Metric.LightningChanneled, "Lightning", "Lightning orbs channeled by relics. Included in Channeled."),
        new(Metric.FrostChanneled, "Frost", "Frost orbs channeled by relics. Included in Channeled."),
        new(Metric.DarkChanneled, "Dark", "Dark orbs channeled by relics. Included in Channeled."),
        new(Metric.PlasmaChanneled, "Plasma", "Plasma orbs channeled by relics. Included in Channeled."),
        new(Metric.GlassChanneled, "Glass", "Glass orbs channeled by relics. Included in Channeled."),
        new(Metric.Stars, "Stars", "Stars granted by relics."),
        new(Metric.Forge, "Forge", "Forge added to the Sovereign Blade by relics."),
        new(Metric.OstyHp, "Osty HP", "HP gained by Osty from relic summons."),
        new(Metric.Doom, "Doom", "Doom stacks applied by relics."),
        new(Metric.ShivsCreated, "Shivs", "Shivs created by relics."),
        new(Metric.Poison, "Poison", "Poison stacks applied by relics."),
        new(Metric.Strength, "Strength", "Strength added by relics."),
        new(Metric.Dexterity, "Dexterity", "Dexterity added by relics."),
        new(Metric.Vigor, "Vigor", "Vigor granted by relics."),
        new(Metric.Plating, "Plating", "Plating granted by relics."),
        new(Metric.Thorns, "Thorns", "Thorns stacks granted by relics."),
        new(Metric.Weak, "Weak", "Weak applied by relics."),
        new(Metric.Vulnerable, "Vulnerable", "Vulnerable applied by relics."),
        new(Metric.Artifact, "Artifact", "Artifact stacks granted by relics."),
        new(Metric.Intangible, "Intangible", "Intangible stacks granted by relics."),
    });

    public static Mechanic[] Present(IEnumerable<RelicSnapshot> rows)
    {
        var totals = rows.Select(row => row.Totals).ToArray();
        return All.Where(m => totals.Any(t => t.Get(m.Metric) > 0)).ToArray();
    }
}

// Old saves deserialize as zero. Omit the many unused character stats from each row on disk.
public sealed partial record MetricTotals
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Focus { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal FocusLost { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Aim { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal AimSpent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Stretch { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal ArrowDislodges { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbsChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbsEvoked { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbSlots { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbPassives { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbDamage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbBlock { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OrbEnergy { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal LightningChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal FrostChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal DarkChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal PlasmaChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal GlassChanneled { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Stars { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Forge { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal OstyHp { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Doom { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal ShivsCreated { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Poison { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Strength { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Dexterity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Vigor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Plating { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Thorns { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Weak { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Vulnerable { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Artifact { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public decimal Intangible { get; init; }

    private decimal ReadMechanic(Metric metric) => metric switch
    {
        Metric.Focus => Focus,
        Metric.FocusLost => FocusLost,
        Metric.Aim => Aim,
        Metric.AimSpent => AimSpent,
        Metric.Stretch => Stretch,
        Metric.ArrowDislodges => ArrowDislodges,
        Metric.OrbsChanneled => OrbsChanneled,
        Metric.OrbsEvoked => OrbsEvoked,
        Metric.OrbSlots => OrbSlots,
        Metric.OrbPassives => OrbPassives,
        Metric.OrbDamage => OrbDamage,
        Metric.OrbBlock => OrbBlock,
        Metric.OrbEnergy => OrbEnergy,
        Metric.LightningChanneled => LightningChanneled,
        Metric.FrostChanneled => FrostChanneled,
        Metric.DarkChanneled => DarkChanneled,
        Metric.PlasmaChanneled => PlasmaChanneled,
        Metric.GlassChanneled => GlassChanneled,
        Metric.Stars => Stars,
        Metric.Forge => Forge,
        Metric.OstyHp => OstyHp,
        Metric.Doom => Doom,
        Metric.ShivsCreated => ShivsCreated,
        Metric.Poison => Poison,
        Metric.Strength => Strength,
        Metric.Dexterity => Dexterity,
        Metric.Vigor => Vigor,
        Metric.Plating => Plating,
        Metric.Thorns => Thorns,
        Metric.Weak => Weak,
        Metric.Vulnerable => Vulnerable,
        Metric.Artifact => Artifact,
        Metric.Intangible => Intangible,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    private MetricTotals AddMechanic(Metric metric, decimal amount) => metric switch
    {
        Metric.Focus => this with { Focus = Focus + amount },
        Metric.FocusLost => this with { FocusLost = FocusLost + amount },
        Metric.Aim => this with { Aim = Aim + amount },
        Metric.AimSpent => this with { AimSpent = AimSpent + amount },
        Metric.Stretch => this with { Stretch = Stretch + amount },
        Metric.ArrowDislodges => this with { ArrowDislodges = ArrowDislodges + amount },
        Metric.OrbsChanneled => this with { OrbsChanneled = OrbsChanneled + amount },
        Metric.OrbsEvoked => this with { OrbsEvoked = OrbsEvoked + amount },
        Metric.OrbSlots => this with { OrbSlots = OrbSlots + amount },
        Metric.OrbPassives => this with { OrbPassives = OrbPassives + amount },
        Metric.OrbDamage => this with { OrbDamage = OrbDamage + amount },
        Metric.OrbBlock => this with { OrbBlock = OrbBlock + amount },
        Metric.OrbEnergy => this with { OrbEnergy = OrbEnergy + amount },
        Metric.LightningChanneled => this with { LightningChanneled = LightningChanneled + amount },
        Metric.FrostChanneled => this with { FrostChanneled = FrostChanneled + amount },
        Metric.DarkChanneled => this with { DarkChanneled = DarkChanneled + amount },
        Metric.PlasmaChanneled => this with { PlasmaChanneled = PlasmaChanneled + amount },
        Metric.GlassChanneled => this with { GlassChanneled = GlassChanneled + amount },
        Metric.Stars => this with { Stars = Stars + amount },
        Metric.Forge => this with { Forge = Forge + amount },
        Metric.OstyHp => this with { OstyHp = OstyHp + amount },
        Metric.Doom => this with { Doom = Doom + amount },
        Metric.ShivsCreated => this with { ShivsCreated = ShivsCreated + amount },
        Metric.Poison => this with { Poison = Poison + amount },
        Metric.Strength => this with { Strength = Strength + amount },
        Metric.Dexterity => this with { Dexterity = Dexterity + amount },
        Metric.Vigor => this with { Vigor = Vigor + amount },
        Metric.Plating => this with { Plating = Plating + amount },
        Metric.Thorns => this with { Thorns = Thorns + amount },
        Metric.Weak => this with { Weak = Weak + amount },
        Metric.Vulnerable => this with { Vulnerable = Vulnerable + amount },
        Metric.Artifact => this with { Artifact = Artifact + amount },
        Metric.Intangible => this with { Intangible = Intangible + amount },
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };
}
