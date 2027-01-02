using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The wheel of the badges: a golden rim with bulbs, a slice for each thing, as wide as it is likely, and a pointer that hits their lines.
internal sealed class MedalWheel : Grid
{
    private const double Size = 572, Radius = Size / 2, Rim = 33, Bulbs = 24;
    private static readonly (string Edge, string Middle)[] Good = [("#38A38B", "#1C6354"), ("#4A8BD8", "#285290"), ("#6DA548", "#406A2A"), ("#8A70D4", "#51408C")], Bad = [("#A83A52", "#64202F"), ("#8A3140", "#501A24")];

    private readonly RotateTransform turn = new(), kick = new();
    private readonly List<double> starts = [];
    private readonly List<Canvas> pieces = [];
    private readonly List<Ellipse> bulbs = [];
    private readonly Canvas disc;

    public IReadOnlyList<AzaharGymRun.Slice> Slices { get; }

    public MedalWheel(int number, IReadOnlyList<AzaharGymRun.Slice> slices, string called = "MEDALLA")
    {
        Slices = slices;
        (Width, Height, VerticalAlignment) = (Size, Size + 26, VerticalAlignment.Center);
        AutomationProperties.SetName(this, "Ruleta con " + string.Join(", ", slices.Select(slice => slice.Name)));
        disc = new Canvas { Width = Size, Height = Size, RenderTransform = turn, RenderTransformOrigin = new Point(0.5, 0.5), CacheMode = new BitmapCache(2) };
        double total = slices.Sum(slice => slice.Weight), at = 0;
        var (good, bad) = (0, 0);
        foreach (var slice in slices)
        {
            var wide = 360 * slice.Weight / total;
            starts.Add(at);
            var piece = Piece(slice, at, wide, slice.Prize == GymPrize.MasterBall ? ("#FFE08A", "#D79A1C") : slice.Good ? Good[good++ % Good.Length] : Bad[bad++ % Bad.Length]);
            pieces.Add(piece);
            disc.Children.Add(piece);
            at += wide;
        }

        var middle = new Grid { Width = Size, Height = Size, VerticalAlignment = VerticalAlignment.Bottom };
        middle.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0x60, 0, 0, 0)), Margin = new Thickness(-7, 1, -7, -15) });
        middle.Children.Add(new Ellipse { Fill = GymLook.Metal(3) });
        middle.Children.Add(new Ellipse { Fill = new SolidColorBrush(GymLook.Ink), Margin = new Thickness(Rim - 5) });
        middle.Children.Add(disc);
        var lamps = new Canvas { Width = Size, Height = Size };
        for (int index = 0; index < Bulbs; index++)
        {
            var bulb = new Ellipse { Width = 10, Height = 10 };
            var place = On((index + 0.5) * 360 / Bulbs, Radius - (Rim - 5) / 2);
            Canvas.SetLeft(bulb, place.X - 5);
            Canvas.SetTop(bulb, place.Y - 5);
            bulbs.Add(bulb);
            lamps.Children.Add(bulb);
        }
        middle.Children.Add(lamps);
        middle.Children.Add(new Ellipse { Width = 100, Height = 100, Fill = GymLook.Metal(3) });
        middle.Children.Add(new Ellipse { Width = 84, Height = 84, Fill = new SolidColorBrush(Color.FromRgb(0x1B, 0x1C, 0x31)) });
        middle.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new TextBlock { Text = called, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xBE, 0xC1, 0xD5)), HorizontalAlignment = HorizontalAlignment.Center },
                new TextBlock { Text = $"{number}", FontSize = 34, LineHeight = 36, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(GymLook.Star), HorizontalAlignment = HorizontalAlignment.Center },
            },
        });
        Children.Add(middle);
        Children.Add(new Canvas
        {
            Width = 48, Height = 76, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = kick, RenderTransformOrigin = new Point(0.5, 0.2),
            Children =
            {
                new Path { Data = Geometry.Parse("M0,8 Q24,-6 48,8 L24,72 Z"), Fill = Brushes.White, Stroke = new SolidColorBrush(GymLook.Ink), StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round },
                new Path { Data = new EllipseGeometry(new Point(24, 17), 7, 7), Fill = new SolidColorBrush(GymLook.Bad) },
            },
        });
        Light(0);
    }

    // From the top, as the clock goes.
    private static Point On(double degrees, double far) => new(Radius + far * Math.Sin(degrees * Math.PI / 180), Radius - far * Math.Cos(degrees * Math.PI / 180));

    private static Canvas Piece(AzaharGymRun.Slice slice, double at, double wide, (string Edge, string Middle) tone)
    {
        const double far = Radius - Rim;
        var fill = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(Radius, Radius), GradientOrigin = new Point(Radius, Radius), RadiusX = far, RadiusY = far,
            GradientStops = { new GradientStop(GymLook.Of(tone.Middle), 0.2), new GradientStop(GymLook.Of(tone.Edge), 1) } };
        // Only one thing would be a whole circle, that an arc cannot draw.
        Geometry shape = wide > 359.9 ? new EllipseGeometry(new Point(Radius, Radius), far, far) : new PathGeometry([new PathFigure(new Point(Radius, Radius),
            [new LineSegment(On(at, far), true), new ArcSegment(On(at + wide, far), new Size(far, far), 0, wide > 180, SweepDirection.Clockwise, true)], true)]);
        var piece = new Canvas { Width = Size, Height = Size, Children = { new Path { Data = shape, Fill = fill, Stroke = new SolidColorBrush(GymLook.Ink), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round } } };
        // Drawn as if the slice were at the top, and turned to its place: the picture by the rim and the name from it to the centre.
        var inside = new Canvas { Width = Size, Height = Size, RenderTransform = new RotateTransform(at + wide / 2, Radius, Radius) };
        if (GymLook.Small(slice.Prize, 32) is FrameworkElement picture)
        {
            Canvas.SetLeft(picture, Radius - picture.Width / 2);
            Canvas.SetTop(picture, Rim + 24 - picture.Height / 2);
            inside.Children.Add(picture);
        }
        var label = new TextBlock { Text = slice.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Width = 148, Height = 22, TextAlignment = TextAlignment.Right,
            Foreground = slice.Prize == GymPrize.MasterBall ? new SolidColorBrush(Color.FromRgb(0x20, 0x18, 0x06)) : Brushes.White,
            RenderTransform = new TransformGroup { Children = { new TranslateTransform(-148, -11), new RotateTransform(-90), new TranslateTransform(Radius, Rim + 46) } } };
        inside.Children.Add(label);
        piece.Children.Add(inside);
        return piece;
    }

    // One of every three, and they walk. Null: all.
    private void Light(int? step)
    {
        for (int index = 0; index < bulbs.Count; index++)
            bulbs[index].Fill = step is null || (index + step) % 3 == 0 ? Brushes.LemonChiffon : new SolidColorBrush(Color.FromRgb(0x7D, 0x5A, 0x18));
    }

    // Turns until it stops in this one and leaves it lit.
    public async Task Stop(int which)
    {
        var (from, to) = (starts[which], which + 1 < starts.Count ? starts[which + 1] : 360);
        // Anywhere inside it, never on a line.
        await Roll(360 * 7 - (from + (to - from) * (0.18 + 0.64 * Random.Shared.NextDouble())));
        Light(null);
        for (int index = 0; index < pieces.Count; index++)
            if (index != which) Motion.Fade(pieces[index], 0.28, 350);
    }

    // It slows down until it stops, with a tick on every line it passes.
    private async Task Roll(double angle)
    {
        if (!Motion.Enabled)
        {
            turn.Angle = angle;
            await Task.Delay(400);
            return;
        }
        var end = new TaskCompletionSource();
        var clock = Stopwatch.StartNew();
        var (passed, ticked, last, lamp) = (0, TimeSpan.Zero, TimeSpan.Zero, -1);
        var length = TimeSpan.FromSeconds(6);
        void Frame(object? sender, EventArgs e)
        {
            var part = Math.Min(1, clock.Elapsed / length);
            turn.Angle = angle * (1 - Math.Pow(1 - part, 3.4));
            // Lines that have gone under the pointer.
            var lines = (int)(turn.Angle / 360) * starts.Count + starts.Count(start => start > 0 && 360 - start <= turn.Angle % 360);
            // It goes back to its place at the same pace on any screen.
            kick.Angle = lines != passed ? -16 : kick.Angle * Math.Pow(0.0002, (clock.Elapsed - last).TotalSeconds);
            last = clock.Elapsed;
            if (lines != passed && clock.Elapsed - ticked > TimeSpan.FromMilliseconds(70))
            {
                Sounds.Play(Sounds.Kind.Move);
                ticked = clock.Elapsed;
            }
            passed = lines;
            if ((int)(turn.Angle / 40) is var step && step != lamp) Light(lamp = step);
            if (part < 1) return;
            CompositionTarget.Rendering -= Frame;
            kick.Angle = 0;
            end.TrySetResult();
        }
        CompositionTarget.Rendering += Frame;
        await end.Task;
        await Task.Delay(450);
    }
}
