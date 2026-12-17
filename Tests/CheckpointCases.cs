// Run by IntegrationSmoke with logging redirected. All persistence targets a fresh temp directory.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using RelicLedger.Core;
using RelicLedger.Game;

internal static class CheckpointCases
{
    private static T Blank<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    private static void Set(object instance, string name, object value) =>
        AccessTools.Field(instance.GetType(), name).SetValue(instance, value);
    private static object? Call(string method, params object?[] args) =>
        AccessTools.Method(typeof(Tracker), method).Invoke(null, args);
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    private static RunState State(params ulong[] ids)
    {
        var state = Blank<RunState>();
        var rng = Blank<RunRngSet>();
        Set(rng, "<Seed>k__BackingField", 123UL);
        Set(rng, "<StringSeed>k__BackingField", "SEED");
        Set(state, "<Rng>k__BackingField", rng);
        var players = new List<Player>();
        foreach (var id in ids)
        {
            var player = Blank<Player>();
            Set(player, "<NetId>k__BackingField", id);
            Set(player, "_relics", new List<RelicModel>());
            players.Add(player);
        }
        Set(state, "_players", players);
        Set(state, "_mapPointHistory", new List<List<MegaCrit.Sts2.Core.Runs.History.MapPointHistoryEntry>>());
        return state;
    }

    private static Task Finish(Task gameWrite, LedgerSnapshot? snapshot)
    {
        var args = new object?[] { gameWrite, snapshot };
        Call("AfterSaveRun", args);
        return (Task)args[0]!;
    }

    public static void Run()
    {
        var directory = Directory.CreateTempSubdirectory("RelicLedger-");
        var fields = new[] { "_storageDirectory", "<Current>k__BackingField", "<Status>k__BackingField",
            "_state", "_startTime", "_replay", "_activeRoom" }.ToDictionary(n => n, n => AccessTools.Field(typeof(Tracker), n));
        var previous = fields.Values.ToDictionary(f => f, f => f.GetValue(null));
        var managerState = AccessTools.Field(typeof(RunManager), "<State>k__BackingField");
        var previousState = managerState.GetValue(RunManager.Instance);
        try
        {
            fields["_storageDirectory"].SetValue(null, directory.FullName);
            fields["<Current>k__BackingField"].SetValue(null, null);
            var state = State(2, 1);
            var save = new SerializableRun
            {
                StartTime = 42,
                SerializableRng = new SerializableRunRngSet { Seed = "SEED" },
                Players = new() { new SerializablePlayer { NetId = 1 }, new SerializablePlayer { NetId = 2 } }
            };
            LedgerSnapshot? Capture()
            {
                managerState.SetValue(RunManager.Instance, state);
                var args = new object?[] { save, null };
                Call("BeforeSaveRun", args);
                return (LedgerSnapshot?)args[1];
            }
            Call("LoadRun", state, save.StartTime, false);
            var ledger = Tracker.Current!;
            var source = new RelicSource("1", "SCALES", "Scales");
            ledger.Record(source, Metric.Healing, 2);
            var before = Capture() ?? throw new Exception("Owner order rejected");
            var path = Path.Combine(directory.FullName, "checkpoints", ledger.RunId + ".json");
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = Finish(gate.Task, before);
            ledger.BeginFight("first", "Test");
            ledger.GainBlock("hero", 4, source);
            ledger.Record(source, Metric.Damage, 12);
            Tracker.Save();
            Check(!File.Exists(path), "Live report or pending game write created a checkpoint");
            gate.SetResult(true);
            pending.GetAwaiter().GetResult();
            Check(LedgerStore.Load(path)!.Snapshot().Fights.Count == 0, "Asynchronous save captured later effects");
            var fault = new IOException("Synthetic game save error");
            var failed = Finish(Task.FromException(fault), Capture());
            Check(failed.IsFaulted && ReferenceEquals(failed.Exception!.InnerException, fault), "Game exception changed");
            var canceled = Finish(Task.FromCanceled(new CancellationToken(true)), Capture());
            Check(canceled.IsCanceled, "Game cancellation changed");
            Check(LedgerStore.Load(path)!.Snapshot().Fights.Count == 0, "Failed save replaced checkpoint");

            save.StartTime++;
            Check(Capture() == null, "Accepted unrelated start time");
            save.StartTime--;
            save.SerializableRng.Seed = "OTHER";
            Check(Capture() == null, "Accepted unrelated seed");
            save.SerializableRng.Seed = "SEED";
            save.Players[1].NetId = 3;
            Check(Capture() == null, "Accepted another roster");
            save.Players[1].NetId = 2;
            save.PreFinishedRoom = new SerializableRoom { RoomType = RoomType.Event, IsPreFinished = true };
            Check(Capture()!.ActiveFightId == "first", "Event incorrectly closed a fight");
            foreach (var type in new[] { RoomType.Monster, RoomType.Elite, RoomType.Boss })
            {
                save.PreFinishedRoom.RoomType = type;
                var rewards = Capture()!;
                Check(rewards.ActiveFightId == null && rewards.Fights.Single().Completed && rewards.Block.Count == 0,
                    "Reward checkpoint left combat open for " + type);
            }
            Check(ledger.ActiveFightId == "first" && ledger.BlockAmount("hero") == 4, "Checkpoint changed live fight");
            fields["_activeRoom"].SetValue(null, Blank<CombatRoom>());
            Call("OnCombatEnded", Blank<CombatRoom>());
            Check(ledger.ActiveFightId == "first", "Late end notification closed an unrelated fight");
            save.PreFinishedRoom = null;
            state = State(1, 2);
            Check(Capture() == null, "Continue's reload-counter write captured the abandoned attempt");
            Call("LoadRun", state, save.StartTime, false);
            var restored = Tracker.Current!;
            Check(restored.RunId == ledger.RunId && restored.Snapshot().Fights.Count == 0 &&
                restored.Snapshot().Relics.Single().Totals.Healing == 2, "Continue kept abandoned statistics");
            restored.Record(source, Metric.Damage, 3);
            Finish(Task.CompletedTask, Capture()).GetAwaiter().GetResult();
            Check(LedgerStore.Load(path)!.Snapshot().Relics.Single().Totals.Damage == 3, "Synchronous save failed");
            var finishedDir = Path.Combine(directory.FullName, "finished");
            Check(!Directory.Exists(finishedDir), "Regular saves produced an ending");
            restored.BeginFight("lost", "Final encounter");
            restored.Record(source, Metric.PurchasePrice, 100);
            restored.Record(source, Metric.HealingOffered, 6);
            restored.Record(source, Metric.HealingMeasured, 2);
            Call("AfterRunEnded", RunManager.Instance, false);
            Check(RunReports.Current is { Outcome: "Defeat" } && RunReports.History().Count == 1,
                "Missing or duplicate finished report");
            var finished = RunReports.Current!;
            Check(finished.Snapshot.Fights.Single().Completed && finished.Snapshot.ActiveFightId == null,
                "Defeat left the fight open");
            Call("AfterRunEnded", RunManager.Instance, true);
            Check(ReferenceEquals(finished, RunReports.Current), "Duplicate completion rewrote the outcome");
            Call("LoadRun", state, save.StartTime, true);
            Check(Tracker.Current!.RunId != restored.RunId && Tracker.Current.Snapshot().Relics.Count == 0 &&
                Capture() == null, "Replay shared live run state");
            Call("AfterRunEnded", RunManager.Instance, true);
            Check(RunReports.Current == null && Directory.GetFiles(finishedDir).Length == 1, "Replay published a result");
            File.WriteAllText(Path.Combine(finishedDir, "damaged.json"), "{");
            var history = RunReports.History().Single();
            var finalTotals = history.Snapshot.Relics.Single().Totals;
            Check(history.Outcome == "Defeat" && finalTotals.PurchasePrice == 100 && finalTotals.Overheal == 4,
                "Archive lost measurements or failed to recover after an unreadable file");
            Console.WriteLine("PASS: finished reports, last combat, validation, duplicate endings and replay exclusion.");
            File.WriteAllText(path, "{");
            Call("LoadRun", state, save.StartTime, false);
            Check(Tracker.Current!.Snapshot().Relics.Count == 0 && Tracker.Status.Contains("load checkpoint"),
                "Corrupted checkpoint was not isolated");
            Console.WriteLine("PASS: checkpoint timing, cancellation, failures, owner order, retry, reward rooms, replay and corruption.");
        }
        finally
        {
            managerState.SetValue(RunManager.Instance, previousState);
            // Drop the synthetic roster and detach its event handlers before restoring the test harness.
            Call("LoadRun", State(), 0L, false);
            foreach (var field in previous) field.Key.SetValue(null, field.Value);
            directory.Delete(recursive: true);
        }
    }
}
