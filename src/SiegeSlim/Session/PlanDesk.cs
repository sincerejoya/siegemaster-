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

    public PlanDesk(PlanModel model, AppPreferences prefs, Action save, Func<string?> name, Action<Action> ui, string service = PlanRelay.ServiceUrl)
    {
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
        model.SetColorCommand = new RelayCommand(p => { if (p is PlanColor color) { model.Color = color.Index; Publish(); } });
        model.UndoCommand = new RelayCommand(_ => { if (_board.Undo() is PlanItem item) Sent(item); });
        model.ClearCommand = new RelayCommand(_ =>
        {
            foreach (var item in _board.On(Key, model.Floor).Where(item => item.Kind != PlanItem.Pick).ToList())
                if (_board.Remove(item.Id) is PlanItem gone) _session?.Share(gone);
            Publish();
        });
        model.AssignCommand = new RelayCommand(p => { if (p is PlanMate mate) Assign(mate); });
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
        session.Changed += () => { if (ReferenceEquals(session, _session)) Publish(); };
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

    void Assign(PlanMate mate)
    {
        if (!_model.Tool.StartsWith("op:", StringComparison.Ordinal))
        {
            if (mate.Operator.Length > 0) Pick(mate, "", mate.Job);
            return;
        }
        Pick(mate, _model.Tool[3..], mate.Job);
        _model.Tool = PlanModel.Move;
        Publish();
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

    void Sent(PlanItem item)
    {
        _session?.Share(item);
        Publish();
    }

    void Publish()
    {
        var model = _model;
        model.Items = _board.On(Key, model.Floor).ToList();
        model.CanUndo = _board.CanUndo;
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

    public void Dispose() => Unlink();
}
