using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SiegeSlim.Core;
using SiegeSlim.Models;

namespace SiegeSlim;

/// <summary>Draws a plan. The board, the previews and the minimap all use this, so they always look the same.</summary>
public static class PlanPainter
{
    const double BlankRatio = 1600.0 / 900;
    public static readonly IBrush Paper = new SolidColorBrush(Color.Parse("#0B0F16"));

    public static Bitmap? Floor(IReadOnlyList<PlanFloor> floors, int floor) => floor >= 0 && floor < floors.Count ? floors[floor].Load() : null;
    public static double Ratio(Bitmap? picture) => picture is null ? BlankRatio : picture.Size.Width / Math.Max(1, picture.Size.Height);
    public static Point At(Rect board, double[] points, int i) => new(board.X + points[i * 2] * board.Width, board.Y + points[i * 2 + 1] * board.Height);
    public static Color ColorOf(string who) => Color.Parse(PlanModel.Palette[int.TryParse(who, out var index) && index >= 0 && index < PlanModel.Palette.Length ? index : 0]);

    public static void Paint(DrawingContext context, Rect board, Bitmap? picture, IEnumerable<PlanItem> items, double token)
    {
        if (picture is not null)
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                context.DrawImage(picture, board);
        else
        {
            var line = new Pen(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)), 1);
            for (var i = 0; i <= 32; i++) context.DrawLine(line, new Point(board.X + board.Width * i / 32, board.Y), new Point(board.X + board.Width * i / 32, board.Bottom));
            for (var i = 0; i <= 18; i++) context.DrawLine(line, new Point(board.X, board.Y + board.Height * i / 18), new Point(board.Right, board.Y + board.Height * i / 18));
        }
        // Cones, then lines, so markers stay readable on top of them.
        foreach (var item in items.Where(item => item.Points.Length >= 2 && item.Kind != PlanItem.Pick).OrderBy(item => PlanCone.Has(item) ? 0 : item.Kind is PlanItem.Arrow or PlanItem.Pen ? 1 : 2))
            Draw(context, board, item, token);
    }

    public static void Draw(DrawingContext context, Rect board, PlanItem item, double token)
    {
        var color = ColorOf(item.Who);
        var brush = new SolidColorBrush(color);
        var dark = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        var at = At(board, item.Points, 0);
        var k = Math.Clamp(token / 28, 0.5, 1.2);
        switch (item.Kind)
        {
            case PlanItem.Arrow or PlanItem.Pen:
                var points = Enumerable.Range(0, item.Points.Length / 2).Select(i => At(board, item.Points, i)).ToList();
                foreach (var pen in new[] { new Pen(dark, 6 * k, lineCap: PenLineCap.Round), new Pen(brush, 3 * k, lineCap: PenLineCap.Round) })
                    for (var i = 1; i < points.Count; i++) context.DrawLine(pen, points[i - 1], points[i]);
                if (item.Kind == PlanItem.Arrow)
                {
                    var way = points[^1] - points[0];
                    way /= Math.Max(0.001, Math.Sqrt(way.X * way.X + way.Y * way.Y));
                    var side = new Vector(-way.Y, way.X);
                    var tip = new StreamGeometry();
                    using (var g = tip.Open())
                    {
                        g.BeginFigure(points[^1] + way * 5 * k, true);
                        g.LineTo(points[^1] - way * 11 * k + side * 8 * k);
                        g.LineTo(points[^1] - way * 11 * k - side * 8 * k);
                        g.EndFigure(true);
                    }
                    context.DrawGeometry(brush, new Pen(dark, 1.5 * k), tip);
                }
                break;
            case PlanItem.Operator:
                var box = new Rect(at.X - token / 2, at.Y - token / 2, token, token);
                context.DrawRectangle(new SolidColorBrush(Color.Parse("#E6101620")), new Pen(brush, 2.2 * k), box.Inflate(3 * k), 7 * k, 7 * k);
                if (Controls.OperatorArt.Get(item.Text) is Bitmap art)
                    using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                        context.DrawImage(art, box);
                else
                {
                    var letter = Text(Initials(item.Text), Brushes.White, 13 * k);
                    context.DrawText(letter, new Point(at.X - letter.Width / 2, at.Y - letter.Height / 2));
                }
                break;
            case PlanItem.Mark when PlanCone.Has(item):
                var cone = PlanCone.Read(item.Points, board.Width, board.Height);
                Point One(int which) => new(board.X + cone.Corner(which).X, board.Y + cone.Corner(which).Y);
                var wedge = new StreamGeometry();
                using (var g = wedge.Open())
                {
                    g.BeginFigure(at, true);
                    g.LineTo(One(-1));
                    g.ArcTo(One(1), new Size(cone.Reach, cone.Reach), 0, cone.Half > Math.PI / 2, SweepDirection.Clockwise);
                    g.EndFigure(true);
                }
                context.DrawGeometry(new SolidColorBrush(Color.FromArgb(70, color.R, color.G, color.B)), new Pen(brush, 2 * k, lineJoin: PenLineJoin.Round), wedge);
                context.DrawEllipse(brush, new Pen(new SolidColorBrush(Color.Parse("#101620")), 2 * k), at, 6 * k, 6 * k);
                break;
            case PlanItem.Mark:
                PlanMarkIcon.Draw(context, item.Text, at, token, brush);
                break;
            case PlanItem.Label:
                var text = Text(item.Text, brush, 14 * k);
                context.DrawRectangle(new SolidColorBrush(Color.Parse("#D9101620")), null, new Rect(at.X - 6 * k, at.Y - text.Height / 2 - 3 * k, text.Width + 12 * k, text.Height + 6 * k), 5 * k, 5 * k);
                context.DrawText(text, new Point(at.X, at.Y - text.Height / 2));
                break;
        }
    }

    static string Initials(string name) => name.Length == 0 ? "?" : string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(word => word[0]));

    public static FormattedText Text(string text, IBrush brush, double size) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI, Inter", FontStyle.Normal, FontWeight.SemiBold), size, brush);
}

/// <summary>A plan to look at, not to touch: one floor, or every floor that is used, side by side.</summary>
public sealed class PlanPicture : Control
{
    public const int UsedFloors = -1;
    public static readonly StyledProperty<string?> MapProperty = AvaloniaProperty.Register<PlanPicture, string?>(nameof(Map));
    public static readonly StyledProperty<IReadOnlyList<PlanItem>?> ItemsProperty = AvaloniaProperty.Register<PlanPicture, IReadOnlyList<PlanItem>?>(nameof(Items));
    public static readonly StyledProperty<int> FloorProperty = AvaloniaProperty.Register<PlanPicture, int>(nameof(Floor), UsedFloors);
    public string? Map { get => GetValue(MapProperty); set => SetValue(MapProperty, value); }
    public IReadOnlyList<PlanItem>? Items { get => GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
    public int Floor { get => GetValue(FloorProperty); set => SetValue(FloorProperty, value); }

    static PlanPicture() => AffectsRender<PlanPicture>(MapProperty, ItemsProperty, FloorProperty);
    public PlanPicture() => ClipToBounds = true;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(PlanPainter.Paper, new Rect(Bounds.Size));
        if (Map is not string map) return;
        var pictures = PlanFloors.For(map);
        var items = Items ?? [];
        var floors = Floor >= 0 ? [Floor] : items.Where(item => item.Kind != PlanItem.Pick).Select(item => item.Floor).Distinct().Order().Take(4).ToList();
        if (floors.Count == 0) floors.Add(0);
        // Two floors go beside or under each other, whichever draws them bigger.
        var ratio = PlanPainter.Ratio(PlanPainter.Floor(pictures, floors[0]));
        var beside = Math.Min(Bounds.Width / 2, Bounds.Height * ratio) >= Math.Min(Bounds.Width, Bounds.Height / 2 * ratio);
        int across = floors.Count == 1 || (floors.Count == 2 && !beside) ? 1 : 2, down = (floors.Count + across - 1) / across;
        var cell = new Size(Bounds.Width / across, Bounds.Height / down);
        for (var i = 0; i < floors.Count; i++)
        {
            var box = new Rect(new Point(i % across * cell.Width, i / across * cell.Height), cell).Deflate(1);
            var on = items.Where(item => item.Floor == floors[i] && item.Kind != PlanItem.Pick && item.Points.Length >= 2).ToList();
            var picture = PlanPainter.Floor(pictures, floors[i]);
            using (context.PushClip(box))
                PlanPainter.Paint(context, Closer(box, PlanPainter.Ratio(picture), on), picture, on, Math.Clamp(box.Width / 15, 13, 26));
            var name = PlanPainter.Text(floors[i] < pictures.Count ? pictures[floors[i]].Name : "Floor " + (floors[i] + 1), Brushes.White, 11);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#CC101620")), null, new Rect(box.X + 5, box.Y + 5, name.Width + 10, name.Height + 4), 4, 4);
            context.DrawText(name, new Point(box.X + 10, box.Y + 7));
        }
    }

    /// <summary>Where the floor goes so the play fills the box, but never closer than about half of the floor.</summary>
    static Rect Closer(Rect box, double ratio, List<PlanItem> items)
    {
        var whole = Math.Min(box.Width, box.Height * ratio);
        if (items.Count == 0) return new Rect(box.Center.X - whole / 2, box.Center.Y - whole / ratio / 2, whole, whole / ratio);
        double Low(int odd) => items.SelectMany(item => item.Points.Where((_, i) => i % 2 == odd)).Min();
        double High(int odd) => items.SelectMany(item => item.Points.Where((_, i) => i % 2 == odd)).Max();
        double left = Low(0) - 0.08, right = High(0) + 0.08, top = Low(1) - 0.1, bottom = High(1) + 0.1;
        var width = Math.Clamp(Math.Min(box.Width / (right - left), box.Height * ratio / (bottom - top)), whole, whole * 1.9);
        var height = width / ratio;
        return new Rect(Place(box.X, box.Width, width, (left + right) / 2), Place(box.Y, box.Height, height, (top + bottom) / 2), width, height);

        // Centred on the play, without showing empty space past the edge of the picture.
        static double Place(double start, double room, double size, double middle) => size <= room ? start + (room - size) / 2
            : Math.Clamp(start + room / 2 - middle * size, start + room - size, start);
    }
}