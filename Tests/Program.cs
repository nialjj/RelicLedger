using System;
using System.IO;
using System.Linq;
using RelicLedger.Core;

public static class Program
{
    private static readonly RelicSource Relic = new("player-1", "BRONZE_SCALES", "Bronze Scales");
    private static readonly RelicSource Other = new("player-2", "BRONZE_SCALES", "Bronze Scales");
    private static int _assertions;

    public static void Main()
    {
        _assertions = 0;
        OutsideCombatAndFightTotals();
        BlockAttribution();
        ResumeAndRunIdentity();
        Persistence();
        SnapshotIsolationAndValidation();
        NumericDamageAttribution();
        MergedPowerProvenance();
        Console.WriteLine($"PASS: {_assertions} assertions across 7 relic ledger scenarios.");
    }

    private static void OutsideCombatAndFightTotals()
    {
        var ledger = new Ledger("run-a");
        ledger.Register(Relic);
        ledger.Record(Relic, Metric.Healing, 2); // The game already capped a six-point heal at two missing HP.
        Equal(0, ledger.Snapshot().Fights.Count, "outside combat does not invent a fight");
        ledger.BeginFight("room-1", "Jaw Worm");
        ledger.RegisterForFight(Relic);
        ledger.RegisterForFight(Relic);
        Equal(1, ledger.Snapshot().Fights[0].Relics.Count, "owned zero relic appears once per fight");
        Equal(0, ledger.Snapshot().Fights[0].Relics.Single().Totals.Damage, "registered fight relic begins at zero");
        ledger.Record(Relic, Metric.Damage, 3);
        ledger.Record(Relic, Metric.CardsDrawn, 2);
        ledger.EndFight();
        ledger.BeginFight("room-2", "Cultist");
        ledger.Record(Relic, Metric.Damage, 7);
        ledger.Record(Other, Metric.Damage, 4);
        ledger.EndFight();
        var snapshot = ledger.Snapshot();
        Equal(10, Row(snapshot, Relic).Damage, "run sums fights once");
        Equal(2, Row(snapshot, Relic).Healing, "actual capped healing");
        Equal(3, snapshot.Fights[0].Relics.Single().Totals.Damage, "first fight stays separate");
        Equal(7, snapshot.Fights[1].Relics.Single(r => r.Source.Key == Relic.Key).Totals.Damage, "second fight separate");
        Equal(4, Row(snapshot, Other).Damage, "multiplayer owners separate");
    }

    private static void BlockAttribution()
    {
        var ledger = new Ledger("run-b");
        ledger.BeginFight("f1", "Block test");
        ledger.GainBlock("hero", 5); // A card supplied this first.
        ledger.GainBlock("hero", 8, Relic);
        Equal(0, ledger.ConsumeBlock("hero", 3), "card block absorbs first");
        Equal(0, Row(ledger.Snapshot(), Relic).HealthSaved, "block gained alone saves no health");
        Equal(4, ledger.ConsumeBlock("hero", 6), "mixed hit only credits relic share");
        Equal(4, Row(ledger.Snapshot(), Relic).HealthSaved, "actual absorbed block counted");
        Equal(4, ledger.ConsumeBlock("hero", 999), "credit capped at remaining relic block");
        Equal(8, Row(ledger.Snapshot(), Relic).HealthSaved, "total saved cannot exceed relic block");
        ledger.GainBlock("hero", 10, Relic);
        ledger.ClearBlock("hero"); // Turn ends: unused block expires.
        Equal(0, ledger.ConsumeBlock("hero", 10), "expired block cannot save health");
        Equal(18, Row(ledger.Snapshot(), Relic).BlockGained, "gained and saved remain distinct");
        ledger.GainBlock("other-hero", 4, Other);
        Equal(0, ledger.ConsumeBlock("hero", 9), "creature block is separate");
        Equal(4, ledger.ConsumeBlock("other-hero", 4), "second creature credited separately");
        ledger.GainBlock("hero", 3, Relic);
        Equal(3, ledger.BlockAmount("hero"), "tracked block query");
        ledger.ReconcileBlock("hero", 5);
        Equal(5, ledger.BlockAmount("hero"), "resume adds only missing unattributed block");
        ledger.ReconcileBlock("hero", 5);
        Equal(5, ledger.BlockAmount("hero"), "reconciliation does not double block");
        Equal(2, ledger.DiscardBlock("hero", 2), "partial block loss removes FIFO lots");
        Equal(1, ledger.ConsumeBlock("hero", 3), "discarded block saves no health");
        ledger.GainBlock("hero", 3, Relic);
        ledger.EndFight();
        ledger.BeginFight("f2", "New fight");
        Equal(0, ledger.ConsumeBlock("hero", 3), "block cannot leak between fights");
    }

    private static void ResumeAndRunIdentity()
    {
        var ledger = new Ledger("run-c");
        Equal(true, ledger.BeginFight("f1", "Cultist"), "new fight starts");
        ledger.Record(Relic, Metric.Damage, 4);
        Equal(false, ledger.BeginFight("f1", "Cultist"), "repeat start idempotent");
        Equal(1, ledger.Snapshot().Fights.Count, "repeat lifecycle does not add fight");
        ledger.EndFight();
        Equal(false, ledger.BeginFight("f1", "Cultist"), "completed fight not reopened");
        Equal(null, ledger.ActiveFightId, "completed fight stays inactive");
        Equal(false, ledger.StartRun("run-c"), "same run preserves data");
        Equal(4, Row(ledger.Snapshot(), Relic).Damage, "same run keeps totals");
        Equal(true, ledger.StartRun("run-d"), "new run resets explicitly");
        Equal(0, ledger.Snapshot().Relics.Count, "new run has no stale relic totals");
        Equal(0, ledger.Snapshot().Fights.Count, "new run has no stale fights");
    }

    private static void Persistence()
    {
        var path = Path.Combine(Path.GetTempPath(), "relic-ledger-test-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var ledger = new Ledger("persisted-run");
            ledger.BeginFight("f1", "Save mid-fight");
            ledger.GainBlock("hero", 2);
            ledger.GainBlock("hero", 9, Relic);
            ledger.ConsumeBlock("hero", 5); // Three relic block used, six remains.
            ledger.Record(Relic, Metric.CardsDrawn, 2);
            LedgerStore.Save(path, ledger);
            var restored = LedgerStore.Load(path)!;
            Equal("persisted-run", restored.RunId, "run ID restored");
            Equal("f1", restored.ActiveFightId, "active fight restored");
            Equal(false, restored.BeginFight("f1", "Save mid-fight"), "resume does not duplicate fight");
            Equal(6, restored.ConsumeBlock("hero", 99), "mid-fight block lots survive restart");
            Equal(9, Row(restored.Snapshot(), Relic).HealthSaved, "restored credit includes prior consumed block once");
            Equal(2, Row(restored.Snapshot(), Relic).CardsDrawn, "draw survives restart");
            Equal(9, restored.Snapshot().Fights.Single().Relics.Single().Totals.HealthSaved, "fight totals survive restart");
            LedgerStore.Save(path, restored); // Replacement writes must also work.
            Equal(9, Row(LedgerStore.Load(path)!.Snapshot(), Relic).HealthSaved, "atomic replacement readable");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    private static void SnapshotIsolationAndValidation()
    {
        var ledger = new Ledger("validation-run");
        ledger.Record(Relic, Metric.Damage, 2);
        var old = ledger.Snapshot();
        ledger.Record(Relic, Metric.Damage, 5);
        Equal(2, Row(old, Relic).Damage, "snapshots do not change with live ledger");
        Throws<ArgumentOutOfRangeException>(() => ledger.Record(Relic, Metric.Damage, -1), "negative metrics rejected");
        Throws<ArgumentOutOfRangeException>(() => ledger.GainBlock("hero", -1, Relic), "negative block rejected");
        Throws<InvalidDataException>(() => Ledger.Restore(old with { SchemaVersion = 999 }), "future schema rejected");
        Equal(7, Row(ledger.Snapshot(), Relic).Damage, "invalid writes do not change totals");
    }

    private static void NumericDamageAttribution()
    {
        var damage = DamageAttribution.Create(6);
        damage.Add(3, Relic); // Relic Strength bonus.
        damage.Multiply(2); // An unrelated effect doubles all damage.
        Equal(18, damage.Value, "ordered additive and multiplicative pipeline");
        Equal(6, damage.Finish(18)[Relic], "unknown multiplier scales known relic strength");
        Equal(3, damage.Finish(9)[Relic], "overkill cap reduces attributed damage");
        Equal(6, damage.Finish(18)[Relic], "finish does not mutate frame");
        damage.Add(-9, Other);
        Equal(3, damage.Finish(9)[Relic], "negative modifier reduces prior shares");
        Equal(false, damage.Finish(9).ContainsKey(Other), "negative additive modifier earns no bonus damage");
        damage.Multiply(0.5m, Other);
        Equal(1.5m, damage.Finish(4.5m)[Relic], "defensive multiplier reduces prior shares");
        Equal(false, damage.Finish(4.5m).ContainsKey(Other), "defensive multiplier earns no bonus damage");
        var amplified = DamageAttribution.Create(0);
        amplified.Add(10, Relic);
        amplified.Multiply(2, Other);
        Equal(20, amplified.Finish(20).Values.Sum(), "overlapping marginal bonuses cannot exceed actual damage");
        Equal(true, amplified.Finish(5).Values.Sum() <= 5, "overlapping bonus cap scales to actual HP loss");
        var multiplied = DamageAttribution.Create(10);
        multiplied.Multiply(1.5m, Relic);
        Equal(5, multiplied.Finish(15)[Relic], "positive multiplier receives its marginal bonus");
        Equal(0, multiplied.Finish(0).Count, "no credit on zero resolved damage");
        var synergy = DamageAttribution.Create(6);
        synergy.Add(1, Relic);
        synergy.Multiply(2, Other);
        Equal(1, synergy.Finish(14)[Relic], "owned multiplier preserves earlier marginal credit");
        Equal(7, synergy.Finish(14)[Other], "owned multiplier gets its newly added damage");
        Equal(8, synergy.Finish(14).Values.Sum(), "relic synergy is not counted twice");
        multiplied.Multiply(-1, Relic);
        Equal(0, multiplied.Value, "negative factors clamp to zero");
        Equal(0, multiplied.Finish(5).Count, "zero pipeline cannot invent source damage");
        var renamed = DamageAttribution.Create(1);
        renamed.Add(1, Relic);
        renamed.Add(1, Relic with { DisplayName = "Localized name" });
        Equal(1, renamed.Finish(3).Count, "stable IDs group renamed relic sources");

        // Hook.ModifyBlock applies enchantments before the observed model loop.
        // Reconcile the real first model input as an unknown change (SyncMath).
        var enchantedBlock = DamageAttribution.Create(5);
        enchantedBlock.Add(15 - enchantedBlock.Value);
        enchantedBlock.Add(1, Relic);
        Equal(1, enchantedBlock.Finish(16)[Relic], "unattributed enchantment plus ten does not inflate one Dexterity block");
        var multipliedEnchantment = DamageAttribution.Create(5);
        multipliedEnchantment.Add(10 - multipliedEnchantment.Value);
        multipliedEnchantment.Add(1, Relic);
        Equal(1, multipliedEnchantment.Finish(11)[Relic], "unattributed enchantment multiplier does not inflate one Dexterity block");
    }

    private static void MergedPowerProvenance()
    {
        var powers = new PowerProvenance();
        powers.Add("hero-strength", 2); // Card supplied two unknown stacks.
        powers.Add("hero-strength", 2, Relic);
        powers.Add("hero-strength", 4, Other);
        Equal(8, powers.Amount("hero-strength"), "power amount includes unknown stacks");
        Equal(2, powers.Shares("hero-strength")[Relic], "known stacks retain source");
        Equal(3, powers.Attribute("hero-strength", 12)[Relic], "benefit uses total stack count denominator");
        Equal(6, powers.Attribute("hero-strength", 12)[Other], "multiple relics receive pro-rata benefit");
        powers.Set("hero-strength", 4);
        Equal(1, powers.Shares("hero-strength")[Relic], "merged stack loss is proportional");
        Equal(2, powers.Shares("hero-strength")[Other], "second source reduced proportionally");
        Equal(3, powers.Attribute("hero-strength", 12)[Relic], "proportions remain stable after stack loss");
        powers.Set("hero-strength", 6);
        Equal(1, powers.Shares("hero-strength")[Relic], "reconciled unknown stacks gain no relic attribution");
        Equal(2, powers.Attribute("hero-strength", 12)[Relic], "new unknown stacks dilute relic share");
        powers.Add("other-strength", 5, Relic);
        Equal(5, powers.Amount("other-strength"), "different power identities stay separate");
        powers.Set("hero-strength", 0);
        Equal(0, powers.Shares("hero-strength").Count, "zero power discards stale provenance");
        powers.Set("hero-strength", 2, Other);
        Equal(false, powers.Shares("hero-strength").ContainsKey(Relic), "reapplied power does not revive old source");
        powers.Set("hero-strength", 2, Relic);
        Equal(false, powers.Shares("hero-strength").ContainsKey(Relic), "same stack amount cannot transfer existing provenance");
        powers.Set("hero-strength", -3, Relic);
        Equal(0, powers.Amount("hero-strength"), "negative power amount has no positive provenance");
        Equal(0, powers.Shares("hero-strength").Count, "crossing through zero removes prior sources");
        powers.Set("hero-strength", -1, Relic);
        Equal(0, powers.Amount("hero-strength"), "a reduced debuff creates no positive stack attribution");
        powers.Set("hero-strength", 1, Relic);
        Equal(1, powers.Shares("hero-strength")[Relic], "positive stack after debuff is attributed afresh");
        powers.Clear();
        Equal(0, powers.Amount("other-strength"), "new combat can clear all provenance");
    }

    private static MetricTotals Row(LedgerSnapshot snapshot, RelicSource source) =>
        snapshot.Relics.Single(r => r.Source.Key == source.Key).Totals;

    private static void Equal<T>(T expected, T actual, string context)
    {
        _assertions++;
        if (!Equals(expected, actual)) throw new Exception($"{context}: expected {expected}, got {actual}");
    }

    private static void Equal(decimal expected, decimal actual, string context) => Equal<decimal>(expected, actual, context);

    private static void Throws<T>(Action action, string context) where T : Exception
    {
        _assertions++;
        try { action(); }
        catch (T) { return; }
        throw new Exception(context + ": expected " + typeof(T).Name);
    }
}
