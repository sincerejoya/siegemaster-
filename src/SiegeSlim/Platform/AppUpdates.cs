using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json.Nodes;
using SiegeSlim.Core;
using Velopack;
using Velopack.Sources;

namespace SiegeSlim;

/// <summary>
/// Velopack feed against GitHub Releases. A check is quiet. An install never starts while RainbowSix.exe is running.
/// </summary>
public sealed class AppUpdates
{
    public static string AssemblyVersion
    {
        get
        {
            var version = typeof(AppUpdates).Assembly.GetName().Version;
            if (version is null) return "0.1.12";
            var build = version.Build < 0 ? 0 : version.Build;
            return version.Major + "." + version.Minor + "." + build;
        }
    }

    public static string BakedRepository =>
        typeof(AppUpdates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UpdateRepository")?.Value?.Trim() ?? "";

    readonly ISiegeData _data;
    readonly ISecretStore _secrets;
    readonly Func<CancellationToken> _token;
    readonly SemaphoreSlim _gate = new(1, 1);
    UpdateManager? _manager;
    UpdateInfo? _offer;
    int _waiting;

    public event Action? Changed;

    public string Current { get; private set; } = AssemblyVersion;
    public string Latest { get; private set; } = "";
    public string Notes { get; private set; } = "";
    public string Status { get; private set; } = "Nothing is checked until a GitHub repository or feed URL is set.";
    public string Notice { get; private set; } = "";
    public bool NoticeVisible { get; private set; }
    public bool CanApply { get; private set; }
    public bool TokenSaved => !string.IsNullOrWhiteSpace(_secrets.Load().UpdateToken);

    public AppUpdates(ISiegeData data, ISecretStore secrets, Func<CancellationToken> token)
    {
        _data = data;
        _secrets = secrets;
        _token = token;
    }

    public void Dismiss()
    {
        NoticeVisible = false;
        Changed?.Invoke();
    }

    public async Task ResumeOrCheckAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(6), _token()).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_data.Preferences.UpdateApplyRequested)
        {
            await ApplyAsync().ConfigureAwait(false);
            return;
        }
        await CheckAsync(quiet: true).ConfigureAwait(false);
    }

    public Task QuietCheckAsync() => CheckAsync(quiet: true);

    public async Task CheckAsync(bool quiet)
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            var prefs = _data.Preferences;
            if (quiet && !UpdatePolicy.Due(prefs.UpdateCheckedAt, DateTimeOffset.UtcNow)) return;

            var feed = UpdatePolicy.ResolveFeed(prefs.UpdateFeedUrl, prefs.UpdateRepository, BakedRepository);
            if (feed is null)
            {
                Status = "No update feed is set. A GitHub Actions build fills this in from the repository, or type owner/name here.";
                CanApply = false;
                if (!quiet) NoticeVisible = false;
                return;
            }

            if (!OperatingSystem.IsWindows())
            {
                Status = "Version " + Current + ". Update & restart runs in the Windows install. Feed " + feed + ".";
                CanApply = false;
                return;
            }

            var channel = UpdatePolicy.Channel(prefs.UpdateChannel);
            _manager = CreateManager(feed, channel);
            if (_manager.CurrentVersion is { } installed) Current = installed.ToString();

            if (!_manager.IsInstalled)
            {
                CanApply = false;
                NoticeVisible = false;
                if (quiet)
                {
                    Status = "Version " + Current + ". This copy was not installed by Setup.exe, so it cannot apply an update.";
                    return;
                }
                await DescribeRemoteAsync(feed, channel == UpdatePolicy.Beta).ConfigureAwait(false);
                Stamp();
                return;
            }

            var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
            Stamp();
            if (info is null)
            {
                Latest = Current;
                Notes = "";
                CanApply = false;
                NoticeVisible = false;
                Status = "You're on " + Current + ". No newer " + channel + " release.";
                if (prefs.UpdateApplyRequested)
                {
                    prefs.UpdateApplyRequested = false;
                    _data.SavePreferences();
                }
                return;
            }

            Remember(info);
            var game = ProcessWatch.GameIsOpen();
            Notice = game
                ? "Update " + Latest + " is available. Rainbow Six is open, so it will not install until the game closes."
                : "Update " + Latest + " is available.";
            NoticeVisible = true;
            CanApply = true;
            Status = Notice;
        }
        catch (Exception ex)
        {
            CanApply = _offer is not null;
            Status = "Update check failed. " + ex.Message;
            AppLog.Write("Update check failed: " + ex.Message);
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
        }
    }

    public async Task ApplyAsync()
    {
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            var prefs = _data.Preferences;
            prefs.UpdateApplyRequested = true;
            _data.SavePreferences();

            var feed = UpdatePolicy.ResolveFeed(prefs.UpdateFeedUrl, prefs.UpdateRepository, BakedRepository);
            if (feed is null)
            {
                Status = "Set a GitHub repository or feed URL first.";
                return;
            }
            if (!OperatingSystem.IsWindows())
            {
                Status = "Update & restart runs in the Windows install.";
                return;
            }

            _manager ??= CreateManager(feed, UpdatePolicy.Channel(prefs.UpdateChannel));
            if (!_manager.IsInstalled)
            {
                CanApply = false;
                Status = "This copy was not installed by Setup.exe. Install a release, then use Update & restart.";
                return;
            }

            var pending = _manager.UpdatePendingRestart;
            if (pending is null)
            {
                _offer ??= await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
                if (_offer is null)
                {
                    Status = "No update is available.";
                    CanApply = false;
                    NoticeVisible = false;
                    prefs.UpdateApplyRequested = false;
                    _data.SavePreferences();
                    return;
                }
                Remember(_offer);
            }
            else
            {
                Latest = pending.Version.ToString();
                Notes = NotesOf(pending);
            }

            if (!UpdatePolicy.MayApply(ProcessWatch.GameIsOpen()))
            {
                Status = "Downloaded updates wait here. Rainbow Six is open, so " + Latest + " will install when the game closes.";
                Notice = Status;
                NoticeVisible = true;
                CanApply = true;
                return;
            }

            if (pending is null && _offer is not null)
            {
                Status = "Downloading " + Latest + "…";
                Changed?.Invoke();
                await _manager.DownloadUpdatesAsync(_offer, progress =>
                {
                    Status = "Downloading " + Latest + " (" + progress + "%)…";
                    Changed?.Invoke();
                }).ConfigureAwait(false);
                pending = _manager.UpdatePendingRestart ?? _offer.TargetFullRelease;
            }

            if (pending is null) return;
            if (!UpdatePolicy.MayApply(ProcessWatch.GameIsOpen()))
            {
                Status = Latest + " is ready. Rainbow Six is open, so it will install when the game closes.";
                Notice = Status;
                NoticeVisible = true;
                return;
            }

            Status = "Installing " + Latest + " and restarting…";
            Changed?.Invoke();
            _manager.ApplyUpdatesAndRestart(pending);
        }
        catch (Exception ex)
        {
            Status = "The update did not start. " + ex.Message;
            AppLog.Write("Update apply failed: " + ex.Message);
        }
        finally
        {
            _gate.Release();
            Changed?.Invoke();
            if (_data.Preferences.UpdateApplyRequested && ProcessWatch.GameIsOpen())
                _ = WaitForGameAsync();
        }
    }

    /// <summary>Called on Exit. Applies a requested update only when the game is closed.</summary>
    public void ApplyOnExitIfReady()
    {
        try
        {
            if (!_data.Preferences.UpdateApplyRequested) return;
            if (!UpdatePolicy.MayApply(ProcessWatch.GameIsOpen())) return;
            if (_manager?.UpdatePendingRestart is not { } pending) return;
            _manager.ApplyUpdatesAndExit(pending);
        }
        catch (Exception ex)
        {
            AppLog.Write("Update on exit failed: " + ex.Message);
        }
    }

    async Task WaitForGameAsync()
    {
        if (Interlocked.Exchange(ref _waiting, 1) == 1) return;
        try
        {
            var token = _token();
            while (ProcessWatch.GameIsOpen())
            {
                await Task.Delay(TimeSpan.FromSeconds(20), token).ConfigureAwait(false);
            }
            await ApplyAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            Interlocked.Exchange(ref _waiting, 0);
        }
    }

    UpdateManager CreateManager(string feed, string channel)
    {
        var token = _secrets.Load().UpdateToken;
        if (string.IsNullOrWhiteSpace(token)) token = null;
        var beta = channel == UpdatePolicy.Beta;
        IUpdateSource source = UpdatePolicy.IsGitHubRepo(feed)
            ? new GithubSource(feed, token, beta)
            : new SimpleWebSource(feed);
        return new UpdateManager(source, new UpdateOptions
        {
            ExplicitChannel = channel,
            AllowVersionDowngrade = true,
        });
    }

    void Remember(UpdateInfo info)
    {
        _offer = info;
        Latest = info.TargetFullRelease.Version.ToString();
        Notes = NotesOf(info.TargetFullRelease);
        if (info.IsDowngrade)
            Notes = "This moves off the current version." + (Notes.Length == 0 ? "" : "\n\n" + Notes);
    }

    static string NotesOf(VelopackAsset asset) =>
        string.IsNullOrWhiteSpace(asset.NotesMarkdown) ? "" : asset.NotesMarkdown.Trim();

    async Task DescribeRemoteAsync(string feed, bool beta)
    {
        var repo = UpdatePolicy.GitHubRepo(feed);
        if (repo is null)
        {
            Status = "Version " + Current + ". This copy was not installed by Setup.exe. Feed " + feed + ".";
            Latest = "";
            return;
        }

        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SiegeMaster/" + Current);
        var token = _secrets.Load().UpdateToken;
        if (!string.IsNullOrWhiteSpace(token))
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        var url = "https://api.github.com/repos/" + repo.Value.Owner + "/" + repo.Value.Name + "/releases?per_page=10";
        var json = await http.GetStringAsync(url, _token()).ConfigureAwait(false);
        var releases = JsonNode.Parse(json)?.AsArray();
        JsonNode? match = null;
        if (releases is not null)
        {
            foreach (var release in releases)
            {
                var pre = release?["prerelease"]?.GetValue<bool>() ?? false;
                if (pre == beta)
                {
                    match = release;
                    break;
                }
            }
        }
        if (match is null)
        {
            Latest = "";
            Notes = "";
            Status = "Version " + Current + ". No " + (beta ? "beta" : "stable") + " release is published yet. This copy was not installed by Setup.exe.";
            return;
        }
        Latest = (match["tag_name"]?.ToString() ?? "").TrimStart('v');
        var body = match["body"]?.ToString() ?? "";
        Notes = body.Length > 800 ? body[..800] : body;
        Status = "Latest " + (beta ? "beta" : "stable") + " release is " + Latest
            + ". This copy is " + Current + " and was not installed by Setup.exe, so Update & restart stays off.";
    }

    void Stamp()
    {
        _data.Preferences.UpdateCheckedAt = DateTimeOffset.UtcNow;
        _data.SavePreferences();
    }
}
