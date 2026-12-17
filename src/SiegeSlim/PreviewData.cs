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
                Certainty = "Confirmed",
                CertaintyColor = "#3dcc7a",
                Headline = "Rollback: +48 RP restored, banned player mira.k from your Bank Ranked match on Dec 12",
                Detail = "That match left recent history. The roster was complete and mira.k is the only banned account on it. Ban status is from stats.cc. reputation.gg is not queried.",
                ProfileId = "sample-mira",
            },
            new RollbackRow
            {
                When = "Dec 9 21:40",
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
            Bar(22, "#b48cff", "D", "Diamond III"), Bar(16, "#b48cff", "", "Diamond I"), Bar(10, "#e23d5a", "Ch", "Champion"),
        ];
        board.Rows =
        [
            Row("▲", "#3dcc7a", "1", "lyl", "512", "61.2%", "1.84", "9,842", "Champion", "#e23d5a"),
            Row("▲", "#3dcc7a", "2", "Huvabuba", "488", "59.4%", "1.71", "9,610", "Champion", "#e23d5a"),
            Row("▼", "#f05252", "3", "Zakariyuh", "470", "58.1%", "1.66", "9,404", "Champion", "#e23d5a"),
            Row("•", "#8b8d93", "4", "n0va", "455", "57.0%", "1.52", "8,990", "Diamond I", "#b48cff"),
            Row("▲", "#3dcc7a", "5", "mira.k", "441", "56.4%", "1.48", "8,772", "Diamond II", "#b48cff"),
            Row("▼", "#f05252", "6", "ash.main", "420", "55.1%", "1.41", "8,510", "Diamond III", "#b48cff"),
            Row("▲", "#3dcc7a", "7", "kaid.tv", "399", "54.8%", "1.37", "8,240", "Emerald I", "#3ecf8e"),
            Row("•", "#8b8d93", "8", "rookie", "380", "53.2%", "1.29", "7,980", "Emerald II", "#3ecf8e"),
        ];
    }

    static void FillProfile(ProfileModel profile)
    {
        profile.Name = "jumpmaster-";
        profile.Level = "445";
        profile.LastPlayed = "Last played 11 minutes ago";
        profile.RankName = "Platinum III";
        profile.RankColor = "#4fd2c4";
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
            new SeasonVm { Name = "High Stakes", Flex = "Platinum III", FlexColor = "#4fd2c4", FlexRp = "3,275 RP", Solo = "Gold I", SoloColor = "#e0b84a", SoloRp = "2,410 RP" },
            new SeasonVm { Name = "Daybreak", Flex = "Gold II", FlexColor = "#e0b84a", FlexRp = "2,860 RP", Solo = "Silver I", SoloColor = "#c5c8ce", SoloRp = "1,940 RP" },
            new SeasonVm { Name = "Deadly Omen", Flex = "Gold III", FlexColor = "#e0b84a", FlexRp = "2,510 RP", Solo = "Gold I", SoloColor = "#e0b84a", SoloRp = "2,220 RP" },
        ];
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

    static void FillLive(LiveModel live)
    {
        live.TeamA =
        [
            Player("jumpmaster-", "Plat III", "#4fd2c4", "Gold I", "#e0b84a", "445", "842", "54%", "1.43", "0.81", "48%", "Ash, Nomad", "Doc, Wamai", "Emerald", "#3ecf8e", ""),
            Player("ash.main", "Diamond III", "#b48cff", "Plat I", "#4fd2c4", "390", "1204", "56%", "1.41", "0.90", "51%", "Ash, Iana", "Melusi, Smoke", "Diamond", "#b48cff", ""),
            Player("?", "?", "#8b8d93", "?", "#8b8d93", "?", "?", "?", "?", "?", "?", "?", "?", "?", "#8b8d93", ""),
            Player("mira.k", "Gold II", "#e0b84a", "Gold II", "#e0b84a", "210", "430", "49%", "0.98", "0.70", "44%", "Thermite, Ace", "Mira, Kaid", "Plat", "#4fd2c4", "Banned"),
            Player("rook", "Silver I", "#c5c8ce", "Silver III", "#c5c8ce", "88", "190", "47%", "0.91", "0.66", "39%", "Sledge, Buck", "Rook, Mute", "Gold", "#e0b84a", ""),
        ];
        live.TeamB =
        [
            Player("n0va", "Emerald II", "#3ecf8e", "Plat II", "#4fd2c4", "360", "990", "57%", "1.36", "0.88", "52%", "Zero, Flores", "Azami, Solis", "Diamond", "#b48cff", ""),
            Player("kaid.tv", "Plat I", "#4fd2c4", "Plat III", "#4fd2c4", "275", "610", "53%", "1.18", "0.77", "46%", "Ace, Nomad", "Kaid, Mute", "Emerald", "#3ecf8e", ""),
            Player("echo.gg", "Gold I", "#e0b84a", "Gold III", "#e0b84a", "190", "340", "51%", "1.05", "0.74", "42%", "Hibana, Ying", "Echo, Lesion", "Plat", "#4fd2c4", ""),
            Player("?", "?", "#8b8d93", "?", "#8b8d93", "?", "?", "?", "?", "?", "?", "?", "?", "?", "#8b8d93", ""),
            Player("pulse", "Bronze I", "#c4895a", "Copper I", "#b15a3c", "40", "70", "41%", "0.72", "0.55", "33%", "Fuze, Amaru", "Pulse, Castle", "Silver", "#c5c8ce", ""),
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

    static LivePlayer Player(string name, string flex, string flexColor, string solo, string soloColor, string level, string matches, string wr, string kd, string kpm, string hs, string atk, string def, string max, string maxColor, string ban) =>
        new()
        {
            Name = name, Flex = flex, FlexColor = flexColor, Solo = solo, SoloColor = soloColor,
            Level = level, Matches = matches, WinRate = wr, Kd = kd, Kpm = kpm, Hs = hs,
            Atk = atk, Def = def, Max = max, MaxColor = maxColor, Ban = ban, Hidden = name == "?",
        };
}
