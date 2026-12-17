using System;
using System.IO;
using System.Text.Json;

namespace RelicLedger.Core;

public static class LedgerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Writes beside the destination and renames only after the complete JSON is flushed.</summary>
    public static void Save(string path, Ledger ledger)
        => SaveSnapshot(path, ledger.Snapshot());

    internal static void SaveSnapshot(string path, LedgerSnapshot snapshot)
        => Write(path, snapshot);

    internal static void Write<T>(string path, T snapshot)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, snapshot, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static Ledger? Load(string path)
    {
        if (!File.Exists(path)) return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        var snapshot = JsonSerializer.Deserialize<LedgerSnapshot>(stream, JsonOptions)
            ?? throw new InvalidDataException("Empty Relic Ledger snapshot.");
        return Ledger.Restore(snapshot);
    }
}
