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
        HoverBreakdown();
        HoverAndInspectSelection();
        BlockAttribution();
        ResumeAndRunIdentity();
        Persistence();
        SnapshotIsolationAndValidation();
        CheckpointIntegrity();
        ReacquisitionAndRoster();
        NumericDamageAttribution();
        MergedPowerProvenance();
        _assertions += AttributionCases.Run();
        Console.WriteLine($"PASS: {_assertions} assertions across 12 relic ledger scenarios.");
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

    private static void HoverBreakdown()
    {
        var ledger = new Ledger("hover");
        RelicBreakdown Read(RelicSource source) =>
            ledger.ReadRelic(source.OwnerId, source.RelicId) ?? throw new Exception("Missing hover row for " + source.Key);

        Equal(null, ledger.ReadRelic(Relic.OwnerId, Relic.RelicId), "unknown relic has no hover data");
        Equal(0, ledger.Snapshot().Relics.Count, "hover cannot register a relic");
        ledger.Register(Relic);
        var before = Read(Relic);
        Equal(null, before.FightHeader, "no encounter column before combat");
        Equal(Metric.Damage, before.Highlights(Relic.RelicId).First().Metric, "Bronze Scales shows damage even at zero");
        Equal(false, before.Highlights("UNKNOWN").Any(), "no speculative stats for an unfamiliar relic");
        Equal(0, ledger.Snapshot().Fights.Count, "hover cannot start a fight");

        ledger.BeginFight("first", "First");
        ledger.RegisterForFight(Relic);
        var zero = Read(Relic);
        Equal("Fight", zero.FightHeader, "active fight header");
        Equal(new MetricTotals(), zero.Fight, "owned relic starts with zero fight totals");
        ledger.Record(Relic, Metric.Damage, 3);
        ledger.Record(Other, Metric.Damage, 12);
        Equal(0, zero.Run.Damage, "old hover snapshot remains immutable");
        Equal(3, Read(Relic).Run.Damage, "refresh reflects new damage");
        Equal(12, Read(Other).Fight!.Damage, "same relic on another player has a separate fight total");
        ledger.EndFight();
        Equal("Last fight", Read(Relic).FightHeader, "completed fight header");
        var anchor = new RelicSource(Relic.OwnerId, "ANCHOR", "Anchor");
        ledger.Register(anchor);
        Equal(null, Read(anchor).Fight, "new pickup was absent from the completed fight");
        Equal(null, Read(anchor).FightHeader, "new pickup has only a run column");

        ledger.BeginFight("second", "Second");
        ledger.RegisterForFight(Relic);
        Equal(0, Read(Relic).Fight!.Damage, "fight values reset while run totals continue");
        Equal(null, Read(Other).Fight, "missing player cannot inherit their previous encounter");
        Equal(1, ledger.Snapshot().Fights.Last().Relics.Count, "hover cannot add an absent player to a fight");
        ledger.Record(Relic, Metric.Damage, 6);
        ledger.GainBlock("hero", 10, anchor);
        var unused = Read(anchor);
        Equal(Metric.HealthSaved, unused.Highlights(anchor.RelicId).First().Metric, "unused block still shows HP saved");
        Equal(0, unused.Fight!.HealthSaved, "block granted has not yet saved HP");
        ledger.ConsumeBlock("hero", 7);
        Equal(7, Read(anchor).Fight!.HealthSaved, "refresh shows only consumed relic block");
        ledger.EndFight();
        var last = Read(Relic);
        Equal(6, last.Fight!.Damage, "last fight replaces earlier encounter");
        Equal(9, last.Run.Damage, "run combines only the hovered owner's damage");
        Equal(last, Read(Relic), "repeated reads leave the totals unchanged");
        Equal("0", RelicBreakdown.Format(0), "zero displayed explicitly");
        Equal("<0.01", RelicBreakdown.Format(0.001m), "small contributions cannot round to zero");
        Equal("0.01", RelicBreakdown.Format(0.01m), "smallest ordinary fraction");
        Equal("1.25", RelicBreakdown.Format(1.249m), "fraction rounded to two decimal places");
    }

    private static void HoverAndInspectSelection()
    {
        var effects = new MetricTotals { Activations = 2, PowersApplied = 3 };
        RelicBreakdown Read(MetricTotals totals) => new(totals, new MetricTotals(), true);
        var scales = Read(effects with { Damage = 9 });
        Equal(Metric.Damage, scales.Highlights("BRONZE_SCALES").Single().Metric, "damage alone on hover");
        Equal(true, scales.Details("BRONZE_SCALES").Select(x => x.Metric).SequenceEqual(
            new[] { Metric.Damage, Metric.PowersApplied, Metric.Activations }), "inspect includes powers and triggers");
        Equal(Metric.BonusDamage, Read(effects).Highlights("VAJRA").Single().Metric, "pending bonus damage takes priority");
        var anchor = Read(new MetricTotals { BlockGained = 10, Activations = 1 });
        Equal(true, anchor.Highlights("ANCHOR").Select(x => x.Metric).SequenceEqual(
            new[] { Metric.HealthSaved, Metric.BlockGained }), "hover distinguishes unused and consumed block");
        Equal(3, anchor.Details("ANCHOR").Count(), "inspect includes trigger alongside both block stats");
        Equal(Metric.PowersApplied, Read(effects).Highlights("UNKNOWN").Single().Metric, "power fallback");
        Equal(Metric.Activations, Read(new MetricTotals { Activations = 1 }).Highlights("UNKNOWN").Single().Metric,
            "trigger fallback");
        Equal(0, Read(new MetricTotals()).Details("UNKNOWN").Count(), "no invented details for unknown effects");
        var mixed = Read(effects with
        {
            Damage = 1, BonusDamage = 2, BlockGained = 3, HealthSaved = 2, DamageReduced = 1,
            CardsDrawn = 3, Healing = 2, Energy = 1
        });
        Equal(2, mixed.Highlights("MIXED").Count(), "hover never exceeds two rows");
        Equal(true, mixed.Details("MIXED").Select(x => x.Metric).OrderBy(m => m).SequenceEqual(Enum.GetValues<Metric>()),
            "inspect includes every measured effect exactly once");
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

    private static void CheckpointIntegrity()
    {
        var ledger = new Ledger("checkpoint");
        ledger.BeginFight("01", "Victory");
        ledger.GainBlock("hero", 3, Relic);
        ledger.Record(Relic, Metric.Healing, 2);
        var rewards = ledger.Snapshot(closeFight: true);
        var restored = Ledger.Restore(rewards);
        Equal(true, rewards.Fights.Single().Completed, "reward checkpoint marks the fight completed");
        Equal(null, restored.ActiveFightId, "rewards have no active fight");
        Equal(0, restored.BlockAmount("hero"), "rewards discard unspent block");
        Equal(2, rewards.Fights.Single().Relics.Single().Totals.Healing, "victory heal stays with the fight");
        Equal("01", ledger.ActiveFightId, "checkpoint closure leaves live fight active");
        Equal(3, ledger.BlockAmount("hero"), "checkpoint closure leaves live block unchanged");
        restored.Record(Relic, Metric.Healing, 1);
        Equal(3, Row(restored.Snapshot(), Relic).Healing, "post-reload reward heals count for run");
        Equal(2, restored.Snapshot().Fights.Single().Relics.Single().Totals.Healing, "reward does not change fight");

        var live = ledger.Snapshot();
        var row = live.Relics.Single();
        var fight = live.Fights.Single();
        var block = live.Block.Single();
        void Reject(LedgerSnapshot invalid, string reason) => Throws<InvalidDataException>(() => Ledger.Restore(invalid), reason);
        Reject(live with { Fights = new FightSnapshot[] { null! } }, "null fight rejected");
        Reject(live with { Fights = new[] { fight with { Relics = null! } } }, "missing relic list rejected");
        Reject(live with { Fights = new[] { fight, fight } }, "duplicate fight rejected");
        Reject(live with { Relics = new[] { row, row } }, "duplicate relic rejected");
        Reject(live with { Relics = new[] { row with { Source = null! } } }, "missing owner rejected");
        Reject(live with { Relics = new[] { row with { Totals = new() { Healing = -1 } } } }, "negative statistic rejected");
        Reject(live with { ActiveFightId = null }, "orphaned unfinished fight rejected");
        Reject(rewards with { ActiveFightId = "01" }, "completed active fight rejected");
        Reject(live with { Block = new[] { block with { Lots = null! } } }, "missing block list rejected");
        Reject(live with { Block = new[] { block with { Lots = new BlockLotSnapshot[] { null! } } } }, "missing block lot rejected");
        Reject(live with { Block = new[] { block with { Lots = new[] { new BlockLotSnapshot(Other.Key, 10) } } } }, "unknown block source rejected");
        Reject(live with { Block = new[] { block, block } }, "duplicate creature rejected");
        Equal(3, ledger.ConsumeBlock("hero", 3), "failed restores do not change live state");
    }

    private static void ReacquisitionAndRoster()
    {
        var ledger = new Ledger("owners");
        ledger.BeginFight("floor1", "Twin guardians");
        ledger.Record(Relic, Metric.Damage, 4);
        var renamed = Relic with { DisplayName = "Bronzeschuppen" };
        ledger.RegisterForFight(renamed);
        ledger.RegisterForFight(renamed);
        var row = ledger.Snapshot().Fights.Single().Relics.Single();
        Equal(renamed.DisplayName, row.Source.DisplayName, "active fight reflects current localized name");
        Equal(4, row.Totals.Damage, "renaming does not lose earlier credit");
        ledger.GainBlock("ally", 3, Relic);
        ledger.GainBlock("ally", 4, Other);
        ledger.ConsumeBlock("ally", 5);
        ledger.BeginFight("floor2", "Twin guardians");
        ledger.RegisterForFight(Other);
        Equal(0, ledger.BlockAmount("ally"), "new fight clears old block even if end notification was missed");
        Equal(false, ledger.BeginFight("floor1", "Stale event"), "late start cannot reopen completed fight");
        Equal("floor2", ledger.ActiveFightId, "late start cannot switch fights");
        ledger.Record(Other, Metric.Damage, 7);
        var next = Ledger.Restore(ledger.Snapshot()).Snapshot();
        Equal(2, next.Fights.Count, "same encounter on different floors stays separate");
        Equal(Other.Key, next.Fights.Last().Relics.Single().Source.Key, "removed relic only appears in its actual fights");
        Equal(3, Row(next, Relic).HealthSaved, "co-op block shares one queue per target");
        Equal(2, Row(next, Other).HealthSaved, "second owner only earns consumed block");
        Equal(4, Row(next, Relic).Damage, "past owner credit survives removal");
        Equal(7, Row(next, Other).Damage, "other owner remains independent");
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
