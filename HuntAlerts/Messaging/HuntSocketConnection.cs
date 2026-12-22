using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.Logging;
using ECommons.Schedulers;
using FFXIVClientStructs.FFXIV.Client.UI;
using HuntAlerts.Helpers;
using HuntAlerts.Services;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using SocketIOClient;

namespace HuntAlerts.Messaging;

public sealed class HuntSocketConnection : IDisposable
{
    public const string DefaultServerUri = "wss://huntalerts.pro:24845";

    public static readonly bool ConnectionEnabled = true;

    public enum ConnectionState { Unknown, Connecting, Connected, Disconnected, Reconnecting, Error, Disabled }

    private SocketIOClient.SocketIO? socket;
    private CancellationTokenSource? cancellationTokenSource;
    private readonly ConcurrentDictionary<(string Kind, string World), DateTime> recentMessagesCache = [];
    private readonly FeedGate feedGate = new();
    private readonly FeedGate bozjaGate = new(); // its own, so a Bozja flood can't use up the hunt feed's slots

    public ConnectionState SocketState { get; private set; } = ConnectionState.Unknown;
    public DateTime? LastStateChangeUtc { get; private set; }
    public int ReconnectAttemptCount { get; private set; }
    public string? LastConnectionError { get; private set; }

    public record ConnectionLogEntry(DateTime TimestampUtc, string Level, string Message);

    private readonly List<ConnectionLogEntry> connectionLog = [];
    // Written from socket threads, read from Draw: hand the UI a snapshot.
    public IReadOnlyList<ConnectionLogEntry> ConnectionLog { get { lock (connectionLog) return connectionLog.ToArray(); } }

    public string ServerUri { get; }

    public HuntSocketConnection(string? serverUri = null)
    {
        ServerUri = serverUri ?? DefaultServerUri;
        Connect();
    }

    private void SetSocketState(ConnectionState s)
    {
        SocketState = s;
        LastStateChangeUtc = DateTime.UtcNow;
    }

    private void LogConnection(string level, string message)
    {
        lock (connectionLog)
        {
            connectionLog.Add(new ConnectionLogEntry(DateTime.UtcNow, level, message));
            while (connectionLog.Count > 50) connectionLog.RemoveAt(0);
        }
    }

    private void Connect()
    {
        if (!ConnectionEnabled)
        {
            SetSocketState(ConnectionState.Disabled);
            LogConnection("INFO", "Server connection disabled in this build.");
            PluginLog.Information("HuntAlerts: server connection disabled (ConnectionEnabled = false).");
            return;
        }

        cancellationTokenSource = new CancellationTokenSource();
        socket = new SocketIOClient.SocketIO(ServerUri, new SocketIOOptions
        {
            Reconnection = true,
            ReconnectionAttempts = int.MaxValue,
            ReconnectionDelay = 1000,
            ReconnectionDelayMax = 300000,
            RandomizationFactor = 0.5,
            Transport = SocketIOClient.Transport.TransportProtocol.WebSocket,
        });

        socket.ClientWebSocketProvider = () => new BoundedWebSocket(new SocketIOClient.Transport.WebSockets.DefaultClientWebSocket());

        socket.OnConnected += (_, _) =>
        {
            SetSocketState(ConnectionState.Connected);
            ReconnectAttemptCount = 0;
            LogConnection("OK", "Connected.");
            PluginLog.Information("Connected to SocketIO.");
        };
        socket.OnDisconnected += (_, reason) =>
        {
            SetSocketState(ConnectionState.Disconnected);
            LogConnection("WARN", $"Disconnected: {reason}");
            PluginLog.Information($"Disconnected from SocketIO: {reason}");
        };
        socket.OnReconnectAttempt += (_, e) =>
        {
            SetSocketState(ConnectionState.Reconnecting);
            ReconnectAttemptCount = e;
            LogConnection("INFO", $"Reconnecting (attempt {e})...");
            PluginLog.Information($"Reconnecting... Attempt: {e}");
        };
        socket.OnReconnectError += (_, e) =>
        {
            LastConnectionError = e?.ToString();
            LogConnection("ERROR", $"Reconnect error: {e?.Message ?? e?.ToString()}");
            PluginLog.Warning($"Reconnection error: {e}");
        };

        socket.On("event", async response =>
        {
            var messageString = response.GetValue<string>();
            await ProcessMessage(messageString);
        });

        socket.On("bozja", response =>
        {
            if (!HuntAlerts.C.BozjaEnabled) return;
            try
            {
                ProcessBozjaMessage(response.GetValue<string>());
            }
            catch (Exception ex)
            {
                PluginLog.Warning("HuntAlerts: could not read bozja payload.");
                PluginLog.Verbose($"bozja: {ex}");
            }
        });

        SetSocketState(ConnectionState.Connecting);
        LogConnection("INFO", $"Connecting...");
        socket.ConnectAsync().ContinueWith(task =>
        {
            if (task.IsFaulted)
            {
                SetSocketState(ConnectionState.Error);
                LastConnectionError = task.Exception?.GetBaseException().Message;
                LogConnection("ERROR", $"Initial connect failed: {LastConnectionError}");
                PluginLog.Warning("SocketIO connection error");
                PluginLog.Verbose($"SocketIO connection error: {task.Exception}");
            }
        });
    }

    public async Task ReconnectAsync()
    {
        if (!ConnectionEnabled)
        {
            SetSocketState(ConnectionState.Disabled);
            LogConnection("INFO", "Reconnect ignored; server connection disabled in this build.");
            return;
        }

        LogConnection("INFO", "Manual reconnect requested.");
        SetSocketState(ConnectionState.Connecting);
        try
        {
            await socket!.DisconnectAsync();
        }
        catch (Exception ex)
        {
            LogConnection("WARN", $"Disconnect during reconnect raised: {ex.Message}");
        }
        try
        {
            await socket!.ConnectAsync();
        }
        catch (Exception ex)
        {
            SetSocketState(ConnectionState.Error);
            LastConnectionError = ex.Message;
            LogConnection("ERROR", $"Reconnect failed: {ex.Message}");
            PluginLog.Warning($"Manual reconnect failed: {ex}");
        }
    }

    public Task ProcessMessage(string messageString)
    {
        if (string.IsNullOrEmpty(messageString) || messageString.Length > 8192) return Task.CompletedTask;
        try
        {
            if (messageString.StartsWith("Alert:"))
            {
                var alertMessage = messageString["Alert:".Length..].Trim();
                var formatted = "HuntAlerts Admin Broadcast\n" + alertMessage;
                var message = new SeStringBuilder().AddUiForeground(16).AddText(formatted).AddUiForegroundOff().Build();
                // Socket thread: IChatGui's queue is not thread-safe, so print on the framework thread.
                feedGate.TrySchedule(messageString, () => _ = new TickScheduler(() => { try { PrintChat(message); } finally { feedGate.Complete(); } }));
                return Task.CompletedTask;
            }

            var huntMessage = JsonConvert.DeserializeObject<HuntMessage>(messageString);
            if (huntMessage == null || (huntMessage.Type != "new_hunt" && huntMessage.Type != "srank") ||
                string.IsNullOrWhiteSpace(huntMessage.Kind) || huntMessage.Kind.Length > 64 ||
                string.IsNullOrWhiteSpace(huntMessage.World) || huntMessage.World.Length > 64) return Task.CompletedTask;

            if (!Svc.ClientState.IsLoggedIn) return Task.CompletedTask;

            feedGate.TrySchedule(messageString, () => _ = new TickScheduler(() =>
            {
                try
                {
                    if (huntMessage.Type == "new_hunt")
                    {
                        huntMessage.LocationCoords = "";
                        HandleTrainEvent(huntMessage);
                    }
                    else if (huntMessage.Type == "srank")
                        HandleSRankEvent(huntMessage);
                }
                catch (Exception e)
                {
                    e.Log();
                }
                finally { feedGate.Complete(); }
            }));
        }
        catch (JsonException ex)
        {
            PluginLog.Warning("HuntAlerts: invalid JSON payload from server.");
            PluginLog.Verbose($"json: {ex}");
        }
        return Task.CompletedTask;
    }

    public sealed class BozjaRole
    {
        [JsonProperty("id")]    public string? Id { get; set; }
        [JsonProperty("label")] public string? Label { get; set; }
    }

    public sealed class BozjaMessage
    {
        [JsonProperty("type")]         public string? Type { get; set; }
        [JsonProperty("roles")]        public List<BozjaRole>? Roles { get; set; }
        [JsonProperty("label")]        public string? Label { get; set; }
        [JsonProperty("content")]      public string? Content { get; set; }
        [JsonProperty("author")]       public string? Author { get; set; }
        [JsonProperty("source")]       public string? Source { get; set; }
        [JsonProperty("posted_epoch")] public long Posted_Epoch { get; set; }
        [JsonProperty("messageId")]    public string? MessageId { get; set; }
        [JsonProperty("images")]       public List<string>? Images { get; set; }
    }

    public void ProcessBozjaMessage(string messageString)
    {
        if (string.IsNullOrEmpty(messageString) || messageString.Length > 8192) return;
        BozjaMessage? bm;
        try
        {
            bm = JsonConvert.DeserializeObject<BozjaMessage>(messageString);
        }
        catch (JsonException ex)
        {
            PluginLog.Warning("HuntAlerts: invalid bozja JSON payload from server.");
            PluginLog.Verbose($"json: {ex}");
            return;
        }
        if (bm == null) return;
        if (!Svc.ClientState.IsLoggedIn) return;

        CleanBozjaMessage(bm);
        BozjaFeed.Run(bozjaGate, messageString, run => _ = new TickScheduler(run), () => HandleBozjaEvent(bm), e => e.Log());
    }

    private static void CleanBozjaMessage(BozjaMessage bm)
    {
        bm.Label = BozjaFeed.Text(bm.Label, 200);
        bm.Content = BozjaFeed.Text(bm.Content, 4000);
        bm.Author = BozjaFeed.Text(bm.Author, 100);
        bm.Source = BozjaFeed.Text(bm.Source, 200);
        bm.MessageId = BozjaFeed.Text(bm.MessageId, 64);
        bm.Roles = bm.Roles?.Where(r => r != null).Take(BozjaFeed.MaxRoles)
            .Select(r => new BozjaRole { Id = BozjaFeed.Text(r.Id, 64), Label = BozjaFeed.Text(r.Label, 100) }).ToList();
        bm.Images = BozjaFeed.Images(bm.Images);
    }

    private void HandleBozjaEvent(BozjaMessage bm)
    {
        var config = HuntAlerts.C;
        if (!config.BozjaEnabled) return;

        if (Service.Snooze.IsSnoozed)
        {
            PluginLog.Verbose($"Bozja suppressed: snoozed for {Math.Ceiling(Service.Snooze.SnoozeRemaining.TotalMinutes)}m more.");
            return;
        }
        var label = !string.IsNullOrWhiteSpace(bm.Label)
            ? bm.Label!
            : string.Join(", ", (bm.Roles ?? []).Select(r => r.Label ?? r.Id).Where(s => !string.IsNullOrEmpty(s)));
        if (string.IsNullOrWhiteSpace(label)) label = "Bozja";

        var content = HuntMessageFormatting.ReplaceTimestampsWithLocalTime(bm.Content ?? "");
        content = HuntMessageFormatting.RemoveDiscordEmojis(content).Trim();
        var postedLocal = bm.Posted_Epoch > 0 ? HuntMessageFormatting.ConvertTime(bm.Posted_Epoch) : "";

        PluginLog.Verbose($"Bozja alert: {label} msg={bm.MessageId}");

        var ht = new HuntTrainMessage(content, "bozja", label, bm.Source ?? "",
            "", "", "", postedLocal, bm.Posted_Epoch, "", 0, "", 1, false, false,
            bm.Author ?? "", messageId: bm.MessageId ?? "")
        {
            Images = bm.Images,
        };
        var link = Service.MessageCacheManager.AddMessage(ht);

        Service.IPCManager.OnBozjaMessageReceived(new BozjaAlertMessage(
            label,
            (bm.Roles ?? []).Select(r => r.Id ?? "").Where(s => s.Length > 0).ToList(),
            content, bm.Source ?? "", bm.Author ?? "", bm.Posted_Epoch,
            bm.Images ?? [], bm.MessageId ?? ""));

        if (Utilities.HideAlertsNow)
        {
            PluginLog.Verbose("Bozja alert hidden: in duty.");
            return;
        }

        Service.ToastWindow.ShowBozja(ht);

        if (config.ChatAlertsEnabled)
        {
            var b = new SeStringBuilder();
            if (config.BozjaTextColor != 0) b.AddUiForeground((ushort)config.BozjaTextColor);
            b.Add(link);
            b.AddText($"[Bozja] {label} (Click for message)");
            if (!string.IsNullOrEmpty(content)) b.AddText("\n" + content);
            b.Add(RawPayload.LinkTerminator);
            if (config.BozjaTextColor != 0) b.AddUiForegroundOff();
            PrintChat(b.Build());
        }

        if (!Utilities.MuteAlertSoundNow && config.BozjaSoundEffect != 0)
            UIGlobals.PlayChatSoundEffect((uint)config.BozjaSoundEffect);
    }

    public void SimulateHuntMessage(HuntMessage hm)
    {
        _ = new TickScheduler(() =>
        {
            try
            {
                if (hm.Type == "new_hunt") HandleTrainEvent(hm);
                else if (hm.Type == "srank") HandleSRankEvent(hm);
            }
            catch (Exception e)
            {
                e.Log();
            }
        });
    }

    private void HandleTrainEvent(HuntMessage hm)
    {
        var config = HuntAlerts.C;

        PluginLog.Verbose($"New train: Kind={hm.Kind} World={hm.World}");

        if (Service.Snooze.IsSnoozed)
        {
            PluginLog.Verbose($"Train suppressed: snoozed for {Math.Ceiling(Service.Snooze.SnoozeRemaining.TotalMinutes)}m more.");
            return;
        }

        if (!HuntAlertFilter.IsTrainGroupEnabled(config, hm.Kind))
        {
            PluginLog.Verbose($"Train kind '{hm.Kind}' not enabled.");
            return;
        }
        if (!WorldData.TryGetWorld(hm.World, out var canonicalWorld)) return;
        hm.World = canonicalWorld.Name;
        foreach (var old in recentMessagesCache)
            if (DateTime.UtcNow - old.Value >= TimeSpan.FromMinutes(2)) recentMessagesCache.TryRemove(old.Key, out _);
        var dedupeKey = (hm.Kind, hm.World);
        if (config.SuppressDuplicates &&
            recentMessagesCache.TryGetValue(dedupeKey, out var last) &&
            DateTime.UtcNow - last < TimeSpan.FromMinutes(2))
        {
            PluginLog.Verbose("Train suppressed by dedup window.");
            return;
        }
        if (config.SuppressDuplicates && recentMessagesCache.Count < 1024) recentMessagesCache[dedupeKey] = DateTime.UtcNow;

        var playerCtx = SnapshotPlayer();
        var huntDc = HuntAlertFilter.DatacenterOf(hm.World);

        switch (config.Scope)
        {
            case ScopeMode.AllConfigured:
                if (huntDc == null || !HuntAlertFilter.IsDataCenterEnabled(config, huntDc))
                {
                    PluginLog.Verbose($"Train DC '{huntDc}' not enabled.");
                    return;
                }
                if (!HuntAlertFilter.IsWorldEnabled(config, hm.World))
                {
                    PluginLog.Verbose($"Train world '{hm.World}' not enabled.");
                    return;
                }
                break;
            case ScopeMode.CurrentDatacenterOnly:
                if (playerCtx.CurrentDatacenter == null || playerCtx.CurrentDatacenterName != huntDc)
                {
                    PluginLog.Verbose("Train not on player's current DC.");
                    return;
                }
                break;
            case ScopeMode.CurrentRegionOnly:
            {
                var playerRegion = HuntAlertFilter.RegionOf(playerCtx.CurrentWorldName);
                if (playerRegion == WorldData.RegionId.Unknown || playerRegion != HuntAlertFilter.RegionOf(hm.World))
                {
                    PluginLog.Verbose("Train not in player's current region.");
                    return;
                }
                break;
            }
            case ScopeMode.CurrentWorldOnly:
                if (playerCtx.CurrentWorldName != hm.World)
                {
                    PluginLog.Verbose("Train not on player's current world.");
                    return;
                }
                break;
            case ScopeMode.HomeWorldOnly:
                if (playerCtx.HomeWorldName != hm.World)
                {
                    PluginLog.Verbose("Train not on player's home world.");
                    return;
                }
                break;
        }

        var content = HuntMessageFormatting.ReplaceTimestampsWithLocalTime(hm.Content ?? "");
        content = HuntMessageFormatting.RemoveDiscordEmojis(content);

        var aetheryteName = HuntMessageParsing.StripLocalized(hm.AetheryteName);
        uint aetheryteId = 0;
        uint startTerritoryTypeId = 0;
        Vector2 mapLocationCoords = new();
        var startZone = HuntMessageParsing.StripLocalized(hm.LocationName ?? "");

        if (!string.IsNullOrEmpty(aetheryteName) && aetheryteName != "invalid")
        {
            var anywhere = MapManager.LookupAetheryteByNameExcel(aetheryteName);
            if (anywhere is not null)
            {
                aetheryteId = anywhere.Value.RowId;
                aetheryteName = anywhere.Value.PlaceName.Value.Name.ExtractText();
                startZone = anywhere.Value.Territory.Value.PlaceName.Value.Name.ExtractText();
                startTerritoryTypeId = anywhere.Value.Territory.RowId;
                var (id, x, y) = MapManager.GetAetheryteTerritoryCoords(aetheryteId);
                if (id != 0 && x != 0 && y != 0)
                {
                    x += Random.Shared.NextSingle() * (0.1f - -0.1f) + -0.1f;
                    y += Random.Shared.NextSingle() * (0.1f - -0.1f) + -0.1f;
                    mapLocationCoords = new Vector2((float)x, (float)y);

                }
            }
        }


        if (string.IsNullOrEmpty(aetheryteName) || aetheryteName == "invalid") aetheryteName = "Unknown";

        var lifestreamHooked = config.LifestreamIntegration && IsLifestreamLoaded();
        var openMapOnArrival = config.OpenMapOnArrival;
        var postedLocal = HuntMessageFormatting.ConvertTime(hm.Posted_Epoch);
        var huntRegion = huntDc != null && WorldData.TryGetWorld(hm.World, out var hwInfo) ? WorldData.RegionLabel(hwInfo.Region) : "";
        var currentRegion = playerCtx.CurrentRegionName;

        var formattedDetail =
            $"Kind: Hunt Train{Environment.NewLine}Hunt: {hm.Kind}{Environment.NewLine}" +
            $"Start Zone: {startZone}{Environment.NewLine}Aetheryte: {aetheryteName}{Environment.NewLine}" +
            $"World: {hm.World}{Environment.NewLine}Posted: {postedLocal}{Environment.NewLine}{Environment.NewLine}" +
            content;

        var huntWorldId = TryGetWorld(hm.World, out var huntWorld) ? huntWorld.RowId : 0u;
        var huntRegionRowId = huntWorld.DataCenter.ValueNullable?.Region.RowId ?? 0u;
        var currentRegionRowId = playerCtx.CurrentRegion?.RowId ?? 0u;

        var htMessage = new HuntTrainMessage(
            formattedDetail, hm.Type, hm.Kind, hm.World,
            playerCtx.CurrentWorldName, currentRegion, huntRegion,
            postedLocal, hm.Posted_Epoch, aetheryteName, aetheryteId, startZone, instance: 1,
            openMapOnArrival, lifestreamHooked,
            currentRegionRowId: currentRegionRowId, huntRegionRowId: huntRegionRowId,
            startTerritoryTypeId: startTerritoryTypeId,
            mapLocation: mapLocationCoords, messageId: hm.MessageId ?? "");
        var typedAlert = new HuntAlertMessage(
            formattedDetail,
            hm.Type ?? "",
            hm.Kind ?? "",
            huntWorldId,
            playerCtx.CurrentWorld?.RowId ?? 0,
            currentRegionRowId,
            huntRegionRowId,
            DateTimeOffset.FromUnixTimeSeconds(hm.Posted_Epoch),
            hm.Posted_Epoch,
            aetheryteId,
            startTerritoryTypeId,
            1,
            mapLocationCoords,
            0,
            hm.MessageId ?? "");

        var link = Service.MessageCacheManager.AddMessage(htMessage);
        Service.IPCManager.OnHuntTrainMessageReceived(htMessage);
        Service.IPCManager.OnHuntAlertMessageReceived(typedAlert);

        if (Utilities.HideAlertsNow)
        {
            PluginLog.Verbose("Train alert hidden: in duty.");
            return;
        }

        Service.ToastWindow.Show(htMessage);

        if (config.ChatAlertsEnabled)
        {
            var dcName = HuntAlertFilter.DatacenterOf(hm.World);
            var dcPart = config.ShowDatacenterInNotification && !string.IsNullOrEmpty(dcName) ? $", {dcName}" : "";
            PrintChat(BuildLinkedLine(link, $"{hm.Kind} train starting on {hm.World}{dcPart}! (Click for info)", config.TextColor));
        }

        if (!Utilities.MuteAlertSoundNow)
        {
            if (config.UseCustomTrainSound && Sounds.Train.Exists)
                Sounds.Train.Play(config.CustomTrainSoundVolume);
            else if (config.SoundEffect != 0)
                UIGlobals.PlayChatSoundEffect((uint)config.SoundEffect);
        }
    }

    private void HandleSRankEvent(HuntMessage hm)
    {
        var config = HuntAlerts.C;

        if (Service.Snooze.IsSnoozed)
        {
            PluginLog.Verbose($"S Rank suppressed: snoozed for {Math.Ceiling(Service.Snooze.SnoozeRemaining.TotalMinutes)}m more.");
            return;
        }

        if (!config.SRankEnabled)
        {
            PluginLog.Verbose("S Rank disabled globally.");
            return;
        }

        if (!HuntAlertFilter.IsSRankGroupEnabled(config, hm.Kind))
        {
            PluginLog.Verbose($"S Rank kind '{hm.Kind}' not enabled.");
            return;
        }

        var playerCtx = SnapshotPlayer();
        var huntDc = HuntAlertFilter.DatacenterOf(hm.World);

        switch (config.SRankScope)
        {
            case ScopeMode.AllConfigured:
                if (huntDc == null || !HuntAlertFilter.IsSRankDataCenterEnabled(config, huntDc))
                {
                    PluginLog.Verbose($"S Rank DC '{huntDc}' not enabled.");
                    return;
                }
                if (!HuntAlertFilter.IsSRankWorldEnabled(config, hm.World))
                {
                    PluginLog.Verbose($"S Rank world '{hm.World}' not enabled.");
                    return;
                }
                break;
            case ScopeMode.CurrentDatacenterOnly:
                if (playerCtx.CurrentDatacenter == null || playerCtx.CurrentDatacenterName != huntDc)
                {
                    PluginLog.Verbose("S Rank not on player's current DC.");
                    return;
                }
                break;
            case ScopeMode.CurrentRegionOnly:
            {
                var playerRegion = HuntAlertFilter.RegionOf(playerCtx.CurrentWorldName);
                if (playerRegion == WorldData.RegionId.Unknown || playerRegion != HuntAlertFilter.RegionOf(hm.World))
                {
                    PluginLog.Verbose("S Rank not in player's current region.");
                    return;
                }
                break;
            }
            case ScopeMode.CurrentWorldOnly:
                if (playerCtx.CurrentWorldName != hm.World)
                {
                    PluginLog.Verbose("S Rank not on player's current world.");
                    return;
                }
                break;
            case ScopeMode.HomeWorldOnly:
                if (playerCtx.HomeWorldName != hm.World)
                {
                    PluginLog.Verbose("S Rank not on player's home world.");
                    return;
                }
                break;
        }

        var creatureName = HuntMessageParsing.StripLocalized(hm.CreatureName ?? "");
        var locationName = HuntMessageParsing.StripLocalized(hm.LocationName ?? "");
        var aetheryteName = HuntMessageParsing.StripLocalized(hm.AetheryteName ?? "");
        var instance = hm.Instance < 1 ? 1 : hm.Instance;
        var deathTime = hm.DeathTime;
        var postedLocal = HuntMessageFormatting.ConvertTime(hm.Posted_Epoch);

        var huntRegion = WorldData.TryGetWorld(hm.World, out var hwInfo) ? WorldData.RegionLabel(hwInfo.Region) : "";
        var currentRegion = playerCtx.CurrentRegionName;
        var lifestreamHooked = config.LifestreamIntegration && IsLifestreamLoaded();
        var openMapOnArrival = config.OpenMapOnArrival;

        uint aetheryteId = 0;
        uint startTerritoryTypeId = 0;
        Vector2 mapLocationCoords = new();
        string startLocation = aetheryteName;
        var (mx, my) = HuntMessageParsing.ExtractCoordinates(hm.LocationCoords ?? "");
        if (mx is not null && my is not null)
            mapLocationCoords.X = mx ?? 0;
            mapLocationCoords.Y = my ?? 0;

        if (deathTime == 0)
        {
            if (TryGetOpenWorldTerritory(locationName, out var tt))
            {
                startTerritoryTypeId = tt;
                if (string.IsNullOrEmpty(startLocation) || startLocation == "invalid")
                {
                    var (id, name) = MapManager.GetZonePrimaryAetheryte(tt);
                    aetheryteId = id;
                    startLocation = name;
                }
                else
                {
                    var match = MapManager.LookupAetheryteByName(tt, startLocation);
                    if (match is not null)
                    {
                        aetheryteId = match.Value.RowId;
                    }
                    else if (MapManager.LookupAetheryteByNameAnywhere(startLocation) is { } global)
                    {
                        aetheryteId = global.RowId;
                        startLocation = global.Name;
                        if (!string.IsNullOrEmpty(global.ZoneName)) locationName = global.ZoneName;
                    }
                    else
                    {
                        var (id, name) = MapManager.GetZonePrimaryAetheryte(tt);
                        aetheryteId = id;
                        startLocation = name;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(startLocation) && startLocation != "invalid")
            {
                var anywhere = MapManager.LookupAetheryteByNameAnywhere(startLocation);
                if (anywhere is not null)
                {
                    aetheryteId = anywhere.Value.RowId;
                    startLocation = anywhere.Value.Name;
                    if (!string.IsNullOrEmpty(anywhere.Value.ZoneName))
                        locationName = anywhere.Value.ZoneName;
                }
            }
        }

        if (string.IsNullOrEmpty(startLocation) || startLocation == "invalid") startLocation = "Unknown";
        if (string.IsNullOrEmpty(aetheryteName) || aetheryteName == "invalid") aetheryteName = "Unknown";

        if (deathTime == 0)
        {
            var detail =
                $"Type: S Rank{Environment.NewLine}Hunt: {hm.Kind}{Environment.NewLine}" +
                $"World: {hm.World}{Environment.NewLine}Start Zone: {locationName}{Environment.NewLine}" +
                $"Instance: {instance}{Environment.NewLine}Aetheryte: {startLocation}{Environment.NewLine}" +
                $"Posted: {postedLocal}{Environment.NewLine}Creature: {creatureName}{Environment.NewLine}{Environment.NewLine}" +
                $"Location: {locationName} ({mapLocationCoords.X}, {mapLocationCoords.Y}){Environment.NewLine}Aetheryte: {aetheryteName}";

            var huntWorldId = TryGetWorld(hm.World, out var huntWorld) ? huntWorld.RowId : 0u;
            var huntRegionRowId = huntWorld.DataCenter.ValueNullable?.Region.RowId ?? 0u;
            var currentRegionRowId = playerCtx.CurrentRegion?.RowId ?? 0u;

            var htMessage = new HuntTrainMessage(
                detail, hm.Type, hm.Kind, hm.World,
                playerCtx.CurrentWorldName ?? "", currentRegion, huntRegion,
                postedLocal, hm.Posted_Epoch, startLocation, aetheryteId, locationName, instance,
                openMapOnArrival, lifestreamHooked, creatureName,
                currentRegionRowId: currentRegionRowId, huntRegionRowId: huntRegionRowId,
                startTerritoryTypeId: startTerritoryTypeId,
                mapLocation: mapLocationCoords, messageId: hm.MessageId ?? "");

            var typedAlert = new HuntAlertMessage(
                detail,
                hm.Type ?? "",
                hm.Kind ?? "",
                huntWorldId,
                playerCtx.CurrentWorld?.RowId ?? 0,
                currentRegionRowId,
                huntRegionRowId,
                DateTimeOffset.FromUnixTimeSeconds(hm.Posted_Epoch),
                hm.Posted_Epoch,
                aetheryteId,
                startTerritoryTypeId,
                instance,
                mapLocationCoords,
                Svc.Data.GetExcelSheet<BNpcName>(ClientLanguage.English).FirstOrNull(r => r.Singular.ExtractText().Equals(creatureName.Trim(), StringComparison.OrdinalIgnoreCase))?.RowId,
                hm.MessageId ?? "");

            var link = Service.MessageCacheManager.AddMessage(htMessage);
            Service.IPCManager.OnHuntTrainMessageReceived(htMessage);
            Service.IPCManager.OnHuntAlertMessageReceived(typedAlert);

            // Recorded to history + IPC above; withhold the intrusive alert while
            // in instanced content (still visible in Recent Hunts afterwards).
            if (Utilities.HideAlertsNow)
            {
                PluginLog.Verbose("S Rank alert hidden: in duty.");
                return;
            }

            Service.ToastWindow.Show(htMessage);

            var dcName = HuntAlertFilter.DatacenterOf(hm.World);
            var dcPart = config.ShowDatacenterInNotification && !string.IsNullOrEmpty(dcName) ? $", {dcName}" : "";
            var label = instance > 1
                ? $"{hm.Kind} S Rank {creatureName} (i{instance}) spawned on {hm.World}{dcPart}! (Click for info)"
                : $"{hm.Kind} S Rank {creatureName} spawned on {hm.World}{dcPart}! (Click for info)";

            if (config.ChatAlertsEnabled)
                PrintChat(BuildLinkedLine(link, label, config.SRankTextColor));

            if (!Utilities.MuteAlertSoundNow)
            {
                if (config.UseCustomSRankSound && Sounds.SRank.Exists)
                    Sounds.SRank.Play(config.CustomSRankSoundVolume);
                else if (config.SRankSoundEffect != 0)
                    UIGlobals.PlayChatSoundEffect((uint)config.SRankSoundEffect);
            }
        }
        else
        {
            var deathWorldId = TryGetWorld(hm.World, out var deathWorld) ? deathWorld.RowId : 0u;
            var deathCreatureId = Svc.Data.GetExcelSheet<BNpcName>(ClientLanguage.English)
                .FirstOrNull(r => r.Singular.ExtractText().Equals(creatureName.Trim(), StringComparison.OrdinalIgnoreCase))?.RowId;
            Service.IPCManager.OnDeath(new SRankDeathMessage(hm.World, deathWorldId, creatureName, deathCreatureId, instance, deathTime, hm.MessageId ?? ""));

            if (!config.SRankKillNotifications || !config.ChatAlertsEnabled)
            {
                PluginLog.Verbose("S Rank kill notification suppressed by setting.");
                return;
            }
            if (Utilities.HideAlertsNow)
            {
                PluginLog.Verbose("S Rank kill notification hidden: in duty.");
                return;
            }
            var label = $"{hm.Kind} S Rank {creatureName} on {hm.World} was killed at {HuntMessageFormatting.ConvertTime(deathTime)}.";
            var b = new SeStringBuilder();
            if (config.SRankKillTextColor != 0) b.AddUiForeground((ushort)config.SRankKillTextColor);
            b.AddText(label);
            if (config.SRankKillTextColor != 0) b.AddUiForegroundOff();
            PrintChat(b.Build());
        }
    }

    private readonly record struct PlayerContextSnapshot(World? CurrentWorld, World? HomeWorld)
    {
        public WorldDCGroupType? CurrentDatacenter => CurrentWorld?.DataCenter.ValueNullable;
        public WorldRegionGroup? CurrentRegion => CurrentDatacenter?.Region.ValueNullable;
        public string CurrentWorldName => CurrentWorld?.Name.ExtractText() ?? "";
        public string HomeWorldName => HomeWorld?.Name.ExtractText() ?? "";
        public string CurrentDatacenterName =>
            WorldData.TryGetWorld(CurrentWorldName, out var w) ? w.Datacenter : (CurrentDatacenter?.Name.ExtractText() ?? "");
        public string CurrentRegionName => CurrentRegion?.Name.ExtractText() ?? "";
    }

    private static PlayerContextSnapshot SnapshotPlayer()
    {
        if (!Svc.ClientState.IsLoggedIn || Svc.Objects.LocalPlayer == null)
            return new PlayerContextSnapshot(null, null);

        var cw = Svc.Objects.LocalPlayer.CurrentWorld.ValueNullable;
        var hw = Svc.Objects.LocalPlayer.HomeWorld.ValueNullable;
        var cdc = cw?.DataCenter.ValueNullable;
        var cr = cdc?.Region.ValueNullable;
        if (cw == null || hw == null || cdc == null || cr == null)
            return new PlayerContextSnapshot(null, null);

        return new PlayerContextSnapshot(cw, hw);
    }

    private static bool IsLifestreamLoaded() =>
        Svc.PluginInterface.InstalledPlugins.FirstOrDefault(p => p.InternalName == "Lifestream")?.IsLoaded == true;

    private static bool TryGetOpenWorldTerritory(string? zoneName, out uint territoryType)
    {
        territoryType = 0;
        if (string.IsNullOrEmpty(zoneName)) return false;
        var placeNameId = MapManager.ResolvePlaceNameId(zoneName);
        if (placeNameId != 0 && Svc.Data.GetExcelSheet<TerritoryType>().TryGetFirst(
                t => t.TerritoryIntendedUse.RowId == (uint)TerritoryIntendedUseEnum.Open_World
                  && t.PlaceName.RowId == placeNameId,
                out var match))
        {
            territoryType = match.RowId;
            return true;
        }
        PluginLog.Verbose($"TryGetOpenWorldTerritory: no open-world territory matched '{zoneName}' (placeNameId={placeNameId})");
        return false;
    }

    public static TerritoryType? GetOpenWorldTerritory(string? zoneName)
    {
        if (string.IsNullOrEmpty(zoneName)) return null;
        if (!Svc.Data.GetExcelSheet<TerritoryType>(Dalamud.Game.ClientLanguage.English).TryGetFirst(
                t => t.TerritoryIntendedUse.RowId == (uint)TerritoryIntendedUseEnum.Open_World
                  && (t.PlaceName.ValueNullable?.Name.ExtractText() ?? "").EqualsIgnoreCase(zoneName),
                out var match)) return match;
        return null;
    }

    private static bool TryGetWorld(string worldName, out World world)
    {
        world = default;
        if (string.IsNullOrWhiteSpace(worldName)) return false;
        return Svc.Data.GetExcelSheet<World>().TryGetFirst(w => w.IsPublic && w.Name.ExtractText().Equals(worldName, StringComparison.OrdinalIgnoreCase), out world);
    }

    private static SeString BuildLinkedLine(DalamudLinkPayload link, string text, int color)
    {
        var b = new SeStringBuilder();
        if (color != 0) b.AddUiForeground((ushort)color);
        b.Add(link).AddText(text).Add(RawPayload.LinkTerminator);
        if (color != 0) b.AddUiForegroundOff();
        return b.Build();
    }

    private void PrintChat(SeString message)
    {
        var config = HuntAlerts.C;
        if (config.UseDalamudChat)
            Svc.Chat.Print(new() { Message = message });
        else
            Svc.Chat.Print(new() { Message = message, Type = config.OutputChat });
    }

    public void Dispose()
    {
        try
        {
            cancellationTokenSource?.Cancel();
            cancellationTokenSource?.Dispose();
            // Disconnect before Dispose, bounded so unload can't hang on a dead server.
            socket?.DisconnectAsync().Wait(TimeSpan.FromSeconds(2));
            socket?.Dispose();
        }
        catch (Exception ex)
        {
            PluginLog.Error($"{ex}");
        }
    }
}
