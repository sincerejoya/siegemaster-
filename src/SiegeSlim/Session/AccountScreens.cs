using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

/// <summary>Keeps every screen that shows "you" on the account that is signed in now.</summary>
public sealed class AccountScreens(ShellModel shell, ISiegeData data, Action showSample, Action<Action> ui)
{
    string _shown = Key(data);

    static string Key(ISiegeData data) => data.SelfProfileId + "|" + data.AccountName;

    /// <summary>Call on the UI thread. Does nothing when it is still the same account, as after a session renewal.</summary>
    public async Task ChangedAsync(CancellationToken ct)
    {
        var now = Key(data);
        if (now == _shown) return;
        _shown = now;
        shell.AccountName = GameProfiles.ButtonLabel(data.AccountName, data.SelfProfileId);
        // The old account's numbers must not sit under the new name while the new ones load.
        ApplySeason(new PlayerHeader());
        if (shell.Live.IsSample) showSample();
        else MarkSelf();
        shell.Live.Refresh();
        shell.Refresh();
        await LoadSeasonAsync(ct);
    }

    public void MarkSelf()
    {
        if (shell.Live.IsSample) return;
        var id = data.SelfProfileId;
        var name = data.AccountName;
        foreach (var row in shell.Live.TeamA.Concat(shell.Live.TeamB))
        {
            var mine = string.IsNullOrWhiteSpace(row.ProfileId) || string.IsNullOrWhiteSpace(id)
                ? !string.IsNullOrWhiteSpace(name) && row.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                : row.ProfileId.Equals(id, StringComparison.OrdinalIgnoreCase);
            if (row.IsSelf == mine) continue;
            row.IsSelf = mine;
            row.Refresh();
        }
    }

    public async Task LoadSeasonAsync(CancellationToken ct)
    {
        var season = shell.Season;
        var id = data.SelfProfileId;
        season.Name = data.AccountName ?? "Your account";
        if (string.IsNullOrWhiteSpace(id))
        {
            season.Status = "Sign in with Ubisoft to load your current season.";
            season.Refresh();
            return;
        }
        season.Status = "Loading current season…";
        season.Refresh();
        try
        {
            var header = await data.RefreshHeaderAsync(id, ct);
            // Somebody else may have signed in while this was loading.
            ui(() => { if (data.SelfProfileId == id) ApplySeason(header); });
        }
        catch (Exception ex)
        {
            AppLog.Write("Season stats: " + ex.Message);
            ui(() =>
            {
                if (data.SelfProfileId != id) return;
                season.Status = AppSession.Friendly(ex);
                season.Refresh();
            });
        }
    }
    void ApplySeason(PlayerHeader header)
    {
        var season = shell.Season;
        var ranked = header.Ranked;
        season.Name = string.IsNullOrWhiteSpace(header.Username) ? (data.AccountName ?? "Your account") : header.Username;
        season.Season = SeasonNotifications.Label(header);
        season.Level = header.Level > 0 ? header.Level.ToString() : "—";
        season.Flex = header.Flex?.Name ?? "—";
        season.FlexColor = header.Flex?.Color ?? "#8b8d93";
        season.FlexRp = header.Flex?.Rp is int flexRp ? flexRp + " RP" : "";
        season.FlexTip = header.Flex is null ? "Flex rank unavailable" : "Flex · " + header.Flex.Name + (header.Flex.Rp is int rp ? " · " + rp + " RP" : "");
        season.Solo = header.Solo?.Name ?? "—";
        season.SoloColor = header.Solo?.Color ?? "#8b8d93";
        season.SoloRp = header.Solo?.Rp is int soloRp ? soloRp + " RP" : "";
        season.SoloTip = header.Solo is null ? "Solo/Duo rank unavailable" : "Solo/Duo · " + header.Solo.Name + (header.Solo.Rp is int srp ? " · " + srp + " RP" : "");
        season.Peak = header.MaxFlex?.Name ?? "—";
        season.PeakColor = header.MaxFlex?.Color ?? "#8b8d93";
        season.PeakRp = header.MaxFlex?.Rp is int peakRp ? peakRp + " RP" : "";
        season.PeakTip = header.MaxFlex is null ? "Lifetime peak rank and RP" : "Lifetime peak · " + header.MaxFlex.Name + (header.MaxFlex.Rp is int prp ? " · " + prp + " RP" : "");
        season.Matches = ranked is null ? "—" : ranked.Matches.ToString();
        season.Record = ranked is null ? "—" : ranked.Wins + " / " + ranked.Losses;
        season.WinRate = Fmt.Wr(ranked?.Wr);
        season.Kd = Fmt.Kd(ranked?.Kd);
        var kpm = ranked?.Kpm ?? (ranked is { Matches: > 0 } ? Math.Round(ranked.Kills / (double)ranked.Matches, 2) : null);
        season.Kpm = Fmt.Num(kpm);
        season.Hs = Fmt.Wr(ranked?.Hs ?? header.Hs);
        season.WrColor = StatTone.WinRate(season.WinRate);
        season.KdColor = StatTone.Kd(season.Kd);
        season.Status = season.Season + " · Ranked Flex and Solo for this account.";
        season.Refresh();
        shell.Refresh();
    }
}
