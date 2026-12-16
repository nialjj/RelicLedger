using System;
using System.Linq;
using RelicLedger.Core;

public static class AttributionCases
{
    public static int Run()
    {
        var assertions = 0;
        void Equal(decimal expected, decimal actual, string context)
        {
            assertions++;
            if (expected != actual) throw new Exception($"{context}: expected {expected}, got {actual}");
        }

        var first = new RelicSource("1", "TEST", "First");
        var second = new RelicSource("2", "TEST", "Second");
        var powers = new PowerProvenance();
        // EffectScopes can use the source of a delayed power only if every
        // remaining stack is known. A rounded-down 0.999... loses that source.
        powers.Set("power", 3, first);
        powers.Set("power", 1);
        Equal(1, powers.Shares("power")[first], "3 to 1 retains exclusive ownership");
        Equal(7, powers.Attribute("power", 7)[first], "all subsequent damage retains its source");
        powers.Add("power", 6, first);
        powers.Set("power", 2);
        powers.Set("power", 1);
        Equal(1, powers.Shares("power")[first], "successive decay retains exclusive ownership");

        powers.Add("power", 2, second);
        powers.Add("power", 3);
        powers.Set("power", 2);
        Equal(1, powers.Shares("power").Values.Sum(), "mixed decay reserves unknown stacks");
        Equal(2, powers.Attribute("power", 12)[first], "owner one after mixed decay");
        Equal(4, powers.Attribute("power", 12)[second], "owner two after mixed decay");

        var hit = DamageAttribution.Create(0);
        hit.Add(3, first);
        hit.Add(-2);
        Equal(1, hit.Finish(1)[first], "reduction keeps all remaining damage attributed");
        hit.Add(2, second);
        hit.Multiply(1);
        hit.Add(0, first);
        Equal(3, hit.Finish(3).Values.Sum(), "neutral callbacks preserve shares");
        hit.Multiply(0);
        hit.Add(1, second);
        Equal(1, hit.Finish(1).Count, "zeroing prior hit removes all earlier shares");
        Equal(1, hit.Finish(1)[second], "new contribution after zero is exclusive");

        var capped = DamageAttribution.Create(0);
        foreach (var owner in new[] { first, second, first with { OwnerId = "3" }, first with { OwnerId = "4" } })
        {
            var amount = owner.OwnerId == "4" ? 10 : 1;
            capped.Add(amount, owner);
            powers.Add("shared", amount, owner);
        }
        Equal(11, capped.Finish(11).Values.Sum(), "four rounded shares stay within the hit cap");
        Equal(11, powers.Attribute("shared", 11).Values.Sum(), "four rounded shares stay within the power cap");

        // For each stack mixture, a benefit equal to the original stack count
        // should restore the original split even after any number of decreases.
        for (var a = 1; a <= 10; a++)
        for (var b = 0; b <= 10; b++)
        for (var unknown = 0; unknown <= 10; unknown++)
        {
            powers.Clear();
            powers.Add("power", a, first);
            powers.Add("power", b, second);
            powers.Add("power", unknown);
            var total = a + b + unknown;
            for (var left = total; left >= 1; left--)
            {
                powers.Set("power", left);
                var split = powers.Attribute("power", total);
                split.TryGetValue(second, out var other);
                if (split[first] != a || other != b)
                    throw new Exception($"Power split changed after decay: {a}, {b}, {unknown} unknown, {left} remaining");
            }
        }
        assertions++;
        return assertions;
    }
}
