using System.Security.Cryptography;
using System.Text;

namespace SiegeSlim.Core;

/// <summary>
/// Memory and disk cache for remote GET bodies, with one in-flight call per key,
/// a slow send pace, and a host-wide cooldown after HTTP 429.
/// </summary>
public sealed class StatsCache
{
    readonly string? _directory;
    readonly object _gate = new();
    readonly Dictionary<string, Entry> _memory = new(StringComparer.Ordinal);
    readonly Dictionary<string, Task<string>> _flight = new(StringComparer.Ordinal);
    readonly SemaphoreSlim _pace = new(1, 1);
    DateTimeOffset _nextSend = DateTimeOffset.MinValue;
    DateTimeOffset _blockedUntil = DateTimeOffset.MinValue;
    int _strikes;

    public StatsCache(string? directory = null)
    {
        _directory = directory;
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
    }

    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;
    public Func<TimeSpan, CancellationToken, Task> Wait { get; set; } = Task.Delay;
    public TimeSpan Spacing { get; set; } = TimeSpan.FromMilliseconds(550);
    public string HostName { get; set; } = "stats.cc";
    public string? Notice { get; set; }

    public static string CacheDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SiegeMaster", "cache");

    public async Task<string> GetAsync(string key, TimeSpan ttl, Func<CancellationToken, Task<string>> fetch, CancellationToken ct, bool keep = true)
    {
        if (TryFresh(key, out var fresh)) return fresh;
        Task<string> work;
        lock (_gate)
        {
            if (_flight.TryGetValue(key, out var pending))
                work = pending;
            else
            {
                work = LoadAsync(key, ttl, fetch, ct, keep);
                _flight[key] = work;
            }
        }
        try
        {
            return await work.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (_flight.TryGetValue(key, out var current) && current == work)
                    _flight.Remove(key);
            }
        }
    }

    public async Task PaceAsync(CancellationToken ct)
    {
        await _pace.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var wait = _nextSend - Clock();
            if (wait > TimeSpan.Zero)
                await Wait(wait, ct).ConfigureAwait(false);
            _nextSend = Clock() + Spacing;
        }
        finally
        {
            _pace.Release();
        }
    }

    public void Invalidate()
    {
        lock (_gate) _memory.Clear();
        Notice = null;
        if (string.IsNullOrWhiteSpace(_directory) || !Directory.Exists(_directory)) return;
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            try { File.Delete(file); }
            catch (IOException) { /* the next read misses */ }
        }
    }

    async Task<string> LoadAsync(string key, TimeSpan ttl, Func<CancellationToken, Task<string>> fetch, CancellationToken ct, bool keep)
    {
        if (Clock() < _blockedUntil)
        {
            if (TryAny(key, out var stale)) return stale;
            throw Cooldown();
        }
        await PaceAsync(ct).ConfigureAwait(false);
        try
        {
            var body = await fetch(ct).ConfigureAwait(false);
            _strikes = 0;
            Notice = null;
            if (keep) Store(key, body, ttl);
            return body;
        }
        catch (ApiException ex) when (ex.Status == 429)
        {
            var wait = ex.RetryAfter ?? Backoff();
            _blockedUntil = Clock() + wait;
            _strikes++;
            Notice = "Rate limited by " + HostName + " — showing cached data (retry in " + Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) + "s)";
            if (TryAny(key, out var stale)) return stale;
            throw new ApiException(Notice, 429, ex.Kind, wait);
        }
    }

    TimeSpan Backoff() => _strikes switch
    {
        0 => TimeSpan.FromSeconds(15),
        1 => TimeSpan.FromSeconds(30),
        _ => TimeSpan.FromSeconds(60),
    };

    ApiException Cooldown()
    {
        var wait = _blockedUntil - Clock();
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
        Notice = "Rate limited by " + HostName + " — showing cached data (retry in " + Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) + "s)";
        return new ApiException(Notice, 429, "rate_limited", wait);
    }

    bool TryFresh(string key, out string body) => TryRead(key, freshOnly: true, out body);

    bool TryAny(string key, out string body) => TryRead(key, freshOnly: false, out body);

    bool TryRead(string key, bool freshOnly, out string body)
    {
        lock (_gate)
        {
            if (_memory.TryGetValue(key, out var entry) && (!freshOnly || entry.Expires > Clock()))
            {
                body = entry.Body;
                return true;
            }
        }
        body = "";
        if (string.IsNullOrWhiteSpace(_directory)) return false;
        var path = Path.Combine(_directory, FileName(key));
        if (!File.Exists(path)) return false;
        string text;
        try { text = File.ReadAllText(path); }
        catch (IOException) { return false; }
        var split = text.IndexOf('\n');
        if (split <= 0 || !long.TryParse(text[..split], out var ticks)) return false;
        var expires = new DateTimeOffset(ticks, TimeSpan.Zero);
        if (freshOnly && expires <= Clock()) return false;
        body = text[(split + 1)..];
        lock (_gate) _memory[key] = new Entry(body, expires);
        return true;
    }

    void Store(string key, string body, TimeSpan ttl)
    {
        var expires = Clock() + ttl;
        lock (_gate) _memory[key] = new Entry(body, expires);
        if (string.IsNullOrWhiteSpace(_directory)) return;
        var path = Path.Combine(_directory, FileName(key));
        var payload = expires.UtcTicks + "\n" + body;
        try { File.WriteAllText(path, payload); }
        catch (IOException) { /* memory still holds it */ }
    }

    static string FileName(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(hash) + ".json";
    }

    readonly record struct Entry(string Body, DateTimeOffset Expires);
}
