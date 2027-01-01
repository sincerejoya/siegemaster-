using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

public sealed record PlanFloor(string Name, Func<Bitmap?> Load);

/// <summary>
/// Floor pictures for a map: bundled ones first, then any the person added. Files are named like
/// "2-first-floor.jpg", and the number sets the order.
/// </summary>
public static class PlanFloors
{
    static readonly Dictionary<string, IReadOnlyList<PlanFloor>> Cache = new(StringComparer.Ordinal);
    static readonly string[] Types = [".png", ".jpg", ".jpeg", ".webp", ".bmp"];

    public static string Folder(string map) => Path.Combine(ImageCache.LocalDir(), "plan-maps", MapThumbnails.Key(map) ?? "other");

    public static IReadOnlyList<PlanFloor> For(string map)
    {
        var key = MapThumbnails.Key(map) ?? "other";
        if (Cache.TryGetValue(key, out var known)) return known;
        var floors = new List<PlanFloor>();
        var root = new Uri("avares://SiegeSlim/Assets/blueprints/" + key);
        try
        {
            foreach (var uri in AssetLoader.GetAssets(root, null).OrderBy(uri => uri.AbsolutePath, StringComparer.Ordinal))
                floors.Add(new PlanFloor(PlanMaps.FloorName(uri.AbsolutePath), Once(() => { using var stream = AssetLoader.Open(uri); return new Bitmap(stream); })));
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException) { }
        if (Directory.Exists(Folder(map)))
            foreach (var file in Directory.GetFiles(Folder(map)).Where(file => Types.Contains(Path.GetExtension(file).ToLowerInvariant())).OrderBy(file => file, StringComparer.OrdinalIgnoreCase))
                floors.Add(new PlanFloor(PlanMaps.FloorName(file), Once(() => new Bitmap(file))));
        return Cache[key] = floors.Take(8).ToList();
    }

    public static void Add(string map, string source)
    {
        if (!Types.Contains(Path.GetExtension(source).ToLowerInvariant())) return;
        Directory.CreateDirectory(Folder(map));
        var target = Path.Combine(Folder(map), Path.GetFileName(source));
        if (!File.Exists(target)) File.Copy(source, target);
        Cache.Remove(MapThumbnails.Key(map) ?? "other");
    }

    static Func<Bitmap?> Once(Func<Bitmap> open)
    {
        Bitmap? loaded = null;
        var tried = false;
        return () =>
        {
            if (tried) return loaded;
            tried = true;
            try { loaded = open(); }
            catch (Exception ex) { AppLog.Write("Floor picture: " + ex.Message); }
            return loaded;
        };
    }
}

/// <summary>The board itself. Everything is drawn, so a busy plan costs one redraw and no extra controls.</summary>
public sealed class PlanCanvas : Control
{
    PlanModel? _model;
    double _zoom = 1;
    Vector _pan;
    PlanItem? _held;
    Point _heldFrom;
    List<Point>? _stroke;
    Point? _panFrom;
    Point _hover;
    bool _hovering;
    bool _erasing;
    // The cone under the mouse, and which of its dots is being pulled: 0 the end, -1 and 1 the sides.
    string? _hot;
    int? _pull;
    PlanItem? _cone;

    public event Action<Point>? LabelWanted;

    public PlanCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) _model.Redraw -= InvalidateVisual;
        _model = DataContext as PlanModel;
        if (_model is not null) _model.Redraw += InvalidateVisual;
        InvalidateVisual();
    }

    Bitmap? Picture => _model is { } m ? PlanPainter.Floor(m.FloorPictures, m.Floor) : null;
    string Who => _model!.Color.ToString(CultureInfo.InvariantCulture);
    bool Idle => _model?.Tool == PlanModel.Move;
    bool Coning => _model?.Tool == "mark:hold";

    Rect Board()
    {
        var ratio = PlanPainter.Ratio(Picture);
        var width = Math.Min(Bounds.Width, Bounds.Height * ratio);
        var size = new Size(width * _zoom, width / ratio * _zoom);
        return new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2) + _pan, size);
    }

    Point ToBoard(Point p)
    {
        var board = Board();
        return new Point(Math.Clamp((p.X - board.X) / board.Width, 0, 1), Math.Clamp((p.Y - board.Y) / board.Height, 0, 1));
    }

    double TokenSize => Math.Clamp(28 * Math.Sqrt(_zoom), 26, 50);

    PlanItem? Hit(Point p)
    {
        if (_model is null) return null;
        var board = Board();
        for (var i = _model.Items.Count - 1; i >= 0; i--)
        {
            var item = _model.Items[i];
            if (item.Kind == PlanItem.Pick || item.Points.Length < 2) continue;
            if (item.Kind is PlanItem.Arrow or PlanItem.Pen)
            {
                for (var n = 1; n < item.Points.Length / 2; n++)
                    if (Distance(p, PlanPainter.At(board, item.Points, n - 1), PlanPainter.At(board, item.Points, n)) < 7) return item;
                continue;
            }
            var at = PlanPainter.At(board, item.Points, 0);
            var reach = item.Kind == PlanItem.Label ? new Size(Math.Max(30, item.Text.Length * 7.5), 22) : new Size(TokenSize, TokenSize);
            var center = item.Kind == PlanItem.Label ? at + new Vector(reach.Width / 2, 0) : at;
            if (Math.Abs(p.X - center.X) <= reach.Width / 2 + 2 && Math.Abs(p.Y - center.Y) <= reach.Height / 2 + 2) return item;
        }
        // A cone is big, so whatever stands inside it comes first.
        return _model.Items.LastOrDefault(item => PlanCone.Has(item) && PlanCone.Read(item.Points, board.Width, board.Height).Covers(p.X - board.X, p.Y - board.Y));
    }

    static double Distance(Point p, Point a, Point b)
    {
        var line = b - a;
        var length = line.X * line.X + line.Y * line.Y;
        var t = length < 0.001 ? 0 : Math.Clamp(((p.X - a.X) * line.X + (p.Y - a.Y) * line.Y) / length, 0, 1);
        return Point.Distance(p, a + line * t);
    }

    PlanItem? Hot => _hot is null ? null : _model?.Items.FirstOrDefault(item => item.Id == _hot && PlanCone.Has(item));

    static Point Dot(Rect board, PlanCone cone, int which) => which == 0
        ? new Point(board.X + cone.X + cone.Reach * Math.Cos(cone.Aim), board.Y + cone.Y + cone.Reach * Math.Sin(cone.Aim))
        : new Point(board.X + cone.Corner(which).X, board.Y + cone.Corner(which).Y);

    int? DotAt(Point p)
    {
        if (!(Idle || Coning) || Hot is not PlanItem item) return null;
        var board = Board();
        var cone = PlanCone.Read(item.Points, board.Width, board.Height);
        foreach (var which in new[] { 0, -1, 1 }) if (Point.Distance(p, Dot(board, cone, which)) < 10) return which;
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_model is null) return;
        Focus();
        var p = e.GetPosition(this);
        _hover = p;
        var buttons = e.GetCurrentPoint(this).Properties;
        e.Handled = true;
        // One thing at a time: a second button during a drag changes nothing.
        if (_held is not null || _stroke is not null || _pull is not null || _panFrom is not null || _erasing) return;
        if (buttons.IsRightButtonPressed)
        {
            _held = Hit(p);
            _heldFrom = p;
            if (_held is null) _panFrom = p;
            return;
        }
        if (buttons.IsMiddleButtonPressed) { _panFrom = p; return; }
        if (!buttons.IsLeftButtonPressed) return;
        var tool = _model.Tool;
        var at = ToBoard(p);
        if (DotAt(p) is int dot)
        {
            _pull = dot;
            _cone = Hot;
        }
        else if (Idle) _panFrom = p;
        else if (tool == PlanModel.Erase)
        {
            _erasing = true;
            Erase(p);
        }
        else if (Coning || tool is PlanItem.Arrow or PlanItem.Pen) _stroke = [at];
        else if (tool == PlanItem.Label) LabelWanted?.Invoke(p);
        else if (tool.StartsWith("op:", StringComparison.Ordinal))
            _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Operator, Text = tool[3..], Points = [at.X, at.Y], Who = Who });
        else if (tool.StartsWith("mark:", StringComparison.Ordinal))
            _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Mark, Text = tool[5..], Points = [at.X, at.Y], Who = Who });
    }

    void Erase(Point p)
    {
        if (Hit(p) is PlanItem gone) _model?.ItemRemoved?.Invoke(gone.Id);
    }

    public void AddLabel(Point where, string text)
    {
        var at = ToBoard(where);
        if (_model is null || string.IsNullOrWhiteSpace(text)) return;
        var clean = text.Trim();
        _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Label, Text = clean.Length > 80 ? clean[..80] : clean, Points = [at.X, at.Y], Who = Who });
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _hover = p;
        _hovering = true;
        if (_panFrom is Point from)
        {
            _pan += p - from;
            _panFrom = p;
        }
        else if (_erasing) Erase(p);
        else if (_pull is int dot && _cone is PlanItem item)
        {
            var board = Board();
            var cone = PlanCone.Read(item.Points, board.Width, board.Height);
            double dx = p.X - board.X - cone.X, dy = p.Y - board.Y - cone.Y;
            var angle = Math.Atan2(dy, dx);
            cone = dot == 0
                ? cone with { Aim = angle, Reach = Math.Max(18, Math.Sqrt(dx * dx + dy * dy)) }
                : cone with { Half = Math.Abs(Math.IEEERemainder(angle - cone.Aim, 2 * Math.PI)) };
            _cone = item with { Points = cone.Write(board.Width, board.Height) };
        }
        else if (_stroke is not null)
        {
            var at = ToBoard(p);
            if (_model?.Tool != PlanItem.Pen)
            {
                if (_stroke.Count == 1) _stroke.Add(at);
                else _stroke[1] = at;
            }
            else if (_stroke.Count < 200 && Point.Distance(at, _stroke[^1]) > 0.004) _stroke.Add(at);
        }
        else if (_held is null)
        {
            var was = _hot;
            if (DotAt(p) is null) _hot = Hit(p) is PlanItem under && PlanCone.Has(under) ? under.Id : null;
            Cursor = DotAt(p) is not null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            if (was == _hot && _model?.Tool.Contains(':') != true) return;
        }
        InvalidateVisual();
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        // Delete and Esc work on the map, but never take the keyboard away from someone who is typing.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox) Focus();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovering = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_model is null || _held is not null || _stroke is not null || _pull is not null) return;
        if (e.Key is Key.Delete or Key.Back && _hovering) Erase(_hover);
        else if (e.Key == Key.Escape && !Idle) _model.SetToolCommand.Execute(PlanModel.Move);
        else return;
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        if (_held is PlanItem held)
        {
            if (e.InitialPressMouseButton != MouseButton.Right) return;
            _held = null;
            if (Point.Distance(p, _heldFrom) > 2) _model?.ItemMoved?.Invoke(Shifted(held, p - _heldFrom));
        }
        else if (_stroke is not null || _pull is not null || _erasing)
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            if (_pull is not null && _cone is PlanItem shaped && shaped.Points != Hot?.Points) _model?.ItemMoved?.Invoke(shaped);
            (_pull, _cone, _erasing) = (null, null, false);
            if (_stroke is { } stroke)
            {
                _stroke = null;
                if (Coning) _model!.ItemAdded?.Invoke(NewCone(stroke));
                else if (stroke.Count > 1 && Point.Distance(stroke[0], stroke[^1]) + stroke.Count * 0.002 > 0.012) _model?.ItemAdded?.Invoke(Line(stroke));
            }
        }
        _panFrom = null;
        InvalidateVisual();
    }

    PlanItem Line(List<Point> stroke) => new()
    {
        Kind = _model!.Tool == PlanItem.Arrow ? PlanItem.Arrow : PlanItem.Pen,
        Points = stroke.SelectMany(at => new[] { Math.Round(at.X, 4), Math.Round(at.Y, 4) }).ToArray(),
        Who = Who,
    };

    /// <summary>Drag out a cone to aim it. A plain click looks up, at a usual size.</summary>
    PlanItem NewCone(List<Point> stroke)
    {
        var board = Board();
        var way = new Vector((stroke[^1].X - stroke[0].X) * board.Width, (stroke[^1].Y - stroke[0].Y) * board.Height);
        var far = Math.Sqrt(way.X * way.X + way.Y * way.Y);
        var dragged = far > 10;
        var cone = new PlanCone(stroke[0].X * board.Width, stroke[0].Y * board.Height, dragged ? Math.Atan2(way.Y, way.X) : -Math.PI / 2, dragged ? Math.Max(24, far) : board.Width * 0.1, PlanCone.DefaultHalf);
        return new PlanItem { Kind = PlanItem.Mark, Text = "hold", Points = cone.Write(board.Width, board.Height), Who = Who };
    }

    /// <summary>Moves something as one piece. It stops at the edge and keeps its shape.</summary>
    PlanItem Shifted(PlanItem item, Vector by)
    {
        var board = Board();
        var xs = item.Points.Where((_, i) => i % 2 == 0).ToList();
        var ys = item.Points.Where((_, i) => i % 2 == 1).ToList();
        double dx = Keep(by.X / board.Width, xs), dy = Keep(by.Y / board.Height, ys);
        return item with { Points = item.Points.Select((v, i) => Math.Round(Math.Clamp(v + (i % 2 == 0 ? dx : dy), 0, 1), 4)).ToArray() };

        static double Keep(double move, List<double> at) => Math.Max(Math.Min(0, -at.Min()), Math.Min(Math.Max(0, 1 - at.Max()), move));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        var before = Board();
        var next = Math.Clamp(_zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), 1, 5);
        var share = new Point((p.X - before.X) / before.Width, (p.Y - before.Y) / before.Height);
        _zoom = next;
        if (next <= 1.001) _pan = default;
        else
        {
            var after = Board();
            _pan += new Vector(p.X - (after.X + share.X * after.Width), p.Y - (after.Y + share.Y * after.Height));
        }
        e.Handled = true;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(PlanPainter.Paper, new Rect(Bounds.Size));
        if (_model is null) return;
        var board = Board();
        var items = _model.Items.Select(item => _held?.Id == item.Id ? Shifted(item, _hover - _heldFrom) : _cone?.Id == item.Id ? _cone : item);
        PlanPainter.Paint(context, board, Picture, items, TokenSize);
        if (_stroke is { } stroke && (Coning || stroke.Count > 1)) PlanPainter.Draw(context, board, Coning ? NewCone(stroke) : Line(stroke), TokenSize);
        else if (_hovering && _pull is null && _model.Tool.Contains(':') && DotAt(_hover) is null)
        {
            var at = ToBoard(_hover);
            using (context.PushOpacity(0.55))
                PlanPainter.Draw(context, board, Coning ? NewCone([at]) : new PlanItem { Kind = _model.Tool.StartsWith("op:", StringComparison.Ordinal) ? PlanItem.Operator : PlanItem.Mark, Text = _model.Tool[(_model.Tool.IndexOf(':') + 1)..], Points = [at.X, at.Y], Who = Who }, TokenSize);
        }
        if ((Idle || Coning) && _held is null && (_cone ?? Hot) is PlanItem hot)
        {
            var cone = PlanCone.Read(hot.Points, board.Width, board.Height);
            foreach (var which in new[] { 0, -1, 1 }) context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(Color.Parse("#101620")), 2), Dot(board, cone, which), 5.5, 5.5);
        }
    }
}
/// <summary>Icons for the quick marks: sin's own pictures for the drone, hard breach and defuser, line icons for the rest.</summary>
public sealed class PlanMarkIcon : Control
{
    public static readonly StyledProperty<string?> MarkProperty = AvaloniaProperty.Register<PlanMarkIcon, string?>(nameof(Mark));
    public string? Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    static PlanMarkIcon() => AffectsRender<PlanMarkIcon>(MarkProperty);

    public override void Render(DrawingContext context) =>
        Draw(context, Mark ?? "", new Rect(Bounds.Size).Center, Math.Min(Bounds.Width, Bounds.Height), new SolidColorBrush(Color.Parse("#E6EDF5")), plate: false);

    static readonly Dictionary<string, Geometry> Shapes = new()
    {
        ["smoke"] = Geometry.Parse("M7,17 A4,4 0 0 1 7,10 A5,5 0 0 1 16,8.5 A4.3,4.3 0 0 1 17,17 Z"),
        ["hold"] = Geometry.Parse("M12,20 L4.5,6 A15,15 0 0 1 19.5,6 Z M12,20 L12,20.1"),
        ["wall"] = Geometry.Parse("M4,5 L20,5 L20,19 L4,19 Z M9.3,5 L9.3,19 M14.6,5 L14.6,19 M4,12 L20,12"),
        ["hole"] = Geometry.Parse("M4,4 L4,20 M20,4 L20,20 M8,12 L16,12 M10.5,9 L7.5,12 L10.5,15 M13.5,9 L16.5,12 L13.5,15"),
        ["trap"] = Geometry.Parse("M12,4 L21,19 L3,19 Z M12,9.5 L12,14 M12,16.4 L12,16.8"),
        ["cam"] = Geometry.Parse("M4,8 L15,8 L15,16 L4,16 Z M15,11 L20,8.5 L20,15.5 L15,13"),
    };

    static readonly Dictionary<string, Bitmap?> Pictures = [];

    static Bitmap? Picture(string mark)
    {
        if (mark is not ("drone" or "breach" or "plant")) return null;
        if (Pictures.TryGetValue(mark, out var known)) return known;
        using var stream = AssetLoader.Open(new Uri("avares://SiegeSlim/Assets/marks/" + mark + ".png"));
        return Pictures[mark] = new Bitmap(stream);
    }

    public static void Draw(DrawingContext context, string mark, Point at, double size, IBrush brush, bool plate = true)
    {
        var picture = Picture(mark);
        Shapes.TryGetValue(mark, out var shape);
        if (picture is null && shape is null) return;
        if (plate) context.DrawEllipse(new SolidColorBrush(Color.Parse(picture is null ? "#E6101620" : "#F22A3546")), new Pen(brush, Math.Max(1.5, size / 13)), at, size / 2 + 3, size / 2 + 3);
        if (picture is not null)
        {
            var box = size * (plate ? 0.92 : 1);
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(picture, new Rect(at.X - box / 2, at.Y - box / 2, box, box));
            return;
        }
        var scale = size * (plate ? 0.72 : 1) / 24;
        using (context.PushTransform(Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y)))
            context.DrawGeometry(null, new Pen(brush, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), shape!);
    }
}
