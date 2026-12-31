using System.Windows;
using System.Windows.Media;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// A backdrop won in a capsule, that moves slowly behind everything. It only spends anything while Live.
internal sealed class LivingBackdrop : FrameworkElement
{
    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private string? look;
    private bool live;
    // It does not start empty: as if it had been going for a while.
    private double time = 40;

    public LivingBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        AddVisualChild(scene);
        clock = new FrameClock(30, 12, gone => { time += gone; Draw(); });
        SizeChanged += (_, _) => Draw();
        Unloaded += (_, _) => clock.Stop();
        Loaded += (_, _) => Move();
    }

    public string? Look
    {
        get => look;
        set { if (look != value) { look = value; Draw(); Move(); } }
    }

    public bool Live
    {
        get => live;
        set { live = value; Move(); }
    }

    // Smaller things for a small sample.
    public double Unit { get; set; } = 1;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));

    private void Move()
    {
        if (live && look is not null && IsLoaded && Motion.Enabled) clock.Start();
        else clock.Stop();
    }

    private void Draw()
    {
        using var on = scene.RenderOpen();
        if (look is null || ActualWidth < 1 || ActualHeight < 1) return;
        on.PushTransform(new ScaleTransform(Unit, Unit));
        Paint(on, look, ActualWidth / Unit, ActualHeight / Unit, time);
        on.Pop();
    }

    // How far something has gone from one side to the other, entering again when it leaves.
    private static double Round(double start, double gone, double size, double margin)
    {
        var whole = size + margin * 2;
        var at = (start * whole + gone) % whole;
        return (at < 0 ? at + whole : at) - margin;
    }

    private static Color Rgb(uint color) => Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);

    private static void Paint(DrawingContext on, string look, double wide, double tall, double t)
    {
        // As many things in a big window as in a small one, for its size.
        int Many(int count) => (int)Math.Clamp(count * wide * tall / 780000, count * 0.35, count * 2.2);
        switch (look)
        {
            case "burbujas":
                for (var i = 0; i < Many(30); i++)
                {
                    double size = 6 + Chance(i, 1) * 34, x = Chance(i, 2) * wide + Math.Sin(t * 0.7 + i) * 16, y = tall - Round(Chance(i, 3), t * (14 + Chance(i, 4) * 26), tall, 60);
                    on.DrawEllipse(Ink(Rgb(0x9FE3FF), 0.09), Line(Rgb(0xCDF1FF), 0.3, 1.4), new(x, y), size, size);
                    on.DrawEllipse(Ink(Colors.White, 0.5), null, new(x - size * 0.38, y - size * 0.42), size * 0.17, size * 0.12);
                }
                break;
            case "nieve":
                for (var i = 0; i < Many(95); i++)
                {
                    double size = 1.4 + Chance(i, 1) * 3.6;
                    on.DrawEllipse(Ink(Colors.White, 0.25 + Chance(i, 5) * 0.5), null, new(Round(Chance(i, 2), t * 7 + Math.Sin(t * 0.8 + i) * 18, wide, 20), Round(Chance(i, 3), t * (14 + size * 9), tall, 10)), size, size);
                }
                break;
            case "lluvia":
                for (var i = 0; i < Many(120); i++)
                {
                    double near = 0.4 + Chance(i, 1) * 0.6, y = Round(Chance(i, 3), t * 560 * near, tall, 40), x = Round(Chance(i, 2), -t * 95 * near, wide, 40);
                    on.DrawLine(Line(Rgb(0xA9D4FF), 0.14 + near * 0.3, 0.8 + near), new(x, y), new(x - 5 * near, y + 28 * near));
                }
                break;
            case "estrellas":
                for (var i = 0; i < Many(120); i++)
                {
                    double size = 0.8 + Chance(i, 1) * 1.9, lit = 0.25 + 0.65 * Math.Pow(Math.Sin(t * (0.3 + Chance(i, 4) * 0.8) + i), 2);
                    on.DrawEllipse(Ink(i % 7 == 0 ? Rgb(0xFFE3A6) : Colors.White, lit), null, new(Chance(i, 2) * wide, Chance(i, 3) * tall), size, size);
                }
                // A shooting one every nine seconds.
                var turn = (int)(t / 9);
                var way = t % 9 / 0.9;
                if (way < 1)
                {
                    var head = new Point(wide * (0.35 + Chance(turn, 8) * 0.6) - way * 330, tall * Chance(turn, 9) * 0.45 + way * 150);
                    on.DrawLine(Line(Colors.White, 0.85 * Math.Sin(way * Math.PI), 2), head, head + new Vector(80, -36) * Math.Min(1, way * 3));
                }
                break;
            case "hojas": Leaves(on, wide, tall, t, Many(34), [Rgb(0xE8792F), Rgb(0xD9A441), Rgb(0xB84A2B), Rgb(0xE9B44C)], 11, 0.62); break;
            case "petalos": Leaves(on, wide, tall, t, Many(42), [Rgb(0xFFB7D0), Rgb(0xFFD9E6), Rgb(0xFF94B8)], 7.5, 0.66); break;
            case "pixeles":
                for (var i = 0; i < Many(60); i++)
                {
                    double size = 6 * (1 + (int)(Chance(i, 1) * 4)), x = Math.Floor(Chance(i, 2) * wide / 6) * 6, y = Math.Floor((tall - Round(Chance(i, 3), t * (12 + Chance(i, 4) * 34), tall, 40)) / 6) * 6;
                    on.DrawRectangle(Ink(i % 3 == 0 ? Rgb(0x9BE564) : i % 3 == 1 ? Rgb(0x5BC8FF) : Rgb(0xFF7AC6), 0.16 + Chance(i, 5) * 0.3), null, new Rect(x, y, size, size));
                }
                break;
            case "bolas":
                for (var i = 0; i < Many(22); i++)
                {
                    var size = 13 + Chance(i, 1) * 22;
                    Ball(on, Round(Chance(i, 2), t * (8 + Chance(i, 5) * 16), wide, 50), Round(Chance(i, 3), t * (6 + Chance(i, 4) * 12), tall, 50), size, t * (i % 2 == 0 ? 14 : -11) + i * 40, 0.34);
                }
                break;
            case "luciernagas":
                for (var i = 0; i < Many(38); i++)
                {
                    var at = new Point(Chance(i, 2) * wide + Math.Sin(t * 0.31 + i * 2) * 70 + Math.Sin(t * 0.83 + i) * 18, Chance(i, 3) * tall + Math.Cos(t * 0.27 + i * 3) * 55);
                    var lit = Math.Pow(Math.Max(0, Math.Sin(t * (0.6 + Chance(i, 4) * 0.7) + i * 5)), 1.5);
                    Glow(on, at, 10 + Chance(i, 1) * 16, Rgb(0xD9FF7A), lit * 0.7);
                    on.DrawEllipse(Ink(Rgb(0xFBFFD6), lit), null, at, 1.9, 1.9);
                }
                break;
            case "rejilla": Grid(on, wide, tall, t); break;
            case "aurora": Aurora(on, wide, tall, t); break;
            case "galaxia": Galaxy(on, wide, tall, t, Many(230)); break;
            case "brasas":
                Glow(on, new(wide / 2, tall * 1.12), Math.Max(wide, tall) * 0.6, Rgb(0xFF6A2B), 0.2 + 0.03 * Math.Sin(t * 1.7));
                for (var i = 0; i < Many(70); i++)
                {
                    double part = (Chance(i, 3) + t * (0.03 + Chance(i, 4) * 0.06)) % 1, lit = Math.Sin(part * Math.PI) * (0.6 + 0.4 * Math.Sin(t * 5 + i));
                    var at = new Point(Chance(i, 2) * wide + Math.Sin(t * 0.8 + i) * 22 + part * 40, tall * (1.05 - part * 1.05));
                    var size = 1 + Chance(i, 1) * 2.4;
                    if (i % 4 == 0) Glow(on, at, size * 6, Rgb(0xFF8A3A), lit * 0.5);
                    on.DrawEllipse(Ink(Mix(Rgb(0xFFD27A), Rgb(0xFF5A26), part), lit), null, at, size, size);
                }
                break;
            case "confeti":
                Color[] papers = [Rgb(0xFF5B6E), Rgb(0xFFB33F), Rgb(0xF7E85C), Rgb(0x5FDC7C), Rgb(0x4FB4FF), Rgb(0xB07BFF)];
                for (var i = 0; i < Many(70); i++)
                {
                    on.PushTransform(new TranslateTransform(Round(Chance(i, 2), Math.Sin(t * 0.9 + i) * 26, wide, 20), Round(Chance(i, 3), t * (22 + Chance(i, 4) * 34), tall, 20)));
                    on.PushTransform(new RotateTransform(i * 40 + t * (30 + Chance(i, 5) * 60)));
                    var fold = Math.Abs(Math.Cos(t * (1 + Chance(i, 6)) + i));
                    on.DrawRectangle(Ink(papers[i % papers.Length], 0.55), null, new Rect(-3.4, -5.5 * fold, 6.8, 11 * fold));
                    on.Pop();
                    on.Pop();
                }
                break;
            case "corazones":
                for (var i = 0; i < Many(34); i++)
                {
                    double beat = 1 + 0.1 * Math.Sin(t * 3 + i), size = (5 + Chance(i, 1) * 13) * beat;
                    Patterns.Heart(on, new(Chance(i, 2) * wide + Math.Sin(t * 0.6 + i) * 20, tall - Round(Chance(i, 3), t * (12 + Chance(i, 4) * 22), tall, 40)), size, Math.Sin(t * 0.7 + i * 2) * 16, i % 3 == 0 ? Rgb(0xFF6F91) : i % 3 == 1 ? Rgb(0xFFA3C4) : Rgb(0xC98BFF), 0.2 + Chance(i, 5) * 0.35);
                }
                break;
            case "codigo": Code(on, wide, tall, t); break;
            case "medusas": Jellies(on, wide, tall, t, Many(9)); break;
            case "fuegos": Fireworks(on, wide, tall, t); break;
        }
    }

    // Signs of our own, of three by four points.
    private static readonly Geometry[] Signs = Enumerable.Range(0, 14).Select(sign =>
    {
        var all = new GeometryGroup();
        for (var dot = 0; dot < 12; dot++) if (Chance(sign * 13 + dot, 77) > 0.42) all.Children.Add(new RectangleGeometry(new Rect(dot % 3 * 3.4, dot / 3 * 3.4, 3, 3)));
        var flat = all.GetFlattenedPathGeometry();
        flat.Freeze();
        return (Geometry)flat;
    }).ToArray();

    private static void Code(DrawingContext on, double wide, double tall, double t)
    {
        const double line = 18;
        const int tail = 12;
        var columns = (int)Math.Clamp(wide / 30, 8, 46);
        var inks = Enumerable.Range(0, tail).Select(at => Ink(at == 0 ? Rgb(0xD9FFE4) : Rgb(0x4DF08A), at == 0 ? 0.75 : 0.5 * (1 - (double)at / tail))).ToArray();
        for (var column = 0; column < columns; column++)
        {
            var row = (int)(Round(Chance(column, 3), t * (50 + Chance(column, 4) * 90), tall, tail * line) / line);
            for (var at = 0; at < tail; at++)
            {
                var y = (row - at) * line;
                if (y < -line || y > tall) continue;
                on.PushTransform(new TranslateTransform((column + 0.3) * wide / columns, y));
                // One of them changes now and then.
                on.DrawGeometry(inks[at], null, Signs[(int)(Chance(column * 31 + row - at, (int)(t * 0.8 + Chance(column, at) * 9)) * Signs.Length)]);
                on.Pop();
            }
        }
    }

    private static void Jellies(DrawingContext on, double wide, double tall, double t, int count)
    {
        for (var i = 0; i < 26; i++) on.DrawEllipse(Ink(Rgb(0xBFF4FF), 0.12 + Chance(i, 5) * 0.2), null, new(Chance(i, 11) * wide, tall - Round(Chance(i, 12), t * (5 + Chance(i, 13) * 9), tall, 10)), 1.6, 1.6);
        Color[] colors = [Rgb(0x7FE6FF), Rgb(0xFF9BE0), Rgb(0xB59BFF)];
        for (var i = 0; i < count; i++)
        {
            // It pushes itself and lets itself go.
            double push = t * (0.9 + Chance(i, 6) * 0.5) + i * 1.7, pulse = Math.Sin(push), size = 20 + Chance(i, 1) * 30;
            var color = colors[i % 3];
            var at = new Point(Chance(i, 2) * wide + Math.Sin(t * 0.16 + i) * 60, tall - Round(Chance(i, 3), t * (9 + Chance(i, 4) * 9) - Math.Cos(push) * 7, tall, 130));
            double half = size * (1 - 0.12 * pulse), high = size * (0.95 + 0.14 * pulse);
            Glow(on, at, size * 2.3, color, 0.2);
            for (var arm = 0; arm < 5; arm++)
            {
                var hair = new StreamGeometry();
                using (var line = hair.Open())
                {
                    var x = at.X + (arm - 2) * half * 0.38;
                    line.BeginFigure(new(x, at.Y), false, false);
                    for (var step = 1; step <= 7; step++) line.LineTo(new(x + Math.Sin(push * 1.2 - step * 0.8 + arm) * step * 1.7, at.Y + step * size * (arm % 2 == 0 ? 0.3 : 0.22)), true, true);
                }
                hair.Freeze();
                on.DrawGeometry(null, Line(color, 0.38, 1.6), hair);
            }
            var bell = new StreamGeometry();
            using (var line = bell.Open())
            {
                line.BeginFigure(new(at.X - half, at.Y + 2), true, true);
                line.BezierTo(new(at.X - half, at.Y - high * 1.25), new(at.X + half, at.Y - high * 1.25), new(at.X + half, at.Y + 2), true, true);
                line.QuadraticBezierTo(new(at.X, at.Y - size * 0.22), new(at.X - half, at.Y + 2), true, true);
            }
            bell.Freeze();
            on.DrawGeometry(Ink(color, 0.3), Line(Mix(color, Colors.White, 0.4), 0.55, 1.5), bell);
            on.DrawEllipse(Ink(Colors.White, 0.3), null, new(at.X - half * 0.35, at.Y - high * 0.55), half * 0.2, high * 0.12);
        }
    }

    private static void Fireworks(DrawingContext on, double wide, double tall, double t)
    {
        Color[] colors = [Rgb(0xFFD36B), Rgb(0xFF6F91), Rgb(0x6FD6FF), Rgb(0xA6F07A), Rgb(0xC79BFF)];
        const double every = 1.3, lasts = 3.2;
        for (var back = 0; back < 3; back++)
        {
            var turn = (int)(t / every) - back;
            var gone = (t - turn * every) / lasts;
            if (gone is < 0 or >= 1) continue;
            var top = new Point(wide * (0.12 + Chance(turn, 1) * 0.76), tall * (0.14 + Chance(turn, 2) * 0.36));
            var color = colors[(int)(Chance(turn, 3) * colors.Length)];
            const double rise = 0.26;
            if (gone < rise)
            {
                var up = Out(gone, 0, rise);
                var head = new Point(top.X, Between(tall + 10, top.Y, up));
                on.DrawLine(Line(Mix(color, Colors.White, 0.5), 0.6 * (1 - up * 0.6), 2), head, new(head.X, head.Y + 34 * (1 - up)));
                continue;
            }
            double open = Out(gone, rise, 0.8), left = 1 - Part(gone, 0.5, 1), size = Math.Min(wide, tall) * (0.16 + Chance(turn, 4) * 0.14), fall = Math.Pow(gone - rise, 2) * tall * 0.22;
            Glow(on, top, size * 1.3, color, 0.24 * (1 - Part(gone, rise, 0.6)));
            const int sparks = 44;
            for (var i = 0; i < sparks; i++)
            {
                var way = new Vector(Math.Cos(i * Math.Tau / 22 + (i >= 22 ? 0.14 : 0)), Math.Sin(i * Math.Tau / 22 + (i >= 22 ? 0.14 : 0))) * size * (i >= 22 ? 0.58 : 1);
                Point to = top + way * open + new Vector(0, fall), from = top + way * Math.Max(0, open - 0.16 * left) + new Vector(0, fall * 0.8);
                on.DrawLine(Line(i >= 22 ? Mix(color, Colors.White, 0.6) : color, left * (0.55 + 0.35 * Math.Sin(t * 14 + i * 3)), 1.8), from, to);
            }
        }
    }

    private static readonly Geometry Leaf = Frozen("M0,-1 C0.85,-0.55 0.75,0.55 0,1 C-0.75,0.55 -0.85,-0.55 0,-1 Z");

    private static Geometry Frozen(string shape)
    {
        var geometry = Geometry.Parse(shape);
        geometry.Freeze();
        return geometry;
    }

    private static void Leaves(DrawingContext on, double wide, double tall, double t, int count, Color[] colors, double size, double alpha)
    {
        for (var i = 0; i < count; i++)
        {
            double big = size * (0.7 + Chance(i, 1) * 0.8), swing = Math.Sin(t * (0.5 + Chance(i, 5) * 0.6) + i * 2);
            on.PushTransform(new TranslateTransform(Round(Chance(i, 2), t * 13 + swing * 34, wide, 40), Round(Chance(i, 3), t * (15 + Chance(i, 4) * 24), tall, 25)));
            on.PushTransform(new RotateTransform(i * 50 + t * 22 * (i % 2 == 0 ? 1 : -1) + swing * 35));
            // It turns in the air as well.
            on.PushTransform(new ScaleTransform(big * (0.35 + 0.65 * Math.Abs(Math.Cos(t * 0.6 + i))), big));
            on.DrawGeometry(Ink(colors[i % colors.Length], alpha), null, Leaf);
            on.Pop();
            on.Pop();
            on.Pop();
        }
    }

    private static void Grid(DrawingContext on, double wide, double tall, double t)
    {
        Color pink = Rgb(0xFF5BC8), blue = Rgb(0x58E1FF);
        double sky = tall * 0.6, middle = wide / 2, sun = Math.Min(wide, tall) * 0.2;
        Glow(on, new(middle, sky - sun * 0.4), sun * 2.6, pink, 0.3);
        on.PushClip(new RectangleGeometry(new Rect(0, 0, wide, sky)));
        var shine = new LinearGradientBrush(Color.FromArgb(0x92, 0xFF, 0xC8, 0x57), Color.FromArgb(0x92, 0xFF, 0x4F, 0x9A), 90);
        shine.Freeze();
        for (var i = 0; i < 8; i++)
        {
            // Cut in strips, thinner towards the bottom.
            double top = sky - sun * 1.4 + i * sun * 0.25;
            on.PushClip(new RectangleGeometry(new Rect(0, top, wide, sun * 0.25 * (1 - i * 0.07))));
            on.DrawEllipse(shine, null, new(middle, sky - sun * 0.4), sun, sun);
            on.Pop();
        }
        on.Pop();
        for (var i = 0; i < 13; i++)
        {
            var near = Math.Pow((i + t * 0.35 % 1) / 13, 2.3);
            on.DrawLine(Line(pink, 0.12 + near * 0.5, 1 + near * 1.6), new(0, sky + near * (tall - sky)), new(wide, sky + near * (tall - sky)));
        }
        for (var i = -16; i <= 16; i++) on.DrawLine(Line(pink, 0.3, 1.2), new(middle + i * wide * 0.022, sky), new(middle + i * wide * 0.17, tall));
        on.DrawLine(Line(blue, 0.7, 2), new(0, sky), new(wide, sky));
    }

    private static void Aurora(DrawingContext on, double wide, double tall, double t)
    {
        Color[] colors = [Rgb(0x4DF0B0), Rgb(0x55B8FF), Rgb(0xB57BFF)];
        for (var band = 0; band < 3; band++)
        {
            double Low(double x) => tall * (0.42 + band * 0.1) + Math.Sin(x * 3.1 + t * 0.21 + band * 2) * tall * 0.09 + Math.Sin(x * 7.3 - t * 0.33 + band) * tall * 0.035;
            var veil = new StreamGeometry();
            using (var line = veil.Open())
            {
                line.BeginFigure(new(0, Low(0)), true, true);
                for (var i = 1; i <= 40; i++) line.LineTo(new(wide * i / 40, Low(i / 40.0)), false, true);
                for (var i = 40; i >= 0; i--) line.LineTo(new(wide * i / 40, Low(i / 40.0) - tall * (0.34 + 0.09 * Math.Sin(i * 0.22 + t * 0.4 + band))), false, true);
            }
            veil.Freeze();
            var color = colors[band];
            var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
            brush.GradientStops.Add(new(Color.FromArgb(0, color.R, color.G, color.B), 0));
            brush.GradientStops.Add(new(Color.FromArgb((byte)(80 + 24 * Math.Sin(t * 0.5 + band * 2)), color.R, color.G, color.B), 0.68));
            brush.GradientStops.Add(new(Color.FromArgb(0, color.R, color.G, color.B), 1));
            brush.Freeze();
            on.DrawGeometry(brush, null, veil);
        }
        for (var i = 0; i < 45; i++) on.DrawEllipse(Ink(Colors.White, 0.2 + 0.4 * Math.Pow(Math.Sin(t * 0.5 + i), 2)), null, new(Chance(i, 1) * wide, Chance(i, 2) * tall * 0.6), 1.1, 1.1);
    }

    private static void Galaxy(DrawingContext on, double wide, double tall, double t, int count)
    {
        var middle = new Point(wide * 0.58, tall * 0.5);
        var size = Math.Max(wide, tall) * 0.56;
        Glow(on, middle, size * 0.95, Rgb(0x6A3FD0), 0.34);
        Glow(on, middle + new Vector(-size * 0.3, size * 0.12), size * 0.5, Rgb(0xE0559F), 0.2);
        Glow(on, middle + new Vector(size * 0.34, -size * 0.14), size * 0.5, Rgb(0x3F9BE8), 0.22);
        Glow(on, middle, size * 0.16, Rgb(0xFFF0D0), 0.6);
        for (var i = 0; i < count; i++)
        {
            // Two arms, that turn slower the farther they are.
            double far = Math.Sqrt(Chance(i, 1)), angle = far * 6.2 + i % 2 * Math.PI + (Chance(i, 2) - 0.5) * 1.1 + t * 0.045 / (0.35 + far);
            var at = middle + new Vector(Math.Cos(angle) * far * size, Math.Sin(angle) * far * size * 0.52);
            var star = 0.8 + Chance(i, 3) * 1.8;
            on.DrawEllipse(Ink(i % 4 == 0 ? Rgb(0xFFC9E6) : i % 4 == 1 ? Rgb(0xBFE1FF) : Colors.White, 0.3 + 0.55 * Math.Pow(Math.Sin(t * 0.7 + i), 2)), null, at, star, star);
        }
    }
}
