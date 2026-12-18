using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace RelicLedger.Core;

public enum Metric
{
    Damage, CardsDrawn, Healing, BlockGained, HealthSaved, Energy,
    Activations, PowersApplied, BonusDamage, DamageReduced,
    GoldGained, GoldSaved, GoldLost, NetGold, PurchasePrice, HealingOffered, HealingMeasured,
    Focus, FocusLost, Aim, AimSpent, Stretch, ArrowDislodges,
    OrbsChanneled, OrbsEvoked, OrbSlots, OrbPassives, OrbDamage, OrbBlock,
    OrbEnergy, LightningChanneled, FrostChanneled, DarkChanneled, PlasmaChanneled, GlassChanneled,
    Stars, Forge, OstyHp, Doom, ShivsCreated, Poison,
    Strength, Dexterity, Vigor, Plating, Thorns, Weak,
    Vulnerable, Artifact, Intangible,
}

/// <summary>An owner's relic type. Duplicate copies of the same relic are grouped.</summary>
public sealed record RelicSource(string OwnerId, string RelicId, string DisplayName)
{
    [JsonIgnore]
    public string Key => KeyFor(OwnerId, RelicId);
    internal static string KeyFor(string ownerId, string relicId) => ownerId + "\u001f" + relicId;
}

public sealed partial record MetricTotals
{
    public decimal Damage { get; init; }
    public decimal CardsDrawn { get; init; }
    public decimal Healing { get; init; }
    public decimal BlockGained { get; init; }
    public decimal HealthSaved { get; init; }
    public decimal Energy { get; init; }
    public decimal Activations { get; init; }
    public decimal PowersApplied { get; init; }
    public decimal BonusDamage { get; init; }
    public decimal DamageReduced { get; init; }
    public decimal GoldGained { get; init; }
    public decimal GoldSaved { get; init; }
    public decimal GoldLost { get; init; }
    public decimal PurchasePrice { get; init; }
    // Older checkpoints contain Healing without matching offers. Pair new
    // offers only with the restored HP observed at the same time.
    public decimal HealingOffered { get; init; }
    public decimal HealingMeasured { get; init; }
    [JsonIgnore] public decimal UnusedBlock => Math.Max(0, BlockGained - HealthSaved);
    [JsonIgnore] public decimal Overheal => Math.Max(0, HealingOffered - HealingMeasured);
    [JsonIgnore] public decimal? BlockUsedPercent => Percent(HealthSaved, BlockGained);
    [JsonIgnore] public decimal? HealUsedPercent => Percent(HealingMeasured, HealingOffered);
    public static decimal? Percent(decimal numerator, decimal denominator) =>
        denominator > 0 ? numerator / denominator * 100 : null;

    // Include the balance in reports but always recompute it from the three
    // components, including when loading checkpoints from before gold tracking.
    public decimal NetGold => GoldGained + GoldSaved - GoldLost;

    public decimal Get(Metric metric) => metric switch
    {
        Metric.Damage => Damage,
        Metric.CardsDrawn => CardsDrawn,
        Metric.Healing => Healing,
        Metric.BlockGained => BlockGained,
        Metric.HealthSaved => HealthSaved,
        Metric.Energy => Energy,
        Metric.Activations => Activations,
        Metric.PowersApplied => PowersApplied,
        Metric.BonusDamage => BonusDamage,
        Metric.DamageReduced => DamageReduced,
        Metric.GoldGained => GoldGained,
        Metric.GoldSaved => GoldSaved,
        Metric.GoldLost => GoldLost,
        Metric.NetGold => NetGold,
        Metric.PurchasePrice => PurchasePrice,
        Metric.HealingOffered => HealingOffered,
        Metric.HealingMeasured => HealingMeasured,
        _ => ReadMechanic(metric)
    };

    internal MetricTotals Add(Metric metric, decimal amount) => metric switch
    {
        Metric.Damage => this with { Damage = Damage + amount },
        Metric.CardsDrawn => this with { CardsDrawn = CardsDrawn + amount },
        Metric.Healing => this with { Healing = Healing + amount },
        Metric.BlockGained => this with { BlockGained = BlockGained + amount },
        // Adding repeated fractions across several hits can differ from the
        // one-time grant by a decimal unit. Never credit more than was granted.
        Metric.HealthSaved => this with { HealthSaved = Math.Min(BlockGained, HealthSaved + amount) },
        Metric.Energy => this with { Energy = Energy + amount },
        Metric.Activations => this with { Activations = Activations + amount },
        Metric.PowersApplied => this with { PowersApplied = PowersApplied + amount },
        Metric.BonusDamage => this with { BonusDamage = BonusDamage + amount },
        Metric.DamageReduced => this with { DamageReduced = DamageReduced + amount },
        Metric.GoldGained => this with { GoldGained = GoldGained + amount },
        Metric.GoldSaved => this with { GoldSaved = GoldSaved + amount },
        Metric.GoldLost => this with { GoldLost = GoldLost + amount },
        Metric.PurchasePrice => this with { PurchasePrice = PurchasePrice + amount },
        Metric.HealingOffered => this with { HealingOffered = HealingOffered + amount },
        Metric.HealingMeasured => this with { HealingMeasured = HealingMeasured + amount },
        _ => AddMechanic(metric, amount)
    };
}

public sealed record RelicSnapshot(RelicSource Source, MetricTotals Totals);
public sealed record FightSnapshot(string Id, string Label, bool Completed, IReadOnlyList<RelicSnapshot> Relics);
public sealed record BlockShareSnapshot(string SourceKey, decimal Amount);
public sealed record BlockLotSnapshot(string? SourceKey, decimal Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BlockShareSnapshot>? Shares = null);
public sealed record CreatureBlockSnapshot(string CreatureId, IReadOnlyList<BlockLotSnapshot> Lots);
public sealed record LedgerSnapshot(
    int SchemaVersion,
    string RunId,
    DateTimeOffset StartedUtc,
    string? ActiveFightId,
    IReadOnlyList<RelicSnapshot> Relics,
    IReadOnlyList<FightSnapshot> Fights,
    IReadOnlyList<CreatureBlockSnapshot> Block);

/// <summary>
/// Local, observational statistics. Record amounts actually resolved by the game,
/// rather than card text, intended healing, or unconsumed block.
/// </summary>
public sealed class Ledger
{
    public const int SchemaVersion = 1;
    private readonly object _gate = new();
    private readonly Dictionary<string, RelicSnapshot> _relics = new(StringComparer.Ordinal);
    private readonly List<Fight> _fights = new();
    private readonly Dictionary<string, Queue<BlockLotSnapshot>> _block = new(StringComparer.Ordinal);
    private Fight? _active;

    public string RunId { get; private set; }
    public DateTimeOffset StartedUtc { get; private set; }
    public string? ActiveFightId { get { lock (_gate) return _active?.Id; } }

    // Return just the two immutable rows needed by a hovered relic. Looking at an
    // item must never register it, start a run, or copy the entire fight history.
    public RelicBreakdown? ReadRelic(string ownerId, string relicId)
    {
        var key = RelicSource.KeyFor(ownerId, relicId);
        lock (_gate)
        {
            if (!_relics.TryGetValue(key, out var run)) return null;
            var fight = _active ?? _fights.LastOrDefault();
            MetricTotals? totals = null;
            if (fight != null && fight.Relics.TryGetValue(key, out var row)) totals = row.Totals;
            return new RelicBreakdown(run.Totals, totals, _active != null);
        }
    }

    private sealed class Fight
    {
        public string Id { get; }
        public string Label { get; set; }
        public bool Completed { get; set; }
        public Dictionary<string, RelicSnapshot> Relics { get; } = new(StringComparer.Ordinal);
        public Fight(string id, string label) { Id = id; Label = label; }
    }

    public Ledger(string runId)
    {
        RunId = Required(runId, nameof(runId));
        StartedUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>Only call on a confirmed new run; the same ID leaves data intact.</summary>
    public bool StartRun(string runId)
    {
        Required(runId, nameof(runId));
        lock (_gate)
        {
            if (RunId == runId) return false;
            RunId = runId;
            StartedUtc = DateTimeOffset.UtcNow;
            _relics.Clear(); _fights.Clear(); _block.Clear(); _active = null;
            return true;
        }
    }

    public void Register(RelicSource source)
    {
        ValidateSource(source);
        lock (_gate) RegisterLocked(source);
    }

    /// <summary>Include an owned relic in the active fight even before it has any measured effect.</summary>
    public void RegisterForFight(RelicSource source)
    {
        ValidateSource(source);
        lock (_gate)
        {
            RegisterLocked(source);
            if (_active is not null)
            {
                if (!_active.Relics.TryGetValue(source.Key, out var row))
                    _active.Relics[source.Key] = new(source, new());
                else if (row.Source != source)
                    _active.Relics[source.Key] = row with { Source = source };
            }
        }
    }

    private void RegisterLocked(RelicSource source)
    {
        if (!_relics.TryGetValue(source.Key, out var row))
            _relics[source.Key] = new(source, new());
        else if (row.Source != source)
            _relics[source.Key] = row with { Source = source };
    }

    public void Record(RelicSource source, Metric metric, decimal amount)
    {
        ValidateSource(source);
        Nonnegative(amount);
        if (metric == Metric.NetGold || !Enum.IsDefined(typeof(Metric), metric))
            throw new ArgumentOutOfRangeException(nameof(metric), "Only individual effect amounts can be recorded.");
        lock (_gate)
        {
            RegisterLocked(source);
            if (amount == 0) return;
            var row = _relics[source.Key];
            _relics[source.Key] = row with { Totals = row.Totals.Add(metric, amount) };
            if (_active is not null)
            {
                if (!_active.Relics.TryGetValue(source.Key, out var fightRow)) fightRow = new(source, new());
                _active.Relics[source.Key] = fightRow with { Source = source, Totals = fightRow.Totals.Add(metric, amount) };
            }
        }
    }

    /// <summary>
    /// New IDs create a fight; an active ID resumes it. A completed ID is a no-op,
    /// preventing repeated lifecycle notifications from creating another fight.
    /// </summary>
    public bool BeginFight(string id, string label)
    {
        Required(id, nameof(id));
        Required(label, nameof(label));
        lock (_gate)
        {
            var existing = _fights.FirstOrDefault(f => f.Id == id);
            if (existing is not null)
            {
                if (existing.Completed) return false;
                _active = existing;
                existing.Label = label;
                return false;
            }
            if (_active is not null) _active.Completed = true;
            _block.Clear();
            _active = new(id, label);
            _fights.Add(_active);
            return true;
        }
    }

    public void EndFight()
    {
        lock (_gate)
        {
            if (_active is not null) _active.Completed = true;
            _active = null;
            _block.Clear();
        }
    }

    /// <summary>Use when block expires, is removed, or is replaced without absorbing damage.</summary>
    public void ClearBlock(string creatureId)
    {
        Required(creatureId, nameof(creatureId));
        lock (_gate) _block.Remove(creatureId);
    }

    public decimal BlockAmount(string creatureId)
    {
        Required(creatureId, nameof(creatureId));
        lock (_gate) return _block.TryGetValue(creatureId, out var lots) ? lots.Sum(l => l.Amount) : 0;
    }

    /// <summary>Remove expired or otherwise lost block without crediting health saved.</summary>
    public decimal DiscardBlock(string creatureId, decimal amount) => RemoveBlock(creatureId, amount, absorbed: false);

    /// <summary>
    /// Match observed block after a resume or an uninstrumented change. New block
    /// is unattributed; removed block earns no health-saved credit.
    /// </summary>
    public void ReconcileBlock(string creatureId, decimal actualAmount)
    {
        Required(creatureId, nameof(creatureId));
        Nonnegative(actualAmount);
        lock (_gate)
        {
            var tracked = BlockAmount(creatureId);
            if (actualAmount > tracked) GainBlock(creatureId, actualAmount - tracked);
            else if (actualAmount < tracked) DiscardBlock(creatureId, tracked - actualAmount);
        }
    }

    /// <summary>
    /// Track all block, including card block with a null source, so a relic is
    /// credited only for its FIFO share of block actually consumed by a hit.
    /// </summary>
    public void GainBlock(string creatureId, decimal amount, RelicSource? source = null)
    {
        Required(creatureId, nameof(creatureId));
        Nonnegative(amount);
        if (source is not null) ValidateSource(source);
        lock (_gate)
        {
            if (source is not null) Record(source, Metric.BlockGained, amount);
            if (amount == 0) return;
            if (!_block.TryGetValue(creatureId, out var lots)) _block[creatureId] = lots = new();
            lots.Enqueue(new(source?.Key, amount));
        }
    }

    // Keep one merged Plating grant in a single FIFO position. Putting all
    // relic block first or last would bias the result when a hit uses only part.
    internal void GainSharedBlock(string creatureId, decimal amount, IReadOnlyDictionary<RelicSource, decimal> shares)
    {
        Required(creatureId, nameof(creatureId));
        Nonnegative(amount);
        var portions = new List<BlockShareSnapshot>();
        decimal allocated = 0;
        foreach (var (source, value) in shares)
        {
            ValidateSource(source);
            Nonnegative(value);
            if (value == 0) continue;
            allocated += value;
            if (allocated > amount) throw new ArgumentException("Block shares exceed the grant.", nameof(shares));
            portions.Add(new(source.Key, value));
        }
        if (amount == 0) return;
        lock (_gate)
        {
            foreach (var (source, value) in shares) Record(source, Metric.BlockGained, value);
            if (!_block.TryGetValue(creatureId, out var lots)) _block[creatureId] = lots = new();
            lots.Enqueue(new(null, amount, portions.AsReadOnly()));
        }
    }

    /// <summary>Credit only tracked relic block that absorbed damage.</summary>
    public decimal ConsumeBlock(string creatureId, decimal amount) => RemoveBlock(creatureId, amount, absorbed: true);

    private decimal RemoveBlock(string creatureId, decimal amount, bool absorbed)
    {
        Required(creatureId, nameof(creatureId));
        Nonnegative(amount);
        lock (_gate)
        {
            if (!_block.TryGetValue(creatureId, out var lots)) return 0;
            decimal credited = 0, removed = 0;
            while (amount > 0 && lots.Count > 0)
            {
                var lot = lots.Dequeue();
                var consumed = Math.Min(amount, lot.Amount);
                amount -= consumed;
                removed += consumed;
                if (lot.Shares is { } shares)
                {
                    var retained = new List<BlockShareSnapshot>();
                    decimal used = 0, left = 0;
                    foreach (var share in shares)
                    {
                        var spent = Math.Min(consumed - used, AttributionMath.Proportion(share.Amount, lot.Amount, consumed));
                        used += spent;
                        if (absorbed && spent > 0)
                            Record(_relics[share.SourceKey].Source, Metric.HealthSaved, spent);
                        // Cap both sums independently in case a repeating fraction rounded up.
                        var keep = Math.Min(lot.Amount - consumed - left, share.Amount - spent);
                        if (keep > 0)
                        {
                            retained.Add(share with { Amount = keep });
                            left += keep;
                        }
                    }
                    credited += used;
                    lot = lot with { Shares = retained.AsReadOnly() };
                }
                else if (absorbed && lot.SourceKey is not null && _relics.TryGetValue(lot.SourceKey, out var row))
                {
                    Record(row.Source, Metric.HealthSaved, consumed);
                    credited += consumed;
                }
                if (consumed < lot.Amount)
                {
                    // Queue has no prepend operation. Preserve chronological order.
                    var rest = lots.ToArray();
                    lots.Clear();
                    lots.Enqueue(lot with { Amount = lot.Amount - consumed });
                    foreach (var next in rest) lots.Enqueue(next);
                }
            }
            if (lots.Count == 0) _block.Remove(creatureId);
            return absorbed ? credited : removed;
        }
    }

    public LedgerSnapshot Snapshot() => Snapshot(closeFight: false);

    /// <summary>Close only the checkpoint copy when the save resumes on the reward screen.</summary>
    internal LedgerSnapshot Snapshot(bool closeFight)
    {
        lock (_gate)
            return new(SchemaVersion, RunId, StartedUtc, closeFight ? null : _active?.Id,
                _relics.Values.ToArray(),
                _fights.Select(f => new FightSnapshot(f.Id, f.Label, f.Completed || closeFight, f.Relics.Values.ToArray())).ToArray(),
                closeFight ? Array.Empty<CreatureBlockSnapshot>() :
                    _block.Select(kv => new CreatureBlockSnapshot(kv.Key, kv.Value.ToArray())).ToArray());
    }

    public static Ledger Restore(LedgerSnapshot snapshot)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (snapshot.SchemaVersion != SchemaVersion)
            throw new InvalidDataException($"Unsupported Relic Ledger schema {snapshot.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(snapshot.RunId) || snapshot.Relics is null || snapshot.Fights is null || snapshot.Block is null)
            throw new InvalidDataException("Incomplete Relic Ledger snapshot.");
        var ledger = new Ledger(snapshot.RunId) { StartedUtc = snapshot.StartedUtc };
        foreach (var row in snapshot.Relics)
        {
            ValidateRow(row);
            if (!ledger._relics.TryAdd(row.Source.Key, row)) throw new InvalidDataException("Duplicate relic source.");
        }
        var fightIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var saved in snapshot.Fights)
        {
            if (saved is null || string.IsNullOrWhiteSpace(saved.Id) || string.IsNullOrWhiteSpace(saved.Label) || saved.Relics is null)
                throw new InvalidDataException("Incomplete fight statistics.");
            if (!fightIds.Add(saved.Id)) throw new InvalidDataException("Duplicate fight ID.");
            var fight = new Fight(saved.Id, saved.Label) { Completed = saved.Completed };
            foreach (var row in saved.Relics)
            {
                ValidateRow(row);
                if (!ledger._relics.ContainsKey(row.Source.Key)) throw new InvalidDataException("Unknown fight relic source.");
                if (!fight.Relics.TryAdd(row.Source.Key, row)) throw new InvalidDataException("Duplicate fight relic source.");
            }
            ledger._fights.Add(fight);
        }
        if (snapshot.ActiveFightId is not null)
        {
            ledger._active = ledger._fights.FirstOrDefault(f => f.Id == snapshot.ActiveFightId && !f.Completed)
                ?? throw new InvalidDataException("Active fight does not exist or is already complete.");
        }
        if (ledger._fights.Any(f => !f.Completed && f != ledger._active))
            throw new InvalidDataException("Snapshot contains an inactive unfinished fight.");
        foreach (var creature in snapshot.Block)
        {
            if (creature is null || string.IsNullOrWhiteSpace(creature.CreatureId) || creature.Lots is null)
                throw new InvalidDataException("Incomplete block statistics.");
            var lots = new Queue<BlockLotSnapshot>();
            foreach (var lot in creature.Lots)
            {
                if (lot is null || lot.Amount < 0) throw new InvalidDataException("Invalid block lot.");
                if (lot.SourceKey is not null && !ledger._relics.ContainsKey(lot.SourceKey))
                    throw new InvalidDataException("Unknown block relic source.");
                if (lot.Shares is { } shares)
                {
                    if (lot.SourceKey is not null) throw new InvalidDataException("Ambiguous block source.");
                    decimal allocated = 0;
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var portion in shares)
                    {
                        if (portion is null || portion.Amount <= 0 || portion.Amount > lot.Amount - allocated ||
                            portion.SourceKey is null || !ledger._relics.ContainsKey(portion.SourceKey) || !keys.Add(portion.SourceKey))
                            throw new InvalidDataException("Invalid block share.");
                        allocated += portion.Amount;
                    }
                    if (lot.Amount > 0) lots.Enqueue(lot with { Shares = Array.AsReadOnly(shares.ToArray()) });
                }
                else if (lot.Amount > 0) lots.Enqueue(lot);
            }
            if (!ledger._block.TryAdd(creature.CreatureId, lots)) throw new InvalidDataException("Duplicate block creature.");
        }
        return ledger;
    }

    private static void ValidateRow(RelicSnapshot row)
    {
        if (row is null || row.Totals is null) throw new InvalidDataException("Missing relic statistics.");
        try { ValidateSource(row.Source); }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid relic source.", ex); }
        foreach (Metric metric in Enum.GetValues(typeof(Metric)))
            if (metric != Metric.NetGold && row.Totals.Get(metric) < 0)
                throw new InvalidDataException("Negative relic statistics.");
    }

    private static void ValidateSource(RelicSource source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        Required(source.OwnerId, nameof(source.OwnerId));
        Required(source.RelicId, nameof(source.RelicId));
        Required(source.DisplayName, nameof(source.DisplayName));
        if (source.OwnerId.Contains('\u001f') || source.RelicId.Contains('\u001f'))
            throw new ArgumentException("Relic identifiers cannot contain the unit separator.");
    }

    private static string Required(string value, string name) =>
        !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException("A value is required.", name);

    private static void Nonnegative(decimal amount)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Statistics must be nonnegative.");
    }
}
