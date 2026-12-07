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
            loadFailed = true;
            PluginLog.Warning($"HistoryStore: load failed; history saves disabled to preserve the file ({ex.Message}).");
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
