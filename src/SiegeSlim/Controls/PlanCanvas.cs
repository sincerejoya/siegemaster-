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
    const double BoardWidth = 1600;
    const double BoardHeight = 900;
    PlanModel? _model;
    double _zoom = 1;
    Vector _pan;
    PlanItem? _held;
    Point _heldFrom;
    List<Point>? _stroke;
    Point? _panFrom;
    Point _hover;
    bool _hovering;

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

    Bitmap? Picture => _model is { } m && m.Floor < m.FloorPictures.Count ? m.FloorPictures[m.Floor].Load() : null;

    Rect Board()
    {
        var picture = Picture;
        var ratio = picture is null ? BoardWidth / BoardHeight : picture.Size.Width / Math.Max(1, picture.Size.Height);
        var width = Math.Min(Bounds.Width, Bounds.Height * ratio);
        var size = new Size(width * _zoom, width / ratio * _zoom);
        return new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2) + _pan, size);
    }

    Point ToBoard(Point p)
    {
        var board = Board();
        return new Point(Math.Clamp((p.X - board.X) / board.Width, 0, 1), Math.Clamp((p.Y - board.Y) / board.Height, 0, 1));
    }

    static Point At(Rect board, double[] points, int i) => new(board.X + points[i * 2] * board.Width, board.Y + points[i * 2 + 1] * board.Height);

    double TokenSize => Math.Clamp(26 * Math.Sqrt(_zoom), 24, 46);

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
                    if (Distance(p, At(board, item.Points, n - 1), At(board, item.Points, n)) < 7) return item;
                continue;
            }
            var at = At(board, item.Points, 0);
            var reach = item.Kind == PlanItem.Label ? new Size(Math.Max(30, item.Text.Length * 7.5), 22) : new Size(TokenSize, TokenSize);
            var center = item.Kind == PlanItem.Label ? at + new Vector(reach.Width / 2, 0) : at;
            if (Math.Abs(p.X - center.X) <= reach.Width / 2 + 2 && Math.Abs(p.Y - center.Y) <= reach.Height / 2 + 2) return item;
        }
        return null;
    }

    static double Distance(Point p, Point a, Point b)
    {
        var line = b - a;
        var length = line.X * line.X + line.Y * line.Y;
        var t = length < 0.001 ? 0 : Math.Clamp(((p.X - a.X) * line.X + (p.Y - a.Y) * line.Y) / length, 0, 1);
        return Point.Distance(p, a + line * t);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_model is null) return;
        Focus();
        var p = e.GetPosition(this);
        var buttons = e.GetCurrentPoint(this).Properties;
        e.Handled = true;
        if (buttons.IsRightButtonPressed)
        {
            if (Hit(p) is PlanItem gone) _model.ItemRemoved?.Invoke(gone.Id);
            return;
        }
        if (buttons.IsMiddleButtonPressed) { _panFrom = p; return; }
        var tool = _model.Tool;
        var who = _model.Color.ToString(CultureInfo.InvariantCulture);
        var at = ToBoard(p);
        if (tool == PlanModel.Move)
        {
            _held = Hit(p);
            _heldFrom = p;
            if (_held is null) _panFrom = p;
        }
        else if (tool is PlanItem.Arrow or PlanItem.Pen) _stroke = [at];
        else if (tool == PlanItem.Label) LabelWanted?.Invoke(p);
        else if (tool.StartsWith("op:", StringComparison.Ordinal))
            _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Operator, Text = tool[3..], Points = [at.X, at.Y], Who = who });
        else if (tool.StartsWith("mark:", StringComparison.Ordinal))
            _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Mark, Text = tool[5..], Points = [at.X, at.Y], Who = who });
    }

    public void AddLabel(Point where, string text)
    {
        var at = ToBoard(where);
        if (_model is null || string.IsNullOrWhiteSpace(text)) return;
        var clean = text.Trim();
        _model.ItemAdded?.Invoke(new PlanItem { Kind = PlanItem.Label, Text = clean.Length > 80 ? clean[..80] : clean, Points = [at.X, at.Y], Who = _model.Color.ToString(CultureInfo.InvariantCulture) });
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
        else if (_stroke is not null)
        {
            var at = ToBoard(p);
            if (_model?.Tool == PlanItem.Arrow)
            {
                if (_stroke.Count == 1) _stroke.Add(at);
                else _stroke[1] = at;
            }
            else if (_stroke.Count < 200 && Point.Distance(at, _stroke[^1]) > 0.004) _stroke.Add(at);
        }
        else if (_held is null && _model?.Tool.Contains(':') != true) return;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hovering = false;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var p = e.GetPosition(this);
        if (_held is PlanItem held)
        {
            _held = null;
            if (Point.Distance(p, _heldFrom) > 2) _model?.ItemMoved?.Invoke(Shifted(held, p - _heldFrom));
        }
        if (_stroke is { } stroke)
        {
            _stroke = null;
            if (stroke.Count > 1 && Point.Distance(stroke[0], stroke[^1]) + stroke.Count * 0.002 > 0.012)
                _model?.ItemAdded?.Invoke(new PlanItem
                {
                    Kind = _model.Tool == PlanItem.Arrow ? PlanItem.Arrow : PlanItem.Pen,
                    Points = stroke.SelectMany(at => new[] { Math.Round(at.X, 4), Math.Round(at.Y, 4) }).ToArray(),
                    Who = _model.Color.ToString(CultureInfo.InvariantCulture),
                });
        }
        _panFrom = null;
        InvalidateVisual();
    }

    PlanItem Shifted(PlanItem item, Vector by)
    {
        var board = Board();
        double dx = by.X / board.Width, dy = by.Y / board.Height;
        return item with { Points = item.Points.Select((v, i) => Math.Round(Math.Clamp(v + (i % 2 == 0 ? dx : dy), 0, 1), 4)).ToArray() };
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
        context.FillRectangle(new SolidColorBrush(Color.Parse("#0B0F16")), new Rect(Bounds.Size));
        if (_model is null) return;
        var board = Board();
        if (Picture is Bitmap picture) context.DrawImage(picture, board);
        else
        {
            var line = new Pen(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)), 1);
            for (var i = 0; i <= 32; i++) context.DrawLine(line, new Point(board.X + board.Width * i / 32, board.Y), new Point(board.X + board.Width * i / 32, board.Bottom));
            for (var i = 0; i <= 18; i++) context.DrawLine(line, new Point(board.X, board.Y + board.Height * i / 18), new Point(board.Right, board.Y + board.Height * i / 18));
        }
        // Lines first, so markers stay readable on top of them.
        foreach (var item in _model.Items.OrderBy(item => item.Kind is PlanItem.Arrow or PlanItem.Pen ? 0 : 1))
        {
            if (item.Points.Length < 2 || item.Kind == PlanItem.Pick) continue;
            var shown = _held?.Id == item.Id ? Shifted(item, _hover - _heldFrom) : item;
            Draw(context, board, shown);
        }
        if (_stroke is { Count: > 1 } stroke)
            Draw(context, board, new PlanItem { Kind = _model.Tool == PlanItem.Arrow ? PlanItem.Arrow : PlanItem.Pen, Points = stroke.SelectMany(at => new[] { at.X, at.Y }).ToArray(), Who = _model.Color.ToString(CultureInfo.InvariantCulture) });
        if (_hovering && _model.Tool.Contains(':'))
        {
            var at = ToBoard(_hover);
            using (context.PushOpacity(0.55))
                Draw(context, board, new PlanItem { Kind = _model.Tool.StartsWith("op:", StringComparison.Ordinal) ? PlanItem.Operator : PlanItem.Mark, Text = _model.Tool[(_model.Tool.IndexOf(':') + 1)..], Points = [at.X, at.Y], Who = _model.Color.ToString(CultureInfo.InvariantCulture) });
        }
    }

    void Draw(DrawingContext context, Rect board, PlanItem item)
    {
        var color = Color.Parse(PlanModel.Palette[int.TryParse(item.Who, out var index) && index >= 0 && index < PlanModel.Palette.Length ? index : 0]);
        var brush = new SolidColorBrush(color);
        var at = At(board, item.Points, 0);
        switch (item.Kind)
        {
            case PlanItem.Arrow or PlanItem.Pen:
                var points = Enumerable.Range(0, item.Points.Length / 2).Select(i => At(board, item.Points, i)).ToList();
                foreach (var pen in new[] { new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), 6, lineCap: PenLineCap.Round), new Pen(brush, 3, lineCap: PenLineCap.Round) })
                    for (var i = 1; i < points.Count; i++) context.DrawLine(pen, points[i - 1], points[i]);
                if (item.Kind == PlanItem.Arrow)
                {
                    var way = points[^1] - points[0];
                    var length = Math.Max(0.001, Math.Sqrt(way.X * way.X + way.Y * way.Y));
                    way /= length;
                    var side = new Vector(-way.Y, way.X);
                    var tip = new StreamGeometry();
                    using (var g = tip.Open())
                    {
                        g.BeginFigure(points[^1] + way * 5, true);
                        g.LineTo(points[^1] - way * 11 + side * 8);
                        g.LineTo(points[^1] - way * 11 - side * 8);
                        g.EndFigure(true);
                    }
                    context.DrawGeometry(brush, new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), 1.5), tip);
                }
                break;
            case PlanItem.Operator:
                var size = TokenSize;
                var box = new Rect(at.X - size / 2, at.Y - size / 2, size, size);
                context.DrawRectangle(new SolidColorBrush(Color.Parse("#E6101620")), new Pen(brush, 2), box.Inflate(3), 7, 7);
                if (Controls.OperatorArt.Get(item.Text) is Bitmap art) context.DrawImage(art, box);
                else Write(context, item.Text.Length > 0 ? item.Text[..1] : "?", at, Brushes.White, 14, center: true);
                break;
            case PlanItem.Mark:
                PlanMarkIcon.Draw(context, item.Text, at, TokenSize, brush);
                break;
            case PlanItem.Label:
                var text = Text(item.Text, brush, 14);
                context.DrawRectangle(new SolidColorBrush(Color.Parse("#D9101620")), null, new Rect(at.X - 6, at.Y - text.Height / 2 - 3, text.Width + 12, text.Height + 6), 5, 5);
                context.DrawText(text, new Point(at.X, at.Y - text.Height / 2));
                break;
        }
    }

    static FormattedText Text(string text, IBrush brush, double size) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI, Inter", FontStyle.Normal, FontWeight.SemiBold), size, brush);

    static void Write(DrawingContext context, string text, Point at, IBrush brush, double size, bool center)
    {
        var drawn = Text(text, brush, size);
        context.DrawText(drawn, center ? new Point(at.X - drawn.Width / 2, at.Y - drawn.Height / 2) : at);
    }
}

/// <summary>Small line icons for the quick marks, drawn here so no artwork is borrowed.</summary>
public sealed class PlanMarkIcon : Control
{
    public static readonly StyledProperty<string?> MarkProperty = AvaloniaProperty.Register<PlanMarkIcon, string?>(nameof(Mark));
    public string? Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    static PlanMarkIcon() => AffectsRender<PlanMarkIcon>(MarkProperty);

    public override void Render(DrawingContext context) =>
        Draw(context, Mark ?? "", new Rect(Bounds.Size).Center, Math.Min(Bounds.Width, Bounds.Height), new SolidColorBrush(Color.Parse("#E6EDF5")), plate: false);

    static readonly Dictionary<string, Geometry> Shapes = new()
    {
        ["breach"] = Geometry.Parse("M4,3 L9,3 M15,3 L20,3 M4,21 L9,21 M15,21 L20,21 M4,3 L4,21 M20,3 L20,21 M12,6 L13.5,10.5 L18,12 L13.5,13.5 L12,18 L10.5,13.5 L6,12 L10.5,10.5 Z"),
        ["drone"] = Geometry.Parse("M7,9 L17,9 L17,15 L7,15 Z M5,6 L5,18 M19,6 L19,18 M10.5,12 L13.5,12"),
        ["plant"] = Geometry.Parse("M5,10 L19,10 L19,19 L5,19 Z M9,10 L9,6 L15,6 L15,10 M9,14.5 L15,14.5"),
        ["smoke"] = Geometry.Parse("M7,17 A4,4 0 0 1 7,10 A5,5 0 0 1 16,8.5 A4.3,4.3 0 0 1 17,17 Z"),
        ["hold"] = Geometry.Parse("M3,12 Q12,3 21,12 Q12,21 3,12 Z M12,9.5 A2.5,2.5 0 1 1 11.99,9.5"),
        ["wall"] = Geometry.Parse("M4,5 L20,5 L20,19 L4,19 Z M9.3,5 L9.3,19 M14.6,5 L14.6,19 M4,12 L20,12"),
        ["hole"] = Geometry.Parse("M4,4 L4,20 M20,4 L20,20 M8,12 L16,12 M10.5,9 L7.5,12 L10.5,15 M13.5,9 L16.5,12 L13.5,15"),
        ["trap"] = Geometry.Parse("M12,4 L21,19 L3,19 Z M12,9.5 L12,14 M12,16.4 L12,16.8"),
        ["cam"] = Geometry.Parse("M4,8 L15,8 L15,16 L4,16 Z M15,11 L20,8.5 L20,15.5 L15,13"),
    };

    public static void Draw(DrawingContext context, string mark, Point at, double size, IBrush brush, bool plate = true)
    {
        if (!Shapes.TryGetValue(mark, out var shape)) return;
        if (plate) context.DrawEllipse(new SolidColorBrush(Color.Parse("#E6101620")), new Pen(brush, 2), at, size / 2 + 2, size / 2 + 2);
        var scale = size * (plate ? 0.72 : 1) / 24;
        using (context.PushTransform(Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(at.X, at.Y)))
            context.DrawGeometry(null, new Pen(brush, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), shape);
    }
}
