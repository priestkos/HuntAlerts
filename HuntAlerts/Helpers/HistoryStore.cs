using System;
using System.IO;
using ECommons.DalamudServices;
using ECommons.Logging;
using Newtonsoft.Json;

namespace HuntAlerts.Helpers;

internal sealed class PersistedCache
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public int Capacity { get; set; }
    public int CommandCount { get; set; }

    public int ClearedAtCount { get; set; }
    public HuntTrainMessage?[] Slots { get; set; } = Array.Empty<HuntTrainMessage?>();
}

internal static class HistoryStore
{
    private const string FileName = "HuntAlerts.History.json";
    private static bool loadFailed;

    private static string FilePath =>
        Path.Combine(Svc.PluginInterface.ConfigDirectory.FullName, FileName);

    public static PersistedCache? TryLoad()
    {
        try
        {
            var json = File.ReadAllText(FilePath);
            var doc  = JsonConvert.DeserializeObject<PersistedCache>(json);
            if (doc == null || doc.Slots == null) throw new InvalidDataException("Invalid history data.");
            if (doc.Version != PersistedCache.CurrentVersion)
                throw new InvalidDataException($"Unsupported history version {doc.Version}.");
            return doc;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception ex)
        {
            // Unreadable or another version: keep the file under a new name and start a fresh history.
            // If it cannot even be moved, stop saving this session so it is never overwritten.
            var aside = $"{FilePath}.bad-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}";
            try
            {
                File.Move(FilePath, aside);
                PluginLog.Warning($"HistoryStore: could not load history ({ex.Message}); kept it as {Path.GetFileName(aside)} and started a new one.");
            }
            catch (Exception moveEx)
            {
                loadFailed = true;
                PluginLog.Warning($"HistoryStore: could not load history ({ex.Message}) or set it aside ({moveEx.Message}); history saves are off until restart.");
            }
            return null;
        }
    }

    public static void Save(int capacity, int commandCount, int clearedAtCount, HuntTrainMessage?[] slots)
    {
        if (loadFailed) return;
        try
        {
            Svc.PluginInterface.ConfigDirectory.Create();
            var doc  = new PersistedCache { Capacity = capacity, CommandCount = commandCount, ClearedAtCount = clearedAtCount, Slots = slots };
            var json = JsonConvert.SerializeObject(doc, Formatting.None);
            AtomicHistory.Write(FilePath, stream =>
            {
                using var writer = new StreamWriter(stream, leaveOpen: true);
                writer.Write(json);
            });
        }
        catch (Exception ex)
        {
            PluginLog.Warning($"HistoryStore: save failed ({ex.Message}).");
        }
    }
}
