using System;
using System.Collections.Generic;
using System.IO;

namespace ECommons.DalamudServices
{
    internal static class Svc { public static FakePlugin PluginInterface = new(); }
    internal sealed class FakePlugin
    {
        public FileInfo ConfigFile = null!;
        public DirectoryInfo ConfigDirectory = null!;
        public Func<object?> Read = () => null;
        public object? GetPluginConfig() => Read();
    }
}
namespace ECommons.IPC
{
    internal static class ECommonsIPC { public static class Lifestream { public static bool Available => false; } }
}
namespace HuntAlerts
{
    internal enum ScopeMode { CurrentDatacenterOnly }
    internal sealed class Configuration
    {
        public int Version = 4;
        public HashSet<string> EnabledSRankDatacenters = [], EnabledSRankWorlds = [], EnabledTrainGroups = [], EnabledSRankGroups = [], EnabledDatacenters = [], EnabledWorlds = [];
        public ScopeMode SRankScope;
        public int SRankSoundEffect, SoundEffect;
        public bool LifestreamIntegration;
        public int LastSeenChangelogVersion;
        public void Save() => File.WriteAllText(ECommons.DalamudServices.Svc.PluginInterface.ConfigFile.FullName, "saved");
    }
    internal static class Changelog { public const int Revision = 1; }
    internal static class HuntGroups { public static readonly string[] All = []; }
}
namespace HuntAlerts.Helpers
{
    internal sealed class HuntTrainMessage { }
    internal static class WorldData
    {
        internal sealed record DataCenter(string Name, string[] Worlds);
        public static readonly DataCenter[] DatacentersInOrder = [];
    }
}
