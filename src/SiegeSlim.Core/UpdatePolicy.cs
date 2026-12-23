namespace SiegeSlim.Core;

/// <summary>
/// Decides when a packaged build may look for a release and when it may install one.
/// </summary>
public static class UpdatePolicy
{
    public const string Stable = "stable";
    public const string Beta = "beta";
    public static readonly TimeSpan QuietInterval = TimeSpan.FromHours(4);

    public static string Channel(string? value) =>
        string.Equals(value?.Trim(), Beta, StringComparison.OrdinalIgnoreCase) ? Beta : Stable;

    public static bool Due(DateTimeOffset? lastCheck, DateTimeOffset now) =>
        lastCheck is null || now - lastCheck >= QuietInterval;

    /// <summary>Startup always checks, even if a quiet check ran recently.</summary>
    public static bool StartupDue() => true;

    public static bool IsNewer(string? latest, string? current)
    {
        if (!TryVersion(latest, out var next) || !TryVersion(current, out var now)) return false;
        return next > now;
    }

    static bool TryVersion(string? text, out Version version)
    {
        version = new Version(0, 0);
        var value = (text ?? "").Trim().TrimStart('v', 'V');
        if (value.Length == 0) return false;
        var cut = value.IndexOfAny(['-', '+']);
        if (cut > 0) value = value[..cut];
        return Version.TryParse(value, out version!);
    }

    /// <summary>
    /// First non-empty value wins: an explicit feed URL, then owner/name, then the repository baked in by CI.
    /// Owner/name becomes a GitHub Releases URL. Anything else is ignored.
    /// </summary>
    public static string? ResolveFeed(string? feedUrl, string? repository, string? baked)
    {
        foreach (var candidate in new[] { feedUrl, repository, baked })
        {
            var value = candidate?.Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(value)) continue;
            if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                    return value;
                continue;
            }
            var parts = value.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && parts.All(IsRepoPart))
                return "https://github.com/" + parts[0] + "/" + parts[1];
        }
        return null;
    }

    public static bool IsGitHubRepo(string feed)
    {
        if (!Uri.TryCreate(feed, UriKind.Absolute, out var uri)) return false;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2;
    }

    public static (string Owner, string Name)? GitHubRepo(string feed)
    {
        if (!Uri.TryCreate(feed, UriKind.Absolute, out var uri)) return null;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;
        return (parts[0], parts[1]);
    }

    static bool IsRepoPart(string part) =>
        part.Length > 0 && part.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.');
}
