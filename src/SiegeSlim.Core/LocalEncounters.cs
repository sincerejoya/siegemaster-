namespace SiegeSlim.Core;

public sealed class MetPlayer
{
    public string Name { get; init; } = "";
    public string? ProfileId { get; init; }
    public int Matches { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
    public string LastMap { get; init; } = "";
}

/// <summary>Players who shared a match stored on this PC, including an imported stats.cc history.</summary>
public static class LocalEncounters
{
    public static List<MetPlayer> FromRosters(string ownerId, IEnumerable<StoredRoster> rosters)
    {
        var map = new Dictionary<string, Acc>(StringComparer.OrdinalIgnoreCase);
        foreach (var roster in rosters)
        {
            foreach (var player in roster.Players)
            {
                if (IsOwner(ownerId, player)) continue;
                if (string.IsNullOrWhiteSpace(player.Name) && string.IsNullOrWhiteSpace(player.ProfileId)) continue;
                var key = !string.IsNullOrWhiteSpace(player.ProfileId)
                    ? "id:" + player.ProfileId
                    : "name:" + player.Name.Trim();
                if (!map.TryGetValue(key, out var acc))
                {
                    acc = new Acc { Name = player.Name.Trim(), ProfileId = player.ProfileId };
                    map[key] = acc;
                }
                if (acc.Name.Length == 0 && !string.IsNullOrWhiteSpace(player.Name)) acc.Name = player.Name.Trim();
                if (string.IsNullOrWhiteSpace(acc.ProfileId) && !string.IsNullOrWhiteSpace(player.ProfileId)) acc.ProfileId = player.ProfileId;
                acc.Matches++;
                if (roster.PlayedAt is { } at && (acc.Last is null || at > acc.Last))
                {
                    acc.Last = at;
                    acc.Map = roster.Map ?? "";
                }
            }
        }
        return map.Values
            .Select(acc => new MetPlayer
            {
                Name = acc.Name.Length == 0 ? "Unknown" : acc.Name,
                ProfileId = acc.ProfileId,
                Matches = acc.Matches,
                LastPlayed = acc.Last,
                LastMap = acc.Map,
            })
            .OrderByDescending(player => player.Matches)
            .ThenByDescending(player => player.LastPlayed ?? DateTimeOffset.MinValue)
            .ThenBy(player => player.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static bool IsOwner(string ownerId, RosterPlayer player)
    {
        if (player.Self) return true;
        return !string.IsNullOrWhiteSpace(ownerId)
            && !string.IsNullOrWhiteSpace(player.ProfileId)
            && player.ProfileId.Equals(ownerId, StringComparison.OrdinalIgnoreCase);
    }

    sealed class Acc
    {
        public string Name = "";
        public string? ProfileId;
        public int Matches;
        public DateTimeOffset? Last;
        public string Map = "";
    }
}
