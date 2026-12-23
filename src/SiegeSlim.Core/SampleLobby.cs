namespace SiegeSlim.Core;

/// <summary>Preview Ranked lobby shown on Live Match before the first real scan.</summary>
public static class SampleLobby
{
    public static LiveMatch Create(string? selfName = null)
    {
        var you = string.IsNullOrWhiteSpace(selfName) || selfName is "?" ? "jumpmaster-" : selfName.Trim();
        var teamA = new List<LiveRow>
        {
            Row(you, true, "Platinum I · 3,470", "Platinum II · 3,210", "448", "33", "73%", "1.48", "5.73", "48%", "Champion I · 4,720 #412"),
            Row("AshMain", false, "Emerald III · 3,620", "Emerald IV · 3,540", "312", "41", "61%", "1.22", "4.10", "44%", "Emerald I · 3,880"),
            Row("ThermiteHQ", false, "Gold I · 2,980", "Gold II · 2,910", "206", "28", "54%", "1.05", "3.40", "39%", "Platinum V · 3,040"),
            Row("MuteStack", false, "Diamond III · 4,120", "Diamond IV · 4,040", "501", "62", "68%", "1.31", "4.55", "51%", "Champion V · 4,510"),
            Row("ValkCam", false, "Platinum IV · 3,180", "Gold I · 2,990", "177", "19", "58%", "0.97", "3.12", "36%", "Platinum III · 3,260"),
        };
        var teamB = new List<LiveRow>
        {
            Row("NightRook", false, "Emerald II · 3,710", "Emerald III · 3,640", "288", "37", "59%", "1.18", "3.88", "42%", "Diamond V · 4,020"),
            Row("Breachline", false, "Gold III · 2,740", "Gold IV · 2,680", "154", "22", "50%", "0.91", "2.95", "33%", "Gold I · 2,960"),
            Row("FrostWire", false, "Platinum V · 3,020", "Platinum IV · 3,110", "233", "30", "63%", "1.14", "3.61", "41%", "Emerald V · 3,510"),
            Row("DocRush", false, "Silver I · 2,480", "Silver II · 2,410", "98", "16", "44%", "0.82", "2.40", "29%", "Gold V · 2,560"),
            Row("AceBandit", false, "Diamond I · 4,280", "Diamond II · 4,190", "466", "55", "71%", "1.42", "4.90", "53%", "Champion II · 4,640"),
        };
        var match = StatsParser.FromNames(teamA.Concat(teamB).ToList(), "sample", "Sample Ranked lobby. Scan a match to replace it.");
        match.Playlist = "Ranked";
        match.Map = "Clubhouse";
        match.FreeForAll = false;
        return match;
    }

    static LiveRow Row(string name, bool self, string flex, string solo, string level, string matches, string wr, string kd, string kpm, string hs, string max) => new()
    {
        Name = name,
        ProfileId = "sample-" + name,
        IsSelf = self,
        Flex = flex,
        Solo = solo,
        Level = level,
        Matches = matches,
        Wr = wr,
        Kd = kd,
        Kpm = kpm,
        Hs = hs,
        MaxRank = max,
        FlexColor = "#7FE0FF",
        SoloColor = "#7FE0FF",
        MaxColor = max.Contains('#') ? "#FFD98A" : "#7FE0FF",
        MaxTip = "Lifetime peak: " + max,
        KdValue = double.TryParse(kd, out var kdValue) ? kdValue : null,
        WrValue = double.TryParse(wr.TrimEnd('%'), out var wrValue) ? wrValue : null,
        KpmValue = double.TryParse(kpm, out var kpmValue) ? kpmValue : null,
    };
}
