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
    /// <summary>Their colour on the plan. Null until they say, and always null for apps from before locked colours.</summary>
    public int? Color { get; internal set; }
    /// <summary>Their app knows colours and votes.</summary>
    public bool CanVote { get; internal init; }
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
    const int Version = 2;
    public const int Colors = 5;
    public static readonly TimeSpan VoteTime = TimeSpan.FromSeconds(30);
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

    /// <summary>Your colour. While you are linked it only changes when a teammate already has it.</summary>
    public int Color { get; private set; }
    public event Action<int>? ColorChanged;

    readonly List<PlanVote> _votes = [];
    /// <summary>The suggestion to show now. Others wait their turn.</summary>
    public PlanVote? Vote => _votes.FirstOrDefault(vote => vote.Ready);
    public bool Suggesting => _votes.Any(vote => vote.From is null);
    /// <summary>A vote ended: the suggestion, and whether it passed. Null means it was called off.</summary>
    public event Action<PlanVote, bool?>? Decided;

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
                    Left(root.GetProperty("id").GetString()!);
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
        CallOffAll(_ => true);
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
        Unlinked(id);
        Changed?.Invoke();
    }

    public void Share(PlanItem item) => Share([item]);

    public void Share(IReadOnlyCollection<PlanItem> items)
    {
        foreach (var part in items.Chunk(40)) Tell(new Note { Kind = "items", Items = [.. part] });
    }

    void Tell(Note note)
    {
        foreach (var peer in _peers.Values.Where(peer => peer.Linked)) SendTo(peer, note);
    }

    /// <summary>Your own choice of colour. Refused while you are linked.</summary>
    public bool SetColor(int color)
    {
        if (color is < 0 or >= Colors || _peers.Values.Any(peer => peer.Linked)) return false;
        Color = color;
        return true;
    }

    // Both sides see the same two keys, so they agree on who keeps a colour without asking each other.
    void SettleColor()
    {
        var clash = _peers.Values.Any(peer => peer.Linked && peer.Color == Color && peer.PublicKey.AsSpan().SequenceCompareTo(_public) < 0);
        if (!clash) return;
        var taken = _peers.Values.Where(peer => peer.Linked).Select(peer => peer.Color).ToHashSet();
        var free = Enumerable.Range(0, Colors).Where(color => !taken.Contains(color)).ToList();
        if (free.Count == 0) return;
        Color = free[0];
        Tell(new Note { Kind = "color", Color = Color });
        ColorChanged?.Invoke(Color);
    }

    /// <summary>Asks the linked teammates to vote on a play. False when nobody can, or your last one is still open.</summary>
    public bool Suggest(PlanPlay play, DateTime now)
    {
        var voters = _peers.Values.Where(peer => peer.Linked && peer.CanVote).ToList();
        if (voters.Count == 0 || Suggesting || !play.IsValid) return false;
        var mine = play with { Id = Guid.NewGuid().ToString("N"), Items = play.Items.Select(item => item with { Who = Color.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList() };
        var vote = new PlanVote { Play = mine, FromName = _name, Started = now, Mine = true, Yes = 1, Total = voters.Count + 1, Voters = voters.Select(peer => peer.Id).ToHashSet(StringComparer.Ordinal) };
        _votes.Add(vote);
        foreach (var peer in voters)
            foreach (var part in mine.Items.Chunk(30))
                SendTo(peer, new Note { Kind = "play", PlayId = mine.Id, Name = mine.Name, Board = mine.Board, Count = mine.Items.Count, Total = vote.Total, Items = [.. part] });
        Changed?.Invoke();
        return true;
    }

    public void CastVote(string playId, bool yes)
    {
        var vote = _votes.FirstOrDefault(vote => vote.Play.Id == playId && vote.From is not null && vote.Mine is null);
        if (vote is null || !_peers.TryGetValue(vote.From!, out var peer)) return;
        vote.Mine = yes;
        SendTo(peer, new Note { Kind = "vote", PlayId = playId, Yes = yes });
        Changed?.Invoke();
    }

    /// <summary>Takes your own suggestion back.</summary>
    public void CancelSuggestion()
    {
        if (_votes.FirstOrDefault(vote => vote.From is null) is not { } vote) return;
        End(vote, null);
    }

    /// <summary>Ends votes that ran out of time. Call it now and then while a vote is open.</summary>
    public void Tick(DateTime now)
    {
        foreach (var vote in _votes.ToList())
        {
            // The suggester decides. A little longer here, in case their answer is on its way.
            if (vote.From is null && now - vote.Started > VoteTime) End(vote, vote.Yes > vote.No && vote.Votes.ContainsValue(true));
            else if (vote.From is not null && now - vote.Started > VoteTime + TimeSpan.FromSeconds(10)) End(vote, null);
        }
    }

    void Count(PlanVote vote)
    {
        vote.Yes = 1 + vote.Votes.Values.Count(yes => yes);
        vote.No = vote.Votes.Values.Count(yes => !yes);
        vote.Total = 1 + vote.Voters.Count;
        if (vote.Voters.Count == 0) End(vote, null);
        else if (vote.Yes * 2 > vote.Total && vote.Votes.ContainsValue(true)) End(vote, true);
        else if (vote.No * 2 >= vote.Total) End(vote, false);
        else
        {
            foreach (var id in vote.Voters)
                if (_peers.TryGetValue(id, out var peer)) SendTo(peer, new Note { Kind = "tally", PlayId = vote.Play.Id, Count = vote.Yes, No = vote.No, Total = vote.Total });
            Changed?.Invoke();
        }
    }

    void End(PlanVote vote, bool? passed)
    {
        if (!_votes.Remove(vote)) return;
        Decided?.Invoke(vote, passed);
        // Told last, so the play itself is already there when they hear that it passed.
        if (vote.From is null)
            foreach (var id in vote.Voters)
                if (_peers.TryGetValue(id, out var peer)) SendTo(peer, new Note { Kind = "playend", PlayId = vote.Play.Id, Yes = passed == true, Off = passed is null });
        Changed?.Invoke();
    }

    void Left(string id)
    {
        if (!_peers.Remove(id)) return;
        Unlinked(id);
        Changed?.Invoke();
    }

    void Unlinked(string id)
    {
        CallOffAll(vote => vote.From == id);
        foreach (var vote in _votes.Where(vote => vote.From is null && vote.Voters.Remove(id)).ToList())
        {
            vote.Votes.Remove(id);
            Count(vote);
        }
    }

    void CallOffAll(Func<PlanVote, bool> which)
    {
        foreach (var vote in _votes.Where(which).ToList())
            if (_votes.Remove(vote) && vote.Ready) Decided?.Invoke(vote, null);
    }

    void Hello(string id)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new Greeting { Name = _name, Key = _public, V = Version });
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
                CanVote = hello.V >= 2,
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
                Unlinked(from);
                Changed?.Invoke();
                break;
            case "color" when sender.Linked && note.Color is >= 0 and < Colors:
                sender.Color = note.Color;
                SettleColor();
                Changed?.Invoke();
                break;
            case "play" when sender.Linked:
                Suggested(sender, note);
                break;
            case "vote" when sender.Linked:
                if (_votes.FirstOrDefault(vote => vote.From is null && vote.Play.Id == note.PlayId) is { } mine && mine.Voters.Contains(from) && mine.Votes.TryAdd(from, note.Yes)) Count(mine);
                break;
            case "tally":
                if (Theirs(from, note) is { } open)
                {
                    (open.Yes, open.No, open.Total) = (Math.Clamp(note.Count, 0, 20), Math.Clamp(note.No, 0, 20), Math.Clamp(note.Total, 0, 20));
                    Changed?.Invoke();
                }
                break;
            case "playend":
                if (Theirs(from, note) is { } over) End(over, note.Off ? null : note.Yes);
                break;
            case "items" when sender.Linked:
                var any = false;
                foreach (var item in note.Items) any |= _board.Merge(item);
                if (any) Changed?.Invoke();
                break;
        }
    }

    PlanVote? Theirs(string from, Note note) => _votes.FirstOrDefault(vote => vote.From == from && vote.Play.Id == note.PlayId);

    // A play comes in parts, because one message has a size limit.
    void Suggested(PlanPeer sender, Note note)
    {
        var vote = Theirs(sender.Id, note);
        if (vote is null)
        {
            if (_votes.Any(other => other.From == sender.Id) || note.PlayId is not { Length: > 0 and <= 40 } || PlanPlay.MapOf(note.Board) is null || note.Count is < 1 or > PlanPlay.MaxItems) return;
            vote = new PlanVote
            {
                Play = new PlanPlay { Id = note.PlayId, Name = PlanPlay.CleanName(note.Name), Board = note.Board },
                From = sender.Id, FromName = sender.Name, Started = DateTime.UtcNow, Expected = note.Count, Yes = 1, Total = Math.Clamp(note.Total, 2, 20),
            };
            _votes.Add(vote);
        }
        foreach (var item in note.Items ?? [])
            if (++vote.Arrived <= vote.Expected && PlanPlay.Fits(item, vote.Play.Board)) vote.Play.Items.Add(item);
        if (vote.Ready) Changed?.Invoke();
    }

    void SendAll(PlanPeer peer)
    {
        SendTo(peer, new Note { Kind = "color", Color = Color });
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
        public int V { get; set; }
    }

    sealed class Note
    {
        public string Kind { get; set; } = "";
        public List<PlanItem> Items { get; set; } = [];
        public int Color { get; set; } = -1;
        public string PlayId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Board { get; set; } = "";
        public int Count { get; set; }
        public int No { get; set; }
        public int Total { get; set; }
        public bool Yes { get; set; }
        public bool Off { get; set; }
    }
}
