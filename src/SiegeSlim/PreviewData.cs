using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public static class PreviewData
{
    public static ShellModel Shell()
    {
        var shell = new ShellModel();
        FillHome(shell.Home);
        FillBoards(shell.Boards);
        FillProfile(shell.Profile);
        FillLive(shell.Live);
        shell.AccountName = "jumpmaster-";
        shell.Rollbacks.Rows =
        [
            new RollbackRow
            {
                When = "Dec 14 09:12",
                Rank = "Champion #142",
                RankColor = "#e23d5a",
                Certainty = "Confirmed",
                CertaintyColor = "#3dcc7a",
                Headline = "Rollback: +48 RP restored, banned player mira.k from your Bank Ranked match on Dec 12",
                Detail = "That match left recent history. The roster was complete and mira.k is the only banned account on it. Ban status is from stats.cc. reputation.gg is not queried.",
                ProfileId = "sample-mira",
            },
            new RollbackRow
            {
                When = "Dec 9 21:40",
                Rank = "Legend",
                RankColor = "#f6e7a8",
                Certainty = "Likely",
                CertaintyColor = "#e0c48a",
                Headline = "Likely rollback: +22 RP restored, banned player ash.main from your Kanal match on Dec 8",
                Detail = "The scoreboard roster was incomplete, so this is not certain.",
                ProfileId = "sample-ash",
            },
            new RollbackRow
            {
                When = "Dec 2 18:05",
                Certainty = "Unknown",
                CertaintyColor = "#9a9aa3",
                Headline = "Rollback detected (+15 RP). No stored roster identifies a banned account.",
                Detail = "Ranked RP changed and no new match was played. Ubisoft does not publish a rollback event; this is inferred.",
            },
        ];
        shell.Current = shell.Home;
        return shell;
    }

    static void FillHome(HomeModel home)
    {
        home.MatchesTrend =
        [
            Pt("W1", 8), Pt("W2", 11), Pt("W3", 7), Pt("W4", 14), Pt("W5", 9), Pt("W6", 12), Pt("W7", 7),
        ];
        home.KdTrend =
        [
            Pt("W1", 1.12), Pt("W2", 1.28), Pt("W3", 1.21), Pt("W4", 1.46), Pt("W5", 1.33), Pt("W6", 1.51), Pt("W7", 1.43),
        ];
        home.Operators =
        [
            new OpRow { Name = "Solid Snake", Side = "ATK", Rounds = "86", WinRate = "62%", Kd = "1.58" },
            new OpRow { Name = "Doc", Side = "DEF", Rounds = "74", WinRate = "57%", Kd = "1.31" },
            new OpRow { Name = "Nomad", Side = "ATK", Rounds = "61", WinRate = "55%", Kd = "1.22" },
            new OpRow { Name = "Wamai", Side = "DEF", Rounds = "48", WinRate = "60%", Kd = "1.40" },
        ];
        home.MatchRows =
        [
            new MatchRow { When = "Dec 16 22:40", Map = "Bank", Playlist = "Ranked", Score = "7-4", Kd = "1.40", Outcome = "Win" },
            new MatchRow { When = "Dec 16 21:58", Map = "Kanal", Playlist = "Ranked", Score = "4-5", Kd = "0.80", Outcome = "Loss" },
            new MatchRow { When = "Dec 15 19:12", Map = "Chalet", Playlist = "Ranked", Score = "7-3", Kd = "1.75", Outcome = "Win" },
        ];
        home.Maps =
        [
            new MapRow { Name = "Bank", Matches = "14", WinRate = "64%", Kd = "1.52" },
            new MapRow { Name = "Kanal", Matches = "11", WinRate = "55%", Kd = "1.28" },
            new MapRow { Name = "Clubhouse", Matches = "9", WinRate = "67%", Kd = "1.61" },
            new MapRow { Name = "Chalet", Matches = "8", WinRate = "50%", Kd = "1.19" },
        ];
    }

    static void FillBoards(BoardModel board)
    {
        board.Bars =
        [
            Bar(18, "#b15a3c", "C", "Copper V"), Bar(28, "#b15a3c", "", "Copper I"), Bar(36, "#c4895a", "B", "Bronze III"), Bar(48, "#c4895a", "", "Bronze I"),
            Bar(62, "#c5c8ce", "S", "Silver III"), Bar(78, "#c5c8ce", "", "Silver I"), Bar(96, "#e0b84a", "G", "Gold II"), Bar(88, "#e0b84a", "", "Gold I"),
            Bar(70, "#4fd2c4", "P", "Platinum III"), Bar(54, "#4fd2c4", "", "Platinum I"), Bar(40, "#3ecf8e", "E", "Emerald II"), Bar(30, "#3ecf8e", "", "Emerald I"),
            Bar(22, "#b48cff", "D", "Diamond III"), Bar(16, "#b48cff", "", "Diamond I"),
            Bar(14, "#e23d5a", "C", "Champion V"), Bar(11, "#e23d5a", "", "Champion III"), Bar(9, "#e23d5a", "", "Champion I"),
            Bar(8, "#f6e7a8", "L", "Legend V"), Bar(6, "#f6e7a8", "", "Legend I"),
        ];
        board.Rows =
        [
            Row("▲", "#3dcc7a", "1", "lyl", "512", "61.2%", "1.84", "12,400", "Legend I #1", "#f6e7a8"),
            Row("▲", "#3dcc7a", "2", "Huvabuba", "488", "59.4%", "1.71", "9,842", "Champion I #1", "#e23d5a"),
            Row("▼", "#f05252", "3", "Zakariyuh", "470", "58.1%", "1.66", "9,404", "Champion V", "#e23d5a"),
            Row("•", "#8b8d93", "4", "n0va", "455", "57.0%", "1.52", "8,990", "Diamond I", "#b48cff"),
            Row("▲", "#3dcc7a", "5", "mira.k", "441", "56.4%", "1.48", "8,240", "Emerald I", "#3ecf8e"),
            Row("▼", "#f05252", "6", "ash.main", "420", "55.1%", "1.41", "7,510", "Platinum I", "#4fd2c4"),
            Row("▲", "#3dcc7a", "7", "kaid.tv", "399", "54.8%", "1.37", "6,240", "Gold I", "#e0b84a"),
            Row("•", "#8b8d93", "8", "rookie", "380", "53.2%", "1.29", "4,980", "Silver I", "#c5c8ce"),
        ];
    }

    static void FillProfile(ProfileModel profile)
    {
        profile.Name = "jumpmaster-";
        profile.Level = "445";
        profile.LastPlayed = "Last played 11 minutes ago";
        profile.PlatformKey = "pc";
        profile.Slices =
        [
            new PlatformSlice { Key = "pc", Linked = true, RankName = "Legend I", RankColor = "#f6e7a8", Rp = "3,275 RP", Kd = "1.49", WinRate = "74%", Headshot = "59%", Level = "445" },
            new PlatformSlice { Key = "xbl", Linked = true, RankName = "Champion III", RankColor = "#e23d5a", Rp = "4,720 RP", Kd = "1.12", WinRate = "61%", Headshot = "48%", Level = "210" },
            new PlatformSlice { Key = "psn", Linked = false },
        ];
        profile.RankName = "Legend I";
        profile.RankColor = "#f6e7a8";
        profile.Rp = "3,275 RP";
        profile.Kd = "1.49";
        profile.WinRate = "74%";
        profile.Headshot = "59%";
        profile.TopOps = "Solid Snake · Doc";
        profile.TopOperators =
        [
            new OpRow { Name = "Ash", Side = "ATK" },
            new OpRow { Name = "Nomad", Side = "ATK" },
            new OpRow { Name = "Doc", Side = "DEF" },
            new OpRow { Name = "Wamai", Side = "DEF" },
        ];
        profile.BanText = "No active Ubisoft ban";
        profile.BanColor = "#9a9aa3";
        profile.ReputationUrl = ReputationLinks.Profile("jumpmaster-", "sample-profile");
        profile.Modes =
        [
            new ModeRow { Mode = "Ranked Flex", Kd = "1.49", WinRate = "74%", Matches = "42" },
            new ModeRow { Mode = "Arcade", Kd = "1.22", WinRate = "51%", Matches = "18" },
            new ModeRow { Mode = "Quick Match", Kd = "1.35", WinRate = "58%", Matches = "68" },
        ];
        profile.Sessions = [Pt("S1", 3100), Pt("S2", 3180), Pt("S3", 3050), Pt("S4", 3220), Pt("S5", 3275)];
        profile.WeekMatches = "19";
        profile.WeekStreak = "W3";
        profile.WeekRp = "+86";
        profile.WeekWr = "63%";
        profile.WeekKd = "1.38";
        profile.WeekKpm = "0.82";
        profile.Seasons =
        [
            new SeasonVm { Name = "High Stakes", Flex = "Legend I", FlexColor = "#f6e7a8", FlexRp = "5,420 RP", Solo = "Champion I", SoloColor = "#e23d5a", SoloRp = "4,980 RP" },
            new SeasonVm { Name = "Daybreak", Flex = "Champion V", FlexColor = "#e23d5a", FlexRp = "4,610 RP", Solo = "Champion III", SoloColor = "#e23d5a", SoloRp = "4,720 RP" },
            new SeasonVm { Name = "Deadly Omen", Flex = "Diamond I", FlexColor = "#b48cff", FlexRp = "4,480 RP", Solo = "Diamond V", SoloColor = "#b48cff", SoloRp = "4,020 RP" },
            new SeasonVm { Name = "Commanding Force", Flex = "Emerald II", FlexColor = "#3ecf8e", FlexRp = "3,640 RP", Solo = "Platinum V", SoloColor = "#4fd2c4", SoloRp = "3,080 RP" },
            new SeasonVm { Name = "Heavy Mettle", Flex = "Gold I", FlexColor = "#e0b84a", FlexRp = "2,910 RP", Solo = "Silver III", SoloColor = "#c5c8ce", SoloRp = "2,240 RP" },
            new SeasonVm { Name = "Deep Freeze", Flex = "Bronze I", FlexColor = "#c4895a", FlexRp = "1,860 RP", Solo = "Copper V", SoloColor = "#b15a3c", SoloRp = "1,040 RP" },
        ];
        profile.Matches = SampleMatches();
        profile.GraphSamples = SampleGraph();
        profile.GraphMetric = "kd";
        profile.GraphRange = "30d";
        profile.GraphSeason = "High Stakes";
        profile.ReloadGraph();
        profile.Encounters =
        [
            new MetVm { Name = "mira.k", ProfileId = "sample-mira", Matches = "14", Last = "Dec 16", Map = "Bank" },
            new MetVm { Name = "ash.main", ProfileId = "sample-ash", Matches = "9", Last = "Dec 12", Map = "Kanal" },
            new MetVm { Name = "n0va", ProfileId = "sample-nova", Matches = "6", Last = "Dec 8", Map = "Clubhouse" },
            new MetVm { Name = "pulse", ProfileId = "sample-pulse", Matches = "2", Last = "Nov 30", Map = "Chalet" },
        ];
        profile.Operators =
        [
            new OpRow { Name = "Ash", Side = "ATK", Rounds = "186", WinRate = "62%", Kd = "1.41" },
            new OpRow { Name = "Nomad", Side = "ATK", Rounds = "140", WinRate = "58%", Kd = "1.22" },
            new OpRow { Name = "Doc", Side = "DEF", Rounds = "164", WinRate = "60%", Kd = "1.18" },
            new OpRow { Name = "Wamai", Side = "DEF", Rounds = "98", WinRate = "55%", Kd = "1.09" },
        ];
        profile.Maps =
        [
            new MapRow { Name = "Bank", Matches = "22", WinRate = "64%", Kd = "1.52" },
            new MapRow { Name = "Kanal", Matches = "18", WinRate = "55%", Kd = "1.28" },
            new MapRow { Name = "Clubhouse", Matches = "15", WinRate = "67%", Kd = "1.61" },
            new MapRow { Name = "Chalet", Matches = "11", WinRate = "50%", Kd = "1.19" },
        ];
        profile.Alts =
        [
            new AltVm { Name = "SincereJoya", Platform = "PC", Detail = "Previous name", ProfileId = "sample-profile" },
            new AltVm { Name = "jumpmaster-", Platform = "PS", Detail = "Emerald", ProfileId = "sample-ps" },
        ];
    }

    static List<HistoryMatch> SampleMatches()
    {
        HistoryPlayer P(string name, string id, string rank, string color, string op, string k, string d, string a, string kd, string hs, string score, string ban = "") => new()
        {
            Name = name, ProfileId = id, Rank = rank, RankColor = color, Operator = op,
            Kills = k, Deaths = d, Assists = a, Kd = kd, Hs = hs, Score = score, Ban = ban,
        };
        var allies = new List<HistoryPlayer>
        {
            P("jumpmaster-", "sample-profile", "Legend I", "#f6e7a8", "Ash", "6", "3", "2", "2.00", "48%", "2480"),
            P("ash.main", "sample-ash", "Legend III", "#f6e7a8", "Iana", "4", "4", "1", "1.00", "41%", "1910"),
            P("mira.k", "sample-mira", "Champion III", "#e23d5a", "Mira", "2", "5", "3", "0.40", "33%", "1420", "Banned"),
            P("rook", "sample-rook", "Diamond I", "#b48cff", "Rook", "3", "3", "2", "1.00", "39%", "1660"),
            P("pulse", "sample-pulse", "Emerald II", "#3ecf8e", "Pulse", "1", "4", "0", "0.25", "20%", "980"),
        };
        var enemies = new List<HistoryPlayer>
        {
            P("n0va", "sample-nova", "Champion V", "#e23d5a", "Azami", "5", "2", "1", "2.50", "52%", "2310"),
            P("kaid.tv", "sample-kaid", "Diamond I", "#b48cff", "Kaid", "3", "4", "2", "0.75", "36%", "1740"),
            P("echo.gg", "sample-echo", "Platinum V", "#4fd2c4", "Echo", "4", "3", "1", "1.33", "42%", "1880"),
            P("lyl", "sample-lyl", "Gold I", "#e0b84a", "Ash", "7", "2", "0", "3.50", "61%", "2600"),
            P("rookie", "sample-rookie", "Copper V", "#b15a3c", "Sledge", "1", "6", "1", "0.17", "18%", "720"),
        };
        return
        [
            new HistoryMatch
            {
                Id = "match-bank-441",
                Map = "Bank", Playlist = "Ranked", When = "2h ago", Outcome = "Win", OutcomeColor = "#3dcc7a",
                Score = "4 - 2", Rp = "+28 RP", RpColor = "#3dcc7a", Rank = "Legend I", RankColor = "#f6e7a8",
                Kills = "6", Deaths = "3", Assists = "2", Kd = "2.00", Hs = "48%", Operators = "Ash, Nomad",
                Duration = "24 min", Server = "wem", StatsUrl = StatsCcLinks.ForMatch("match-bank-441", "jumpmaster-", "sample-profile"),
                Rounds = [new() { Side = "ATK", Result = "W" }, new() { Side = "DEF", Result = "L" }, new() { Side = "ATK", Result = "W" }, new() { Side = "DEF", Result = "W" }, new() { Side = "ATK", Result = "W" }, new() { Side = "DEF", Result = "L" }],
                TeamA = allies, TeamB = enemies,
            },
            new HistoryMatch
            {
                Id = "",
                Map = "Kanal", Playlist = "Quick Match", When = "Dec 16 21:58", Outcome = "Loss", OutcomeColor = "#f05252",
                Score = "3 - 4", Rp = "-19 RP", RpColor = "#f05252", Rank = "Champion V", RankColor = "#e23d5a",
                Kills = "2", Deaths = "5", Assists = "1", Kd = "0.40", Hs = "33%", Operators = "Ace",
                Duration = "21 min", StatsUrl = StatsCcLinks.ForMatch("", "jumpmaster-", "sample-profile"),
                Rounds = [new() { Side = "DEF", Result = "L" }, new() { Side = "ATK", Result = "W" }, new() { Side = "DEF", Result = "L" }],
                TeamA = allies, TeamB = enemies,
            },
            new HistoryMatch
            {
                Id = "match-chalet-220",
                Map = "Chalet", Playlist = "Standard", When = "Dec 15 19:12", Outcome = "Win", OutcomeColor = "#3dcc7a",
                Score = "5 - 3", Rp = "+12 RP", RpColor = "#3dcc7a", Rank = "Diamond I", RankColor = "#b48cff",
                Kills = "4", Deaths = "3", Assists = "2", Kd = "1.33", Hs = "40%", Operators = "Thermite, Doc",
                Duration = "27 min", StatsUrl = StatsCcLinks.ForMatch("match-chalet-220", "jumpmaster-", "sample-profile"),
                TeamA = allies, TeamB = enemies,
            },
        ];
    }

    static List<GraphSample> SampleGraph()
    {
        var now = DateTimeOffset.UtcNow;
        GraphSample Point(int daysAgo, string season, double rp, double kd, double wr, double hs, double kpm, double matches) => new()
        {
            At = now.AddDays(-daysAgo), Season = season,
            Rp = rp, Kd = kd, Wr = wr, Hs = hs, Kpm = kpm, Matches = matches,
            HasRp = true, HasKd = true, HasWr = true, HasHs = true, HasKpm = true, HasMatches = true,
        };
        return
        [
            Point(1, "High Stakes", 5420, 1.52, 68, 51, 0.84, 3),
            Point(3, "High Stakes", 5360, 1.41, 62, 48, 0.79, 4),
            Point(6, "High Stakes", 5290, 1.33, 57, 46, 0.74, 2),
            Point(12, "High Stakes", 5180, 1.22, 54, 44, 0.71, 5),
            Point(24, "Daybreak", 4710, 1.18, 51, 42, 0.68, 3),
            Point(70, "Deadly Omen", 4480, 1.11, 49, 40, 0.66, 4),
            Point(200, "Commanding Force", 3640, 1.05, 47, 38, 0.61, 6),
            Point(400, "Heavy Mettle", 2910, 0.98, 44, 36, 0.55, 3),
        ];
    }

    static void FillLive(LiveModel live)
    {
        live.ScanStatus = "In match — press Tab to scan";
        live.StatsMode = "lifetime";
        live.TeamA =
        [
            Player("jumpmaster-", "Legend I #1", "#f6e7a8", "Champion I", "#e23d5a", "445", "842", "54%", "1.43", "0.81", "48%", "Ash, Nomad", "Doc, Wamai", "Legend I", "#f6e7a8", "", "6", "3", "2", "2.00", "2480", "28", "Ash"),
            Player("ash.main", "Legend III", "#f6e7a8", "Champion II", "#e23d5a", "390", "1204", "56%", "1.41", "0.90", "51%", "Ash, Iana", "Melusi, Smoke", "Legend II", "#f6e7a8", "", "4", "4", "1", "1.00", "1910", "34", "Iana"),
            Player("mira.k", "Champion I #12", "#e23d5a", "Champion III", "#e23d5a", "210", "430", "49%", "0.98", "0.70", "44%", "Thermite, Ace", "Mira, Kaid", "Champion I", "#e23d5a", "Banned", "2", "5", "3", "0.40", "1420", "41", "Mira"),
            Player("rook", "Champion III", "#e23d5a", "Champion IV", "#e23d5a", "88", "190", "47%", "0.91", "0.66", "39%", "Sledge, Buck", "Rook, Mute", "Champion V", "#e23d5a", "", "3", "3", "2", "1.00", "1660", "22", "Rook"),
            Player("pulse", "Champion V", "#e23d5a", "Diamond I", "#b48cff", "40", "70", "41%", "0.72", "0.55", "33%", "Fuze, Amaru", "Pulse, Castle", "Diamond I", "#b48cff", "", "1", "4", "0", "0.25", "980", "55", "Pulse"),
        ];
        live.TeamB =
        [
            Player("n0va", "Legend V", "#f6e7a8", "Legend IV", "#f6e7a8", "360", "990", "57%", "1.36", "0.88", "52%", "Zero, Flores", "Azami, Solis", "Legend V", "#f6e7a8", "", "5", "2", "1", "2.50", "2310", "19", "Azami"),
            Player("kaid.tv", "Legend II", "#f6e7a8", "Champion I", "#e23d5a", "275", "610", "53%", "1.18", "0.77", "46%", "Ace, Nomad", "Kaid, Mute", "Champion II", "#e23d5a", "", "3", "4", "2", "0.75", "1740", "37", "Kaid"),
            Player("echo.gg", "Champion II", "#e23d5a", "Champion V", "#e23d5a", "190", "340", "51%", "1.05", "0.74", "42%", "Hibana, Ying", "Echo, Lesion", "Champion IV", "#e23d5a", "", "4", "3", "1", "1.33", "1880", "26", "Echo"),
            Player("lyl", "Champion IV", "#e23d5a", "Diamond II", "#b48cff", "512", "80", "61%", "1.84", "0.90", "49%", "Ash, Zero", "Doc, Wamai", "Champion I", "#e23d5a", "", "7", "2", "0", "3.50", "2600", "18", "Ash"),
            Player("rookie", "Diamond I", "#b48cff", "Emerald I", "#3ecf8e", "88", "40", "48%", "1.05", "0.60", "40%", "Sledge", "Rook", "Diamond I", "#b48cff", "", "1", "6", "1", "0.17", "720", "63", "Sledge"),
        ];
        live.Map = "Bank";
        live.AvgA = "Avg  KD 1.18   WR 50%   HS 45%";
        live.AvgB = "Avg  KD 1.08   WR 50%   HS 43%";
        live.Rounds =
        [
            new RoundMarkVm { Text = "ATK", Color = "#3dcc7a" },
            new RoundMarkVm { Text = "DEF", Color = "#f05252" },
            new RoundMarkVm { Text = "ATK", Color = "#3dcc7a" },
            new RoundMarkVm { Text = "ATK", Color = "#3dcc7a" },
            new RoundMarkVm { Text = "DEF", Color = "#f05252" },
            new RoundMarkVm { Text = "DEF", Color = "#3dcc7a" },
        ];
    }

    static ChartPoint Pt(string label, double value) => new() { Label = label, Value = value };
    static RankBarVm Bar(double height, string color, string label, string rank) => new() { Height = height, Color = color, Label = label, RankName = rank };

    static BoardRow Row(string delta, string deltaColor, string rank, string name, string level, string wr, string kd, string rp, string badge, string badgeColor) =>
        new()
        {
            Delta = delta, DeltaColor = deltaColor, Rank = rank, Name = name,
            Initial = name.Length == 0 ? "?" : name[..1].ToUpperInvariant(),
            Level = level,
            WinRate = wr, Kd = kd, Rp = rp, Badge = badge, BadgeColor = badgeColor,
        };

    static LivePlayer Player(string name, string flex, string flexColor, string solo, string soloColor, string level, string matches, string wr, string kd, string kpm, string hs, string atk, string def, string max, string maxColor, string ban, string kills = "0", string deaths = "0", string assists = "0", string matchKd = "0.00", string score = "0", string ping = "0", string op = "") =>
        new()
        {
            Name = name, Flex = flex, FlexColor = flexColor, Solo = solo, SoloColor = soloColor,
            Level = level, Matches = matches, WinRate = wr, Kd = kd, Kpm = kpm, Hs = hs,
            Atk = atk, Def = def, Max = max, MaxColor = maxColor, Ban = ban, Hidden = name == "?",
            Kills = kills, Deaths = deaths, Assists = assists, MatchKd = matchKd, Score = score, Ping = ping, Operator = op,
        };
}
