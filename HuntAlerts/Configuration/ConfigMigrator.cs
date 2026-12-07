using System;
using System.IO;
using ECommons.DalamudServices;
using ECommons.IPC;
using ECommons.Logging;
using HuntAlerts.Helpers;

namespace HuntAlerts
{
    internal static class ConfigMigrator
    {
        public static Configuration LoadOrMigrate()
        {
            try
            {
                // A missing file is the only safe reason to create defaults. A null result with an
                // existing file may mean the host could not deserialize it.
                var configPath = Svc.PluginInterface.ConfigFile.FullName;
                bool exists;
                try { File.GetAttributes(configPath); exists = true; }
                catch (FileNotFoundException) { exists = false; }
                catch (DirectoryNotFoundException) { exists = false; }
                if (!exists)
                {
                    var fresh = new Configuration();
                    ApplyDefaults(fresh);
                    fresh.Save();
                    return fresh;
                }

                var existing = Svc.PluginInterface.GetPluginConfig() as Configuration
                    ?? throw new InvalidDataException("Existing HuntAlerts configuration could not be read.");
                if (existing.Version == 4) return existing;
                if (existing.Version == 2) MigrateV2ToV3(existing);
                if (existing.Version == 3)
                {
                    // Preserve the original migration source before the host's config save.
                    File.Copy(configPath, configPath + ".pre-migration." + Guid.NewGuid().ToString("N") + ".bak", overwrite: false);
                    MigrateV3ToV4(existing);
                    existing.Save();
                    return existing;
                }
                throw new InvalidDataException($"Unsupported HuntAlerts configuration version {existing.Version}.");
            }
            catch (Exception ex)
            {
                PluginLog.Warning($"HuntAlerts: config load or migration failed; settings and history preserved ({ex.Message}).");
                throw;
            }
        }

        private static void MigrateV2ToV3(Configuration c)
        {
            c.EnabledSRankDatacenters ??= [];
            c.EnabledSRankWorlds      ??= [];

            foreach (var dc in WorldData.DatacentersInOrder)
            {
                c.EnabledSRankDatacenters.Add(dc.Name);
                foreach (var w in dc.Worlds) c.EnabledSRankWorlds.Add(w);
            }

            c.SRankScope = ScopeMode.CurrentDatacenterOnly;
            c.Version    = 3;
            PluginLog.Information("HuntAlerts: migrated config v2 → v3 (S Rank world/DC selection added; train and general settings preserved).");
        }

        private static void MigrateV3ToV4(Configuration c)
        {
            c.SRankSoundEffect = c.SoundEffect;
            c.Version = 4;
            PluginLog.Information("HuntAlerts: migrated config v3 → v4 (per-type sound effects).");
        }

        private static void ApplyDefaults(Configuration c)
        {
            foreach (var g in HuntGroups.All)
            {
                c.EnabledTrainGroups.Add(g);
                c.EnabledSRankGroups.Add(g);
            }

            foreach (var dc in WorldData.DatacentersInOrder)
            {
                c.EnabledDatacenters.Add(dc.Name);
                c.EnabledSRankDatacenters.Add(dc.Name);
                foreach (var w in dc.Worlds)
                {
                    c.EnabledWorlds.Add(w);
                    c.EnabledSRankWorlds.Add(w);
                }
            }

            if (ECommonsIPC.Lifestream.Available)
                c.LifestreamIntegration = true;

            c.LastSeenChangelogVersion = Changelog.Revision;
        }

    }
}
