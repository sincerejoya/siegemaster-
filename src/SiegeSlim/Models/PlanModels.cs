using System.Windows.Input;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim.Models;

public sealed class PlanModel : UiObject
{
    /// <summary>No tool picked. Right-drag moves things whatever the tool is.</summary>
    public const string Move = "move";
    public const string Erase = "erase";
    public static readonly string[] Palette = ["#FFD24A", "#5EC8FF", "#7CE38B", "#FF8A5C", "#C79BFF"];

    static readonly List<PlanToken> AttackOps = Tokens(PlanSide.Attack);
    static readonly List<PlanToken> DefenseOps = Tokens(PlanSide.Defense);
    static readonly List<PlanToken> AttackMarks = MarkTokens(PlanSide.Attack);
    static readonly List<PlanToken> DefenseMarks = MarkTokens(PlanSide.Defense);

    string _map = "Clubhouse";

    public IReadOnlyList<string> Maps => PlanMaps.Names;
    public string Map
    {
        get => _map;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == _map) return;
            _map = value;
            MapPicked?.Invoke(value);
        }
    }
    /// <summary>Sets the map without running the picked action, for a scan that publishes afterwards.</summary>
    public void SetMap(string map) => _map = map;

    public string Side { get; set; } = PlanSide.Attack;
    public bool IsAttack => Side == PlanSide.Attack;
    public bool IsDefense => Side == PlanSide.Defense;
    public string SideNote { get; set; } = "";
    public int Floor { get; set; }
    public IReadOnlyList<PlanFloor> FloorPictures => PlanFloors.For(_map);
    public List<PlanFloorTab> Floors => FloorPictures.Select((floor, i) => new PlanFloorTab(i, floor.Name, i == Floor)).ToList();
    public bool HasFloors => FloorPictures.Count > 0;
    public bool NoFloors => !HasFloors;
    public string NoFloorText => "No floor picture for " + _map + " yet";

    public string Tool { get; set; } = Move;
    public int Color { get; set; }
    public List<PlanColor> Colors => Palette.Select((hex, i) => new PlanColor(i, Brush.Parse(hex), i == Color)).ToList();
    public List<PlanToken> Operators => IsAttack ? AttackOps : DefenseOps;
    public List<PlanToken> Marks => IsAttack ? AttackMarks : DefenseMarks;
    public string Hint => Tool switch
    {
        Move => "Right-drag moves something. Delete removes what is under the mouse.",
        Erase => "Click or drag over things to remove them.",
        PlanItem.Arrow => "Drag on the map to draw an arrow.",
        PlanItem.Pen => "Drag on the map to draw.",
        PlanItem.Label => "Click the map, then type.",
        "mark:hold" => "Drag from where they stand to where they look. Pull the white dots to change it.",
        _ when Tool.StartsWith("op:", StringComparison.Ordinal) => "Click the map to place " + Tool[3..] + ".",
        _ => "Click the map to place it.",
    };

    public List<PlanItem> Items { get; set; } = [];
    public bool CanUndo { get; set; }
    public List<PlanMate> Team { get; set; } = [];
    public List<PlanMate> Strangers { get; set; } = [];
    public bool HasStrangers => Strangers.Count > 0;
    public string LinkStatus { get; set; } = "";
    public int LinkedCount { get; set; }
    public bool IsLinked => LinkedCount > 0;
    public bool NotLinked => !IsLinked;
    public IBrush MyColor => Brush.Parse(Palette[Math.Clamp(Color, 0, Palette.Length - 1)]);

    /// <summary>What is slid out on the left: "ops", "plays" or nothing.</summary>
    public string Drawer { get; set; } = "";
    public bool DrawerOpen => Drawer.Length > 0;
    public bool OperatorsOpen => Drawer == "ops";
    public bool PlaysOpen => Drawer == "plays";
    public string DrawerArrow => OperatorsOpen ? "M15,5 L8,12 L15,19" : "M9,5 L16,12 L9,19";
    public string DrawerTip => OperatorsOpen ? "Hide the operators" : "Show the operators";

    public List<PlanPlayRow> Plays { get; set; } = [];
    public bool NoPlays => Plays.Count == 0;
    public string PlaysTitle => Map + " · " + (IsAttack ? "attack" : "defense");
    /// <summary>The saved play under the mouse, shown over the board.</summary>
    public PlanPlayRow? Peek { get; set; }
    public bool Peeking => Peek is not null;
    public bool CanSuggest { get; set; }
    public string PlayAction => CanSuggest ? "Suggest" : "Use";
    public string PlayActionTip => CanSuggest ? "Ask your linked teammates to vote on it" : "Put it on the map";
    public bool CanSave { get; set; }

    public PlanVoteCard? Vote { get; set; }
    public bool Voting => Vote is not null;
    public string VoteLine => Vote is null ? "" : Vote.Title + ": " + Vote.Name + (Vote.CanAnswer ? ". Vote in SiegeMaster." : "");
    public string Toast { get; set; } = "";
    public bool HasToast => Toast.Length > 0;

    public bool MinimapShown { get; set; }
    public bool MinimapUnlocked { get; set; }
    public string MinimapLabel => MinimapShown ? "Hide minimap" : "Show minimap";
    public string MinimapTip { get; set; } = "Shows this floor over the game";
    public ICommand ToggleMinimapCommand { get; set; } = RelayCommand.Noop;
    public ICommand LockMinimapCommand { get; set; } = RelayCommand.Noop;
    public string Room { get; set; } = "";

    bool _find = true;
    bool _ask;
    public bool FindTeammates { get => _find; set { if (_find == value) return; _find = value; OptionsEdited?.Invoke(); } }
    public bool AskFirst { get => _ask; set { if (_ask == value) return; _ask = value; OptionsEdited?.Invoke(); } }

    public ICommand SetSideCommand { get; set; } = RelayCommand.Noop;
    public ICommand SetToolCommand { get; set; } = RelayCommand.Noop;
    public ICommand SetFloorCommand { get; set; } = RelayCommand.Noop;
    public ICommand SetColorCommand { get; set; } = RelayCommand.Noop;
    public ICommand UndoCommand { get; set; } = RelayCommand.Noop;
    public ICommand ClearCommand { get; set; } = RelayCommand.Noop;
    public ICommand DrawerCommand { get; set; } = RelayCommand.Noop;
    public ICommand UsePlayCommand { get; set; } = RelayCommand.Noop;
    public ICommand DeletePlayCommand { get; set; } = RelayCommand.Noop;
    public ICommand VoteYesCommand { get; set; } = RelayCommand.Noop;
    public ICommand VoteNoCommand { get; set; } = RelayCommand.Noop;
    public ICommand CancelVoteCommand { get; set; } = RelayCommand.Noop;
    public Action<PlanMate, string>? OperatorPicked;
    public Action<string>? PlaySaved;
    public ICommand LinkCommand { get; set; } = RelayCommand.Noop;

    public Action<PlanItem>? ItemAdded;
    public Action<PlanItem>? ItemMoved;
    public Action<string>? ItemRemoved;
    public Action<PlanMate>? JobEdited;
    public Action<string>? MapPicked;
    public Action? OptionsEdited;
    public Action? FloorsChanged;
    public Action? Redraw;

    static List<PlanToken> Tokens(string side) => PlanOperators.For(side).Select(name => new PlanToken("op:" + name, name)).ToList();
    static List<PlanToken> MarkTokens(string side) => PlanOperators.Marks(side).Select(mark => new PlanToken("mark:" + mark.Id, mark.Name)).ToList();
}

public sealed class PlanToken(string tool, string name) : UiObject
{
    bool _selected;
    public string Tool { get; } = tool;
    public string Name { get; } = name;
    public string MarkId => Tool.StartsWith("mark:", StringComparison.Ordinal) ? Tool[5..] : "";
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
}

/// <summary>One saved play in the list.</summary>
public sealed class PlanPlayRow(PlanPlay play) : UiObject
{
    bool _sure;
    public PlanPlay Play { get; } = play;
    public string Name => Play.Name;
    public string Map => PlanPlay.MapOf(Play.Board) ?? "";
    public IReadOnlyList<PlanItem> Items => Play.Items;
    /// <summary>Delete was clicked once and waits for the second click.</summary>
    public bool Sure { get => _sure; set { if (Set(ref _sure, value)) Refresh(); } }
    public string DeleteLabel => Sure ? "Sure?" : "Delete";
}

/// <summary>The pop-up for a suggested play.</summary>
public sealed record PlanVoteCard(string Id, string Title, string Name, string Map, IReadOnlyList<PlanItem> Items, string Tally, bool IsMine, bool CanAnswer, string Answer)
{
    public bool Answered => Answer.Length > 0;
}

public sealed record PlanColor(int Index, IBrush Fill, bool Selected);
public sealed record PlanFloorTab(int Index, string Name, bool Selected);

public sealed class PlanMate : UiObject
{
    public int Slot { get; init; }
    public string Name { get; init; } = "";
    public bool IsYou { get; init; }
    public string Operator { get; set; } = "";
    public bool HasOperator => Operator.Length > 0;
    public bool NoOperator => !HasOperator;
    public string OperatorTip => HasOperator ? Operator + " · click to change" : "Pick an operator";
    /// <summary>Their colour on the plan, or none when they are not linked.</summary>
    public IBrush? Color { get; set; }
    public bool HasColor => Color is not null;
    public string Job { get; set; } = "";
    public bool Editing { get; set; }
    public string? PeerId { get; set; }
    public bool HasApp => PeerId is not null;
    public bool Linked { get; set; }
    public string LinkLabel { get; set; } = "";
    public string LinkTip => Linked ? "On SiegeMaster and sharing this plan. Click to stop sharing." : LinkLabel == "Waiting" ? "Waiting for them to link too" : "On SiegeMaster. Click to plan together.";
}
