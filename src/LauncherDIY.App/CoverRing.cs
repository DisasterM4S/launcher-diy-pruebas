using System.Windows;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// The frame won in a capsule, over every cover of the library. Without one, nothing.
internal sealed class CoverRing : FrameworkElement
{
    private const double Corner = 7;

    public CoverRing()
    {
        IsHitTestVisible = false;
        DataContextChanged += (_, _) => InvalidateVisual();
        Loaded += (_, _) => { Worn.Changed += InvalidateVisual; InvalidateVisual(); };
        Unloaded += (_, _) => Worn.Changed -= InvalidateVisual;
    }

    // One in particular, for its sample.
    public string? Sample { get; init; }

    protected override void OnRender(DrawingContext on)
    {
        if ((Sample ?? (DataContext is GameRow row ? Worn.Of(AspectKind.Marco, row.Entry.Id) : Worn.Of(AspectKind.Marco))) is not { } look || ActualWidth < 20 || ActualHeight < 20) return;
        double wide = ActualWidth, tall = ActualHeight, thick = Math.Clamp(Math.Min(wide, tall) * 0.052, 4, 13);
        switch (look)
        {
            case "marco-poke": Ball(on, wide, tall, thick, Rgb(0xE6, 0x3E, 0x45), Rgb(0xF4, 0xF4, 0xF8), null); break;
            case "marco-super": Ball(on, wide, tall, thick, Rgb(0x2F, 0x7F, 0xD8), Rgb(0xF4, 0xF4, 0xF8), Rgb(0xE6, 0x3E, 0x45)); break;
            case "marco-ultra": Ball(on, wide, tall, thick, Rgb(0x2A, 0x2B, 0x33), Rgb(0xF4, 0xF4, 0xF8), Rgb(0xFF, 0xCF, 0x3A)); break;
            case "marco-master": Ball(on, wide, tall, thick, Rgb(0x7B, 0x3F, 0xC4), Rgb(0xF4, 0xF4, 0xF8), Rgb(0xFF, 0x7A, 0xC0)); break;
            case "marco-safari":
                Ball(on, wide, tall, thick, Rgb(0x5B, 0x8A, 0x3C), Rgb(0xE9, 0xD9, 0xA8), null);
                foreach (var (x, y, size) in new[] { (0.14, 0.4, 0.34), (0.31, 0.62, 0.42), (0.52, 0.36, 0.3), (0.68, 0.6, 0.4), (0.87, 0.42, 0.34) }) on.DrawEllipse(Ink(Rgb(0x3A, 0x5C, 0x26)), null, new(wide * x, thick * y), thick * size * 1.5, thick * size);
                break;
            case "marco-honor":
                Ball(on, wide, tall, thick, Rgb(0xF6, 0xF7, 0xFB), Rgb(0xF4, 0xF4, 0xF8), null);
                Edge(on, wide, tall, thick * 0.5, Rgb(0xE6, 0x3E, 0x45), 0.75, thick * 0.16);
                break;
            case "marco-lujo":
                Ball(on, wide, tall, thick, Rgb(0x22, 0x21, 0x2A), Rgb(0x2C, 0x2A, 0x35), null);
                Edge(on, wide, tall, thick * 0.28, Rgb(0xE8, 0xB8, 0x4A), 1, thick * 0.14);
                Edge(on, wide, tall, thick * 0.72, Rgb(0xD8, 0x3A, 0x3F), 1, thick * 0.2);
                break;
            case "marco-caramelo":
                Band(on, wide, tall, thick, Ink(Rgb(0xFF, 0xF6, 0xF4)));
                Dashes(on, wide, tall, thick, Ink(Rgb(0xE8, 0x3E, 0x55)), 0.75);
                Edge(on, wide, tall, thick, Rgb(0xA8, 0x24, 0x3A), 0.7, 1);
                break;
            case "marco-pixel":
                Band(on, wide, tall, thick, Ink(Rgb(0x23, 0x2A, 0x3C)));
                Dashes(on, wide, tall, thick, Ink(Rgb(0x8B, 0xE0, 0x5A)), 1);
                Dashes(on, wide, tall, thick * 0.5, Ink(Rgb(0xD8, 0xFF, 0x9A)), 2);
                break;
            case "marco-hojas":
                Edge(on, wide, tall, thick * 0.5, Rgb(0x4C, 0x7A, 0x35), 1, thick * 0.32);
                var around = (wide + tall) * 2;
                var leaves = Math.Max(16, (int)(around / (thick * 1.7)));
                for (var i = 0; i < leaves; i++)
                {
                    var (at, turn) = Along(wide, tall, thick * 0.55, (double)i / leaves);
                    Patterns.Leaf(on, at, thick * (0.62 + Chance(i, 5) * 0.4), turn + (i % 2 == 0 ? 38 : -38), Mix(Rgb(0x3F, 0x8F, 0x4C), Rgb(0xA8, 0xDB, 0x7E), Chance(i, 6)), 1);
                    if (i % 9 == 4) on.DrawEllipse(Ink(Rgb(0xFF, 0x9C, 0xC2)), Line(Rgb(0xFF, 0xE6, 0x8A), 1, thick * 0.14), at, thick * 0.32, thick * 0.32);
                }
                break;
            case "marco-galaxia":
                for (var i = 3; i > 0; i--) Band(on, wide, tall, thick * (0.9 + i * 0.22), Fade(45, Color.FromArgb(0x40, 0x9A, 0x5B, 0xFF), Color.FromArgb(0x40, 0x4F, 0xC8, 0xFF)));
                Band(on, wide, tall, thick, Fade(45, Rgb(0x1B, 0x12, 0x4A), Rgb(0x7A, 0x3F, 0xC4), Rgb(0x24, 0x3C, 0x9E), Rgb(0xC4, 0x4F, 0xA0), Rgb(0x1B, 0x12, 0x4A)));
                for (var i = 0; i < 46; i++) on.DrawEllipse(Ink(Colors.White, 0.4 + Chance(i, 2) * 0.6), null, Along(wide, tall, thick * (0.2 + Chance(i, 3) * 0.6), Chance(i, 1)).At, thick * (0.05 + Chance(i, 4) * 0.08), thick * (0.05 + Chance(i, 4) * 0.08));
                foreach (var part in new[] { 0.06, 0.2, 0.41, 0.58, 0.72, 0.9 }) CardFace.Spark(on, Along(wide, tall, thick * 0.55, part).At, thick * 0.75, Colors.White, 0.95);
                Edge(on, wide, tall, thick, Rgb(0xE3, 0xC8, 0xFF), 0.7, 1);
                break;
            case "marco-madera":
                Band(on, wide, tall, thick, Fade(90, Rgb(0xB9, 0x80, 0x4A), Rgb(0x8A, 0x56, 0x2E), Rgb(0xA8, 0x6F, 0x3D), Rgb(0x6F, 0x42, 0x22)));
                Edge(on, wide, tall, thick * 0.45, Rgb(0x5A, 0x34, 0x1A), 0.55, 1);
                foreach (var at in Corners(wide, tall, thick)) on.DrawEllipse(Ink(Rgb(0xE8, 0xC4, 0x86)), Line(Rgb(0x4A, 0x2A, 0x14), 1, 1), at, thick * 0.24, thick * 0.24);
                break;
            case "marco-plata": Metal(on, wide, tall, thick, Rgb(0xF6, 0xF8, 0xFC), Rgb(0x8C, 0x95, 0xA8)); break;
            case "marco-oro":
                Metal(on, wide, tall, thick, Rgb(0xFF, 0xF1, 0xB0), Rgb(0xC1, 0x86, 0x1C));
                foreach (var at in Corners(wide, tall, thick)) Gem(on, at, thick * 0.85, Rgb(0xE6, 0x3E, 0x62));
                break;
            case "marco-menta":
                Band(on, wide, tall, thick * 0.55, Ink(Rgb(0x7D, 0xF0, 0xC8)));
                Edge(on, wide, tall, thick * 1.05, Rgb(0x7D, 0xF0, 0xC8), 0.75, 1.6);
                break;
            case "marco-hielo":
                Band(on, wide, tall, thick * 0.8, Fade(60, Rgb(0xEC, 0xFB, 0xFF), Rgb(0x8A, 0xD4, 0xF5), Rgb(0xD5, 0xF4, 0xFF), Rgb(0x6F, 0xBC, 0xEC)));
                Teeth(on, wide, thick * 0.7, 1, thick * 2.1, Fade(90, Rgb(0xD5, 0xF4, 0xFF), Rgb(0x8A, 0xD4, 0xF5)));
                break;
            case "marco-fuego":
                Band(on, wide, tall, thick * 0.8, Fade(90, Rgb(0xFF, 0xC2, 0x3D), Rgb(0xFF, 0x7A, 0x2B), Rgb(0xE8, 0x3A, 0x26)));
                Teeth(on, wide, tall - thick * 0.7, -1, thick * 3, Fade(90, Rgb(0xFF, 0xD0, 0x45), Rgb(0xE8, 0x3A, 0x26)));
                Teeth(on, wide, tall - thick * 0.5, -1, thick * 1.6, Fade(90, Rgb(0xFF, 0xF2, 0xA0), Rgb(0xFF, 0xA0, 0x30)));
                break;
            case "marco-neon":
                for (var i = 4; i > 0; i--) Band(on, wide, tall, thick * 0.45 * i, Fade(45, Color.FromArgb(0x38, 0xFF, 0x4F, 0xD8), Color.FromArgb(0x38, 0x3F, 0xE8, 0xFF)));
                Edge(on, wide, tall, thick * 0.42, Fade(45, Rgb(0xFF, 0x86, 0xE6), Rgb(0x8C, 0xF4, 0xFF)), 2.4);
                break;
            case "marco-arcoiris": Band(on, wide, tall, thick * 0.85, Fade(45, Rgb(0xFF, 0x5B, 0x6E), Rgb(0xFF, 0xB3, 0x3F), Rgb(0xF7, 0xE8, 0x5C), Rgb(0x5F, 0xDC, 0x7C), Rgb(0x4F, 0xB4, 0xFF), Rgb(0xB0, 0x7B, 0xFF), Rgb(0xFF, 0x7A, 0xC6))); break;
        }
    }

    private static Color Rgb(byte red, byte green, byte blue) => Color.FromRgb(red, green, blue);

    internal static LinearGradientBrush Fade(double angle, params Color[] colors)
    {
        var brush = new LinearGradientBrush(new GradientStopCollection(colors.Select((color, i) => new GradientStop(color, (double)i / (colors.Length - 1)))), angle);
        brush.Freeze();
        return brush;
    }

    // A point of the frame, from the top left corner and with the clock, and to where it goes.
    private static (Point At, double Turn) Along(double wide, double tall, double inside, double part)
    {
        double across = wide - inside * 2, down = tall - inside * 2, gone = part * (across + down) * 2;
        if (gone < across) return (new(inside + gone, inside), 0);
        if ((gone -= across) < down) return (new(wide - inside, inside + gone), 90);
        if ((gone -= down) < across) return (new(wide - inside - gone, tall - inside), 180);
        return (new(inside, tall - inside - (gone - across)), 270);
    }

    private static void Dashes(DrawingContext on, double wide, double tall, double thick, Brush brush, double length)
    {
        var pen = new Pen(brush, thick) { DashStyle = new DashStyle([length, length], 0), DashCap = PenLineCap.Flat };
        pen.Freeze();
        on.DrawRoundedRectangle(null, pen, new Rect(thick / 2, thick / 2, wide - thick, tall - thick), Math.Max(2, Corner - thick / 2), Math.Max(2, Corner - thick / 2));
    }

    private static Point[] Corners(double wide, double tall, double thick) => [new(thick * 0.75, thick * 0.75), new(wide - thick * 0.75, thick * 0.75), new(thick * 0.75, tall - thick * 0.75), new(wide - thick * 0.75, tall - thick * 0.75)];

    // From the edge inwards, as wide as Thick.
    private static void Band(DrawingContext on, double wide, double tall, double thick, Brush brush)
    {
        var pen = new Pen(brush, thick);
        pen.Freeze();
        on.DrawRoundedRectangle(null, pen, new Rect(thick / 2, thick / 2, wide - thick, tall - thick), Math.Max(2, Corner - thick / 2), Math.Max(2, Corner - thick / 2));
    }

    private static void Edge(DrawingContext on, double wide, double tall, double inside, Color color, double alpha, double thick) => Edge(on, wide, tall, inside, Ink(color, alpha), thick);

    private static void Edge(DrawingContext on, double wide, double tall, double inside, Brush brush, double thick)
    {
        var pen = new Pen(brush, thick);
        pen.Freeze();
        on.DrawRoundedRectangle(null, pen, new Rect(inside, inside, wide - inside * 2, tall - inside * 2), 5, 5);
    }

    private static void Metal(DrawingContext on, double wide, double tall, double thick, Color light, Color dark)
    {
        Band(on, wide, tall, thick * 0.9, Fade(50, light, dark, light, dark, light, dark));
        Edge(on, wide, tall, thick * 0.9, Mix(dark, Colors.Black, 0.45), 0.8, 1);
    }

    private static void Gem(DrawingContext on, Point at, double size, Color color)
    {
        on.PushTransform(new RotateTransform(45, at.X, at.Y));
        on.DrawRectangle(Fade(0, Mix(color, Colors.White, 0.55), color), Line(Rgb(0x8A, 0x5A, 0x10), 1, 1.2), new Rect(at.X - size / 2, at.Y - size / 2, size, size));
        on.Pop();
    }

    // Points that hang from the top, or that rise from the bottom.
    private static void Teeth(DrawingContext on, double wide, double from, int way, double size, Brush brush)
    {
        var shape = new StreamGeometry();
        using (var line = shape.Open())
        {
            var count = Math.Max(6, (int)(wide / (size * 0.62)));
            line.BeginFigure(new(2, from), true, true);
            for (var i = 0; i < count; i++)
            {
                double left = 2 + (wide - 4) * i / count, step = (wide - 4) / count;
                line.LineTo(new(left + step * 0.5, from + way * size * (0.35 + Chance(i, (int)(size * 10)) * 0.65)), false, true);
                line.LineTo(new(left + step, from), false, true);
            }
        }
        shape.Freeze();
        on.DrawGeometry(brush, null, shape);
    }

    // The colours of a ball: one above, another below, and its button.
    private static void Ball(DrawingContext on, double wide, double tall, double thick, Color top, Color low, Color? mark)
    {
        var dark = Rgb(0x1B, 0x1C, 0x26);
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        foreach (var (color, at) in new[] { (Mix(top, Colors.White, 0.12), 0), (top, 0.47), (dark, 0.47), (dark, 0.53), (low, 0.53), (Mix(low, dark, 0.18), 1.0) }) brush.GradientStops.Add(new(color, at));
        brush.Freeze();
        Band(on, wide, tall, thick, brush);
        Edge(on, wide, tall, thick, dark, 0.7, 1);
        if (mark is { } color2)
            foreach (var x in new[] { 0.24, 0.76 }) on.DrawRoundedRectangle(Ink(color2), null, new Rect(wide * x - wide * 0.07, thick * 0.12, wide * 0.14, thick * 0.76), 2, 2);
        foreach (var x in new[] { thick * 0.62, wide - thick * 0.62 })
        {
            on.DrawEllipse(Ink(dark), null, new(x, tall / 2), thick * 0.98, thick * 0.98);
            on.DrawEllipse(Ink(low), null, new(x, tall / 2), thick * 0.56, thick * 0.56);
        }
    }
}
