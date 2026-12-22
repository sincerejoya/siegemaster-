namespace SiegeSlim.Core;

/// <summary>Which remote source a screen is allowed to call.</summary>
public static class DataSources
{
    public const string Prompt =
        "Sign in to Ubisoft Connect in Settings for live 10-player lobby stats — or add a free Arenyze API key";

    public static bool UseStatsCc(bool fallbackEnabled, bool hasKey) => fallbackEnabled && hasKey;

    public static bool CanLoadRemote(bool ubiSignedIn, bool hasArenyze, bool statsFallback, bool hasStatsKey) =>
        ubiSignedIn || hasArenyze || UseStatsCc(statsFallback, hasStatsKey);

    public static string Primary(bool ubiSignedIn, bool hasArenyze, bool statsFallback, bool hasStatsKey)
    {
        if (ubiSignedIn) return "ubi";
        if (hasArenyze) return "arenyze";
        if (UseStatsCc(statsFallback, hasStatsKey)) return "stats.cc";
        return "local";
    }
}
