using System.Windows;
using System.Windows.Media;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// Light over the opening of a pack: sparks, rings, rays and flashes. Still while there is nothing to draw.
internal sealed class Sparks : FrameworkElement
{
    private const int Most = 420;

    private sealed class Spark
    {
        public double X, Y, Across, Down, Age, Life, Size, Turn, Spin;
        public Color Color;
        public bool Star;
        // Where it is going, if it is not free.
        public Point? Home;
    }

    private sealed class Light
    {
        public Point At;
        public double Age, Life, Size;
        public Color Color;
        public Kind Kind;
    }

    private enum Kind { Ring, Rays, Pillar }

    private static readonly StreamGeometry StarShape = Star();
    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly List<Spark> sparks = [];
    private readonly List<Light> lights = [];
    private readonly Random random = new();
    private Color flash;
    private double flashing;

    public Sparks()
    {
        IsHitTestVisible = false;
        AddVisualChild(scene);
        clock = new FrameClock(60, 40, Move);
        Unloaded += (_, _) => clock.Stop();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));

    // Around: in every direction. If not, upwards.
    public void Burst(Point at, Color color, int count, double force, bool around = true)
    {
        if (!Motion.Enabled) return;
        for (var i = 0; i < count && sparks.Count < Most; i++)
        {
            var way = around ? random.NextDouble() * Math.Tau : -Math.PI / 2 + (random.NextDouble() - 0.5) * 1.9;
            var speed = force * (0.25 + random.NextDouble() * 0.75);
            sparks.Add(new Spark { X = at.X, Y = at.Y, Across = Math.Cos(way) * speed, Down = Math.Sin(way) * speed, Life = 0.45 + random.NextDouble() * 0.75, Size = 1.6 + random.NextDouble() * 4,
                Turn = random.NextDouble() * 90, Spin = (random.NextDouble() - 0.5) * 500, Color = Mix(color, Colors.White, random.NextDouble() * 0.7), Star = random.Next(3) == 0 });
        }
        clock.Start();
    }

    // From around towards the point, faster and faster.
    public void Gather(Point at, Color color, int count, double size, double seconds)
    {
        if (!Motion.Enabled) return;
        for (var i = 0; i < count && sparks.Count < Most; i++)
        {
            var from = random.NextDouble() * Math.Tau;
            var far = size * (0.6 + random.NextDouble() * 0.5);
            sparks.Add(new Spark { X = at.X + Math.Cos(from) * far, Y = at.Y + Math.Sin(from) * far, Home = at, Life = seconds * (0.45 + random.NextDouble() * 0.55), Size = 1.6 + random.NextDouble() * 2.8, Spin = 300, Color = Mix(color, Colors.White, random.NextDouble() * 0.5), Star = random.Next(4) == 0 });
        }
        clock.Start();
    }

    public void Ring(Point at, Color color, double size, double wait = 0) => Add(new Light { At = at, Color = color, Size = size, Life = 0.6, Age = -wait });

    // A beam of light from the floor to the ceiling.
    public void Pillar(Point at, Color color, double size, double seconds) => Add(new Light { At = at, Color = color, Size = size, Life = seconds, Kind = Kind.Pillar });

    public void Rays(Point at, Color color, double size, double seconds) => Add(new Light { At = at, Color = color, Size = size, Life = seconds, Kind = Kind.Rays });

    public void Flash(Color color, double strength)
    {
        if (!Motion.Enabled) return;
        (flash, flashing) = (color, strength);
        clock.Start();
    }

    private void Add(Light light)
    {
        if (!Motion.Enabled) return;
        lights.Add(light);
        clock.Start();
    }

    private void Move(double gone)
    {
        foreach (var spark in sparks)
        {
            spark.Age += gone;
            spark.Turn += spark.Spin * gone;
            if (spark.Home is { } home)
            {
                // Curving, as water down a drain.
                var left = Math.Max(0.02, spark.Life - spark.Age);
                double pull = Math.Min(1, gone / left * 1.5), x = home.X - spark.X, y = home.Y - spark.Y;
                spark.X += x * pull - y * gone * 2.2;
                spark.Y += y * pull + x * gone * 2.2;
                continue;
            }
            var brake = Math.Exp(-gone * 2.6);
            spark.Across *= brake;
            spark.Down = spark.Down * brake + 420 * gone;
            spark.X += spark.Across * gone;
            spark.Y += spark.Down * gone;
        }
        foreach (var light in lights) light.Age += gone;
        sparks.RemoveAll(spark => spark.Age >= spark.Life);
        lights.RemoveAll(light => light.Age >= light.Life);
        flashing = Math.Max(0, flashing - gone * 1.9);
        Draw();
        if (sparks.Count == 0 && lights.Count == 0 && flashing <= 0) clock.Stop();
    }

    private void Draw()
    {
        using var on = scene.RenderOpen();
        foreach (var light in lights)
        {
            if (light.Age < 0) continue;
            var part = light.Age / light.Life;
            if (light.Kind == Kind.Pillar) DrawPillar(on, light, Math.Min(Part(part, 0, 0.25), 1 - Part(part, 0.55, 1)));
            else if (light.Kind == Kind.Rays) DrawRays(on, light, Math.Min(Part(light.Age, 0, 0.3), 1 - Part(part, 0.6, 1)));
            else
            {
                var size = light.Size * (0.25 + 0.75 * Out(part, 0, 1));
                on.DrawEllipse(null, Line(light.Color, (1 - part) * 0.85, 1 + 9 * (1 - part)), light.At, size, size);
            }
        }
        foreach (var spark in sparks)
        {
            var left = spark.Home is null ? 1 - spark.Age / spark.Life : Math.Min(1, spark.Age * 5);
            var brush = Ink(spark.Color, Math.Min(1, left * 1.6));
            var size = spark.Size * (0.4 + 0.6 * left);
            if (!spark.Star) { on.DrawEllipse(brush, null, new(spark.X, spark.Y), size, size); continue; }
            var place = Matrix.Identity;
            place.Scale(size * 2.3, size * 2.3);
            place.Rotate(spark.Turn);
            place.Translate(spark.X, spark.Y);
            on.PushTransform(new MatrixTransform(place));
            on.DrawGeometry(brush, null, StarShape);
            on.Pop();
        }
        if (flashing > 0) on.DrawRectangle(Ink(flash, flashing), null, new Rect(RenderSize));
    }

    private static void DrawRays(DrawingContext on, Light light, double alpha)
    {
        if (alpha <= 0) return;
        Glow(on, light.At, light.Size * 0.8, light.Color, 0.5 * alpha);
        var fade = new RadialGradientBrush(Color.FromArgb((byte)(alpha * 120), light.Color.R, light.Color.G, light.Color.B), Color.FromArgb(0, light.Color.R, light.Color.G, light.Color.B)) { MappingMode = BrushMappingMode.Absolute, Center = light.At, GradientOrigin = light.At, RadiusX = light.Size, RadiusY = light.Size };
        fade.Freeze();
        var rays = new StreamGeometry();
        using (var line = rays.Open())
        {
            const int count = 14;
            for (var i = 0; i < count; i++)
            {
                double from = i * Math.Tau / count + light.Age * 0.45, to = from + Math.PI / count * (0.6 + Chance(i, 5) * 0.8);
                line.BeginFigure(light.At, true, true);
                line.LineTo(light.At + new Vector(Math.Cos(from), Math.Sin(from)) * light.Size, false, false);
                line.LineTo(light.At + new Vector(Math.Cos(to), Math.Sin(to)) * light.Size, false, false);
            }
        }
        rays.Freeze();
        on.DrawGeometry(fade, null, rays);
    }

    private void DrawPillar(DrawingContext on, Light light, double alpha)
    {
        if (alpha <= 0) return;
        foreach (var (size, strength, color) in new[] { (1.0, 0.55, light.Color), (0.45, 0.75, Mix(light.Color, Colors.White, 0.75)) })
        {
            Color full = Color.FromArgb((byte)(alpha * strength * 255), color.R, color.G, color.B), none = Color.FromArgb(0, color.R, color.G, color.B);
            var wide = light.Size * size * (0.4 + 0.6 * alpha);
            on.DrawRectangle(CoverRing.Fade(0, none, full, none), null, new Rect(light.At.X - wide / 2, 0, wide, ActualHeight));
        }
    }

    // Four points, one unit from the middle.
    private static StreamGeometry Star()
    {
        var star = new StreamGeometry();
        using (var line = star.Open())
        {
            for (var i = 0; i < 8; i++)
            {
                var far = i % 2 == 0 ? 1 : 0.24;
                var at = new Point(Math.Cos(i * Math.PI / 4) * far, Math.Sin(i * Math.PI / 4) * far);
                if (i == 0) line.BeginFigure(at, true, true);
                else line.LineTo(at, false, false);
            }
        }
        star.Freeze();
        return star;
    }
}
