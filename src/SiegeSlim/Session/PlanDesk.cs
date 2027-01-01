using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

/// <summary>Runs the Planning tab: which plan is open, what your scoreboard scans say, and who is linked.</summary>
public sealed class PlanDesk : IDisposable
{
    readonly PlanModel _model;
    readonly AppPreferences _prefs;
    readonly Action _save;
    readonly Func<string?> _name;
    readonly Action<Action> _ui;
    readonly string _service;
    readonly PlanBoard _board = new(Guid.NewGuid().ToString("N")[..12]);
    PlanSession? _session;
    PlanRelay? _relay;
    string? _matchId;
    MatchKey? _key;
    bool _online;
    bool _scanned;
    string _logged = "";
    List<string> _team = [];
    List<string> _enemies = [];
    readonly PlanPlays _plays;
    readonly Timer _clock;
    string? _listed;
    DateTime _toastUntil;

    public PlanDesk(PlanModel model, AppPreferences prefs, Action save, Func<string?> name, Action<Action> ui, string service = PlanRelay.ServiceUrl, PlanPlays? plays = null)
    {
        _plays = plays ?? new PlanPlays();
        _clock = new Timer(_ => _ui!(Tick));
        model.Color = Math.Clamp(prefs.PlanColor, 0, PlanSession.Colors - 1);
        model.Drawer = prefs.PlanOperatorsOpen ? "ops" : "";
        _model = model;
        _prefs = prefs;
        _save = save;
        _name = name;
        _ui = ui;
        _service = service;
        model.FindTeammates = prefs.PlanFindTeammates;
        model.AskFirst = prefs.PlanAskFirst;
        model.SetSideCommand = new RelayCommand(p => SetSide(p as string ?? PlanSide.Attack, "Picked by you"));
        model.SetToolCommand = new RelayCommand(p =>
        {
            var tool = p as string ?? PlanModel.Move;
            model.Tool = model.Tool == tool ? PlanModel.Move : tool;
            model.Refresh();
            foreach (var token in model.Operators.Concat(model.Marks)) token.Selected = token.Tool == model.Tool;
        });
        model.SetFloorCommand = new RelayCommand(p => { if (p is PlanFloorTab tab) { model.Floor = tab.Index; Publish(); } });
        model.SetColorCommand = new RelayCommand(p => { if (p is PlanColor color && _session?.SetColor(color.Index) != false) SetColor(color.Index); });
        model.UndoCommand = new RelayCommand(_ => Sent(_board.Undo()));
        model.ClearCommand = new RelayCommand(_ => Sent(_board.PutAll(_board.On(Key, model.Floor).Where(item => item.Kind != PlanItem.Pick).Select(item => item with { Gone = true }).ToList())));
        model.OperatorPicked = (mate, op) => Pick(mate, op, mate.Job);
        model.DrawerCommand = new RelayCommand(p =>
        {
            var drawer = p as string ?? "";
            model.Drawer = model.Drawer == drawer ? "" : drawer;
            model.Peek = null;
            prefs.PlanOperatorsOpen = model.OperatorsOpen;
            _save();
            Publish();
        });
        model.PlaySaved = SavePlay;
        model.UsePlayCommand = new RelayCommand(p => { if (p is PlanPlayRow row) UsePlay(row.Play); });
        model.DeletePlayCommand = new RelayCommand(p => { if (p is PlanPlayRow row) DeletePlay(row); });
        model.VoteYesCommand = new RelayCommand(_ => { if (model.Vote is { } vote) _session?.CastVote(vote.Id, true); });
        model.VoteNoCommand = new RelayCommand(_ => { if (model.Vote is { } vote) _session?.CastVote(vote.Id, false); });
        model.CancelVoteCommand = new RelayCommand(_ => _session?.CancelSuggestion());
        model.LinkCommand = new RelayCommand(p => { if (p is PlanMate { PeerId: string id }) ToggleLink(id); });
        model.ItemAdded = item => { if (_board.Put(item with { Id = _board.NewId(), Board = Key, Floor = model.Floor }) is PlanItem added) Sent(added); };
        model.ItemMoved = item => { if (_board.Put(item) is PlanItem moved) Sent(moved); };
        model.ItemRemoved = id => { if (_board.Remove(id) is PlanItem gone) Sent(gone); };
        model.JobEdited = mate => Pick(mate, mate.Operator, mate.Job);
        model.OptionsEdited = OptionsChanged;
        model.MapPicked = _ => { model.Floor = 0; Publish(); };
        model.FloorsChanged = Publish;
        model.Side = PlanSide.Attack;
        model.SideNote = "Scan a scoreboard and this sets itself";
        SetTeam([]);
        Publish();
    }

    string Key => PlanBoard.Key(_model.Map, _model.Side);

    void SetColor(int color)
    {
        _model.Color = color;
        _prefs.PlanColor = color;
        _save();
        Publish();
    }

    // A teammate already had this colour. What you drew changes along with you, for everyone.
    void ColorTaken(int color)
    {
        _model.Color = color;
        Sent(_board.Recolor(color.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    void SavePlay(string name)
    {
        try
        {
            if (PlanPlay.From(_board, Key, name) is not { } play) { Say("Put something on the map first."); return; }
            var saved = _plays.Add(play);
            _listed = null;
            _model.Drawer = "plays";
            Say("Saved as " + saved.Name + ".");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("Saved plays: " + ex.Message);
            Say("Couldn't save the play. Your disk may be full or locked.");
        }
    }

    void DeletePlay(PlanPlayRow row)
    {
        if (!row.Sure)
        {
            foreach (var other in _model.Plays) other.Sure = other == row;
            return;
        }
        try { _plays.Remove(row.Play.Id); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Saved plays: " + ex.Message); Say("Couldn't delete the play."); }
        _listed = null;
        _model.Peek = null;
        Publish();
    }

    void UsePlay(PlanPlay play)
    {
        _model.Peek = null;
        if (!_model.CanSuggest) Place(play);
        else if (_session!.Suggest(play, DateTime.UtcNow)) _clock.Change(1000, 1000);
        else Say("Your last suggestion is still being voted on.");
        Publish();
    }

    /// <summary>Adds a play to what is already on the map. One Undo takes all of it back.</summary>
    void Place(PlanPlay play)
    {
        var who = _model.Color.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var added = _board.PutAll(play.Items.Select(item => item with { Id = _board.NewId(), Who = who }).ToList());
        _session?.Share(added);
        Open(play);
        Say(added.Count == play.Items.Count ? play.Name + " is on the map." : "The map is full, so part of " + play.Name + " is missing.");
    }

    /// <summary>Goes to the map, side and first floor of a play.</summary>
    void Open(PlanPlay play)
    {
        if (play.Board != Key && PlanPlay.MapOf(play.Board) is string map)
        {
            _model.SetMap(map);
            _model.Side = PlanPlay.SideOf(play.Board);
            _model.SideNote = "From the play";
        }
        if (!play.Items.Any(item => item.Floor == _model.Floor)) _model.Floor = play.Items.Select(item => item.Floor).DefaultIfEmpty(0).Min();
    }

    void Decided(PlanVote vote, bool? passed)
    {
        if (passed == true && vote.From is null) Place(vote.Play);
        else if (passed == true)
        {
            Open(vote.Play);
            Say("Voted in: " + vote.Play.Name);
        }
        else Say(passed == false ? "Voted down: " + vote.Play.Name : "The vote on " + vote.Play.Name + " was called off.");
    }

    void Say(string text)
    {
        _model.Toast = text;
        _toastUntil = DateTime.UtcNow.AddSeconds(5);
        _clock.Change(1000, 1000);
        Publish();
    }

    void Tick()
    {
        _session?.Tick(DateTime.UtcNow);
        if (_model.HasToast && DateTime.UtcNow > _toastUntil)
        {
            _model.Toast = "";
            Publish();
        }
        if (!_model.HasToast && !_model.Voting) _clock.Change(Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>The next floor of the plan, for the minimap hotkey. Only floors with something on them, when there are any.</summary>
    public void NextFloor()
    {
        var used = _board.On(Key).Where(item => item.Kind != PlanItem.Pick).Select(item => item.Floor).Distinct().Order().ToList();
        if (used.Count == 0) used = Enumerable.Range(0, _model.FloorPictures.Count).ToList();
        if (used.Count == 0) return;
        _model.Floor = used.Where(floor => floor > _model.Floor).DefaultIfEmpty(used[0]).First();
        Publish();
    }

    /// <summary>A scoreboard was read. A new Match ID, or a different team, starts a fresh plan.</summary>
    public void Scanned(IReadOnlyList<string> names, string? map, SideScan side, string? matchId)
    {
        var team = names.Take(5).Where(Known).ToList();
        var sameTeam = team.Count(name => _team.Any(old => PlanSession.SameName(old, name))) >= Math.Min(2, team.Count);
        var fresh = _scanned && (matchId is not null && _matchId is not null ? matchId != _matchId : !sameTeam);
        if (fresh)
        {
            Unlink();
            _board.Clear();
            _matchId = null;
            _key = null;
        }
        _scanned = true;
        if (matchId is not null) _matchId = matchId;
        _enemies = names.Skip(5).Take(5).Where(Known).ToList();
        SetTeam(team);
        if (PlanMaps.Find(map) is string found && found != _model.Map)
        {
            _model.SetMap(found);
            _model.Floor = 0;
        }
        if (side.Side is not null)
            SetSide(side.Side, side.Round is int round ? "From your scoreboard, round " + round : "From your scoreboard");
        else _model.SideNote = "Couldn't read the side. Pick it here.";
        _key = MatchKey.Create(_matchId, side.FirstHalf) ?? _key;
        Link();
        Publish();

        static bool Known(string? name) => !string.IsNullOrWhiteSpace(name) && name is not ("?" or "—");
    }

    void SetSide(string side, string note)
    {
        _model.Side = PlanSide.Normalize(side) ?? PlanSide.Attack;
        _model.SideNote = note;
        if (_model.Tool.Contains(':')) _model.Tool = PlanModel.Move;
        Publish();
    }

    void SetTeam(List<string> team)
    {
        _team = team;
        var self = _name();
        var rows = new List<PlanMate>();
        for (var i = 0; i < 5; i++)
        {
            var name = i < team.Count ? team[i] : _scanned ? "" : i == 0 ? self ?? "You" : "Teammate " + (i + 1);
            if (name.Length == 0) continue;
            rows.Add(new PlanMate { Slot = i, Name = name, IsYou = PlanSession.SameName(name, self) || (!_scanned && i == 0) });
        }
        _model.Team = rows;
    }

    void OptionsChanged()
    {
        _prefs.PlanFindTeammates = _model.FindTeammates;
        _prefs.PlanAskFirst = _model.AskFirst;
        _save();
        if (_session is not null) _session.AutoLink = !_model.AskFirst;
        if (_model.FindTeammates) Link();
        else Unlink();
        Publish();
    }

    void Link()
    {
        if (_service.Length == 0 || !_model.FindTeammates || _key is null) return;
        if (_relay is not null && _session is not null && _model.Room == _key.Room)
        {
            _session.Team = _team;
            _session.Enemies = _enemies;
            return;
        }
        Unlink();
        var relay = new PlanRelay(_service, _key.Room);
        var session = new PlanSession(_key, _name() ?? "", _board, relay.Send) { Team = _team, Enemies = _enemies, AutoLink = !_model.AskFirst };
        session.SetColor(_model.Color);
        session.Changed += () => { if (ReferenceEquals(session, _session)) Publish(); };
        session.ColorChanged += color => { if (ReferenceEquals(session, _session)) ColorTaken(color); };
        session.Decided += (vote, passed) => { if (ReferenceEquals(session, _session)) Decided(vote, passed); };
        relay.Received += frame => _ui(() => { if (ReferenceEquals(session, _session)) session.Receive(frame); });
        relay.Online += online => _ui(() =>
        {
            if (!ReferenceEquals(session, _session)) return;
            _online = online;
            // Nobody is reachable while the connection is down. The service lists everyone again on return.
            if (!online) session.Offline();
            Publish();
        });
        _model.Room = _key.Room;
        _session = session;
        _relay = relay;
        relay.Start();
    }

    void Unlink()
    {
        _relay?.Dispose();
        _session?.Dispose();
        _relay = null;
        _session = null;
        _online = false;
        _model.Room = "";
    }

    void ToggleLink(string id)
    {
        var peer = _session?.Peers.FirstOrDefault(peer => peer.Id == id);
        if (peer is null) return;
        if (peer.Accepted) _session!.Drop(id);
        else _session!.Accept(id);
    }

    // The id comes from the name, so two people filling in the same teammate edit the same pick.
    void Pick(PlanMate mate, string op, string job)
    {
        var item = new PlanItem
        {
            Id = "pick|" + Key + "|" + PlanSession.PickName(mate.Name),
            Board = Key,
            Kind = PlanItem.Pick,
            Who = mate.Name.Length > 40 ? mate.Name[..40] : mate.Name,
            Text = op + "|" + (job.Length > 80 ? job[..80] : job).Trim(),
        };
        if (_board.Put(item) is PlanItem put) Sent(put);
    }

    void Sent(PlanItem item) => Sent([item]);

    void Sent(IReadOnlyCollection<PlanItem> items)
    {
        _session?.Share(items);
        Publish();
    }

    void Publish()
    {
        var model = _model;
        model.Items = _board.On(Key, model.Floor).ToList();
        model.CanUndo = _board.CanUndo;
        model.CanSave = _board.On(Key).Any(item => item.Kind != PlanItem.Pick);
        if (_listed != Key)
        {
            _listed = Key;
            model.Peek = null;
            model.Plays = _plays.On(Key).Select(play => new PlanPlayRow(play)).ToList();
        }
        var picks = model.Items.Where(item => item.Kind == PlanItem.Pick).ToList();
        var peers = _session?.Peers.ToList() ?? [];
        foreach (var mate in model.Team)
        {
            var pick = picks.LastOrDefault(item => PlanSession.SameName(item.Who, mate.Name));
            var parts = (pick?.Text ?? "|").Split('|', 2);
            mate.Operator = parts[0];
            if (!mate.Editing) mate.Job = parts.Length > 1 ? parts[1] : "";
            var peer = peers.FirstOrDefault(peer => peer.OnTeam && PlanSession.SameName(peer.Name, mate.Name));
            mate.PeerId = peer?.Id;
            mate.Linked = peer?.Linked == true;
            mate.Color = mate.IsYou ? model.MyColor : peer is { Linked: true, Color: int color } ? Avalonia.Media.Brush.Parse(PlanModel.Palette[color]) : null;
            mate.LinkLabel = peer is null ? "" : peer.Linked ? "Linked" : peer.Accepted ? "Waiting" : "Link";
            mate.Refresh();
        }
        // Someone in the room whose name was not read from your side of the scoreboard.
        model.Strangers = peers.Where(peer => !peer.OnTeam).Select(peer => new PlanMate
        {
            Name = peer.Name,
            PeerId = peer.Id,
            Linked = peer.Linked,
            LinkLabel = peer.Linked ? "Linked" : peer.Accepted ? "Waiting" : "Let in",
        }).ToList();
        var linked = peers.Count(peer => peer.Linked);
        model.LinkedCount = linked;
        model.CanSuggest = peers.Any(peer => peer is { Linked: true, CanVote: true });
        model.Vote = _session?.Vote is { } vote ? Card(vote) : null;
        if (model.Voting) _clock.Change(1000, 1000);
        model.LinkStatus = _service.Length == 0 ? "Team linking isn't set up in this build. Your plan stays on this PC."
            : !model.FindTeammates ? "Off. Your plan stays on this PC."
            : !_scanned ? "Scan a scoreboard to find teammates who use SiegeMaster."
            : _matchId is null ? "Couldn't read the Match ID. Scan again to find teammates."
            : _key is null ? "Couldn't tell which side you started on. Scan again to find teammates."
            : !_online ? "Connecting…"
            : peers.Count == 0 ? "Nobody else on your team has SiegeMaster open yet."
            : linked == 0 ? "A teammate is on SiegeMaster. Click Link to plan together."
            : "Planning with " + linked + (linked == 1 ? " teammate." : " teammates.");
        if (_service.Length > 0 && model.LinkStatus != _logged) AppLog.Write("Team planning: " + (_logged = model.LinkStatus));
        model.Refresh();
        model.Redraw?.Invoke();
    }

    static PlanVoteCard Card(PlanVote vote)
    {
        var mine = vote.From is null;
        var waiting = Math.Max(0, vote.Total - vote.Yes - vote.No);
        return new PlanVoteCard(vote.Play.Id, mine ? "You suggested a play" : vote.FromName + " suggested a play", vote.Play.Name, PlanPlay.MapOf(vote.Play.Board) ?? "", vote.Play.Items,
            vote.Yes + " yes, " + vote.No + " no" + (waiting > 0 ? ", " + waiting + " to go" : ""), mine, !mine && vote.Mine is null, mine ? "" : vote.Mine switch { true => "You voted yes", false => "You voted no", _ => "" });
    }

    public void Dispose()
    {
        _clock.Dispose();
        Unlink();
    }
}
