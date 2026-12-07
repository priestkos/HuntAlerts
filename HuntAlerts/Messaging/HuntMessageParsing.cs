using ECommons.Logging;
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace HuntAlerts.Messaging;

public static partial class HuntMessageParsing
{
    /// <summary>
    /// Reads a map position from feed text: exactly two standalone numbers in map range (1-42) separated by a
    /// comma, spaces or a hyphen, in any surrounding text ("(12.3, 4.5)", "x 7.25 31.5 y", "21.1 - 9.9",
    /// "Il Mheg ( 30.2 , 6.1 ) i2"). A third number makes the pair ambiguous ("Instance 2 21.4, 18.2"), so
    /// nothing is returned rather than a guess.
    /// </summary>
    public static (float?, float?) ExtractCoordinates(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > 128) return (null, null);
        var numbers = NumberRegex().Matches(message);
        if (numbers.Count != 2) return (null, null);
        var gapStart = numbers[0].Index + numbers[0].Length;
        if (!SeparatorRegex().IsMatch(message.Substring(gapStart, numbers[1].Index - gapStart)) ||
            !float.TryParse(numbers[0].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var x) ||
            !float.TryParse(numbers[1].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var y) ||
            x < 1 || x > 42 || y < 1 || y > 42) return (null, null);
        return (x, y);
    }

    // A number not glued to a word or another number ("i2" is not one); a leading '-' makes it negative (rejected).
    [GeneratedRegex(@"(?<![\w.])-?[0-9]+(?:\.[0-9]+)?(?![\w.])")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\A(?:\s*[,-]\s*|\s+)\z")]
    private static partial Regex SeparatorRegex();

    public static string StripLocalized(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var idx = s.IndexOf('［');
        if (idx < 0) idx = s.IndexOf('[');
        if (idx >= 0) s = s.Substring(0, idx);
        return s.Trim();
    }
}
