using System.Windows;
using System.Windows.Media;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// What jumps out of every click over the app, won in a capsule. It only spends anything for a moment after each one.
internal sealed class Touch : FrameworkElement
{
    private const double Lasts = 0.75;
    private static readonly Color[] Paints = [CardFace.Rgb(0xFF5B6E), CardFace.Rgb(0xFFB33F), CardFace.Rgb(0x5FDC7C), CardFace.Rgb(0x4FB4FF), CardFace.Rgb(0xB07BFF), CardFace.Rgb(0xFF7AC6)];

    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly List<(string Look, Point At, int Seed, double Born)> alive = [];
    private double time;
    private int seed;

    public Touch()
    {
        IsHitTestVisible = false;
        AddVisualChild(scene);
        clock = new FrameClock(60, 30, gone => { time += gone; Draw(); });
        Unloaded += (_, _) => clock.Stop();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));

    public void Add(string look, Point at)
    {
        if (!Motion.Enabled) return;
        if (alive.Count > 5) alive.RemoveAt(0);
        alive.Add((look, at, ++seed, time));
        clock.Start();
    }

    private void Draw()
    {
        alive.RemoveAll(one => time - one.Born >= Lasts);
        using (var on = scene.RenderOpen())
            foreach (var (look, at, which, born) in alive) Paint(on, look, at, which, (time - born) / Lasts, 1);
        if (alive.Count == 0) clock.Stop();
    }

    // Part: from 0 to 1.
    public static void Paint(DrawingContext on, string look, Point at, int seed, double part, double scale)
    {
        if (part is <= 0 or >= 1) return;
        double far = Out(part, 0, 1), left = 1 - Part(part, 0.45, 1);
        Point Away(int i, int of, double size, double fall = 0)
        {
            var angle = i * Math.Tau / of + Chance(i, seed) * 0.5 + seed;
            return at + new Vector(Math.Cos(angle), Math.Sin(angle)) * size * scale * far * (0.65 + Chance(i, seed + 7) * 0.5) + new Vector(0, fall * part * part * scale);
        }
        switch (look)
        {
            case "toque-burbujas":
                for (var i = 0; i < 9; i++)
                {
                    double size = (4 + Chance(i, seed + 1) * 8) * scale * Math.Min(1, part * 5);
                    var to = at + new Vector((Chance(i, seed) - 0.5) * 62 + Math.Sin(part * 7 + i) * 5, 8 - far * (22 + Chance(i, seed + 2) * 52)) * scale;
                    on.DrawEllipse(Ink(CardFace.Rgb(0x9FE3FF), 0.18 * left), Line(CardFace.Rgb(0xCDF1FF), 0.9 * left, 1.5 * scale), to, size, size);
                }
                break;
            case "toque-corazones":
                for (var i = 0; i < 7; i++) Patterns.Heart(on, at + new Vector((Chance(i, seed) - 0.5) * 70 * far + Math.Sin(part * 6 + i) * 4, -far * (18 + Chance(i, seed + 2) * 48)) * scale, (5 + Chance(i, seed + 1) * 6) * scale * Math.Min(1, part * 6), (Chance(i, seed + 3) - 0.5) * 50, i % 2 == 0 ? CardFace.Rgb(0xFF6F91) : CardFace.Rgb(0xFFB3CD), left);
                break;
            case "toque-confeti":
                for (var i = 0; i < 18; i++)
                {
                    var to = Away(i, 18, 58, 46);
                    on.PushTransform(new RotateTransform(Chance(i, seed) * 360 + part * 500, to.X, to.Y));
                    var fold = Math.Abs(Math.Cos(part * 12 + i)) * 5 * scale;
                    on.DrawRectangle(Ink(Paints[i % 6], left), null, new Rect(to.X - 2.6 * scale, to.Y - fold, 5.2 * scale, fold * 2));
                    on.Pop();
                }
                break;
            case "toque-pixeles":
                for (var i = 0; i < 14; i++)
                {
                    var step = 6 * scale;
                    var to = Away(i, 14, 54);
                    var size = step * (part < 0.5 ? 1.5 : 1) * (left < 0.4 ? 0.5 : 1);
                    on.DrawRectangle(Ink(Paints[(i + seed) % 6], left > 0.12 ? 0.95 : 0), null, new Rect(at.X + Math.Round((to.X - at.X) / step) * step - size / 2, at.Y + Math.Round((to.Y - at.Y) / step) * step - size / 2, size, size));
                }
                break;
            case "toque-notas":
                for (var i = 0; i < 5; i++) Note(on, at + new Vector((i - 2) * 17 * (0.4 + far) + Math.Sin(part * 8 + i * 2) * 4, -far * (26 + Chance(i, seed) * 40)) * scale, 7 * scale * Math.Min(1, part * 6), Math.Sin(part * 9 + i) * 14, Paints[(i + seed) % 6], left, (i + seed) % 2 == 0);
                break;
            case "toque-rayos":
                Glow(on, at, 46 * scale * far, CardFace.Rgb(0xFFF08A), 0.6 * left);
                for (var i = 0; i < 6; i++)
                {
                    var angle = i * 60 + seed * 23 + (int)(part * 6) * 11;
                    var way = new Vector(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
                    Patterns.Bolt(on, at + way * (8 + far * 24) * scale, 27 * scale, angle - 90, i % 2 == 0 ? CardFace.Rgb(0xFFE66B) : Colors.White, left);
                }
                break;
            case "toque-bolas":
                for (var i = 0; i < 6; i++)
                {
                    var to = Away(i, 6, 58, 40);
                    Ball(on, to.X, to.Y, 8 * scale * Math.Min(1, part * 5), part * 420 * (i % 2 == 0 ? 1 : -1), left, top: (i % 3) switch { 0 => null, 1 => CardFace.Rgb(0x2F7FD8), _ => CardFace.Rgb(0x7B3FC4) });
                }
                break;
            case "toque-fuegos":
                var color = Paints[seed % 6];
                Glow(on, at, 74 * scale * far, color, 0.5 * left);
                for (var i = 0; i < 36; i++)
                {
                    double angle = i * Math.Tau / 18 + (i >= 18 ? 0.17 : 0), size = (i >= 18 ? 42 : 78) * scale;
                    var way = new Vector(Math.Cos(angle), Math.Sin(angle)) * size;
                    var fall = new Vector(0, part * part * 24 * scale);
                    on.DrawLine(Line(i >= 18 ? Mix(color, Colors.White, 0.7) : color, left, 2.2 * scale), at + way * Math.Max(0, far - 0.22 * left) + fall, at + way * far + fall);
                }
                break;
            default:
                for (var i = 0; i < 10; i++) CardFace.Spark(on, Away(i, 10, 48), (4 + Chance(i, seed + 1) * 5) * scale, i % 2 == 0 ? CardFace.Rgb(0xFFE08A) : Colors.White, left);
                break;
        }
    }

    private static void Note(DrawingContext on, Point at, double size, double turn, Color color, double alpha, bool two)
    {
        if (alpha <= 0.004 || size <= 0) return;
        on.PushTransform(new RotateTransform(turn, at.X, at.Y));
        var pen = Line(color, alpha, size * 0.26);
        foreach (var side in two ? new[] { -0.75, 0.75 } : [0.0])
        {
            var head = at + new Vector(side, 0.8) * size;
            on.DrawEllipse(Ink(color, alpha), null, head, size * 0.55, size * 0.42);
            on.DrawLine(pen, head + new Vector(size * 0.45, 0), head + new Vector(size * 0.45, -size * 2));
        }
        if (two) on.DrawLine(Line(color, alpha, size * 0.5), at + new Vector(-0.35, -1.1) * size, at + new Vector(1.25, -1.1) * size);
        else on.DrawLine(pen, at + new Vector(0.45, -1.2) * size, at + new Vector(1.15, -0.5) * size);
        on.Pop();
    }
}
