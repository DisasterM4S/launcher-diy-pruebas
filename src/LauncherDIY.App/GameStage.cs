using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LauncherDIY.App;

public enum Scene { Embers, Bubbles, Leaves, Sparks, Snow, Stars }

// The place where the legend of a game stands: the light and the ground of its colour, and what floats in the air.
public sealed class GameStage : FrameworkElement
{
    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(GameLook),
        typeof(GameStage), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(CornerRadius),
        typeof(GameStage), new FrameworkPropertyMetadata(new CornerRadius(7), FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Color Night = Color.FromRgb(0x1B, 0x1E, 0x36);
    private static readonly Dictionary<(Color, byte), Brush> Lights = [];
    private readonly FrameClock clock;
    // What floats is drawn apart: the sky and the ground behind it stay as they are.
    private readonly DrawingVisual air = new();
    private double time;

    internal bool AirOnly { get; init; }

    public GameStage()
    {
        IsHitTestVisible = false;
        AddVisualChild(air);
        clock = new FrameClock(60, 24, gone =>
        {
            time += gone;
            DrawAir();
        });
        Unloaded += (_, _) => Live = false;
    }

    public GameLook? Look
    {
        get => (GameLook?)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public CornerRadius Radius
    {
        get => (CornerRadius)GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    // Things float only while they can be seen; otherwise they stay where they are.
    public bool Live
    {
        get => clock.IsRunning;
        set
        {
            if (value && Motion.Enabled) clock.Start();
            else clock.Stop();
        }
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? air : throw new ArgumentOutOfRangeException(nameof(index));

    private void DrawAir()
    {
        using var context = air.RenderOpen();
        if (Look is not { } look || ActualWidth < 1 || ActualHeight < 1) return;
        Float(context, look.Scene, RunView.AccentOf(look), ActualWidth, ActualHeight, time);
    }

    protected override void OnRender(DrawingContext context)
    {
        DrawAir();
        if (Look is not { } look || ActualWidth < 1 || ActualHeight < 1) return;
        var accent = RunView.AccentOf(look);
        double width = ActualWidth, height = ActualHeight;
        var area = new Rect(0, 0, width, height);
        var shape = Rounded(area, Radius);
        air.Clip = shape;
        if (AirOnly) return;
        context.PushClip(shape);

        var sky = new RadialGradientBrush { Center = new(0.5, 0.42), GradientOrigin = new(0.5, 0.42), RadiusX = 0.78, RadiusY = 0.78 };
        sky.GradientStops.Add(new GradientStop(Shade(accent, 0.62), 0));
        sky.GradientStops.Add(new GradientStop(Shade(accent, 0.40), 0.55));
        sky.GradientStops.Add(new GradientStop(Shade(accent, 0.20), 1));
        sky.Freeze();
        context.DrawRectangle(sky, null, area);

        // The ground: a wide hill, and the light that the legend throws on it.
        var ground = new LinearGradientBrush(Shade(accent, 0.52), Shade(accent, 0.16), 90);
        ground.Freeze();
        context.DrawEllipse(ground, null, new Point(width / 2, height * 1.12), width * 0.82, height * 0.34);
        var glow = new RadialGradientBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B));
        glow.Freeze();
        context.DrawEllipse(glow, null, new Point(width / 2, height * 0.89), width * 0.40, height * 0.09);

        context.Pop();
    }

    private static void Float(DrawingContext context, Scene scene, Color accent, double width, double height, double time)
    {
        var count = Math.Clamp((int)(width * height / 2300), 10, 26);
        var size = Math.Clamp(Math.Min(width, height) / 170, 0.7, 1.4);
        // The same places every time, so a card does not change when it is drawn again.
        var random = new Random(7 + (int)scene);
        for (var i = 0; i < count; i++)
        {
            double x = random.NextDouble(), start = random.NextDouble(), speed = 0.6 + random.NextDouble() * 0.8, phase = random.NextDouble() * Math.Tau, big = 0.6 + random.NextDouble() * 0.9;
            // Sides rather than the middle, where the legend stands.
            x = x < 0.5 ? x * 0.72 : 1 - (1 - x) * 0.72;
            var sway = Math.Sin(time * speed + phase);
            // How much of its way it has done, from 0 to 1, and how visible it is on it.
            double Way(double seconds) => (start + time * speed / seconds) % 1;
            double way, fade, y;
            Color color;
            switch (scene)
            {
                case Scene.Embers:
                    way = Way(7); y = 1.02 - way * 1.05; fade = Math.Sin(way * Math.PI) * (0.75 + 0.25 * Math.Sin(time * 7 * speed + phase));
                    color = i % 3 == 0 ? Color.FromRgb(0xFF, 0xE2, 0x9A) : Color.FromRgb(0xFF, 0x9A, 0x4A);
                    Light(context, color, fade, x * width + sway * 7 * size, y * height, big * 1.9 * size);
                    break;
                case Scene.Bubbles:
                    way = Way(10); y = 1.05 - way * 1.1; fade = Math.Sin(way * Math.PI) * 0.75;
                    var center = new Point(x * width + sway * 5 * size, y * height);
                    var line = new SolidColorBrush(Colors.White) { Opacity = fade * 0.8 };
                    line.Freeze();
                    var pen = new Pen(line, 1);
                    pen.Freeze();
                    context.DrawEllipse(null, pen, center, big * 3.6 * size, big * 3.6 * size);
                    context.DrawEllipse(line, null, new Point(center.X - big * 1.2 * size, center.Y - big * 1.2 * size), big * 0.8 * size, big * 0.8 * size);
                    break;
                case Scene.Leaves:
                    way = Way(12); y = way * 1.1 - 0.05; fade = Math.Sin(way * Math.PI) * 0.85;
                    color = i % 3 == 0 ? Color.FromRgb(0xF4, 0xF6, 0xC8) : Color.FromRgb(0xA6, 0xE8, 0xA0);
                    var leaf = new SolidColorBrush(color) { Opacity = fade };
                    leaf.Freeze();
                    context.PushTransform(new TranslateTransform(x * width + sway * 14 * size, y * height));
                    context.PushTransform(new RotateTransform(phase * 57 + sway * 40));
                    context.DrawEllipse(leaf, null, new Point(), big * 3.6 * size, big * 1.5 * size);
                    context.Pop();
                    context.Pop();
                    break;
                case Scene.Snow:
                    way = Way(13); y = way * 1.1 - 0.05; fade = Math.Sin(way * Math.PI) * 0.9;
                    Light(context, Color.FromRgb(0xEC, 0xF8, 0xFF), fade, x * width + sway * 9 * size, y * height, big * 1.7 * size);
                    break;
                default:
                    // Stars and sparks stay in their place and twinkle; sparks quicker, and golden.
                    var sparks = scene == Scene.Sparks;
                    fade = 0.25 + 0.75 * Math.Pow(0.5 + 0.5 * Math.Sin(time * speed * (sparks ? 3.2 : 1.5) + phase), 2);
                    color = sparks ? Color.FromRgb(0xFF, 0xEE, 0xA8) : Color.FromRgb(0xF4, 0xF0, 0xFF);
                    y = start * 0.86;
                    Star(context, color, fade, x * width, y * height, big * (sparks ? 4.2 : 3.4) * size);
                    break;
            }
        }
    }

    // A point with a halo.
    private static void Light(DrawingContext context, Color color, double fade, double x, double y, double radius)
    {
        context.DrawEllipse(Halo(color, fade), null, new Point(x, y), radius * 2.6, radius * 2.6);
    }

    private static Brush Halo(Color color, double fade)
    {
        // Sixteen steps of light are enough, and spare a new brush for each point and frame.
        var step = (byte)Math.Clamp(Math.Round(fade * 16), 0, 16);
        if (Lights.TryGetValue((color, step), out var known)) return known;
        var brush = new RadialGradientBrush();
        byte Alpha(double part) => (byte)(255 * part * step / 16);
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(1), color.R, color.G, color.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0.9), color.R, color.G, color.B), 0.32));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(Alpha(0.22), color.R, color.G, color.B), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        brush.Freeze();
        return Lights[(color, step)] = brush;
    }

    private static void Star(DrawingContext context, Color color, double fade, double x, double y, double radius)
    {
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            var thin = radius * 0.16;
            draw.BeginFigure(new Point(x, y - radius), true, true);
            draw.PolyLineTo([new(x + thin, y - thin), new(x + radius, y), new(x + thin, y + thin), new(x, y + radius),
                new(x - thin, y + thin), new(x - radius, y), new(x - thin, y - thin)], false, false);
        }
        shape.Freeze();
        var brush = new SolidColorBrush(color) { Opacity = fade };
        brush.Freeze();
        context.DrawGeometry(brush, null, shape);
    }

    // The colour of the game over the night of the app; pale colours keep some of their tone instead of turning grey.
    private static Color Shade(Color accent, double amount)
    {
        double low = Math.Min(accent.R, Math.Min(accent.G, accent.B)) * 0.55;
        byte Channel(byte value, byte night) => (byte)Math.Clamp(night + ((value - low) * 255 / (255 - low) * 0.92 - night) * amount, 0, 255);
        return Color.FromRgb(Channel(accent.R, Night.R), Channel(accent.G, Night.G), Channel(accent.B, Night.B));
    }

    private static Geometry Rounded(Rect area, CornerRadius corners)
    {
        var shape = new StreamGeometry();
        using (var draw = shape.Open())
        {
            draw.BeginFigure(new Point(corners.TopLeft, 0), true, true);
            void Corner(double toX, double toY, double endX, double endY, double radius)
            {
                draw.LineTo(new Point(toX, toY), false, false);
                if (radius > 0) draw.ArcTo(new Point(endX, endY), new Size(radius, radius), 0, false, SweepDirection.Clockwise, false, false);
            }
            Corner(area.Width - corners.TopRight, 0, area.Width, corners.TopRight, corners.TopRight);
            Corner(area.Width, area.Height - corners.BottomRight, area.Width - corners.BottomRight, area.Height, corners.BottomRight);
            Corner(corners.BottomLeft, area.Height, 0, area.Height - corners.BottomLeft, corners.BottomLeft);
            Corner(0, corners.TopLeft, corners.TopLeft, 0, corners.TopLeft);
        }
        shape.Freeze();
        return shape;
    }
}

// Shows a picture so that all of them seem equally big: a wide one gets more width and a square one does not fill everything.
public sealed class LegendBox : Decorator
{
    // Part of the area that a picture may cover, and of each side that it may take.
    private const double Area = 0.46, Side = 0.95;

    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(nameof(Look), typeof(GameLook),
        typeof(LegendBox), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public GameLook? Look
    {
        get => (GameLook?)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        if (double.IsInfinity(available.Width) || double.IsInfinity(available.Height)) return base.MeasureOverride(available);
        Child?.Measure(Fitted(available));
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var size = Fitted(final);
        // A little below the middle: it stands on the ground.
        Child?.Arrange(new Rect(new Point((final.Width - size.Width) / 2, (final.Height - size.Height) * 0.56), size));
        return final;
    }

    private Size Fitted(Size room)
    {
        if (Child is not Image { Source: { Width: > 0, Height: > 0 } source }) return room;
        double width = source.Width, height = source.Height;
        // Some move so much that they fill only part of their picture. Kyogre is all fins: their tips may leave the scene.
        var more = Look?.Legend switch { "yveltal-72" => 1.36, "lunala-120" => 1.12, "necrozma-alas-del-alba-120" => 1.12, "kyogre-primigenio-70" => 1.32, _ => 1 };
        // In a wide strip there is no height to spare.
        if (room.Width > room.Height * 2.4) more = 1;
        var scale = Math.Min(Math.Min(room.Width * Side / width, room.Height * Side / height),
            Math.Sqrt(room.Width * room.Height * Area / (width * height))) * more;
        return new Size(width * scale, height * scale);
    }
}
