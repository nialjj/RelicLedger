using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MegaCrit.Sts2.Core.Runs;
using RelicLedger.Core;

namespace RelicLedger.Game;

public sealed record FinishedRun(string Outcome, string Character, int Ascension, int Floor, string Seed,
    DateTimeOffset FinishedUtc, LedgerSnapshot Snapshot)
{
    public string Caption => $"{Outcome}  ·  {Character}  ·  Floor {Floor}  ·  {FinishedUtc.ToLocalTime():dd MMM HH:mm}";
}

/// <summary>Write one immutable result per finished run. Checkpoints remain independent.</summary>
public static class RunReports
{
    private static string Folder => Path.Combine(Tracker.StorageDirectory, "finished");
    private static Ledger? _finishedLedger;
    private static FinishedRun? _result;
    public static FinishedRun? Current => _finishedLedger == Tracker.Current ? _result : null;

    internal static void Finish(RunManager manager, IRunState state, bool victory, Ledger ledger)
    {
        if (ReferenceEquals(_finishedLedger, ledger)) return;
        var outcome = manager.IsAbandoned ? "Abandoned" : victory ? "Victory" : "Defeat";
        string character = "Unknown";
        if (state.Players.Count > 1) character = $"{state.Players.Count} players";
        else if (state.Players.Count == 1 && state.Players[0].Character is { } model)
        {
            character = model.Id.Entry.Replace('_', ' ');
            try { character = model.Title.GetFormattedText(); } catch { }
        }
        var floor = state.TotalFloor;
        _result = new FinishedRun(outcome, character, state.AscensionLevel, floor, state.Rng.StringSeed,
            DateTimeOffset.UtcNow, ledger.Snapshot(closeFight: true));
        _finishedLedger = ledger;
        LedgerStore.Write(Path.Combine(Folder, ledger.RunId + ".json"), _result);
    }

    // Limit reads to recent history. Older files remain available for export.
    public static IReadOnlyList<FinishedRun> History()
    {
        var results = new List<FinishedRun>();
        if (Current is { } latest) results.Add(latest);
        try
        {
            if (Directory.Exists(Folder))
            {
                foreach (var file in new DirectoryInfo(Folder).EnumerateFiles("*.json")
                             .OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    if (results.Count >= 12) break;
                    var id = Path.GetFileNameWithoutExtension(file.Name);
                    if (results.Any(r => r.Snapshot.RunId == id)) continue;
                    try
                    {
                        using var stream = file.OpenRead();
                        var archive = JsonSerializer.Deserialize<FinishedRun>(stream);
                        if (archive?.Snapshot?.RunId != id || archive.Outcome is not ("Victory" or "Defeat" or "Abandoned"))
                            continue;
                        _ = Ledger.Restore(archive.Snapshot);
                        results.Add(archive);
                    }
                    catch (Exception ex) { Tracker.Log("Skipping unreadable run report " + id + ": " + ex.Message); }
                }
            }
        }
        catch (Exception ex) { Tracker.Log("Cannot list run reports: " + ex.Message); }
        return results.OrderByDescending(r => r.FinishedUtc).ToArray();
    }
}
