using System.Text.Json;

namespace SiegeSlim.Core;

public static class LiveLookup
{
    public const string Click = "click";
    public const string Auto = "auto";
    public static readonly TimeSpan SelfCacheTtl = TimeSpan.FromMinutes(15);

    public static string Normalize(string? mode) =>
        string.Equals(mode, Auto, StringComparison.OrdinalIgnoreCase) ? Auto : Click;

    public static bool AutoLoadAll(string? mode) => Normalize(mode) == Auto;
}

public sealed class CachedSelfProfile
{
    public DateTimeOffset SavedAt { get; set; }
    public PlayerHeader Header { get; set; } = new();

    public bool IsFresh(DateTimeOffset now) => now - SavedAt <= LiveLookup.SelfCacheTtl;

    public static CachedSelfProfile? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<CachedSelfProfile>(json); }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this);
}
