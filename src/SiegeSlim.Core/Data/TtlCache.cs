namespace SiegeSlim.Core;

public sealed class TtlCache
{
    readonly Dictionary<string, (DateTimeOffset Expires, object Value)> _items = new();
    readonly Dictionary<string, Task> _flight = new();
    readonly object _gate = new();

    public async Task<T> GetOrAddAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T>> factory, CancellationToken ct)
    {
        Task<T> work;
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var hit) && hit.Expires > DateTimeOffset.UtcNow && hit.Value is T typed)
                return typed;
            if (_flight.TryGetValue(key, out var pending) && pending is Task<T> same)
                work = same;
            else
            {
                work = factory(ct);
                _flight[key] = work;
            }
        }
        try
        {
            var value = await work.ConfigureAwait(false);
            lock (_gate)
                _items[key] = (DateTimeOffset.UtcNow.Add(ttl), value!);
            return value;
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

    public void Clear()
    {
        lock (_gate) _items.Clear();
    }
}
