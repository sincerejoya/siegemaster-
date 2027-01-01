using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class PlanningTests
{
    const string Id = "035c72df-714a-496d-9c35-b68310fa7283";

    static OcrLine Label(string text, double x) => new(text, x - 0.007, 0.21, 0.014, 0.01);

    static readonly OcrLine[] Ranked = [Label("DEF", 0.442), Label("ATK", 0.578), Label("DEF", 0.668), Label("ATK", 0.713), Label("DEF", 0.758)];

    [Theory]
    [InlineData(1, "defense")]
    [InlineData(3, "defense")]
    [InlineData(4, "attack")]
    [InlineData(6, "attack")]
    [InlineData(7, "defense")]
    [InlineData(8, "attack")]
    [InlineData(9, "defense")]
    public void Ranked_side_follows_the_round(int round, string side)
    {
        var scan = SideReader.FromHeader(Ranked, round);
        Assert.Equal(side, scan.Side);
        Assert.Equal("defense", scan.FirstHalf);
    }

    [Theory]
    [InlineData(1, "attack")]
    [InlineData(2, "attack")]
    [InlineData(3, "defense")]
    [InlineData(4, "defense")]
    [InlineData(5, null)]
    public void Quick_match_side_follows_the_round(int round, string? side) =>
        Assert.Equal(side, SideReader.FromHeader([Label("ATK", 0.447), Label("DEF", 0.596)], round).Side);

    [Theory]
    [InlineData(1, "attack")]
    [InlineData(3, "attack")]
    [InlineData(4, "defense")]
    public void A_ranked_board_drawn_larger_is_not_taken_for_quick_match(int round, string side) =>
        Assert.Equal(side, SideReader.FromHeader([Label("ATK", 0.437), Label("DEF", 0.5825)], round, 1.066).Side);

    [Fact]
    public void One_label_is_only_trusted_where_both_modes_agree()
    {
        Assert.Equal("attack", SideReader.FromHeader([Label("ATK", 0.444)], 2).Side);
        Assert.Null(SideReader.FromHeader([Label("ATK", 0.444)], 3).Side);
    }

    [Fact]
    public void German_labels_are_read() =>
        Assert.Equal("attack", SideReader.FromHeader([Label("ANG", 0.442), Label("VTG", 0.578)], 1).Side);

    [Fact]
    public void Side_is_left_open_when_the_two_readings_disagree()
    {
        Assert.Null(SideReader.Combine(new SideScan("attack", "attack", 1), "defense").Side);
        Assert.Equal("defense", SideReader.Combine(new SideScan(null, null, null), "defense").Side);
        Assert.Null(SideReader.Combine(new SideScan(null, null, 5), "defense").FirstHalf);
        Assert.Equal("defense", SideReader.Combine(new SideScan(null, null, 1), "defense").FirstHalf);
    }

    [Fact]
    public void Round_number_comes_from_the_top_of_the_screen()
    {
        Assert.Equal(7, SideReader.RoundNumber([new OcrLine("ROUND 7", 0.48, 0.073, 0.04, 0.01)]));
        Assert.Equal(2, SideReader.RoundNumber([new OcrLine("ROUND 2", 0.484, 0.201, 0.034, 0.01)]));
        Assert.Null(SideReader.RoundNumber([new OcrLine("0:29", 0.478, 0.033, 0.045, 0.02)]));
    }

    [Theory]
    [InlineData("Match 'D: 035c72df-714a-4g6d-9c35-b6B310fa72B3")]
    [InlineData("Match ID: O35c72df-7l4a-496d-9c35-b683l0fa7283")]
    public void Misread_match_ids_still_give_the_same_room(string text) =>
        Assert.Equal(MatchKey.Fold(Id), MatchKey.Fold(text));

    [Fact]
    public void Readings_of_the_match_id_vote()
    {
        Assert.Equal(MatchKey.Fold(Id), MatchKey.Vote(["Match ID: 035c72df-714a-496d-9c35-b68310f*", "Match ID: 035c72df-7.14a-496d-9c35-b68310fa7233", Id, "MENU\nMatch IO: " + Id + "\nB Supply"]));
        Assert.Null(MatchKey.Vote(["Match ID: 035c72df-714a-496d-9c35-b68310f*", ""]));
    }

    [Fact]
    public void Different_or_cut_off_ids_do_not_match()
    {
        Assert.NotEqual(MatchKey.Fold(Id), MatchKey.Fold("5c217a90-3b6d-4f12-a7c4-19d0b53e7f26"));
        Assert.Null(MatchKey.Fold(".72df-714a-496d-9c35-b68310fa7283"));
        Assert.Null(MatchKey.Fold(null));
    }

    [Fact]
    public void The_two_teams_get_different_rooms_and_the_room_hides_the_id()
    {
        var ours = MatchKey.Create(MatchKey.Fold(Id), "attack")!;
        var theirs = MatchKey.Create(MatchKey.Fold(Id), "defense")!;
        Assert.NotEqual(ours.Room, theirs.Room);
        Assert.NotEqual(ours.Secret, theirs.Secret);
        Assert.Equal(32, ours.Room.Length);
        Assert.DoesNotContain("714a", ours.Room);
        Assert.Null(MatchKey.Create(MatchKey.Fold(Id), null));
    }

    [Theory]
    [InlineData("Kettlebox", "Kettlebox", true)]
    [InlineData("OldBiscuit", "oldbiscuit", true)]
    [InlineData("paperlantern", "paperlantern.", true)]
    [InlineData("jumpmaster-", "jumpmaster", true)]
    [InlineData("qwvt", "qwvk", false)]
    [InlineData("Mossbank", "Fern22", false)]
    [InlineData("", "", false)]
    public void Names_allow_one_misread_character(string a, string b, bool same) => Assert.Equal(same, PlanSession.SameName(a, b));

    static PlanItem Op(PlanBoard board, string name) => new() { Id = board.NewId(), Board = "house|attack", Kind = PlanItem.Operator, Points = [0.5, 0.5], Text = name };

    [Fact]
    public void Merging_gives_the_same_plan_in_any_order()
    {
        PlanBoard a = new("a"), b = new("b");
        var first = a.Put(Op(a, "Ash"))!;
        b.Merge(first);
        var moved = b.Put(first with { Points = [0.1, 0.2] })!;
        var removed = a.Put(first with { Gone = true })!;
        a.Merge(moved);
        b.Merge(removed);
        Assert.Equal(a.All.Single(), b.All.Single());
        Assert.False(a.Merge(first));
    }

    [Fact]
    public void Undo_takes_back_only_your_own_edits()
    {
        PlanBoard a = new("a"), b = new("b");
        var mine = a.Put(Op(a, "Ash"))!;
        b.Merge(mine);
        a.Merge(b.Put(mine with { Points = [0.9, 0.9] })!);
        Assert.Null(a.Undo());
        var second = a.Put(Op(a, "Sledge"))!;
        Assert.True(a.Undo()!.Gone);
        Assert.DoesNotContain(a.On("house|attack"), item => item.Id == second.Id);
    }

    [Fact]
    public void Broken_items_from_others_are_refused()
    {
        var board = new PlanBoard("a");
        var good = new PlanItem { Id = "x-1", Board = "house|attack", Kind = PlanItem.Mark, Points = [0.5, 0.5], Clock = 1, Author = "x", Text = "wall" };
        Assert.True(board.Merge(good));
        Assert.False(board.Merge(good with { Id = "x-2", Points = [double.NaN, 0] }));
        Assert.False(board.Merge(good with { Id = "x-3", Points = [40, 0] }));
        Assert.False(board.Merge(good with { Id = "x-4", Kind = "script" }));
        Assert.False(board.Merge(good with { Id = "x-5", Text = new string('a', 500) }));
        Assert.False(board.Merge(good with { Id = "x-6", Text = null! }));
        Assert.False(board.Merge(good with { Id = "x-7", Clock = long.MaxValue }));
        for (var i = 0; i < 2000; i++) board.Merge(good with { Id = "y-" + i });
        Assert.Equal(PlanBoard.MaxItems, board.All.Count);
    }

    /// <summary>Stands in for the service: same messages as service/worker.js, and it records what it could see.</summary>
    sealed class Room
    {
        readonly Dictionary<string, PlanSession> _in = [];
        readonly Queue<(string To, string Frame)> _queue = new();
        public List<string> Seen { get; } = [];

        public PlanSession Join(string id, MatchKey key, string name, PlanBoard board, string[] team, string[] enemies, bool auto = true)
        {
            var session = new PlanSession(key, name, board, frame =>
            {
                Seen.Add(frame);
                using var json = JsonDocument.Parse(frame);
                _queue.Enqueue((json.RootElement.GetProperty("to").GetString()!, JsonSerializer.Serialize(new { t = "msg", from = id, data = json.RootElement.GetProperty("data").GetString() })));
            }) { Team = team, Enemies = enemies, AutoLink = auto };
            var others = _in.Keys.ToArray();
            _in[id] = session;
            session.Receive(JsonSerializer.Serialize(new { t = "welcome", id, peers = others }));
            foreach (var other in others) _in[other].Receive(JsonSerializer.Serialize(new { t = "join", id }));
            Pump();
            return session;
        }

        public void Pump() { while (_queue.TryDequeue(out var next)) if (_in.TryGetValue(next.To, out var to)) to.Receive(next.Frame); }
    }

    static readonly string[] Team = ["Cobalt.", "Mossbank", "Kettlebox", "paperlantern", "jumpmaster-"];
    static readonly string[] Enemy = ["qwvt", "R41NYMONDAY", "Fern22", "SoupSpoonie", "Candle__"];
    static MatchKey Key => MatchKey.Create(MatchKey.Fold(Id), "defense")!;

    [Fact]
    public void Teammates_link_by_themselves_and_share_both_plans()
    {
        var room = new Room();
        PlanBoard a = new("a"), b = new("b");
        a.Put(Op(a, "Mute"));
        b.Put(Op(b, "Jager"));
        var one = room.Join("1", Key, "jumpmaster-", a, Team, Enemy);
        var two = room.Join("2", Key, "Mossbank", b, Team, Enemy);
        Assert.True(one.Peers.Single().Linked);
        Assert.True(two.Peers.Single().Linked);
        Assert.Equal(2, a.On("house|attack").Count());
        Assert.Equal(2, b.On("house|attack").Count());
        two.Share(b.Put(Op(b, "Smoke"))!);
        room.Pump();
        Assert.Equal(3, a.On("house|attack").Count());
        Assert.DoesNotContain(room.Seen, frame => frame.Contains("Mossbank") || frame.Contains("Mute"));
    }

    [Fact]
    public void Asking_first_shares_nothing_until_both_agree()
    {
        var room = new Room();
        PlanBoard a = new("a"), b = new("b");
        a.Put(Op(a, "Mute"));
        var one = room.Join("1", Key, "jumpmaster-", a, Team, Enemy, auto: false);
        var two = room.Join("2", Key, "Mossbank", b, Team, Enemy);
        Assert.False(two.Peers.Single().Linked);
        Assert.Empty(b.All);
        one.Accept("2");
        room.Pump();
        Assert.Single(b.All);
        one.Drop("2");
        room.Pump();
        one.Share(a.Put(Op(a, "Ela"))!);
        room.Pump();
        Assert.Single(b.All);
    }

    [Theory]
    [InlineData("Fern22")]
    [InlineData("SomebodyElse")]
    [InlineData("jumpmaster-")]
    public void Anyone_not_on_your_team_list_waits_to_be_let_in(string name)
    {
        var room = new Room();
        PlanBoard a = new("a"), b = new("b");
        a.Put(Op(a, "Mute"));
        var one = room.Join("1", Key, "jumpmaster-", a, Team, Enemy);
        var two = room.Join("2", Key, name, b, Team, Enemy);
        two.Accept("1");
        room.Pump();
        Assert.False(one.Peers.Single().OnTeam);
        Assert.False(one.Peers.Single().Linked);
        Assert.Empty(b.All);
    }

    [Fact]
    public void A_second_person_using_the_same_name_waits()
    {
        var room = new Room();
        var one = room.Join("1", Key, "jumpmaster-", new PlanBoard("a"), Team, Enemy);
        room.Join("2", Key, "Mossbank", new PlanBoard("b"), Team, Enemy);
        room.Join("3", Key, "Mossbank", new PlanBoard("c"), Team, Enemy);
        Assert.Equal([true, false], one.Peers.OrderBy(peer => peer.Id).Select(peer => peer.Linked));
    }

    [Fact]
    public void Someone_who_joins_while_you_are_still_connecting_is_not_forgotten()
    {
        var sent = new List<string>();
        var late = new PlanSession(Key, "Mossbank", new PlanBoard("b"), sent.Add) { Team = Team };
        late.Receive("{\"t\":\"join\",\"id\":\"1\"}");
        var hello = JsonDocument.Parse(sent[0]).RootElement.GetProperty("data").GetString();
        var session = new PlanSession(Key, "jumpmaster-", new PlanBoard("a"), _ => { }) { Team = Team };
        session.Receive("{\"t\":\"join\",\"id\":\"2\"}");
        session.Receive(JsonSerializer.Serialize(new { t = "msg", from = "2", data = hello }));
        session.Receive("{\"t\":\"welcome\",\"id\":\"1\",\"peers\":[]}");
        Assert.Single(session.Peers);
        session.Offline();
        Assert.Empty(session.Peers);
    }

    [Fact]
    public void Junk_from_the_service_is_ignored()
    {
        var session = new PlanSession(Key, "a", new PlanBoard("a"), _ => { });
        foreach (var frame in new[] { "", "{", "[]", "{\"t\":1}", "{\"t\":\"msg\"}", "{\"t\":\"msg\",\"from\":\"1\",\"data\":\"h!!\"}", "{\"t\":\"msg\",\"from\":\"1\",\"data\":\"hAAAA\"}", "{\"t\":\"welcome\",\"peers\":5}", "{\"t\":\"join\",\"id\":null}" })
            session.Receive(frame);
        Assert.Empty(session.Peers);
    }

    [Fact]
    public async Task The_connection_carries_messages_and_comes_back_after_a_drop()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var server = new HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        using var relay = new PlanRelay($"ws://localhost:{port}", Key.Room);
        var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        relay.Received += frame => got.TrySetResult(frame);
        relay.Start();
        async Task<WebSocket> Next()
        {
            var context = await server.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal("/room/" + Key.Room, context.Request.Url!.AbsolutePath);
            return (await context.AcceptWebSocketAsync(null)).WebSocket;
        }
        var first = await Next();
        first.Abort();
        var second = await Next();
        await second.SendAsync("hello"u8.ToArray(), WebSocketMessageType.Text, true, default);
        Assert.Equal("hello", await got.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        relay.Send("back");
        var buffer = new byte[64];
        var read = await second.ReceiveAsync(buffer, new CancellationTokenSource(10_000).Token);
        Assert.Equal("back", Encoding.UTF8.GetString(buffer, 0, read.Count));
    }

    [Theory]
    [InlineData("2-1f.png", "1F")]
    [InlineData("/Assets/blueprints/kanal/1-sub-basement.png", "Sub basement")]
    [InlineData("4-roof.png", "Roof")]
    [InlineData("2F.png", "2F")]
    [InlineData("2-first-floor.jpg", "First floor")]
    [InlineData("3-.png", "Floor")]
    public void Floor_pictures_are_named_after_their_floor(string file, string name) => Assert.Equal(name, PlanMaps.FloorName(file));

    [Fact]
    public void Every_drawn_map_is_one_the_planner_lists()
    {
        var root = Root();
        // The drawing notes are not part of every copy of the project. Where they are, the pictures must match them.
        var notes = Path.Combine(root, "tools", "maps", "floors");
        var listed = PlanMaps.Names.Select(MapThumbnails.Key).ToHashSet();
        foreach (var map in Directory.GetDirectories(Path.Combine(root, "src", "SiegeSlim", "Assets", "blueprints")))
        {
            Assert.Contains(Path.GetFileName(map), listed);
            Assert.NotEmpty(Directory.GetFiles(map, "*.png"));
            if (!Directory.Exists(notes)) continue;
            var drawn = Directory.GetFiles(Path.Combine(notes, Path.GetFileName(map)), "*.txt").Select(Path.GetFileNameWithoutExtension).OrderBy(name => name);
            Assert.Equal(drawn, Directory.GetFiles(map, "*.png").Select(Path.GetFileNameWithoutExtension).OrderBy(name => name));
        }
    }

    [Fact]
    public void Every_operator_and_map_the_planner_lists_is_known()
    {
        var assets = Path.Combine(Root(), "src", "SiegeSlim", "Assets");
        foreach (var name in PlanOperators.Attackers.Concat(PlanOperators.Defenders))
            Assert.True(File.Exists(Path.Combine(assets, "operators", name.ToLowerInvariant() + ".png")), name);
        var listed = PlanOperators.Attackers.Concat(PlanOperators.Defenders).Select(name => name.ToLowerInvariant()).ToList();
        Assert.Equal(listed.Count, listed.Distinct().Count());
        var bundled = Directory.GetFiles(Path.Combine(assets, "operators"), "*.png").Select(Path.GetFileNameWithoutExtension).Where(name => !name!.StartsWith("recruit"));
        Assert.Empty(bundled.Except(listed));
        foreach (var map in PlanMaps.Names) Assert.Equal(map, PlanMaps.Find(map));
        Assert.Equal("Calypso Casino", ScoreboardLayout.ParseHeader(["RANKED", "CALYPSO CASINO"]).Map);
    }

    static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SiegeSlim.sln"))) folder = folder.Parent;
        return folder!.FullName;
    }
}
