namespace HuntAlerts
{
    public static class Changelog
    {
        public const int Revision = 3;

        public sealed record Entry(string Version, string[] Features, string[] BugFixes);

        public static readonly Entry[] Entries =
        {
            new("1.4.1.12",
                Features: new[]
                {
                    "\"Current region only\" scope for S Rank and Hunt Train alerts",
                    "Posted times follow your Windows time format (12 or 24 hour)",
                },
                BugFixes: new[]
                {
                    "Hunt zones and aetherytes are now recognised in Japanese, German and French as well as English",
                    "The notification window no longer errors after a datacenter transfer",
                    "Your current datacenter is read from the plugin's own world list, so datacenter scopes stay right after the game's world data changes",
                    "The world shows in toast notifications again when no datacenter is known",
                    "No Flag on Map button or map link for a hunt whose zone is unknown",
                }),
            new("1.4.1.8",
                Features: new[]
                {
                    "Per Character configurations",
                    "- Relay channels are now defined for each character, and CWLS are now saved per region as well.",
                    "The Datacenter name can now included in notifications",
                    "Relative timestamps from Discord posts are now supported in notifications",
                    "Some buttons have been removed from the Notification window under certain circumstances",
                    "- i.e. the Party Finder will not appear when not currently on the designated world",
                },
                BugFixes: new[]
                {
                    "Relays to world/region restricted chat channels will not be attempted if unavaliable"
                }),
            new("1.4.0.11",
                Features: new string[0],
                BugFixes: new[]
                {
                    "Fixed nav arrow flipping when looking over the horizon.",
                }),
            new("1.4.0.10",
                Features: new[]
                {
                    "Toast notifications - a positionable on-screen banner for new alerts with fade / slide animations.",
                    "Navigation arrow that points toward a hunt while you are in its zone:",
                    "- Picks up map coordinates from Yell and Shout chat automatically (on by default). Enable Party chat too for hunt trains or treasure maps.",
                    "- Opening an s-rank notification window will set its destination to the mark.",
                    "- New Nav button on S Rank notifications to force it as the arrow's destination.",
                    "Option to disable chat alerts while keeping the popup, toast, and arrow.",
                    "Reorganized the settings page to accommodate the new features.",
                },
                BugFixes: new string[0]),
        };
    }
}
