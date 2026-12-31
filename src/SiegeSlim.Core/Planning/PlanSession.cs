using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SiegeSlim.Core;

public sealed class PlanPeer
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public bool OnTeam { get; init; }
    public bool Accepted { get; internal set; }
    public bool AcceptedMe { get; internal set; }
    public bool Linked => Accepted && AcceptedMe;
    internal byte[] Key { get; init; } = [];
    internal byte[] PublicKey { get; init; } = [];
}

/// <summary>
/// Finds teammates in the same room and shares the plan with them. The service passes sealed messages along
/// and cannot read them. Each pair of apps agrees on its own key, and a plan only goes to a person who has
/// been let in on this side.
/// Not thread safe: call everything from one thread.
/// </summary>
public sealed class PlanSession : IDisposable
{
    const int MaxPeers = 12;
    readonly MatchKey _key;
    readonly string _name;
    readonly PlanBoard _board;
    readonly Action<string> _send;
    readonly ECDiffieHellman _ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    readonly byte[] _public;
    readonly Dictionary<string, PlanPeer> _peers = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Team { get; set; } = [];
    public IReadOnlyList<string> Enemies { get; set; } = [];
    /// <summary>On, a teammate named on your side of the scoreboard is let in without asking.</summary>
    public bool AutoLink { get; set; } = true;
    public IReadOnlyCollection<PlanPeer> Peers => _peers.Values;
    public event Action? Changed;

    public PlanSession(MatchKey key, string name, PlanBoard board, Action<string> send)
    {
        _key = key;
        _name = Trim(name);
        _board = board;
        _send = send;
        _public = _ecdh.ExportSubjectPublicKeyInfo();
    }

    public void Receive(string frame)
    {
        try
        {
            if (frame.Length > 400_000) return;
            using var json = JsonDocument.Parse(frame);
            var root = json.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "welcome":
                    foreach (var id in root.GetProperty("peers").EnumerateArray()) Hello(id.GetString()!);
                    Changed?.Invoke();
                    break;
                case "join":
                    Hello(root.GetProperty("id").GetString()!);
                    break;
                case "leave":
                    if (_peers.Remove(root.GetProperty("id").GetString()!)) Changed?.Invoke();
                    break;
                case "msg":
                    Message(root.GetProperty("from").GetString()!, root.GetProperty("data").GetString()!);
                    break;
            }
        }
        // A broken or forged message is dropped. It must never take the app down.
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or CryptographicException or ArgumentException or NullReferenceException) { }
    }

    /// <summary>The connection dropped, so nobody is reachable. Everyone gets a new id when it returns.</summary>
    public void Offline()
    {
        _peers.Clear();
        Changed?.Invoke();
    }

    public void Accept(string id)
    {
        if (!_peers.TryGetValue(id, out var peer) || peer.Accepted) return;
        peer.Accepted = true;
        SendTo(peer, new Note { Kind = "link" });
        if (peer.Linked) SendAll(peer);
        Changed?.Invoke();
    }

    /// <summary>Stops sharing with one person. They keep what they already have.</summary>
    public void Drop(string id)
    {
        if (!_peers.TryGetValue(id, out var peer) || !peer.Accepted) return;
        peer.Accepted = false;
        SendTo(peer, new Note { Kind = "unlink" });
        Changed?.Invoke();
    }

    public void Share(PlanItem item)
    {
        foreach (var peer in _peers.Values.Where(peer => peer.Linked)) SendTo(peer, new Note { Kind = "items", Items = [item] });
    }

    void Hello(string id)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new Greeting { Name = _name, Key = _public });
        Send(id, "h" + Convert.ToBase64String(Seal(_key.Secret, body, "hello"u8.ToArray())));
    }

    void Message(string from, string data)
    {
        if (data.Length < 2) return;
        var sealedBytes = Convert.FromBase64String(data[1..]);
        if (data[0] == 'h')
        {
            if (_peers.ContainsKey(from) || _peers.Count >= MaxPeers) return;
            var hello = JsonSerializer.Deserialize<Greeting>(Open(_key.Secret, sealedBytes, "hello"u8.ToArray()))!;
            using var theirs = ECDiffieHellman.Create();
            theirs.ImportSubjectPublicKeyInfo(hello.Key, out _);
            var shared = _ecdh.DeriveKeyFromHash(theirs.PublicKey, HashAlgorithmName.SHA256);
            var name = Trim(hello.Name);
            var onTeam = Team.Any(player => SameName(player, name)) && !Enemies.Any(player => SameName(player, name)) && !SameName(_name, name)
                && !_peers.Values.Any(peer => peer.OnTeam && SameName(peer.Name, name));
            var peer = new PlanPeer
            {
                Id = from,
                Name = name,
                OnTeam = onTeam,
                PublicKey = hello.Key,
                Key = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, _key.Secret, "pair"u8.ToArray()),
            };
            _peers[from] = peer;
            if (AutoLink && onTeam) Accept(from);
            else Changed?.Invoke();
            return;
        }
        if (data[0] != 'p' || !_peers.TryGetValue(from, out var sender)) return;
        var note = JsonSerializer.Deserialize<Note>(Open(sender.Key, sealedBytes, sender.PublicKey))!;
        switch (note.Kind)
        {
            case "link":
                if (sender.AcceptedMe) return;
                sender.AcceptedMe = true;
                if (sender.Linked) SendAll(sender);
                Changed?.Invoke();
                break;
            case "unlink":
                sender.AcceptedMe = false;
                Changed?.Invoke();
                break;
            case "items" when sender.Linked:
                var any = false;
                foreach (var item in note.Items) any |= _board.Merge(item);
                if (any) Changed?.Invoke();
                break;
        }
    }

    void SendAll(PlanPeer peer)
    {
        foreach (var part in _board.All.Chunk(40)) SendTo(peer, new Note { Kind = "items", Items = [.. part] });
    }

    void SendTo(PlanPeer peer, Note note) =>
        Send(peer.Id, "p" + Convert.ToBase64String(Seal(peer.Key, JsonSerializer.SerializeToUtf8Bytes(note), _public)));

    void Send(string to, string data) => _send(JsonSerializer.Serialize(new { t = "msg", to, data }));

    static byte[] Seal(byte[] key, byte[] body, byte[] context)
    {
        var sealedBytes = new byte[12 + 16 + body.Length];
        RandomNumberGenerator.Fill(sealedBytes.AsSpan(0, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(sealedBytes.AsSpan(0, 12), body, sealedBytes.AsSpan(28), sealedBytes.AsSpan(12, 16), context);
        return sealedBytes;
    }

    static byte[] Open(byte[] key, byte[] sealedBytes, byte[] context)
    {
        if (sealedBytes.Length < 28) throw new CryptographicException("Too short.");
        var body = new byte[sealedBytes.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(sealedBytes.AsSpan(0, 12), sealedBytes.AsSpan(28), sealedBytes.AsSpan(12, 16), body, context);
        return body;
    }

    static string Trim(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).Take(32).ToArray()).Trim();
        return clean.Length == 0 ? "Unknown player" : clean;
    }

    /// <summary>Scoreboard names come from reading the screen, so one wrong character is allowed in longer names.</summary>
    public static bool SameName(string? a, string? b)
    {
        string x = Fold(a), y = Fold(b);
        if (x.Length < 2 || y.Length < 2) return false;
        if (x == y) return true;
        if (Math.Min(x.Length, y.Length) < 6 || Math.Abs(x.Length - y.Length) > 1) return false;
        var i = 0;
        while (i < x.Length && i < y.Length && x[i] == y[i]) i++;
        var (restX, restY) = (x[i..], y[i..]);
        return x.Length == y.Length ? restX[1..] == restY[1..] : x.Length > y.Length ? restX[1..] == restY : restX == restY[1..];

        static string Fold(string? name) => new((name ?? "").Trim().ToLowerInvariant()
            .Select(c => c switch { 'o' => '0', 'l' or 'i' or '|' => '1', _ => c }).ToArray());
    }

    /// <summary>One spelling per player for a pick, so two scans of the same name edit the same pick.</summary>
    public static string PickName(string name)
    {
        var clean = new string(name.Trim().ToLowerInvariant().Select(c => c switch { 'o' => '0', 'l' or 'i' or '|' => '1', _ => c }).Take(32).ToArray());
        return clean.Length == 0 ? "?" : clean;
    }

    public void Dispose() => _ecdh.Dispose();

    sealed class Greeting
    {
        public string Name { get; set; } = "";
        public byte[] Key { get; set; } = [];
    }

    sealed class Note
    {
        public string Kind { get; set; } = "";
        public List<PlanItem> Items { get; set; } = [];
    }
}
