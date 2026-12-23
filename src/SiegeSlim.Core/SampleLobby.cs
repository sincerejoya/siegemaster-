namespace SiegeSlim.Core;

/// <summary>Preview Ranked lobby shown on Live Match before the first real scan.</summary>
public static class SampleLobby
{
    public static readonly string[] Operators =
    [
        "ash", "jager", "buck", "mira", "ace", "azami", "dokkaebi", "vigil",
        "thermite", "smoke", "thatcher", "bandit", "sledge", "mute", "hibana", "valkyrie",
    ];

    static readonly string[] Maps = ["Clubhouse", "Oregon", "Bank", "Chalet", "Kafe Dostoyevsky", "Border", "Nighthaven Labs", "Lair"];
    static readonly string[] Tags =
    [
        "jumpmaster-", "AshMain", "ThermiteHQ", "MuteStack", "ValkCam", "NightRook", "Breachline", "FrostWire",
        "DocRush", "AceBandit", "mira.k", "JagerPeek", "BuckShot", "HibanaCharge", "SmokePlant", "ThatcherEMP",
        "BanditTrick", "SledgeHammer", "AzamiKiba", "VigilEdge", "DokkaLogic", "AceSelma", "KaidRtila", "LesionGu",
    ];

    public static LiveMatch Create(string? selfName = null, Random? rng = null)
    {
        rng ??= Random.Shared;
        var you = string.IsNullOrWhiteSpace(selfName) || selfName is "?" ? null : selfName.Trim();
        var names = Tags.OrderBy(_ => rng.Next()).Take(10).ToList();
        if (you is not null)
        {
            names.RemoveAll(name => name.Equals(you, StringComparison.OrdinalIgnoreCase));
            names.Insert(0, you);
            names = names.Take(10).ToList();
        }
        var ops = Operators.OrderBy(_ => rng.Next()).Take(10).ToList();
        var rows = new List<LiveRow>();
        for (var i = 0; i < 10; i++)
            rows.Add(RandomRow(names[i], i == 0 && you is not null, ops[i], rng));
        var match = StatsParser.FromNames(rows, "sample", "Sample Ranked lobby. Scan a match to replace it.");
        match.Playlist = "Ranked";
        match.Map = Maps[rng.Next(Maps.Length)];
        match.FreeForAll = false;
        return match;
    }

    static LiveRow RandomRow(string name, bool self, string op, Random rng)
    {
        var flexRank = rng.Next(8, 38);
        var soloRank = Math.Clamp(flexRank + rng.Next(-3, 3), 1, 40);
        var maxRank = Math.Clamp(Math.Max(flexRank, soloRank) + rng.Next(0, 4), flexRank, 40);
        var flexRp = RpFor(flexRank, rng);
        var soloRp = RpFor(soloRank, rng);
        var maxRp = Math.Max(flexRp, RpFor(maxRank, rng));
        var place = maxRank >= 36 && rng.Next(3) == 0 ? rng.Next(1, 800) : 0;
        var flex = Label(flexRank, flexRp, 0);
        var solo = Label(soloRank, soloRp, 0);
        var max = Label(maxRank, maxRp, place);
        var kd = Math.Round(0.75 + rng.NextDouble() * 1.10, 2);
        var wr = rng.Next(42, 69);
        var kpm = Math.Round(0.45 + rng.NextDouble() * 0.70, 2);
        var hs = rng.Next(32, 65);
        var matches = rng.Next(12, 80);
        return new LiveRow
        {
            Name = name,
            ProfileId = "sample-" + name,
            IsSelf = self,
            Operator = op,
            Flex = flex,
            Solo = solo,
            Level = rng.Next(80, 341).ToString(),
            Matches = matches.ToString(),
            Wr = wr + "%",
            Kd = kd.ToString("0.00"),
            Kpm = kpm.ToString("0.00"),
            Hs = hs + "%",
            MaxRank = max,
            FlexColor = "#7FE0FF",
            SoloColor = "#7FE0FF",
            MaxColor = place > 0 ? "#FFD98A" : "#7FE0FF",
            MaxTip = "Lifetime peak: " + max,
            KdValue = kd,
            WrValue = wr,
            KpmValue = kpm,
            MatchesValue = matches,
        };
    }

    static int RpFor(int rank, Random rng) => rank >= 36 ? rng.Next(4500, 4900) : 2000 + rank * 70 + rng.Next(0, 80);

    static string Label(int rank, int rp, int place)
    {
        var chip = UbiRanks.Chip(rank, rp, place);
        return chip.Rp is > 0 ? chip.Name + " · " + chip.Rp.Value.ToString("N0") : chip.Name;
    }
}
