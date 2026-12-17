namespace SiegeSlim.Core;

public sealed class TtlCache
{
    readonly Dictionary<string, (DateTimeOffset Expires, object Value)> _items = new();
    readonly object _gate = new();

    public async Task<T> GetOrAddAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var hit) && hit.Expires > DateTimeOffset.UtcNow && hit.Value is T typed)
                return typed;
        }
        var value = await factory(ct).ConfigureAwait(false);
        lock (_gate)
            _items[key] = (DateTimeOffset.UtcNow.Add(ttl), value!);
        return value;
    }

    public void Clear()
    {
        lock (_gate) _items.Clear();
    }
}
