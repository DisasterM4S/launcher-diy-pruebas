using System.IO;
using System.Windows;
using System.Windows.Media;

namespace LauncherDIY.App;

// How each console wakes up when one of its games is opened: a second of drawing of our own, that ends in its silhouette.
internal sealed class ConsoleIntro : FrameworkElement
{
    public const double Seconds = 1.35;

    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Sin animación de consola.txt");
        Enabled = !File.Exists(mark);
    }

    public static void Turn(bool on)
    {
        Enabled = on;
        try
        {
            if (on) File.Delete(mark);
            else File.WriteAllText(mark, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Everything is measured in a screen of 1600 by 900 with the zero in the middle.
    private const double Wide = 1600, Tall = 900, Big = 330;
    private static readonly Color White = Colors.White, Black = Colors.Black;

    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly string platform;
    private readonly Color accent;
    private readonly Geometry shape;
    private double time;

    // Won: the one of the capsules that the player has put on, instead of the one of the console.
    public ConsoleIntro(string platform, Color accent, string? won = null)
    {
        (this.platform, this.accent, shape) = (won ?? platform, accent, ConsoleShapes.Of(platform));
        IsHitTestVisible = false;
        ClipToBounds = true;
        AddVisualChild(scene);
        clock = new FrameClock(60, 40, gone =>
        {
            time += gone;
            Draw();
            if (time >= Seconds) clock!.Stop();
        });
        Loaded += (_, _) => clock.Start();
        Unloaded += (_, _) => clock.Stop();
        SizeChanged += (_, _) => Draw();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));

    private void Draw()
    {
        using var on = scene.RenderOpen();
        if (ActualWidth < 1 || ActualHeight < 1) return;
        Paint(on, new Size(ActualWidth, ActualHeight), Math.Min(1, time / Seconds));
    }

    // T: from 0 to 1.
    internal void Paint(DrawingContext on, Size size, double t)
    {
        var unit = Math.Max(size.Width / Wide, size.Height / Tall);
        // What is in the middle has to fit in a narrow window as well.
        var fit = Math.Min(1, Math.Min(size.Width / (unit * 760), size.Height / (unit * 560)));
        on.PushTransform(new TranslateTransform(size.Width / 2, size.Height / 2));
        on.PushTransform(new ScaleTransform(unit, unit));
        switch (platform)
        {
            case "arranque-ball": Capture(on, t, fit); break;
            case "arranque-confeti": Party(on, t, fit); break;
            case "arranque-combate": Battle(on, t, fit); break;
            case "arranque-evolucion": Evolve(on, t, fit); break;
            case "arranque-salto": Warp(on, t, fit); break;
            case "arranque-telon": Curtain(on, t, fit); break;
            case "arranque-bloques": Blocks(on, t, fit); break;
            case "arranque-ola": Wave(on, t, fit); break;
            case "arranque-rayo": Thunder(on, t, fit); break;
            case "gb": Pixels(on, t, fit); break;
            case "gbc": Colours(on, t, fit); break;
            case "gba": Orbs(on, t, fit); break;
            case "ds": Screens(on, t, fit); break;
            case "dsi": Shutter(on, t, fit); break;
            case "3ds": Depth(on, t, fit); break;
            case "wii": Tiles(on, t, fit); break;
            case "wii-u": Touch(on, t, fit); break;
            case "pc": Desktop(on, t, fit); break;
            case "switch": Sides(on, t, fit, magnets: false); break;
            default: Sides(on, t, fit, magnets: true); break;
        }
        on.Pop();
        on.Pop();
    }

    // Part of the way from one moment to another, soft at both ends.
    internal static double Part(double t, double from, double to)
    {
        var x = Math.Clamp((t - from) / (to - from), 0, 1);
        return x * x * (3 - 2 * x);
    }

    internal static double Out(double t, double from, double to) => 1 - Math.Pow(1 - Math.Clamp((t - from) / (to - from), 0, 1), 3);

    // Goes a little too far and comes back.
    internal static double Over(double t, double from, double to)
    {
        var x = Math.Clamp((t - from) / (to - from), 0, 1) - 1;
        return 1 + 2.4 * x * x * x + 1.4 * x * x;
    }

    internal static double Between(double from, double to, double part) => from + (to - from) * part;

    internal static Color Mix(Color one, Color other, double part) =>
        Color.FromRgb((byte)Between(one.R, other.R, part), (byte)Between(one.G, other.G, part), (byte)Between(one.B, other.B, part));

    internal static SolidColorBrush Ink(Color color, double alpha = 1)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(alpha, 0, 1) * 255), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    internal static Pen Line(Color color, double alpha, double size)
    {
        var pen = new Pen(Ink(color, alpha), size);
        pen.Freeze();
        return pen;
    }

    private static void Ground(DrawingContext on, Color middle, Color edge)
    {
        var brush = new RadialGradientBrush(middle, edge) { RadiusX = 0.62, RadiusY = 0.75 };
        brush.Freeze();
        on.DrawRectangle(brush, null, new Rect(-Wide / 2 - 2, -Tall / 2 - 2, Wide + 4, Tall + 4));
    }

    internal static void Glow(DrawingContext on, Point at, double size, Color color, double alpha)
    {
        if (alpha <= 0.004 || size <= 0) return;
        var brush = new RadialGradientBrush(Color.FromArgb((byte)(Math.Min(1, alpha) * 255), color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B));
        brush.Freeze();
        on.DrawEllipse(brush, null, at, size, size);
    }

    // The console, as big as Size across its longest side.
    private void Console(DrawingContext on, Brush brush, double size, double x = 0, double y = 0, double alpha = 1)
    {
        if (alpha <= 0.004 || size <= 1) return;
        var bounds = shape.Bounds;
        var scale = size / Math.Max(bounds.Width, bounds.Height);
        on.PushOpacity(Math.Min(1, alpha));
        on.PushTransform(new MatrixTransform(scale, 0, 0, scale, x - (bounds.X + bounds.Width / 2) * scale, y - (bounds.Y + bounds.Height / 2) * scale));
        on.DrawGeometry(brush, null, shape);
        on.Pop();
        on.Pop();
    }

    // A Poké Ball that opens: Open goes from 0 to 1.
    internal static void Ball(DrawingContext on, double x, double y, double radius, double turn = 0, double alpha = 1, double open = 0, Color? top = null)
    {
        if (alpha <= 0.004 || radius <= 0.5) return;
        Color red = top ?? Color.FromRgb(0xE6, 0x3E, 0x45), dark = Color.FromRgb(0x22, 0x23, 0x2E);
        on.PushOpacity(Math.Min(1, alpha));
        on.PushTransform(new TranslateTransform(x, y));
        on.PushTransform(new RotateTransform(turn));
        foreach (var side in new[] { -1, 1 })
        {
            var half = new StreamGeometry();
            using (var line = half.Open())
            {
                line.BeginFigure(new(-radius, 0), true, true);
                line.ArcTo(new(radius, 0), new(radius, radius), 0, false, side < 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
            }
            half.Freeze();
            on.PushTransform(new TranslateTransform(0, side * open * radius * 1.1));
            on.DrawGeometry(Ink(side < 0 ? red : Color.FromRgb(0xF4, 0xF4, 0xF8)), Line(dark, 1, radius * 0.09), half);
            if (side < 0) on.DrawEllipse(Ink(White, 0.35), null, new(-radius * 0.4, -radius * 0.55), radius * 0.2, radius * 0.13);
            on.DrawRectangle(Ink(dark), null, new Rect(-radius, -radius * 0.07, radius * 2, radius * 0.14));
            on.Pop();
        }
        if (open < 0.02)
        {
            on.DrawEllipse(Ink(dark), null, default, radius * 0.3, radius * 0.3);
            on.DrawEllipse(Ink(White), null, default, radius * 0.18, radius * 0.18);
        }
        on.Pop();
        on.Pop();
        on.Pop();
    }

    // The same noise always for the same numbers: between 0 and 1.
    internal static double Chance(int one, int other)
    {
        var x = Math.Sin(one * 127.1 + other * 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    // Won in a capsule: a ball falls, shakes and lets the console out.
    private void Capture(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x2B, 0x3A, 0x66), accent, 0.15), Color.FromRgb(0x0D, 0x11, 0x24));
        var fall = Math.Clamp(t / 0.26, 0, 1);
        double y = Between(-640, 60, fall * fall), open = Out(t, 0.62, 0.74), swing = 0;
        if (t is > 0.26 and < 0.4) y -= Math.Sin((t - 0.26) / 0.14 * Math.PI) * 90;
        for (var i = 0; i < 2; i++) if (t > 0.42 + i * 0.1 && t < 0.51 + i * 0.1) swing = Math.Sin((t - 0.42 - i * 0.1) / 0.09 * Math.Tau) * 24;
        on.DrawEllipse(Ink(Black, 0.35 * fall * (1 - open)), null, new(0, 205 * fit), 150 * fit * fall, 22 * fit * fall);
        Glow(on, new(0, 40), 760 * Out(t, 0.62, 0.85), White, 0.95 * Part(t, 0.62, 0.68) * (1 - Part(t, 0.72, 0.98)));
        Ball(on, swing * 2.4 * fit, y * fit, 140 * fit, swing + (1 - fall) * 260, 1 - Part(t, 0.68, 0.8), open);
        for (var i = 0; i < 10 && open > 0; i++)
        {
            double angle = i * Math.PI / 5, far = 150 + open * 330;
            on.DrawEllipse(Ink(Mix(accent, White, 0.5), 1 - Part(t, 0.7, 0.95)), null, new(Math.Cos(angle) * far, Math.Sin(angle) * far * 0.75), 13 * (1 - open * 0.5), 13 * (1 - open * 0.5));
        }
        Console(on, Ink(Mix(White, accent, Part(t, 0.76, 0.95))), Big * fit * Between(0.1, 1, Over(t, 0.64, 0.9)), alpha: Part(t, 0.64, 0.7));
    }

    // Won in a capsule: confetti from both corners.
    private void Party(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(accent, Black, 0.55), Mix(accent, Black, 0.86));
        Console(on, Ink(Mix(accent, Black, 0.6), 0.7), Big * fit * Over(t, 0.08, 0.4), 9, 13);
        Console(on, Ink(accent), Big * fit * Over(t, 0.08, 0.4));
        for (var i = 0; i < 130; i++)
        {
            var side = i % 2 == 0 ? -1 : 1;
            var gone = t - 0.06 - Chance(i, 1) * 0.12;
            if (gone <= 0) continue;
            double push = 900 + Chance(i, 2) * 1300, angle = 0.75 + Chance(i, 3) * 0.6;
            double x = side * (820 - Math.Cos(angle) * push * gone * 1.25), y = 470 - Math.Sin(angle) * push * gone * 1.7 + 1350 * gone * gone;
            on.PushTransform(new TranslateTransform(x, y));
            on.PushTransform(new RotateTransform(Chance(i, 4) * 360 + gone * 700 * side));
            on.DrawRectangle(Ink(Paints[i % 6]), null, new Rect(-9, -15 * Math.Abs(Math.Cos(gone * 16 + i)), 18, 30 * Math.Abs(Math.Cos(gone * 16 + i))));
            on.Pop();
            on.Pop();
        }
    }

    // Won in a capsule: the stripes of a wild battle.
    private void Battle(DrawingContext on, double t, double fit)
    {
        Ground(on, Color.FromRgb(0x9B, 0xD9, 0xA0), Color.FromRgb(0x3E, 0x8E, 0x86));
        for (var i = 0; i < 9; i++) on.DrawRectangle(Ink(White, 0.1), null, new Rect(-Wide / 2, -Tall / 2 + i * 100, Wide, 46));
        var enter = Out(t, 0.42, 0.72);
        on.DrawEllipse(Ink(Color.FromRgb(0x2E, 0x6B, 0x5E), 0.55), null, new(Between(-1100, 0, enter), 190 * fit), 330 * fit, 62 * fit);
        var lit = Part(t, 0.74, 0.84);
        Console(on, Ink(Mix(Color.FromRgb(0x14, 0x20, 0x24), Mix(accent, Black, 0.25), lit)), Big * fit * (1 + 0.07 * Math.Sin(Part(t, 0.76, 0.96) * Math.PI)), Between(1100, 0, enter), 0);
        // Before, the screen blinks and is cut in stripes.
        var blink = t < 0.2 ? Math.Abs(Math.Sin(t / 0.2 * Math.Tau)) : 0;
        var cover = Part(t, 0.16, 0.36);
        var open = Part(t, 0.4, 0.6);
        var dark = Color.FromRgb(0x0B, 0x0C, 0x14);
        if (t < 0.2) on.DrawRectangle(Ink(Mix(dark, White, blink)), null, new Rect(-Wide / 2 - 2, -Tall / 2 - 2, Wide + 4, Tall + 4));
        const double tall = 75;
        for (var i = 0; i < 12; i++)
        {
            var side = i % 2 == 0 ? -1 : 1;
            var x = open > 0 ? side * open * Wide * 1.05 : t < 0.2 ? 0 : side * (1 - cover) * Wide * 0.4;
            on.DrawRectangle(Ink(dark, t < 0.16 ? 0 : 1), null, new Rect(-Wide / 2 - 4 + x, -Tall / 2 + i * tall - 1, Wide + 8, tall + 2));
        }
    }

    // Won in a capsule: a ball that wants to be the console, faster each time.
    private void Evolve(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x2B, 0x2F, 0x6B), accent, 0.12), Color.FromRgb(0x07, 0x08, 0x18));
        for (var i = 0; i < 44; i++)
        {
            double speed = 0.6 + Chance(i, 1), y = 470 - (Chance(i, 2) + t * speed) % 1 * 960, x = (Chance(i, 3) - 0.5) * 900;
            Glow(on, new(x, y), 9 + Chance(i, 4) * 15, Mix(accent, White, 0.6), 0.85 * Part(t, 0, 0.12));
        }
        var done = Part(t, 0.72, 0.8);
        var turn = Math.Pow(Math.Clamp(t / 0.72, 0, 1), 2.1) * Math.Tau * 4.25;
        var other = t >= 0.72 ? 1 : (1 - Math.Cos(turn)) / 2;
        Glow(on, default, 420 * fit * (0.8 + 0.2 * Math.Sin(turn)), White, 0.4 * (1 - done));
        on.DrawEllipse(Ink(White), null, default, 125 * fit * (1 - other), 125 * fit * (1 - other));
        Console(on, Ink(Mix(White, accent, Part(t, 0.8, 0.95))), Big * fit * other);
        var flash = Part(t, 0.68, 0.74) * (1 - Part(t, 0.76, 0.94));
        if (flash > 0) on.DrawRectangle(Ink(White, flash * 0.8), null, new Rect(-Wide / 2 - 2, -Tall / 2 - 2, Wide + 4, Tall + 4));
        for (var i = 0; i < 12 && t > 0.76; i++)
        {
            double far = Out(t, 0.76, 1) * 520 + 90, angle = i * Math.PI / 6;
            on.DrawEllipse(Ink(Mix(accent, White, 0.6), 1 - Part(t, 0.82, 1)), null, new(Math.Cos(angle) * far, Math.Sin(angle) * far * 0.7), 11, 11);
        }
    }

    // Won in a capsule: the stars become lines, and at the end of the jump the console is there.
    private void Warp(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x14, 0x18, 0x40), accent, 0.1), Color.FromRgb(0x03, 0x04, 0x0C));
        var jump = Math.Pow(Part(t, 0.05, 0.62), 2);
        var gone = 1 - Part(t, 0.62, 0.74);
        for (var i = 0; i < 170 && gone > 0; i++)
        {
            double angle = Chance(i, 1) * Math.Tau, near = 60 + (Chance(i, 2) + t * (0.15 + jump * 1.6)) % 1 * 1000, tail = 5 + jump * near * 0.75;
            var way = new Vector(Math.Cos(angle), Math.Sin(angle));
            on.DrawLine(Line(Mix(White, i % 3 == 0 ? accent : Color.FromRgb(0x8F, 0xC9, 0xFF), 0.55), gone * Math.Min(1, near / 330), 2 + near / 210), (Point)(way * near), (Point)(way * (near + tail)));
        }
        Glow(on, default, 1000 * Part(t, 0.4, 0.66), Mix(White, accent, 0.15), Part(t, 0.45, 0.64) * (1 - Part(t, 0.66, 0.95)));
        var ring = Out(t, 0.64, 1);
        if (ring > 0) on.DrawEllipse(null, Line(Mix(accent, White, 0.4), (1 - ring) * 0.9, 16 * (1 - ring) + 1), default, ring * 900, ring * 560);
        Console(on, Ink(accent), Big * fit * Between(0.25, 1, Out(t, 0.62, 0.86)), alpha: Part(t, 0.62, 0.7));
    }

    // Won in a capsule: the curtain of a theatre opens, and a light looks for the console.
    private void Curtain(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(accent, Black, 0.6), Mix(accent, Black, 0.9));
        on.DrawRectangle(Ink(Color.FromRgb(0x6B, 0x42, 0x28)), null, new Rect(-Wide / 2 - 2, 260, Wide + 4, 200));
        var lit = Part(t, 0.3, 0.55);
        var beam = new StreamGeometry();
        using (var line = beam.Open())
        {
            line.BeginFigure(new(-40, -Tall / 2 - 10), true, true);
            line.PolyLineTo([new(40, -Tall / 2 - 10), new(330 * fit, 300), new(-330 * fit, 300)], false, false);
        }
        beam.Freeze();
        on.DrawGeometry(Ink(Color.FromRgb(0xFF, 0xF2, 0xC4), 0.2 * lit), null, beam);
        on.DrawEllipse(Ink(Color.FromRgb(0xFF, 0xF2, 0xC4), 0.4 * lit), null, new(0, 300), 330 * fit, 44 * fit);
        Console(on, Ink(Mix(Black, accent, 0.35 + 0.65 * lit)), Big * fit * Between(0.85, 1, Over(t, 0.45, 0.8)), 0, 30 * fit);
        var open = Part(t, 0.12, 0.66);
        foreach (var side in new[] { -1, 1 })
            for (var fold = 0; fold < 7; fold++)
            {
                // The folds are pressed together at the sides.
                double wide = 122 * (1 - open * 0.72), x = side * (Wide / 2 + 4 - (fold + 0.5) * wide), sway = Math.Sin(t * 9 + fold * 0.8) * 10 * (1 - open);
                on.DrawRectangle(CoverRing.Fade(0, Color.FromRgb(0x7E, 0x12, 0x26), Color.FromRgb(0xD2, 0x2E, 0x45), Color.FromRgb(0x8E, 0x16, 0x2B)), null, new Rect(x - wide / 2 - 1 + sway * 0.3, -Tall / 2 - 4, wide + 2, Tall + 8));
                on.DrawEllipse(Ink(Color.FromRgb(0xF0, 0xC0, 0x4E)), null, new(x + sway * 0.3, Tall / 2 - 14), wide / 2, 12);
            }
        for (var i = 0; i < 10; i++) on.DrawEllipse(Ink(Color.FromRgb(0xB9, 0x22, 0x3A)), Line(Color.FromRgb(0xF0, 0xC0, 0x4E), 1, 7), new((i - 4.5) * 170, -Tall / 2 - 6), 90, 84);
    }

    // Won in a capsule: blocks of colours fall, fill the screen and go away leaving the console.
    private void Blocks(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x1B, 0x20, 0x3A), accent, 0.12), Color.FromRgb(0x0A, 0x0C, 0x18));
        var gone = Part(t, 0.56, 0.86);
        Console(on, Ink(accent), Big * fit * Between(0.7, 1, Over(t, 0.56, 0.86)), alpha: Part(t, 0.54, 0.6));
        const double size = 100;
        for (var x = 0; x < 16; x++)
            for (var y = 0; y < 9; y++)
            {
                double late = (8 - y) * 0.032 + Chance(x, 3) * 0.09, fall = Math.Clamp((t - late) / 0.16, 0, 1);
                if (fall <= 0) continue;
                // Those of the middle go first.
                double leave = Math.Clamp(gone * 2.1 - Math.Sqrt(Math.Pow(x - 7.5, 2) + Math.Pow(y - 4, 2)) * 0.12, 0, 1);
                if (leave >= 1) continue;
                double half = size / 2 * (1 - leave), left = -Wide / 2 + (x + 0.5) * size, top = Between(-Tall / 2 - size, -Tall / 2 + (y + 0.5) * size, fall * fall);
                var color = Paints[(int)(Chance(x / 2, y / 2 + 9) * Paints.Length)];
                on.PushTransform(new RotateTransform(leave * 90, left, top));
                on.DrawRectangle(Ink(Mix(color, Black, 0.35)), null, new Rect(left - half, top - half, half * 2, half * 2));
                on.DrawRectangle(Ink(Mix(color, White, 0.4)), null, new Rect(left - half, top - half, half * 1.86, half * 1.86));
                on.DrawRectangle(Ink(color), null, new Rect(left - half * 0.84, top - half * 0.84, half * 1.68, half * 1.68));
                on.Pop();
            }
    }

    // Won in a capsule: a wave covers everything and leaves the console floating.
    private void Wave(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x9F, 0xE3, 0xFF), accent, 0.12), Color.FromRgb(0x3F, 0x8F, 0xD0));
        double rise = Out(t, 0, 0.42), low = Part(t, 0.5, 0.8), sea = Between(Between(620, -640, rise), 150, low);
        Console(on, Ink(Mix(accent, Black, 0.1)), Big * fit * Between(0.8, 1, Out(t, 0.5, 0.8)), 0, Between(120, -36, Over(t, 0.5, 0.88)) * fit + Math.Sin(t * 14) * 6, Part(t, 0.4, 0.46));
        foreach (var (row, color, alpha) in new[] { (0, Color.FromRgb(0x2E, 0x7F, 0xD0), 0.95), (1, Color.FromRgb(0x2F, 0xA0, 0xDE), 0.9), (2, Color.FromRgb(0x5C, 0xC8, 0xEE), 0.88) })
        {
            var water = new StreamGeometry();
            using (var line = water.Open())
            {
                line.BeginFigure(new(-Wide / 2 - 10, Tall / 2 + 10), true, true);
                for (var x = -Wide / 2 - 10; x <= Wide / 2 + 10; x += 20) line.LineTo(new(x, sea + row * 62 + Math.Sin(x / 150 + t * 9 + row * 1.9) * (34 - row * 7) + Math.Sin(x / 61 - t * 6) * 8), true, true);
                line.LineTo(new(Wide / 2 + 10, Tall / 2 + 10), false, false);
            }
            water.Freeze();
            on.DrawGeometry(Ink(color, alpha), Line(White, 0.85, 9 - row * 2), water);
        }
        for (var i = 0; i < 46; i++)
        {
            double up = (t - 0.08) * (900 + Chance(i, 3) * 700), y = 560 - up + Chance(i, 2) * 500;
            on.DrawEllipse(Ink(White, 0.2), Line(White, 0.7 * (1 - low), 3), new((Chance(i, 1) - 0.5) * Wide, y), 7 + Chance(i, 4) * 20, 7 + Chance(i, 4) * 20);
        }
    }

    // Won in a capsule: a bolt falls over the console, that keeps its charge. The sky lights only once.
    private void Thunder(DrawingContext on, double t, double fit)
    {
        const double hit = 0.44;
        Ground(on, Color.FromRgb(0x2A, 0x2C, 0x5C), Color.FromRgb(0x08, 0x09, 0x1A));
        var after = Math.Max(0, t - hit);
        for (var i = 0; i < 16; i++) Glow(on, new((Chance(i, 1) - 0.5) * 1700 + t * 90, -Tall / 2 + Chance(i, 2) * 130), 190 + Chance(i, 3) * 130, Mix(Color.FromRgb(0x5A, 0x5F, 0x9C), White, 0.4 * Math.Exp(-after * 9) * (t > hit ? 1 : 0)), 0.55);
        for (var i = 0; i < 70; i++)
        {
            double y = (Chance(i, 5) + t * (1.6 + Chance(i, 6))) % 1 * 1000 - 500, x = (Chance(i, 7) - 0.5) * 1800;
            on.DrawLine(Line(Color.FromRgb(0xA9, 0xC4, 0xFF), 0.28, 2.4), new(x, y), new(x - 10, y + 52));
        }
        Console(on, Ink(Mix(Color.FromRgb(0x15, 0x17, 0x34), accent, Part(t, hit, hit + 0.06))), Big * fit * (1 + 0.16 * Math.Exp(-after * 11) * (t > hit ? 1 : 0)), 0, 40 * fit);
        if (t <= hit) return;
        var yellow = Color.FromRgb(0xFF, 0xF0, 0x8A);
        var fade = 1 - Part(t, hit + 0.12, hit + 0.3);
        Glow(on, new(0, 40 * fit), 640, yellow, 0.7 * fade);
        Patterns.Bolt(on, new(20, -Tall / 2 - 30), 560, 2, yellow, fade);
        Patterns.Bolt(on, new(14, -Tall / 2 - 10), 500, 2, White, fade);
        for (var i = 0; i < 8; i++)
        {
            // What is left of it jumps around.
            var spark = 1 - Part(t, hit + 0.2 + Chance(i, 9) * 0.15, 0.98);
            double angle = i * Math.PI / 4 + (int)(t * 26) * 0.7, far = (190 + Chance(i, (int)(t * 26)) * 90) * fit;
            Patterns.Bolt(on, new(Math.Cos(angle) * far, 40 * fit + Math.Sin(angle) * far * 0.75), 74 * fit, angle * 180 / Math.PI - 90, yellow, spark * 0.9);
        }
    }

    // Game Boy: it falls by steps on a green screen, and lifts some pixels.
    private void Pixels(DrawingContext on, double t, double fit)
    {
        Color ink = Color.FromRgb(0x25, 0x38, 0x1E), paper = Color.FromRgb(0x9D, 0xB0, 0x55);
        Ground(on, paper, Mix(paper, ink, 0.3));
        const double pixel = 20;
        double Snap(double value) => Math.Round(value / pixel) * pixel;
        var fall = Math.Clamp(t / 0.5, 0, 1);
        var y = Snap(Between(-560, -30, Math.Pow(fall, 1.6)));
        if (t > 0.5) y -= Snap(Math.Abs(Math.Sin((t - 0.5) / 0.14 * Math.PI)) * 62 * Math.Max(0, 1 - (t - 0.5) / 0.28));
        // Its shadow, as those of that screen.
        Console(on, Ink(ink, 0.2), Big * fit, 14, y + 14);
        Console(on, Ink(ink), Big * fit, 0, y);
        if (t > 0.5)
        {
            var gone = Out(t, 0.5, 0.82);
            for (var i = 0; i < 10; i++)
            {
                var side = i % 2 == 0 ? -1 : 1;
                double x = side * (120 + gone * (90 + i * 24)) * fit, up = (170 - Math.Sin(gone * Math.PI) * (50 + i * 13)) * fit;
                on.DrawRectangle(Ink(ink, 0.9 * (1 - Part(t, 0.72, 0.86))), null, new Rect(Snap(x), Snap(up), pixel - 2, pixel - 2));
            }
        }
        var lit = (int)(Part(t, 0.35, 0.92) * 13);
        for (var i = 0; i < 13; i++) on.DrawRectangle(Ink(ink, i < lit ? 0.95 : 0.16), null, new Rect((i - 6.5) * 26, 250 * fit, 22, 16));
        // The gaps between the points of the screen.
        var gap = Line(paper, 0.32, 1.6);
        for (var x = -Wide / 2; x <= Wide / 2; x += pixel) on.DrawLine(gap, new(x, -Tall / 2), new(x, Tall / 2));
        for (var row = -Tall / 2; row <= Tall / 2; row += pixel) on.DrawLine(gap, new(-Wide / 2, row), new(Wide / 2, row));
    }

    private static readonly Color[] Paints = [Color.FromRgb(0xFF, 0x5B, 0x6E), Color.FromRgb(0xFF, 0xB3, 0x3F), Color.FromRgb(0xF7, 0xE8, 0x5C), Color.FromRgb(0x5F, 0xDC, 0x7C), Color.FromRgb(0x4F, 0xB4, 0xFF), Color.FromRgb(0xB0, 0x7B, 0xFF)];

    // Game Boy Color: drops of paint hop in and mix in the middle.
    private void Colours(DrawingContext on, double t, double fit)
    {
        Ground(on, Color.FromRgb(0x2A, 0x22, 0x4C), Color.FromRgb(0x10, 0x0D, 0x22));
        var together = Part(t, 0.5, 0.68);
        for (var i = 0; i < Paints.Length; i++)
        {
            var start = i * 0.045;
            var way = Out(t, start, start + 0.34);
            double home = (i - 2.5) * 118 * fit, hop = Math.Abs(Math.Sin(way * Math.PI * 2)) * 150 * (1 - way);
            double x = Between(Between(-1000, home, way), 0, together), y = -hop;
            var size = Between(46, 92, together) * fit;
            for (var tail = 3; tail > 0; tail--) on.DrawEllipse(Ink(Paints[i], 0.12 * (1 - way)), null, new(x - tail * 52, y * 0.9), size * (1 - tail * 0.15), size * (1 - tail * 0.15));
            on.DrawEllipse(Ink(Paints[i], 1 - Part(t, 0.64, 0.74)), null, new(x, y), size, size);
        }
        if (t <= 0.62) return;
        var burst = Out(t, 0.62, 1);
        for (var i = 0; i < 18; i++)
        {
            var angle = i * Math.PI / 9;
            on.DrawEllipse(Ink(Paints[i % 6], 0.9 * (1 - burst)), null, new(Math.Cos(angle) * burst * 520, Math.Sin(angle) * burst * 400), 15 * (1 - burst * 0.5), 15 * (1 - burst * 0.5));
        }
        // The colours go across it, and leave it with its own.
        var slide = Part(t, 0.62, 1);
        var brush = new LinearGradientBrush { StartPoint = new(-1.4 + slide * 1.4, 0), EndPoint = new(slide * 1.4 + 0.02, 0.35) };
        for (var i = 0; i < Paints.Length; i++) brush.GradientStops.Add(new(Mix(Paints[i], accent, slide), i / 5.0));
        brush.Freeze();
        Console(on, brush, Big * fit * Between(0.35, 1, Over(t, 0.62, 0.88)), alpha: Part(t, 0.62, 0.7));
    }

    // Game Boy Advance: lights that turn, closer each time, until they are only one.
    private void Orbs(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x1B, 0x1C, 0x48), accent, 0.12), Color.FromRgb(0x0B, 0x0B, 0x20));
        var near = Part(t, 0, 0.6);
        for (var i = 0; i < 8; i++)
            for (var tail = 5; tail >= 0; tail--)
            {
                var before = Math.Max(0, near - tail * 0.022);
                double angle = i * Math.PI / 4 + before * 5.4, far = Math.Pow(1 - before, 1.2) * 620;
                var at = new Point(Math.Cos(angle) * far, Math.Sin(angle) * far * 0.62);
                Glow(on, at, (62 - tail * 7) * fit, i % 2 == 0 ? accent : Color.FromRgb(0xFF, 0xB8, 0xF0), Part(t, 0, 0.12) * (0.85 - tail * 0.14) * (1 - Part(t, 0.6, 0.68)));
            }
        Glow(on, default, 520 * Out(t, 0.54, 0.7), White, 0.95 * Part(t, 0.5, 0.6) * (1 - Part(t, 0.62, 0.92)));
        var ring = Out(t, 0.58, 1);
        if (ring > 0) on.DrawEllipse(null, Line(accent, 0.8 * (1 - ring), 10 * (1 - ring) + 1), default, ring * 760, ring * 470);
        var size = 400 * fit * Between(0.8, 1, Out(t, 0.58, 0.85));
        Console(on, Ink(accent), size, alpha: Part(t, 0.58, 0.68));
        // A reflection goes over it.
        var at2 = Between(-0.4, 1.4, Part(t, 0.68, 0.98));
        var shine = new LinearGradientBrush { StartPoint = new(at2 - 0.22, 0), EndPoint = new(at2 + 0.22, 0.25) };
        foreach (var (color, stop) in new[] { ((byte)0, 0.0), ((byte)230, 0.5), ((byte)0, 1.0) }) shine.GradientStops.Add(new(Color.FromArgb(color, 255, 255, 255), stop));
        shine.Freeze();
        if (t > 0.66) Console(on, shine, size);
    }

    // DS: its two screens come from above and below, and somebody touches the lower one.
    private void Screens(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x2C, 0x29, 0x42), accent, 0.1), Color.FromRgb(0x12, 0x11, 0x1C));
        var close = Over(t, 0, 0.42);
        var leave = Part(t, 0.7, 0.86);
        double width = 400 * fit, height = 215 * fit, y = Math.Max(height / 2 + 9, Between(720, height / 2 + 9, close));
        on.PushOpacity(1 - leave);
        foreach (var side in new[] { -1, 1 })
        {
            var screen = new Rect(-width / 2, side * y - height / 2, width, height);
            on.DrawRoundedRectangle(Ink(Mix(accent, Black, 0.42)), null, Rect.Inflate(screen, 13, 7), 18, 18);
            on.DrawRoundedRectangle(Ink(Mix(White, accent, side < 0 ? 0.16 : 0.05)), null, screen, 8, 8);
        }
        // Lights up along the upper one.
        for (var i = 0; i < 5; i++) on.DrawRoundedRectangle(Ink(accent, Part(t, 0.4 + i * 0.03, 0.47 + i * 0.03)), null, new Rect((i - 2.5) * 62 * fit + 6, -y - 24 * fit, 50 * fit, 48 * fit), 9, 9);
        if (t > 0.44)
            for (var i = 0; i < 2; i++)
            {
                var wave = Out(t, 0.44 + i * 0.07, 0.74 + i * 0.07);
                on.DrawEllipse(null, Line(Mix(accent, Black, 0.2), (1 - wave) * 0.9, 9), new(0, y), wave * 180 * fit, wave * 98 * fit);
            }
        on.DrawEllipse(Ink(Mix(accent, Black, 0.25), Part(t, 0.38, 0.45) * (1 - Part(t, 0.55, 0.65))), null, new(0, y), 17 * fit, 17 * fit);
        on.Pop();
        Console(on, Ink(accent), Big * fit * Between(1.35, 1, Out(t, 0.68, 0.95)), alpha: leave);
    }

    // DSi: the shutter of a camera opens, and there is a flash.
    private void Shutter(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(accent, Black, 0.35), Mix(accent, Black, 0.78));
        Console(on, Ink(Mix(accent, White, 0.25)), Big * fit * Between(0.78, 1, Out(t, 0.12, 0.8)));
        var open = Part(t, 0.12, 0.6);
        if (open < 1)
        {
            const int blades = 8;
            var radius = Between(12, 1250, open * open);
            var twist = open * 1.5;
            Point Corner(int i, double far) => new(Math.Cos(twist + i * 2 * Math.PI / blades) * far, Math.Sin(twist + i * 2 * Math.PI / blades) * far);
            for (var i = 0; i < blades; i++)
            {
                // From one side of the hole outwards, up to where the next blade starts.
                Point one = Corner(i, radius), next = Corner(i + 1, radius);
                Vector before = one - Corner(i - 1, radius), along = next - one;
                before.Normalize();
                along.Normalize();
                var blade = new StreamGeometry();
                using (var line = blade.Open())
                {
                    line.BeginFigure(one, true, true);
                    line.LineTo(next, true, false);
                    line.LineTo(next + along * 3000, true, false);
                    line.LineTo(one + before * 3000, true, false);
                }
                blade.Freeze();
                on.DrawGeometry(Ink(Mix(Color.FromRgb(0x24, 0x24, 0x2B), Color.FromRgb(0x48, 0x48, 0x54), i % 2 * 0.45 + 0.12 * (i % 3))), Line(Black, 0.5, 3), blade);
            }
            on.DrawEllipse(null, Line(accent, 0.6 * (1 - open), 6), default, radius * 0.98, radius * 0.98);
        }
        var flash = Part(t, 0.56, 0.62) * (1 - Part(t, 0.62, 0.86));
        if (flash > 0) on.DrawRectangle(Ink(White, flash * 0.5), null, new Rect(-Wide / 2 - 2, -Tall / 2 - 2, Wide + 4, Tall + 4));
        // The corners of the finder.
        var seen = Part(t, 0.6, 0.72);
        if (seen <= 0) return;
        var pen = Line(White, seen * 0.85, 7);
        double x = Between(330, 270, seen) * fit, y = Between(270, 225, seen) * fit;
        foreach (var sideX in new[] { -1, 1 })
            foreach (var sideY in new[] { -1, 1 })
            {
                on.DrawLine(pen, new(sideX * x, sideY * y), new(sideX * (x - 55 * fit), sideY * y));
                on.DrawLine(pen, new(sideX * x, sideY * y), new(sideX * x, sideY * (y - 55 * fit)));
            }
    }

    // 3DS: what each eye sees comes together, over frames that are at several depths.
    private void Depth(DrawingContext on, double t, double fit)
    {
        Ground(on, Color.FromRgb(0x2B, 0x27, 0x25), Color.FromRgb(0x0C, 0x0C, 0x11));
        var way = Out(t, 0, 0.8);
        for (var i = 0; i < 7; i++)
        {
            var near = (i + 1) / 7.0;
            double size = Between(3.2, 0.62, way) * (0.35 + near * 1.05), shift = Math.Sin(t * 5.2) * 130 * near * (1 - Part(t, 0.45, 0.95));
            var frame = new Rect(-400 * size + shift, -235 * size, 800 * size, 470 * size);
            on.DrawRoundedRectangle(null, Line(Mix(accent, White, near * 0.3), 0.1 + near * 0.3 * way, 2 + near * 5), frame, 26 * size, 26 * size);
        }
        var apart = 230 * (1 - Over(t, 0.08, 0.66)) * fit;
        var alone = Part(t, 0.6, 0.74);
        var size3 = Big * fit * Between(1.5, 1, Out(t, 0, 0.7));
        Console(on, Ink(Color.FromRgb(0xFF, 0x3B, 0x4A)), size3, -apart, 0, 0.72 * Part(t, 0, 0.12) * (1 - alone));
        Console(on, Ink(Color.FromRgb(0x2F, 0xE3, 0xF2)), size3, apart, 0, 0.62 * Part(t, 0, 0.12) * (1 - alone));
        Console(on, Ink(Mix(accent, Black, 0.6)), size3, 9 * alone, 11 * alone, alone * 0.8);
        Console(on, Ink(accent), size3, alpha: alone);
    }

    // Wii: a wall of channels, and the one of the middle comes closer.
    private void Tiles(DrawingContext on, double t, double fit)
    {
        Ground(on, Color.FromRgb(0x2C, 0x4A, 0x55), Color.FromRgb(0x10, 0x1F, 0x26));
        var close = Part(t, 0.48, 0.82);
        const double width = 268, height = 176, gap = 26;
        for (var pass = 0; pass < 2; pass++)
            for (var column = -3; column <= 3; column++)
                for (var row = -2; row <= 2; row++)
                {
                    var middle = column == 0 && row == 0;
                    // The one of the middle, over the others.
                    if (middle != (pass == 1)) continue;
                    var late = Math.Sqrt(column * column + row * row * 1.4) * 0.055;
                    var born = Over(t, late, late + 0.26);
                    if (born <= 0) continue;
                    var size = born * (middle ? Between(1, 7, close) : Between(1, 1.7, close));
                    double far = middle ? 0 : Between(1, 2.1, close), x = column * (width + gap) * far, y = row * (height + gap) * far;
                    var tile = new Rect(x - width * size / 2, y - height * size / 2, width * size, height * size);
                    var color = middle ? Mix(Mix(White, accent, 0.35), Mix(accent, Color.FromRgb(0x10, 0x1F, 0x26), 0.72), close) : Mix(White, accent, 0.12 + 0.07 * ((column + row * 3 + 9) % 4));
                    on.DrawRoundedRectangle(Ink(color, middle ? 1 : 0.85 * (1 - close)), Line(accent, middle ? 1 - close : 0.5 * (1 - close), middle ? 7 : 3), tile, 30 * Math.Min(size, 2), 30 * Math.Min(size, 2));
                }
        Console(on, Ink(Mix(Mix(accent, Black, 0.45), accent, close)), Between(108, Big * fit, Part(t, 0.46, 0.86)) * Over(t, 0, 0.26));
    }

    // Wii U: a finger touches the screen, and the wave lights everything it reaches.
    private void Touch(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x12, 0x33, 0x2C), accent, 0.1), Color.FromRgb(0x08, 0x15, 0x14));
        var wave = Out(t, 0.12, 0.95) * 1050;
        for (var x = -11; x <= 11; x++)
            for (var y = -6; y <= 6; y++)
            {
                double far = Math.Sqrt(x * x + y * y) * 72, late = wave - far;
                var lit = late < 0 ? 0 : Math.Exp(-late / 210);
                var size = 6 + lit * 17;
                if (far > 120) on.DrawEllipse(Ink(Mix(accent, White, lit * 0.6), 0.12 + lit * 0.8), null, new(x * 72, y * 72), size, size);
            }
        for (var i = 0; i < 3; i++)
        {
            var ring = Out(t, 0.12 + i * 0.1, 0.72 + i * 0.1);
            if (ring > 0) on.DrawRoundedRectangle(null, Line(accent, (1 - ring) * 0.9, 12 * (1 - ring) + 1), new Rect(-ring * 760, -ring * 450, ring * 1520, ring * 900), 90 * ring + 20, 90 * ring + 20);
        }
        // The finger.
        var press = Between(1.9, 1, Part(t, 0, 0.13));
        on.DrawEllipse(Ink(White, 0.9 * Part(t, 0, 0.08) * (1 - Part(t, 0.2, 0.36))), null, default, 30 * press, 30 * press);
        Console(on, Ink(accent), 400 * fit * Between(0.2, 1, Over(t, 0.24, 0.62)), alpha: Part(t, 0.24, 0.36));
    }

    // PC: windows open one over another, and the last one is the game.
    private void Desktop(DrawingContext on, double t, double fit)
    {
        Ground(on, Mix(Color.FromRgb(0x1C, 0x22, 0x34), accent, 0.08), Color.FromRgb(0x0A, 0x0C, 0x14));
        for (var i = 0; i < 6; i++)
        {
            var last = i == 5;
            double open = Over(t, 0.05 + i * 0.075, 0.26 + i * 0.075), seen = Part(t, 0.05 + i * 0.075, 0.13 + i * 0.075) * (last ? 1 : 1 - Part(t, 0.5, 0.66) * 0.75);
            if (seen <= 0) continue;
            double width = (last ? 640 : 400) * fit * open, height = (last ? 420 : 250) * fit * open, bar = 34 * fit * open;
            double x = last ? 0 : (i % 2 == 0 ? -1 : 1) * (250 + i * 22) * fit, y = last ? 0 : (-170 + i * 82) * fit;
            on.PushOpacity(seen);
            on.DrawRoundedRectangle(Ink(Color.FromRgb(0x12, 0x15, 0x22)), Line(accent, last ? 0.9 : 0.4, last ? 4 : 2), new Rect(x - width / 2, y - height / 2, width, height), 12, 12);
            on.DrawRoundedRectangle(Ink(accent, last ? 0.85 : 0.35), null, new Rect(x - width / 2, y - height / 2, width, bar), 12, 12);
            for (var dot = 0; dot < 3; dot++) on.DrawEllipse(Ink(Color.FromRgb(0x12, 0x15, 0x22), 0.8), null, new(x + width / 2 - (20 + dot * 24) * fit * open, y - height / 2 + bar / 2), 6 * fit * open, 6 * fit * open);
            on.Pop();
        }
        Glow(on, new(0, 20 * fit), 330 * fit, accent, 0.35 * Part(t, 0.55, 0.75));
        Console(on, Ink(accent), 250 * fit * Between(0.3, 1, Over(t, 0.52, 0.78)), 0, 17 * fit, Part(t, 0.52, 0.62));
    }

    // Switch: the two sides slide along the screen until they fit. In the second one they are pulled from afar.
    private void Sides(DrawingContext on, double t, double fit, bool magnets)
    {
        var other = magnets ? Color.FromRgb(0x6F, 0xD3, 0xFF) : Color.FromRgb(0x57, 0xC9, 0xE8);
        Ground(on, Mix(Color.FromRgb(0x26, 0x24, 0x30), accent, 0.1), Color.FromRgb(0x0D, 0x0D, 0x13));
        const double hit = 0.46;
        double width = 440 * fit, height = 262 * fit, side = 98 * fit;
        var gone = Math.Max(0, t - hit);
        // Everything shakes when they arrive.
        var shake = t < hit ? 0 : Math.Exp(-gone * 13) * Math.Sin(gone * 62) * (magnets ? 7 : 15) * fit;
        var leave = Part(t, 0.74, 0.88);
        on.PushOpacity(1 - leave);
        on.PushTransform(new TranslateTransform(magnets ? 0 : shake * 0.3, magnets ? 0 : shake));
        var seen = Out(t, 0, 0.25);
        on.DrawRoundedRectangle(Ink(Color.FromRgb(0x17, 0x18, 0x20), seen), Line(Color.FromRgb(0x5B, 0x5E, 0x6E), seen, 5), new Rect(-width / 2, -height / 2, width, height), 9, 9);
        on.DrawRoundedRectangle(Ink(Mix(Color.FromRgb(0x2A, 0x2C, 0x3A), White, Part(t, hit, hit + 0.06) * (1 - Part(t, hit + 0.06, 0.8)) * 0.75), seen), null, new Rect(-width / 2 + 22, -height / 2 + 20, width - 44, height - 40), 4, 4);
        var way = Math.Clamp(t / hit, 0, 1);
        foreach (var at in new[] { -1, 1 })
        {
            double x = at * (width + side) / 2, y = 0;
            if (magnets) x += at * 620 * (1 - Math.Pow(way, 2.4));
            else y = at * 640 * (1 - Math.Pow(way, 0.75));
            on.PushTransform(new TranslateTransform(x + (magnets ? at * Math.Abs(shake) : 0), y));
            // Round on the outside only.
            double left = -side / 2, right = side / 2, top = -height / 2 - 3, low = height / 2 + 3, round = 44 * fit;
            var piece = new StreamGeometry();
            using (var line = piece.Open())
            {
                line.BeginFigure(new(-at * side / 2, top), true, true);
                line.LineTo(new(at * (side / 2 - round), top), true, true);
                line.ArcTo(new(at * side / 2, top + round), new(round, round), 0, false, at > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
                line.LineTo(new(at * side / 2, low - round), true, true);
                line.ArcTo(new(at * (side / 2 - round), low), new(round, round), 0, false, at > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
                line.LineTo(new(-at * side / 2, low), true, true);
            }
            piece.Freeze();
            var color = at < 0 ? accent : other;
            on.DrawGeometry(Ink(magnets ? Color.FromRgb(0x30, 0x31, 0x3B) : color), magnets ? Line(color, 0.95, 5) : null, piece);
            var dark = magnets ? color : Mix(color, Black, 0.62);
            on.DrawEllipse(Ink(dark), null, new(0, at * height * 0.17 - 4), 24 * fit, 24 * fit);
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) }) on.DrawEllipse(Ink(dark), null, new(dx * 19 * fit, -at * height * 0.17 + dy * 19 * fit), 8 * fit, 8 * fit);
            on.Pop();
            if (magnets) Glow(on, new(at * width / 2, 0), 270 * fit, color, 0.8 * Part(t, 0.3, hit) * (1 - Part(t, hit + 0.04, 0.8)));
            else if (gone > 0)
                for (var i = 0; i < 5; i++)
                {
                    double far = Out(t, hit, 0.74), angle = (i - 2) * 0.42;
                    var from = new Point(at * (width / 2 + side + 24 + far * 70), (i - 2) * 44 * fit);
                    on.DrawLine(Line(White, (1 - far) * 0.9, 6), from, from + new Vector(at * Math.Cos(angle), Math.Sin(angle)) * 60 * (1 - far));
                }
        }
        on.Pop();
        on.Pop();
        if (magnets && gone > 0)
        {
            var ring = Out(t, hit, 0.98);
            on.DrawEllipse(null, Line(Mix(accent, White, 0.4), (1 - ring) * 0.8, 14 * (1 - ring) + 1), default, 200 + ring * 800, 130 + ring * 500);
        }
        Console(on, Ink(accent), 430 * fit * Between(1.45, 1, Out(t, 0.72, 0.96)), alpha: leave);
    }
}
