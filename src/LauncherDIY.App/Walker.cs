using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// A Pokémon won in a capsule that goes from one side to the other over the lower edge of its place, each in its way.
// It likes to be touched. It only spends anything while Live.
internal sealed class Walker : FrameworkElement
{
    private enum Pace { Step, Hop, Heavy, Roll, Float }

    // Of its height, what the Pokémon takes; the rest is to jump.
    private const double Part1 = 0.72;
    private static readonly Dictionary<int, Rect> Filled = [];

    private readonly int species;
    private readonly Pace pace;
    private readonly double speed;
    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly Random random = new();
    private bool live;
    // At and goal: of its middle, from 0 to 1 of the room there is. Joy: what is left of having been touched.
    // Speaks: when it may call again on its own; said: what is left of calling.
    private double time, at = 0.5, goal = 0.5, rest = 1, walked, joy, face = 1, rolled, speaks, said;

    // Now and then it calls without being touched. Not in the samples of the capsules.
    public bool Calls { get; init; }

    public Walker(string id)
    {
        species = int.Parse(id["paseo-".Length..], System.Globalization.CultureInfo.InvariantCulture);
        // Speed: how many of itself it goes every second.
        (pace, speed) = species switch { 143 => (Pace.Heavy, 0.35), 831 => (Pace.Roll, 1.3), 94 or 151 => (Pace.Float, 1), 778 => (Pace.Float, 0.6), 448 => (Pace.Step, 1.2), 54 => (Pace.Step, 0.6),
            129 => (Pace.Hop, 0.3), 132 => (Pace.Hop, 0.45), 149 => (Pace.Heavy, 0.6), 150 or 385 => (Pace.Float, 1.1), 282 => (Pace.Float, 0.7), 658 => (Pace.Hop, 1.8), 1 or 7 or 104 or 393 => (Pace.Step, 0.7), 4 or 52 or 258 or 722 => (Pace.Step, 0.9), 39 or 175 => (Pace.Hop, 0.55), _ => (Pace.Hop, 1.1) };
        Cursor = Cursors.Hand;
        ClipToBounds = false;
        RenderOptions.SetBitmapScalingMode(scene, BitmapScalingMode.HighQuality);
        AddVisualChild(scene);
        clock = new FrameClock(60, 20, Move);
        speaks = 10 + random.NextDouble() * 15;
        SizeChanged += (_, _) => Draw();
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => clock.Stop();
    }

    public bool Live
    {
        get => live;
        set { live = value; Follow(); }
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));

    // Only it can be touched, not the whole way it walks.
    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) => Math.Abs(hit.HitPoint.X - X) < Tall * 0.5 && hit.HitPoint.Y > ActualHeight - Tall * 1.1 && hit.HitPoint.Y <= ActualHeight ? new PointHitTestResult(this, hit.HitPoint) : null;

    private double Tall => ActualHeight * Part1;
    private double Room => Math.Max(0, ActualWidth - Tall * 1.1);
    private double X => Tall * 0.55 + at * Room;

    private void Follow()
    {
        if (live && IsLoaded && Motion.Enabled) clock.Start();
        else clock.Stop();
        Draw();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        joy = 1.5;
        rest = Math.Max(rest, 1.6);
        goal = at;
        speaks = time + 40 + random.NextDouble() * 50;
        Sounds.Cry(species);
        if (!clock.IsRunning) Draw();
    }

    private void Move(double gone)
    {
        time += gone;
        joy = Math.Max(0, joy - gone);
        said = Math.Max(0, said - gone);
        if (rest > 0)
        {
            // It finishes its last turn.
            rolled += (Math.Round(rolled / 360) * 360 - rolled) * (1 - Math.Exp(-gone * 7));
            rest -= gone;
            // Far enough to be a walk.
            if (rest <= 0) goal = (at + 0.3 + random.NextDouble() * 0.4) % 1;
        }
        else if (Room > 0)
        {
            double left = goal - at, step = speed * Tall * gone / Room;
            walked += speed * gone;
            if (pace == Pace.Roll) rolled += speed * gone * 360 / Math.PI * Math.Sign(left);
            face += (Math.Sign(left) - face) * (1 - Math.Exp(-gone * 12));
            if (Math.Abs(left) <= step)
            {
                (at, rest) = (goal, (pace == Pace.Heavy ? 5 : 1.5) + random.NextDouble() * 4);
                if (Calls && time >= speaks)
                {
                    (speaks, said) = (time + 40 + random.NextDouble() * 50, 0.6);
                    Sounds.Cry(species, quiet: true);
                }
            }
            else at += Math.Sign(left) * step;
        }
        Draw();
    }

    private void Draw()
    {
        using var on = scene.RenderOpen();
        if (ActualWidth < 10 || ActualHeight < 10 || EvolutionPage.Sprite(species) is not BitmapSource sprite) return;
        if (!Filled.TryGetValue(species, out var full)) Filled[species] = full = Full(sprite);
        var going = rest <= 0 && Room > 0;
        double wide = Tall * full.Width / full.Height, tall = Tall, up = 0, lean = 0, squash = 0, spin = 0;
        // Those that are wide, no wider than they would be tall.
        if (wide > Tall * 1.15) (wide, tall) = (Tall * 1.15, Tall * 1.15 * full.Height / full.Width);
        switch (pace)
        {
            case Pace.Float: up = Tall * (0.1 + 0.06 * Math.Sin(time * 2.2)); lean = going ? 7 * Math.Sign(goal - at) : 0; break;
            case Pace.Roll: spin = rolled; break;
            case Pace.Hop when going: up = Math.Abs(Math.Sin(walked * Math.PI * 1.7)) * Tall * 0.17; lean = 4 * Math.Sin(walked * Math.PI * 1.7); break;
            case Pace.Step or Pace.Heavy when going: up = Math.Abs(Math.Sin(walked * Math.PI * 2.2)) * Tall * 0.05; lean = 6 * Math.Sin(walked * Math.PI * 2.2); break;
        }
        // Breathing while it stands.
        if (!going && pace != Pace.Float) squash = 0.022 * Math.Sin(time * 2.4);
        if (said > 0) squash -= 0.1 * Math.Sin(said / 0.6 * Math.PI);
        if (joy > 0) up += Math.Abs(Math.Sin(joy / 1.5 * Math.PI * 3)) * Tall * 0.26;
        double x = X, ground = ActualHeight;
        on.DrawEllipse(Ink(Colors.Black, 0.3 * (1 - Math.Min(0.6, up / Tall * 1.5))), null, new(x, ground - 1.5), wide * 0.4 * (1 - up / Tall * 0.5), Math.Max(2, Tall * 0.04));
        on.PushTransform(new TranslateTransform(x, ground - 2 - up));
        if (spin != 0) on.PushTransform(new RotateTransform(spin, 0, -tall / 2));
        else on.PushTransform(new RotateTransform(lean));
        // They are all drawn looking to the left.
        on.PushTransform(new ScaleTransform((face > 0 ? -1 : 1) * Math.Max(0.15, Math.Abs(face)) * (1 - squash), 1 + squash));
        double scale = tall / full.Height;
        on.DrawImage(sprite, new Rect(-(full.X + full.Width / 2) * scale, -(full.Y + full.Height) * scale, sprite.PixelWidth * scale, sprite.PixelHeight * scale));
        on.Pop();
        on.Pop();
        on.Pop();
        if (joy <= 0) return;
        for (var i = 0; i < 3; i++)
        {
            var part = Math.Clamp((1.5 - joy) * 1.2 - i * 0.22, 0, 1);
            if (part is > 0 and < 1) Heart(on, new(x + (i - 1) * Tall * 0.34 + Math.Sin(part * 7 + i) * 3, ground - Tall * (0.95 + part * 0.6)), Tall * 0.12, 1 - part);
        }
    }

    private static void Heart(DrawingContext on, Point at, double size, double alpha)
    {
        var heart = new StreamGeometry();
        using (var line = heart.Open())
        {
            line.BeginFigure(new(at.X, at.Y + size), true, true);
            line.BezierTo(new(at.X - size * 1.6, at.Y - size * 0.1), new(at.X - size * 0.9, at.Y - size * 1.2), new(at.X, at.Y - size * 0.4), false, true);
            line.BezierTo(new(at.X + size * 0.9, at.Y - size * 1.2), new(at.X + size * 1.6, at.Y - size * 0.1), new(at.X, at.Y + size), false, true);
        }
        heart.Freeze();
        on.DrawGeometry(Ink(Color.FromRgb(0xFF, 0x7A, 0x9C), alpha), null, heart);
    }

    // What of the picture is not empty, in its points: its feet have to touch the ground.
    private static Rect Full(BitmapSource picture)
    {
        var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int wide = plain.PixelWidth, tall = plain.PixelHeight, left = wide, top = tall, right = -1, bottom = -1;
        var dots = new byte[wide * tall * 4];
        plain.CopyPixels(dots, wide * 4, 0);
        for (var y = 0; y < tall; y++)
            for (var x = 0; x < wide; x++)
                if (dots[(y * wide + x) * 4 + 3] > 40) (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        return right < 0 ? new(0, 0, wide, tall) : new(left, top, right - left + 1, bottom - top + 1);
    }
}
