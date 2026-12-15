using System;
using System.Collections.Generic;
using System.Linq;

namespace RelicLedger.Core;

/// <summary>
/// Observes one ordered numeric damage pipeline. Sources receive their measured
/// marginal bonus; unknown modifiers still affect the value and existing shares.
/// Overlapping bonuses are bounded proportionally rather than counted twice.
/// </summary>
public sealed class DamageAttribution
{
    private sealed record Share(RelicSource Source, decimal Amount);
    private readonly Dictionary<string, Share> _shares = new(StringComparer.Ordinal);
    public decimal Value { get; private set; }

    private DamageAttribution(decimal baseAmount) => Value = Math.Max(0, baseAmount);
    public static DamageAttribution Create(decimal baseAmount) => new(baseAmount);

    public void Add(decimal amount, RelicSource? source = null)
    {
        var before = Value;
        Value = Math.Max(0, before + amount);
        if (amount > 0 && source is not null) AddShare(source, amount);
        else if (amount < 0 && before > 0) ScaleShares(Value / before);
        BoundShares();
    }

    public void Multiply(decimal factor, RelicSource? source = null)
    {
        factor = Math.Max(0, factor);
        var before = Value;
        Value = before * factor;
        // An owned multiplier receives the newly added damage in game hook order.
        // Scaling prior owned shares as well would assign the same synergy twice.
        if (factor > 1 && source is not null) AddShare(source, before * (factor - 1));
        else ScaleShares(factor);
        BoundShares();
    }

    /// <summary>
    /// Scale to actual resolved damage, including rounding and overkill caps.
    /// Calling Finish never mutates the frame, so preview queries cannot accrue stats.
    /// </summary>
    public IReadOnlyDictionary<RelicSource, decimal> Finish(decimal finalDamage)
    {
        finalDamage = Math.Max(0, finalDamage);
        var result = new Dictionary<RelicSource, decimal>();
        if (Value == 0 || finalDamage == 0) return result;
        decimal remaining = finalDamage;
        foreach (var share in _shares.Values)
        {
            var amount = Math.Min(remaining, AttributionMath.Proportion(share.Amount, Value, finalDamage));
            if (amount > 0) result[share.Source] = amount;
            remaining -= amount;
        }
        return result;
    }

    private void AddShare(RelicSource source, decimal amount)
    {
        if (_shares.TryGetValue(source.Key, out var prior)) amount += prior.Amount;
        _shares[source.Key] = new(source, amount);
    }

    private void ScaleShares(decimal factor)
    {
        foreach (var key in _shares.Keys.ToArray())
        {
            var row = _shares[key];
            var amount = row.Amount * factor;
            if (amount <= 0) _shares.Remove(key);
            else _shares[key] = row with { Amount = amount };
        }
    }

    private void BoundShares()
    {
        var sum = _shares.Values.Sum(s => s.Amount);
        if (sum <= Value) return;
        decimal remaining = Value;
        foreach (var key in _shares.Keys.ToArray())
        {
            var row = _shares[key];
            var amount = Math.Min(remaining, AttributionMath.Proportion(row.Amount, sum, Value));
            remaining -= amount;
            if (amount <= 0) _shares.Remove(key);
            else _shares[key] = row with { Amount = amount };
        }
    }
}

/// <summary>
/// Tracks positive power stacks from relics and other sources. Stack removal
/// reduces every source proportionally because merged game powers have no
/// remaining stack identity. Unknown stacks stay in the allocation denominator.
/// </summary>
public sealed class PowerProvenance
{
    private sealed record Contribution(RelicSource Source, decimal Amount);
    private sealed class Power
    {
        public decimal Amount;
        public readonly Dictionary<string, Contribution> Sources = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<string, Power> _powers = new(StringComparer.Ordinal);

    public decimal Amount(string powerKey) =>
        _powers.TryGetValue(powerKey, out var power) ? power.Amount : 0;

    public void Add(string powerKey, decimal amount, RelicSource? source = null) =>
        Set(powerKey, Math.Max(0, Amount(powerKey) + amount), source);

    /// <summary>
    /// Match the game's positive stack amount. Attribute only the increase to
    /// source; null means another game effect supplied the additional stacks.
    /// </summary>
    public void Set(string powerKey, decimal actualAmount, RelicSource? source = null)
    {
        if (string.IsNullOrWhiteSpace(powerKey)) throw new ArgumentException("Power identity is required.", nameof(powerKey));
        actualAmount = Math.Max(0, actualAmount);
        if (actualAmount == 0) { _powers.Remove(powerKey); return; }
        if (!_powers.TryGetValue(powerKey, out var power)) _powers[powerKey] = power = new();
        if (actualAmount > power.Amount && source is not null)
        {
            var increase = actualAmount - power.Amount;
            if (power.Sources.TryGetValue(source.Key, out var prior)) increase += prior.Amount;
            power.Sources[source.Key] = new(source, increase);
        }
        else if (actualAmount < power.Amount)
        {
            var ratio = actualAmount / power.Amount;
            decimal remaining = actualAmount;
            foreach (var key in power.Sources.Keys.ToArray())
            {
                var row = power.Sources[key];
                var amount = Math.Min(remaining, row.Amount * ratio);
                remaining -= amount;
                if (amount <= 0) power.Sources.Remove(key);
                else power.Sources[key] = row with { Amount = amount };
            }
        }
        power.Amount = actualAmount;
    }

    /// <summary>Attributed stack counts, excluding unknown stacks.</summary>
    public IReadOnlyDictionary<RelicSource, decimal> Shares(string powerKey) =>
        _powers.TryGetValue(powerKey, out var power)
            ? power.Sources.Values.ToDictionary(s => s.Source, s => s.Amount)
            : new Dictionary<RelicSource, decimal>();

    /// <summary>Allocate a measured benefit pro rata across attributed and unknown stacks.</summary>
    public IReadOnlyDictionary<RelicSource, decimal> Attribute(string powerKey, decimal benefit)
    {
        var result = new Dictionary<RelicSource, decimal>();
        if (benefit <= 0 || !_powers.TryGetValue(powerKey, out var power) || power.Amount <= 0) return result;
        decimal remaining = benefit;
        foreach (var row in power.Sources.Values)
        {
            var value = Math.Min(remaining, AttributionMath.Proportion(row.Amount, power.Amount, benefit));
            if (value > 0) result[row.Source] = value;
            remaining -= value;
        }
        return result;
    }

    public void Clear(string powerKey) => _powers.Remove(powerKey);
    public void Clear() => _powers.Clear();
}

internal static class AttributionMath
{
    public static decimal Proportion(decimal part, decimal whole, decimal total)
    {
        // Multiplication first avoids losing precision for simple fractions,
        // e.g. (6 / 18) * 18. The fallback also handles extreme decimal values.
        try { return part * total / whole; }
        catch (OverflowException) { return part / whole * total; }
    }
}
