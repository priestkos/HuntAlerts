using System;

namespace HuntAlerts.Helpers;

/// Image links from the server feed. They open in the browser on a click, so only plain https addresses pass.
internal static class ImageLink
{
    public const int MaxLength = 2048;

    public static bool TryParse(string? text, out Uri link)
    {
        link = null!;
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.Host.Length == 0
            || uri.UserInfo.Length > 0) return false; // "https://known.site@other.site" opens other.site
        link = uri;
        return true;
    }

    /// Where the link goes, for a tooltip: the site as the browser will look it up, then the address, cut if long.
    public static string Describe(Uri link)
    {
        var address = link.AbsoluteUri;
        return $"Opens {link.IdnHost} in your browser\n{(address.Length > 100 ? address[..100] + "..." : address)}";
    }
}
