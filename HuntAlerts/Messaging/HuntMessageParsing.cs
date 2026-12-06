using ECommons.Logging;
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HuntAlerts.Messaging;

public static partial class HuntMessageParsing
{
    public static (float?, float?) ExtractCoordinates(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 128) return (null, null);
        var match = CoordsRegex().Match(message);
        if (!match.Success ||
            !float.TryParse(match.Groups[1].Success ? match.Groups[1].Value : match.Groups[3].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var x) ||
            !float.TryParse(match.Groups[2].Success ? match.Groups[2].Value : match.Groups[4].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var y) ||
            x < 1 || x > 42 || y < 1 || y > 42) return (null, null);
        return (x, y);
    }

    [GeneratedRegex(@"\A\s*(?:\(\s*([0-9]+(?:\.[0-9]+)?)\s*,\s*([0-9]+(?:\.[0-9]+)?)\s*\)|([0-9]+(?:\.[0-9]+)?)\s*,\s*([0-9]+(?:\.[0-9]+)?))\s*\z")]
    private static partial Regex CoordsRegex();

    public static string StripLocalized(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var idx = s.IndexOf('［');
        if (idx < 0) idx = s.IndexOf('[');
        if (idx >= 0) s = s.Substring(0, idx);
        return s.Trim();
    }
}
