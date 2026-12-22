using System.Text;
using HuntAlerts.Helpers;
using HuntAlerts.Messaging;

int pass = 0, fail = 0;
void Check(bool ok, string name)
{
    if (ok) pass++; else { fail++; Console.WriteLine($"FAIL: {name}"); }
}

// Pre-change RelayFormat.Apply, kept to prove the defaults are byte-identical.
static string OldApply(string? format, string fallback, string world, string zone, string coords, string loc, string inst, string type)
{
    if (string.IsNullOrWhiteSpace(format)) format = fallback;
    return format!.Replace("{world}", world).Replace("{zone}", zone).Replace("{coords}", coords)
        .Replace("{loc}", loc).Replace("{inst}", inst).Replace("{type}", type).Trim();
}

// 1. Blank / missing templates fall back to the old hardcoded output, across the input space.
string[] worlds = { "", "Gilgamesh", "Ultros" };
string[] zones = { "", "Il Mheg" };
string[] coordsSet = { "", "(12.30, 4.50)" };
string[] locs = { "", "<flag>", "Il Mheg (12.30, 4.50)" };
string[] insts = { "", " i2", " i3" };
string?[] blanks = { null, "", "   " };
foreach (var w in worlds) foreach (var z in zones) foreach (var c in coordsSet) foreach (var l in locs) foreach (var i in insts)
foreach (var (fallback, type) in new[] { (RelayFormat.DefaultTrain, "TRAIN"), (RelayFormat.DefaultSRank, "S Rank") })
{
    foreach (var b in blanks)
        Check(RelayFormat.Apply(b, fallback, w, z, c, l, i, type) == OldApply(b, fallback, w, z, c, l, i, type), $"blank default {w}|{l}|{i}");
    Check(RelayFormat.Apply(fallback, fallback, w, z, c, l, i, type) == OldApply(fallback, fallback, w, z, c, l, i, type), $"explicit default {w}|{l}|{i}");
}
Check(RelayFormat.Apply(null, RelayFormat.DefaultTrain, "Ultros", "", "", "<flag>", " i2", "TRAIN") == "Ultros TRAIN: <flag> i2", "train literal");
Check(RelayFormat.Apply("", RelayFormat.DefaultSRank, "Ultros", "", "", "Il Mheg (1.00, 2.00)", "", "S Rank") == "S Rank Ultros: Il Mheg (1.00, 2.00)", "srank literal");

// 2. Single-pass replacement: a value containing a token is not expanded again.
Check(RelayFormat.Apply("{world} {zone} {loc}", "", "W{zone}{loc}", "Z", "", "L", "", "") == "W{zone}{loc} Z L", "no re-expansion");
Check(RelayFormat.Apply("{type}/{coords}/{inst}/{unknown}", "", "", "", "(1, 2)", "", " i2", "TRAIN") == "TRAIN/(1, 2)/ i2/{unknown}", "all tokens + unknown kept");

// 3. UTF-8 byte-aware truncation.
int Bytes(string s) => Encoding.UTF8.GetByteCount(s);
Check(RelayFormat.TruncateUtf8("short", 500) == "short", "no-op under limit");
var ascii = new string('a', 600);
Check(RelayFormat.TruncateUtf8(ascii, 500).Length == 500, "ascii cut to 500");
var jp = new string('あ', 200); // 3 bytes each = 600 bytes, only 200 UTF-16 chars
var jpCut = RelayFormat.TruncateUtf8(jp, 500);
Check(Bytes(jpCut) == 498 && jpCut.Length == 166, "jp cut by bytes");
var emoji = "a" + string.Concat(Enumerable.Repeat("😀", 200)); // 1 + 4*200 bytes
var emojiCut = RelayFormat.TruncateUtf8(emoji, 500);
Check(Bytes(emojiCut) <= 500 && !char.IsHighSurrogate(emojiCut[^1]), "surrogate pair not split");
Check(Bytes(emojiCut) == 497, "emoji cut at last whole char");
for (var max = 0; max <= 20; max++)
{
    const string mixed = "aé😀あb😀";
    var s = RelayFormat.TruncateUtf8(mixed, max);
    Check(Bytes(s) <= max && mixed.StartsWith(s, StringComparison.Ordinal) && (s.Length == 0 || !char.IsHighSurrogate(s[^1])), $"mixed max={max}");
}

// 4. <t:N:R> and <t:N:x> with extreme values: no throw, bad tokens left unchanged.
string[] extremes =
{
    "99999999999999999999999", // overflows long
    long.MaxValue.ToString(),
    (DateTimeOffset.MaxValue.ToUnixTimeSeconds() + 1).ToString(),
};
foreach (var n in extremes)
{
    var r = $"x <t:{n}:R> y";
    Check(Run(() => HuntMessageFormatting.ReplaceTimestampsWithRelativeTime(r)) == r, $"relative unchanged {n}");
    foreach (var f in "tTdDfF")
    {
        var l = $"x <t:{n}:{f}> y";
        Check(Run(() => HuntMessageFormatting.ReplaceTimestampsWithLocalTime(l)) == l, $"local unchanged {n}:{f}");
    }
}
// In-range extremes still convert (and must not throw in a non-UTC local zone).
var maxOk = DateTimeOffset.MaxValue.ToUnixTimeSeconds().ToString();
Check(Run(() => HuntMessageFormatting.ReplaceTimestampsWithRelativeTime($"<t:{maxOk}:R>")).EndsWith("from now"), "max relative converts");
Check(!Run(() => HuntMessageFormatting.ReplaceTimestampsWithLocalTime($"<t:{maxOk}:t>")).Contains("<t"), "max local converts");
Check(Run(() => HuntMessageFormatting.ReplaceTimestampsWithRelativeTime("<t:0:R>")).EndsWith("ago"), "epoch 0 relative");
var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
Check(HuntMessageFormatting.ReplaceTimestampsWithRelativeTime($"a <t:{now - 120}:R> b") == "a 2 minutes ago b", "normal relative");
Check(Run(() => HuntMessageFormatting.ConvertTime(long.MaxValue)) == long.MaxValue.ToString(), "ConvertTime max out of range");
Check(Run(() => HuntMessageFormatting.ConvertTime(long.MinValue)) == long.MinValue.ToString(), "ConvertTime min out of range");
// Times follow the user's regional short-time setting ("t"), not a fixed en-US "hh:mm tt" (upstream f25cca6).
var epoch0Local = DateTimeOffset.FromUnixTimeSeconds(0).LocalDateTime;
Check(HuntMessageFormatting.ConvertTime(0) == epoch0Local.ToString("t"), "ConvertTime 0");
var savedCulture = System.Globalization.CultureInfo.CurrentCulture;
try
{
    var shortTimes = new HashSet<string>();
    foreach (var name in new[] { "en-US", "en-GB", "de-DE", "ja-JP" })
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(name);
        System.Globalization.CultureInfo.CurrentCulture = culture;
        var expected = epoch0Local.ToString("t", culture);
        shortTimes.Add(expected);
        Check(HuntMessageFormatting.ConvertTime(0) == expected, $"ConvertTime follows {name}");
        Check(HuntMessageFormatting.ReplaceTimestampsWithLocalTime("a <t:0:t> b") == $"a {expected} b", $"local timestamp follows {name}");
    }
    // Guards against a vacuous pass: 12-hour en-US must differ from 24-hour en-GB.
    Check(shortTimes.Count > 1, "short time differs across cultures");
}
finally
{
    System.Globalization.CultureInfo.CurrentCulture = savedCulture;
}

// 5. Coordinates from server text: exactly two map-range numbers (1-42) separated by a comma, spaces or a hyphen,
// in any surrounding text; a third number makes the pair ambiguous.
foreach (var (text, expected) in new (string, (float?, float?))[]
{
    ("(12.3, 4.5)", (12.3f, 4.5f)), ("12,4", (12f, 4f)), ("x 7.25 31.5 y", (7.25f, 31.5f)),
    ("21.1 - 9.9", (21.1f, 9.9f)), ("21.1-9.9", (21.1f, 9.9f)), ("Il Mheg ( 30.2 , 6.1 ) i2", (30.2f, 6.1f)),
    ("Instance 2 21.4, 18.2", (null, null)), ("1, 2, 3", (null, null)), ("1, 42", (1f, 42f)),
    ("0, 5", (null, null)), ("42.1, 5", (null, null)), ("-1, 2", (null, null)), ("3, -4", (null, null)),
    ("3, 4 junk", (3f, 4f)), ("3 4", (3f, 4f)), ("3 - 4", (3f, 4f)), ("3 ; 4", (null, null)),
    ("", (null, null)), ("12", (null, null)), ("no numbers here", (null, null)),
})
    Check(HuntMessageParsing.ExtractCoordinates(text) == expected, $"strict coords '{text}'");

// 6. StripLocalized: drop the bracketed localized suffix (ASCII or full-width), trim, null-safe.
Check(HuntMessageParsing.StripLocalized(null!) == "", "strip null");
Check(HuntMessageParsing.StripLocalized("") == "", "strip empty");
Check(HuntMessageParsing.StripLocalized("  Il Mheg  ") == "Il Mheg", "strip trims");
Check(HuntMessageParsing.StripLocalized("Il Mheg [イル・メグ]") == "Il Mheg", "strip ascii bracket");
Check(HuntMessageParsing.StripLocalized("イル・メグ［Il Mheg］") == "イル・メグ", "strip full-width bracket");

// 7. ArrowWaypoint: rejects territory 0 and the (0, 0) "no coords" sentinel; Clear drops it.
ArrowWaypoint.Clear();
ArrowWaypoint.Set(0, 10f, 10f, "t");
Check(!ArrowWaypoint.IsActive, "waypoint ignores territory 0");
ArrowWaypoint.Set(816, 0f, 0f, "t");
Check(!ArrowWaypoint.IsActive, "waypoint ignores (0,0)");
ArrowWaypoint.Set(816, 12.5f, 0f, "chat", null!, force: true);
Check(ArrowWaypoint.IsActive && ArrowWaypoint.TerritoryTypeId == 816 && ArrowWaypoint.MapX == 12.5f
      && ArrowWaypoint.WorldName == "" && ArrowWaypoint.Forced && ArrowWaypoint.Source == "chat", "waypoint set");
ArrowWaypoint.Set(817, 1f, 2f, "notification", "Ultros");
Check(ArrowWaypoint.TerritoryTypeId == 817 && !ArrowWaypoint.Forced && ArrowWaypoint.WorldName == "Ultros", "waypoint replaced");
ArrowWaypoint.Clear();
Check(!ArrowWaypoint.IsActive && !ArrowWaypoint.Forced, "waypoint cleared");

Check(!RegionGuard.SameRegion("", ""), "unknown worlds cannot teleport");
Check(!RegionGuard.SameRegion("??", "??"), "unsupported regions cannot teleport");
Check(RegionGuard.SameRegion("NA", "NA"), "same supported region allowed");
Check(!RegionGuard.SameRegion("NA", "EU"), "different regions rejected");

var historyDir = Path.Combine(Path.GetTempPath(), "huntalerts-test-" + Guid.NewGuid());
Directory.CreateDirectory(historyDir);
try
{
    var path = Path.Combine(historyDir, "history.json");
    File.WriteAllText(path, "original");
    try { AtomicHistory.Write(path, stream => { stream.WriteByte(42); throw new IOException("simulated disk failure"); }); }
    catch (IOException) { }
    Check(File.ReadAllText(path) == "original", "history failure preserves original bytes");
    AtomicHistory.Write(path, stream => stream.Write(Encoding.UTF8.GetBytes("replacement")));
    Check(File.ReadAllText(path) == "replacement", "history atomic replacement writes new content");
    ECommons.DalamudServices.Svc.PluginInterface.ConfigDirectory = new DirectoryInfo(historyDir);
    var storePath = Path.Combine(historyDir, "HuntAlerts.History.json");
    string[] SetAside() => Directory.GetFiles(historyDir, "HuntAlerts.History.json.bad-*").Order().ToArray();
    File.WriteAllText(storePath, "broken JSON");
    Check(HistoryStore.TryLoad() == null, "unreadable history loads as empty");
    Check(SetAside().Select(File.ReadAllText).SequenceEqual(["broken JSON"]), "unreadable history is set aside, not deleted");
    HistoryStore.Save(1, 0, 0, []);
    Check(File.Exists(storePath) && File.ReadAllText(storePath).Contains("\"Version\":2"), "history saving continues after an unreadable file");
    File.WriteAllText(storePath, "{\"Version\":999,\"Slots\":[]}");
    Check(HistoryStore.TryLoad() == null, "other history version loads as empty");
    Check(SetAside().Length == 2 && SetAside().Any(f => File.ReadAllText(f).Contains("999")), "other history version is set aside intact");
    HistoryStore.Save(1, 0, 0, []);
    Check(File.ReadAllText(storePath).Contains("\"Version\":2"), "history saving continues after a version change");
    // When the file cannot even be moved aside (here: locked), saving stays off so the file is never overwritten.
    var locked = "{\"Version\":1,\"Slots\":[]}";
    File.WriteAllText(storePath, locked);
    using (new FileStream(storePath, FileMode.Open, FileAccess.Read, FileShare.None)) { HistoryStore.TryLoad(); }
    HistoryStore.Save(1, 0, 0, []);
    Check(File.ReadAllText(storePath) == locked && SetAside().Length == 2, "history that cannot be set aside is preserved, saves stay off");
    Check(File.ReadAllText(path + ".bak") == "original", "history backup preserves previous content");
}
finally { Directory.Delete(historyDir, true); }

var configDir = Path.Combine(Path.GetTempPath(), "huntalerts-config-test-" + Guid.NewGuid());
Directory.CreateDirectory(configDir);
try
{
    var configPath = Path.Combine(configDir, "config.json");
    var historyPath = Path.Combine(configDir, "HuntAlerts.History.json");
    File.WriteAllText(configPath, "recoverable config");
    File.WriteAllText(historyPath, "recoverable history");
    ECommons.DalamudServices.Svc.PluginInterface.ConfigFile = new FileInfo(configPath);
    ECommons.DalamudServices.Svc.PluginInterface.ConfigDirectory = new DirectoryInfo(configDir);
    ECommons.DalamudServices.Svc.PluginInterface.Read = () => throw new IOException("failed read");
    try { HuntAlerts.ConfigMigrator.LoadOrMigrate(); } catch (IOException) { }
    Check(File.Exists(configPath) && File.ReadAllText(configPath) == "recoverable config", "config load failure preserves config");
    Check(File.Exists(historyPath) && File.ReadAllText(historyPath) == "recoverable history", "config load failure preserves history");
    ECommons.DalamudServices.Svc.PluginInterface.Read = () => null;
    try { HuntAlerts.ConfigMigrator.LoadOrMigrate(); } catch (InvalidDataException) { }
    Check(File.ReadAllText(configPath) == "recoverable config", "null config preserves existing file");
    ECommons.DalamudServices.Svc.PluginInterface.Read = () => new HuntAlerts.Configuration { Version = 1 };
    try { HuntAlerts.ConfigMigrator.LoadOrMigrate(); } catch (InvalidDataException) { }
    Check(File.ReadAllText(configPath) == "recoverable config", "unsupported version preserved");
    ECommons.DalamudServices.Svc.PluginInterface.Read = () => new HuntAlerts.Configuration { Version = 3 };
    HuntAlerts.ConfigMigrator.LoadOrMigrate();
    Check(File.ReadAllText(configPath) == "saved", "supported migration saved");
    Check(Directory.GetFiles(configDir, "config.json.pre-migration.*.bak").Select(File.ReadAllText).Single() == "recoverable config", "migration backup preserved");
}
finally { Directory.Delete(configDir, true); }

var wsSource = new FakeSocket { Count = 8192, End = false };
using (var bounded = new BoundedWebSocket(wsSource))
{
    bool rejected = false;
    try
    {
        for (int i = 0; i < 10; i++) await bounded.ReceiveAsync(8192, CancellationToken.None);
    }
    catch (IOException) { rejected = true; }
    Check(rejected, "fragmented oversized websocket message rejected before reassembly");
    Check(wsSource.Disposed, "oversized websocket disposed");
}

var gate = new FeedGate();
Check(!gate.TrySchedule(new string('x', 8193), () => { }), "feed rejects oversized payload");
var accepted = 0;
for (int i = 0; i < 100; i++) if (gate.TrySchedule("event", () => { })) accepted++;
Check(accepted == 32, "feed queue remains bounded");
gate.Complete();
Check(gate.TrySchedule("event", () => { }), "feed frees pending slot");
var rateGate = new FeedGate();
var rateAccepted = 0;
for (int i = 0; i < 100; i++)
{
    if (rateGate.TrySchedule("event", () => { })) { rateAccepted++; rateGate.Complete(); }
}
Check(rateAccepted == 60, "feed limits sustained scheduling rate");

// Bozja feed: the same limits as the hunt feed, and the pending slot is given back on every path.
var bozjaGate = new FeedGate();
var queued = new List<Action>();
var handled = 0;
for (int i = 0; i < 100; i++) BozjaFeed.Run(bozjaGate, "event", queued.Add, () => handled++, _ => { });
Check(queued.Count == 32 && handled == 0, $"bozja queue is bounded (queued {queued.Count})");
foreach (var action in queued.ToArray()) action();
Check(handled == 32, "bozja queued events run");
queued.Clear();
for (int i = 0; i < 100; i++) BozjaFeed.Run(bozjaGate, "event", queued.Add, () => { }, _ => { });
Check(queued.Count == 28, $"bozja slots are freed, then the rate limit stops it (queued {queued.Count})");
Check(!BozjaFeed.Run(new FeedGate(), new string('x', 8193), a => a(), () => { }, _ => { }), "bozja rejects oversized payload");
var throwGate = new FeedGate();
var logged = 0;
var ran = 0;
for (int i = 0; i < 40; i++) if (BozjaFeed.Run(throwGate, "event", a => a(), () => throw new InvalidOperationException(), _ => logged++)) ran++;
Check(ran == 40 && logged == 40, "a failing bozja handler is logged and frees its slot");
var dispatchGate = new FeedGate();
var dispatchThrew = 0;
for (int i = 0; i < 40; i++)
    try { BozjaFeed.Run(dispatchGate, "event", _ => throw new InvalidOperationException(), () => { }, _ => { }); }
    catch (InvalidOperationException) { dispatchThrew++; }
Check(dispatchThrew == 40, "a failing dispatch frees its slot");

// Bozja fields: long text is cut, never inside a surrogate pair; only a few https images are kept.
Check(BozjaFeed.Text(null, 5) == null && BozjaFeed.Text("short", 5) == "short", "bozja text under the limit is unchanged");
Check(BozjaFeed.Text("123456", 5) == "12345", "bozja text is cut");
Check(BozjaFeed.Text("1234😀", 5) == "1234", "bozja text cut keeps surrogate pairs whole");
Check(BozjaFeed.Images(null).Count == 0, "no bozja images");
Check(BozjaFeed.Images(["https://a.example/1.png", null, "", "http://a.example/2.png", "file:///C:/x.exe", "https://a.example/3.png"])
    .SequenceEqual(["https://a.example/1.png", "https://a.example/3.png"]), "bozja images: only https is kept");
Check(BozjaFeed.Images(Enumerable.Range(0, 50).Select(i => $"https://a.example/{i}.png")).Count == BozjaFeed.MaxImages, "bozja images are capped");

foreach (var bad in new[] { null, "", " ", "http://a.example/x.png", "file:///C:/Windows/notes.txt", @"C:\x.png", @"\\server\share\x.png", "//server/share",
             "ms-settings:about", "javascript:alert(1)", "steam://run/1", "images/x.png", "https://", "https:///x", "https://user@a.example/x.png",
             "https://a.example/" + new string('x', ImageLink.MaxLength) })
    Check(!ImageLink.TryParse(bad, out _), $"image link refused: {(bad is { Length: > 60 } ? "too long" : bad ?? "null")}");
Check(ImageLink.TryParse("https://cdn.example.com/a/b.png?ex=1&hm=2", out var okLink) && okLink.AbsoluteUri == "https://cdn.example.com/a/b.png?ex=1&hm=2", "https image link opens unchanged");
Check(ImageLink.Describe(okLink) == "Opens cdn.example.com in your browser\nhttps://cdn.example.com/a/b.png?ex=1&hm=2", "image link tooltip names the site");
Check(ImageLink.TryParse("https://\u0430pple.example/x.png", out var lookalike) && ImageLink.Describe(lookalike).Contains("Opens xn--"), "tooltip shows a look-alike site name for what it is");
Check(ImageLink.TryParse("HTTPS://A.example/x.png", out var upper) && upper.Host == "a.example", "scheme is case-insensitive");

string Run(Func<string> f)
{
    try { return f(); }
    catch (Exception e) { fail++; Console.WriteLine($"FAIL (threw {e.GetType().Name}): {e.Message}"); return "<threw>"; }
}

Console.WriteLine($"{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;

namespace ECommons.Logging
{
    // Test shim for the one ECommons member HuntMessageFormatting.cs calls.
    internal static class PluginLog
    {
        public static void Verbose(string _) { }
        public static void Warning(string _) { }
        public static void Information(string _) { }
    }
}
