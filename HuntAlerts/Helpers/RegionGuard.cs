namespace HuntAlerts.Helpers;

internal static class RegionGuard
{
    public static bool SameRegion(string current, string target) =>
        current is "JP" or "NA" or "EU" or "OCE" && current == target;
}
