using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SiegeSlim.Core;

/// <summary>
/// Turns the Match ID on the scoreboard into a room that only one team lands in. The ID is the same for all
/// ten players, so the side the team started on is mixed in: the two teams always started on opposite sides.
/// The service is given <see cref="Room"/>, a one-way hash. <see cref="Secret"/> never leaves the PC.
/// </summary>
public sealed partial record MatchKey(string Room, byte[] Secret)
{
    /// <summary>The Match ID that most readings agree on, character by character. The first reading wins a tie.</summary>
    public static string? Vote(IEnumerable<string> reads)
    {
        var ids = reads.Select(text => text.Split('\n').Select(Fold).FirstOrDefault(id => id is not null) ?? Fold(text.Replace('\n', ' '))).OfType<string>().ToList();
        if (ids.Count == 0) return null;
        return new string(Enumerable.Range(0, ids[0].Length).Select(i => ids.GroupBy(id => id[i]).OrderByDescending(same => same.Count()).First().Key).ToArray());
    }

    /// <summary>The Match ID with letters the screen reader mixes up folded together, or null.</summary>
    public static string? Fold(string? text)
    {
        var compact = (text ?? "").Replace(" ", "").Replace(".", "").Replace(",", "").Replace('–', '-').Replace('—', '-');
        var match = IdPattern().Match(compact);
        if (!match.Success) return null;
        var folded = new StringBuilder();
        foreach (var c in match.Value)
        {
            folded.Append(c switch
            {
                '-' => "",
                'o' or 'O' or 'Q' or 'D' => "0",
                'l' or 'I' or 'i' or '|' or '!' => "1",
                'z' or 'Z' => "2",
                's' or 'S' => "5",
                'g' or 'q' => "9",
                '8' or 'b' or 'B' or 'e' or 'E' or 'G' or '&' => "6",
                _ => char.ToLowerInvariant(c).ToString(),
            });
        }
        return folded.ToString();
    }

    public static MatchKey? Create(string? foldedId, string? firstHalf)
    {
        if (string.IsNullOrEmpty(foldedId) || PlanSide.Normalize(firstHalf) is null) return null;
        var seed = Encoding.UTF8.GetBytes("siegemaster-plan-1|" + foldedId + "|" + firstHalf);
        var room = HKDF.DeriveKey(HashAlgorithmName.SHA256, seed, 16, info: "room"u8.ToArray());
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, seed, 32, info: "secret"u8.ToArray());
        return new MatchKey(Convert.ToHexString(room).ToLowerInvariant(), secret);
    }

    [GeneratedRegex(@"[0-9A-Za-z|!&]{8}-[0-9A-Za-z|!&]{4}-[0-9A-Za-z|!&]{4}-[0-9A-Za-z|!&]{4}-[0-9A-Za-z|!&]{12}(?![0-9A-Za-z])")]
    private static partial Regex IdPattern();
}
