using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
using RelicLedger.Core;

namespace RelicLedger.Game;

/// <summary>
/// Lifecycle and sidecar storage. Live reports are independent from checkpoints: a
/// continued game restores only stats captured with a successful game save.
/// </summary>
public static class Tracker
{
    public static object Gate { get; } = new();
    public static Ledger? Current { get; private set; }
    public static string Status { get; private set; } = "Relic Ledger ready. Start or continue a run.";
    private static IRunState? _state;
    private static long _startTime;
    private static bool _replay;
    private static CombatRoom? _activeRoom;
    private static bool _installed;
    private static bool _pendingGoldReport;
    private static string? _storageDirectory;
    private static readonly Dictionary<Player, Action<RelicModel>> RelicSubscriptions = new();
    private static readonly HashSet<string> LoggedErrors = new(StringComparer.Ordinal);

    public static void Install(Harmony harmony)
    {
        if (_installed) return;
        harmony.Patch(AccessTools.Method(typeof(RunManager), "InitializeShared"),
            postfix: new HarmonyMethod(typeof(Tracker), nameof(AfterInitializeShared)));
        harmony.Patch(AccessTools.Method(typeof(RunSaveManager), "SaveRun", new[] { typeof(SerializableRun), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(Tracker), nameof(BeforeSaveRun)),
            postfix: new HarmonyMethod(typeof(Tracker), nameof(AfterSaveRun)));
        harmony.Patch(AccessTools.Method(typeof(RunManager), "OnEnded"),
            postfix: new HarmonyMethod(typeof(Tracker), nameof(AfterRunEnded)));
        RunManager.Instance.RunStarted += OnRunStarted;
        RunManager.Instance.RoomEntered += Save;
        RunManager.Instance.RoomExited += Save;
        CombatManager.Instance.CombatSetUp += OnCombatSetUp;
        CombatManager.Instance.CombatEnded += OnCombatEnded;
        CombatManager.Instance.TurnEnded += _ => Save();
        _installed = true;
        Log("Lifecycle hooks installed; reports and reload checkpoints are kept separately.");
    }

    internal static string StorageDirectory
    {
        get
        {
            if (_storageDirectory != null) return _storageDirectory;
            string root;
            try { root = OS.GetUserDataDir(); }
            catch { root = ""; }
            if (string.IsNullOrWhiteSpace(root))
                root = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "SlayTheSpire2");
            return _storageDirectory = Path.Combine(root, "mod_configs", "RelicLedger");
        }
    }

    private static string ReportPath(string runId) => Path.Combine(StorageDirectory, "reports", runId + ".json");
    private static string CheckpointPath(string runId) => Path.Combine(StorageDirectory, "checkpoints", runId + ".json");

    private static IRunState? ManagerState(RunManager manager)
        => AccessTools.Property(typeof(RunManager), "State").GetValue(manager) as IRunState;

    private static void AfterInitializeShared(RunManager __instance, long startTime)
        => Guard("run initialization", () =>
        {
            var state = ManagerState(__instance);
            if (state != null) LoadRun(state, startTime, __instance.NetService?.Type == NetGameType.Replay);
        });

    private static void OnRunStarted(RunState state)
        => Guard("run start", () =>
        {
            EnsureLoaded(state);
            RegisterOwnedRelics(state);
            Save();
        });

    private static void EnsureLoaded(IRunState state)
    {
        if (ReferenceEquals(state, _state) && Current != null) return;
        var start = AccessTools.Field(typeof(RunManager), "_startTime").GetValue(RunManager.Instance);
        LoadRun(state, start is long value ? value : 0, RunManager.Instance.NetService?.Type == NetGameType.Replay);
    }

    private static void LoadRun(IRunState state, long startTime, bool replay)
    {
        if (state == null) return;
        lock (Gate)
        {
            // A new state object can represent a reload of the same run. Always restore
            // its checkpoint rather than keeping effects from the abandoned attempt.
            if (ReferenceEquals(state, _state) && Current != null && _startTime == startTime && _replay == replay) return;
            Save();
            foreach (var subscription in RelicSubscriptions)
                subscription.Key.RelicObtained -= subscription.Value;
            RelicSubscriptions.Clear();

            var identity = startTime.ToString(CultureInfo.InvariantCulture) + ":" +
                state.Rng.Seed.ToString(CultureInfo.InvariantCulture) + ":" +
                string.Join(",", state.Players.Select(p => p.NetId).OrderBy(x => x).Select(x => x.ToString(CultureInfo.InvariantCulture)));
            // The replay service reuses the original seed, roster and start time.
            if (replay) identity += ":replay";
            var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant()[..24];
            _state = state;
            _startTime = startTime;
            _replay = replay;
            _activeRoom = null;
            EventPatches.ResetCombat();
            Ledger? restored = null;
            Status = replay ? "Replay statistics are separate from the original run."
                : "Tracking this run. Effects before Relic Ledger was enabled are unavailable.";
            try
            {
                if (!replay) restored = LedgerStore.Load(CheckpointPath(id));
                if (restored != null && restored.RunId != id)
                    throw new InvalidDataException("The statistics checkpoint belongs to another run.");
            }
            catch (Exception ex) { restored = null; LogError("load checkpoint", ex); }
            Current = restored ?? new Ledger(id);
            if (restored != null) Status = "Restored statistics from the game's last successful save.";
            foreach (var player in state.Players)
            {
                Action<RelicModel> handler = relic => Guard("relic obtained", () =>
                {
                    Source(relic);
                    Save();
                });
                player.RelicObtained += handler;
                RelicSubscriptions[player] = handler;
            }
            RegisterOwnedRelics(state);
            WriteMetadata();
            Log("Tracking run " + id + (restored != null ? " (checkpoint restored)." : " (new statistics)."));
        }
    }

    private static void RegisterOwnedRelics(IRunState state)
    {
        foreach (var player in state.Players)
            foreach (var relic in player.Relics)
                Source(relic);
    }

    internal static RelicBreakdown? ReadRelic(RelicModel relic)
    {
        if (relic.IsCanonical || !relic.IsMutable || relic.Owner is not { } owner) return null;
        lock (Gate)
        {
            if (_state == null || !ReferenceEquals(owner.RunState, _state)
                || !owner.Relics.Any(r => ReferenceEquals(r, relic))) return null;
            return Current?.ReadRelic(owner.NetId.ToString(CultureInfo.InvariantCulture), relic.Id.ToString());
        }
    }

    public static RelicSource? Source(RelicModel relic)
    {
        try
        {
            if (relic == null || relic.IsCanonical || !relic.IsMutable) return null;
            var owner = relic.Owner;
            if (owner == null || owner.RunState == null) return null;
            // Run-history and compendium relics must never initialize a tracked run.
            if (!ReferenceEquals(owner.RunState, ManagerState(RunManager.Instance))) return null;
            lock (Gate)
            {
                EnsureLoaded(owner.RunState);
                if (Current == null) return null;
                var name = relic.Id.Entry;
                try { name = relic.Title.GetFormattedText(); } catch { }
                var source = new RelicSource(owner.NetId.ToString(CultureInfo.InvariantCulture), relic.Id.ToString(), name);
                // This also creates a zero-value row when a relic is acquired midfight.
                Current.RegisterForFight(source);
                return source;
            }
        }
        catch (Exception ex) { LogError("resolve relic source", ex); return null; }
    }

    public static void Record(RelicSource? source, Metric metric, decimal amount)
    {
        if (source == null || amount <= 0) return;
        Guard("record " + metric, () =>
        {
            lock (Gate)
            {
                if (Current == null) return;
                Current.Record(source, metric, amount);
                if (metric is Metric.GoldGained or Metric.GoldSaved or Metric.GoldLost or Metric.PurchasePrice) _pendingGoldReport = true;
            }
        });
    }

    // Shop purchases and out-of-combat awards can happen after the last room
    // save. Coalesce their several contributions on the existing UI timer.
    internal static void FlushGoldReport()
    {
        lock (Gate)
            if (_pendingGoldReport) Save();
    }

    private static void OnCombatSetUp(CombatState combat)
        => Guard("combat setup", () =>
        {
            lock (Gate)
            {
                if (!ReferenceEquals(combat.RunState, ManagerState(RunManager.Instance))) return;
                EnsureLoaded(combat.RunState);
                if (Current == null) return;
                var state = combat.RunState;
                var room = state.CurrentRoom;
                _activeRoom = room as CombatRoom;
                var encounterId = combat.Encounter?.Id.ToString() ?? "combat";
                var fightId = $"act{state.CurrentActIndex}/floor{state.TotalFloor}/map{state.CurrentMapCoord}/room{room?.Id?.ToString() ?? state.CurrentRoomCount.ToString(CultureInfo.InvariantCulture)}/{encounterId}";
                var name = combat.Encounter?.Id.Entry ?? "Combat";
                try { name = combat.Encounter?.Title.GetFormattedText() ?? name; } catch { }
                if (Current.BeginFight(fightId, $"Floor {state.TotalFloor} · {name}"))
                    EventPatches.ResetCombat();
                RegisterOwnedRelics(state);
                Status = "F8 opens or closes the report. Choose a fight or Whole run above.";
                Save();
            }
        });

    private static void OnCombatEnded(CombatRoom room)
        => Guard("combat end", () =>
        {
            // v0.115.0 emits this after victory hooks, including post-fight healing.
            lock (Gate)
            {
                if (_activeRoom != null && !ReferenceEquals(room, _activeRoom)) return;
                _activeRoom = null;
                Current?.EndFight();
            }
            Save();
        });

    private static void AfterRunEnded(RunManager __instance, bool isVictory)
        => Guard("run end", () =>
        {
            lock (Gate)
            {
                if (_state == null || !ReferenceEquals(_state, ManagerState(__instance))) return;
                Current?.EndFight();
                Save();
                if (!_replay && Current != null) RunReports.Finish(__instance, _state, isVictory, Current);
            }
        });

    /// <summary>Write a user-readable live report, without advancing the reload checkpoint.</summary>
    public static void Save()
        => Guard("save live report", () =>
        {
            lock (Gate)
            {
                if (Current == null) return;
                _pendingGoldReport = false;
                LedgerStore.Save(ReportPath(Current.RunId), Current);
            }
        });

    private static void BeforeSaveRun(SerializableRun save, out LedgerSnapshot? __state)
    {
        __state = null;
        try
        {
            lock (Gate)
                __state = CaptureCheckpoint(ManagerState(RunManager.Instance), save);
        }
        catch (Exception ex) { LogError("capture save checkpoint", ex); }
    }

    private static LedgerSnapshot? CaptureCheckpoint(IRunState? liveState, SerializableRun save)
    {
        // Continue first rewrites the save to increment NumReloads. At this point
        // the manager has a new state but Tracker can still hold the abandoned
        // attempt. Matching StartTime alone would commit that attempt on retry.
        if (_replay || Current == null || liveState == null || !ReferenceEquals(liveState, _state)
            || save.StartTime != _startTime || save.SerializableRng?.Seed != liveState.Rng.StringSeed
            || save.Players == null || !save.Players.Select(p => p.NetId).OrderBy(x => x)
                .SequenceEqual(liveState.Players.Select(p => p.NetId).OrderBy(x => x))) return null;

        // Victory effects precede the reward-screen save, but CombatEnded follows
        // it. A reward-screen reload skips CombatEnded, so close the saved copy.
        bool completed = save.PreFinishedRoom is { IsPreFinished: true } room &&
            room.RoomType is RoomType.Monster or RoomType.Elite or RoomType.Boss;
        return Current.Snapshot(closeFight: completed);
    }

    private static void AfterSaveRun(ref Task __result, LedgerSnapshot? __state)
    {
        if (__state == null) return;
        if (__result.IsCompletedSuccessfully) PersistCheckpoint(__state);
        else __result = CompleteSave(__result, __state);
    }

    private static async Task CompleteSave(Task original, LedgerSnapshot snapshot)
    {
        // Preserve the original failure/cancellation; no checkpoint is written unless
        // serialization and the game's file write both completed successfully.
        await original;
        PersistCheckpoint(snapshot);
    }

    private static void PersistCheckpoint(LedgerSnapshot snapshot)
        => Guard("save checkpoint", () =>
        {
            lock (Gate) LedgerStore.SaveSnapshot(CheckpointPath(snapshot.RunId), snapshot);
        });

    private static void WriteMetadata()
        => Guard("write metadata", () =>
        {
            Directory.CreateDirectory(StorageDirectory);
            var metadata = new
            {
                SchemaVersion = Ledger.SchemaVersion,
                ModVersion = typeof(Tracker).Assembly.GetName().Version?.ToString(),
                GameAssemblyVersion = typeof(RunManager).Assembly.GetName().Version?.ToString(),
                ReportDirectory = "reports",
                ReloadCheckpointDirectory = "checkpoints",
                Attribution = "Observed resolved effects; block consumption attributed in gain order. Indirect value is not inferred."
            };
            File.WriteAllText(Path.Combine(StorageDirectory, "metadata.json"), JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }));
        });

    private static void Guard(string action, Action body)
    {
        try { body(); }
        catch (Exception ex) { LogError(action, ex); }
    }

    private static void LogError(string action, Exception ex)
    {
        var message = action + ": " + ex.GetType().Name + ": " + ex.Message;
        lock (LoggedErrors)
        {
            if (!LoggedErrors.Add(message)) return;
        }
        Status = "Relic Ledger: " + message;
        Log(message);
    }

    public static void Log(string message)
    {
        try { GD.Print("[RelicLedger] " + message); }
        catch { /* Statistics and diagnostics must not interrupt the game. */ }
    }
}
