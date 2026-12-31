using System.Windows.Input;
using Avalonia.Media;
using SiegeSlim.Core;

namespace SiegeSlim.Models;

public sealed class PlanModel : UiObject
{
    public const string Move = "move";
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
        Move => "Drag things to move them. Right-click removes one.",
        PlanItem.Arrow => "Drag on the map to draw an arrow.",
        PlanItem.Pen => "Drag on the map to draw.",
        PlanItem.Label => "Click the map, then type.",
        _ when Tool.StartsWith("op:", StringComparison.Ordinal) => "Click the map to place " + Tool[3..] + ", or click a teammate to give it to them.",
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
    public ICommand AssignCommand { get; set; } = RelayCommand.Noop;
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
    public string OperatorTip => HasOperator ? Operator + " · click to clear" : "Pick an operator on the left, then click here";
    public string Job { get; set; } = "";
    public bool Editing { get; set; }
    public string? PeerId { get; set; }
    public bool HasApp => PeerId is not null;
    public bool Linked { get; set; }
    public string LinkLabel { get; set; } = "";
    public string LinkTip => Linked ? "On SiegeMaster and sharing this plan. Click to stop sharing." : LinkLabel == "Waiting" ? "Waiting for them to link too" : "On SiegeMaster. Click to plan together.";
}
