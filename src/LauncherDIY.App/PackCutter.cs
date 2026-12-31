using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// The pack in the middle of the screen, waiting to be cut: the pointer goes along the dotted line and the strip comes
// off behind it, from either side. With the arrows it is cut little by little.
internal sealed class PackCutter : FrameworkElement
{
    private const double Wide = PackArt.Wide, Tall = PackArt.Tall, Cut = PackArt.Cut, CardWide = 138, CardTall = CardWide * 1.4;
    private const double Reach = 42, Over = 1.25;
    // What is written below, and its button.
    private const double Foot = 96;

    private const double Turning = 0.95;

    private readonly bool several;
    private readonly Sparks sparks;
    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly ImageSource back;
    // As it is seen now, and the golden one that it turns out to be.
    private ImageSource pack;
    private ImageSource? gold;
    private readonly TaskCompletionSource done = new();
    private double time, calm = 1, goal, tip, after = -1, start, nudge, shine;
    // From the left, 1; from the right, -1.
    private int way;
    private bool pressed, turned;

    // Golden: it comes in like the rest and soon shows what it is.
    public PackCutter(PackLook look, bool several, bool golden, Sparks sparks)
    {
        (this.several, this.sparks) = (several, sparks);
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        Stylus.SetIsPressAndHoldEnabled(this, false);
        Stylus.SetIsFlicksEnabled(this, false);
        System.Windows.Automation.AutomationProperties.SetName(this, "Sobre cerrado. Córtalo con el ratón o con las flechas");
        pack = PackArt.Picture(new PackArt(look), Wide, Tall, 3, 0);
        if (golden) gold = PackArt.Picture(new PackArt(PackLook.Gold), Wide, Tall, 3, 0);
        back = CardFace.BackPicture(3);
        AddVisualChild(scene);
        clock = new FrameClock(60, 40, Move);
        Loaded += (_, _) => { if (!Motion.Enabled) Reveal(); Draw(); if (Motion.Enabled) clock.Start(); };
        Unloaded += (_, _) => clock.Stop();
        SizeChanged += (_, _) => Draw();
    }

    // When it is open and the cards are out.
    public Task Done => done.Task;

    // The first cut.
    public event Action? Started;

    // It has turned into gold.
    public event Action? Golden;

    private void Reveal()
    {
        if (gold is null) return;
        (pack, gold, shine, turned) = (gold, null, 1, true);
        Golden?.Invoke();
        Sounds.Play(Sounds.Kind.Gold);
        if (!Motion.Enabled) return;
        sparks.Flash(Color.FromRgb(0xFF, 0xE9, 0xA0), 0.5);
        for (var i = 0; i < 3; i++) sparks.Ring(Outside(Wide / 2, Tall / 2), Color.FromRgb(0xFF, 0xD9, 0x66), Wide * Scale * (0.8 + 0.4 * i), i * 0.12);
        sparks.Burst(Outside(Wide / 2, Tall / 2), Color.FromRgb(0xFF, 0xD9, 0x66), 110, 760);
        sparks.Burst(Outside(Wide / 2, Tall / 2), Colors.White, 40, 620);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));
    // It can be reached from anywhere, not only over what is drawn.
    protected override HitTestResult HitTestCore(PointHitTestParameters hit) => new PointHitTestResult(this, hit.HitPoint);

    private double Scale => Math.Max(0.2, Math.Min(Math.Min(Math.Min(ActualHeight * 0.6, (ActualHeight - Foot) * 0.84), 430) / Tall, ActualWidth * 0.6 / Wide));
    private Point Middle => new(ActualWidth / 2, Math.Min(ActualHeight * 0.47, (ActualHeight - Foot) / 2));

    private Point Inside(Point at) => new((at.X - Middle.X) / Scale + Wide / 2, (at.Y - Middle.Y) / Scale + Tall / 2);
    private Point Outside(double x, double y) => new((x - Wide / 2) * Scale + Middle.X, (y - Tall / 2) * Scale + Middle.Y);

    // Where each card was left, how wide it is and how tilted.
    public (Point Middle, double Width, double Angle) Spot(int card)
    {
        var angle = (card - 2) * 7.0;
        return (Outside(Wide / 2 + (card - 2) * 15, Tall / 2 - 34 + Math.Abs(card - 2) * 3), CardWide * Scale, angle);
    }

    // All of it at once, for whoever does not want to cut it.
    public void CutAll()
    {
        if (after >= 0) return;
        if (way == 0) way = 1;
        Advance(1);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (after >= 0) return;
        Focus();
        var at = Inside(e.GetPosition(this));
        (pressed, start) = (CaptureMouse(), at.X);
        // Not on the line: it moves a little to show where.
        if (Math.Abs(at.Y - Cut) > Reach) nudge = 1;
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!pressed || after >= 0) return;
        var at = Inside(e.GetPosition(this));
        if (Math.Abs(at.Y - Cut) > Reach) { if (way == 0) start = at.X; return; }
        if (way == 0)
        {
            if (Math.Abs(at.X - start) < 5) return;
            var to = Math.Sign(at.X - start);
            // It has to begin on the side it comes from.
            if ((to > 0 ? start : Wide - start) > Wide * 0.55) { nudge = 1; return; }
            way = to;
        }
        Advance((way > 0 ? at.X : Wide - at.X) / Wide);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!pressed) return;
        ReleaseMouseCapture();
        // Almost there is enough.
        if (goal > 0.78) Advance(1);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => pressed = false;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (after >= 0 || e.Key is not (Key.Left or Key.Right)) return;
        if (way == 0) way = e.Key == Key.Right ? 1 : -1;
        if (e.Key == (way > 0 ? Key.Right : Key.Left)) Advance(goal + 0.13);
        e.Handled = true;
    }

    private void Advance(double to)
    {
        to = Math.Clamp(to, 0, 1);
        if (to <= goal) return;
        Reveal();
        if (goal == 0) { Started?.Invoke(); Sounds.Play(Sounds.Kind.Tear); }
        goal = to > 0.97 ? 1 : to;
        if (Motion.Enabled) return;
        tip = goal;
        Draw();
        if (goal >= 1) Finish();
    }

    private void Move(double gone)
    {
        time += gone;
        if (time > Turning && gold is not null) Reveal();
        shine = Math.Max(0, shine - gone * 1.4);
        nudge = Math.Max(0, nudge - gone * 1.6);
        if (after >= 0)
        {
            after += gone;
            Draw();
            if (after >= Over) { clock.Stop(); done.TrySetResult(); }
            return;
        }
        // While it is being cut it stays still.
        calm += ((goal > 0 || pressed ? 0 : 1) - calm) * (1 - Math.Exp(-gone * 14));
        var before = tip;
        tip += (goal - tip) * (1 - Math.Exp(-gone * 24));
        if (tip - before > 0.002) sparks.Burst(Outside(TipX, Cut), Color.FromRgb(0xFF, 0xE9, 0xA8), 1 + (int)Math.Min(8, (tip - before) * 90), 330, around: false);
        if (goal >= 1 && tip > 0.985) Finish();
        Draw();
    }

    private double TipX => way < 0 ? Wide * (1 - tip) : Wide * tip;

    private void Finish()
    {
        if (after >= 0) return;
        (tip, after, IsHitTestVisible) = (1, 0, false);
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!Motion.Enabled) { done.TrySetResult(); return; }
        Sounds.Play(Sounds.Kind.Rip);
        sparks.Burst(Outside(Wide / 2, Cut), Color.FromRgb(0xFF, 0xE9, 0xA8), 60, 720, around: false);
        sparks.Flash(Colors.White, 0.38);
    }

    private void Draw()
    {
        if (ActualWidth <= 0) return;
        using var on = scene.RenderOpen();
        var open = after >= 0;
        // It falls into its place, floats and, once open, falls out.
        double enter = Motion.Enabled ? Over2(time) : 1, leave = open ? Part(after, 0.62, 1.1) : 0;
        var scale = Scale;
        double float1 = Math.Sin(time * 1.7) * 5 * calm, tilt = Math.Sin(time * 1.15) * 1.6 * calm + Math.Sin(nudge * 34) * 2.6 * nudge + (gold is null ? 0 : Math.Sin(time * 60) * 2.4 * Part(time, Turning - 0.4, Turning));
        on.PushTransform(new TranslateTransform(Middle.X, Middle.Y + float1 - (1 - enter) * ActualHeight * 0.75));
        on.PushTransform(new RotateTransform(tilt + (1 - enter) * -16));
        on.PushTransform(new ScaleTransform(scale, scale));
        on.PushTransform(new TranslateTransform(-Wide / 2, -Tall / 2));
        // Just before it turns, the light grows.
        var warm = gold is null ? 0 : Part(time, Turning - 0.4, Turning);
        Glow(on, new(Wide / 2, Tall / 2), 230 + 60 * Math.Max(warm, shine), turned || warm > 0 ? Color.FromRgb(0xFF, 0xCF, 0x5A) : Color.FromRgb(0x8E, 0x7B, 0xFF), (turned ? 0.5 + 0.4 * shine : 0.34 + 0.5 * warm) * (1 - leave));

        if (open) Cards(on);
        on.PushOpacity(1 - leave);
        on.PushTransform(new TranslateTransform(0, leave * leave * 330));
        if (several)
            foreach (var (angle, across) in new[] { (-7.0, -13.0), (6.0, 12.0) })
            {
                on.PushTransform(new RotateTransform(angle, Wide / 2 + across, Tall * 0.9));
                on.DrawImage(pack, new Rect(across, 2, Wide, Tall));
                on.DrawRectangle(Ink(Colors.Black, 0.3), null, new Rect(across + 3, 8, Wide - 6, Tall - 12));
                on.Pop();
            }
        double from = way < 0 ? TipX : 0, to = way < 0 ? Wide : TipX;
        if (tip <= 0) on.DrawImage(pack, new Rect(0, 0, Wide, Tall));
        else
        {
            // The light of what is inside.
            var strength = open ? 1 - Part(after, 0.3, 0.9) : 0.35 + 0.5 * tip;
            var light = new RadialGradientBrush { GradientStops = { new(Color.FromArgb((byte)(strength * 240), 255, 250, 225), 0), new(Color.FromArgb((byte)(strength * 130), 255, 232, 160), 0.4), new(Color.FromArgb(0, 255, 225, 140), 1) } };
            light.Freeze();
            on.DrawEllipse(light, null, new((from + to) / 2, Cut), (to - from) * 0.72, open ? 60 + 90 * Out(after, 0, 0.4) : 34 + 26 * tip);
            on.PushClip(Torn(from, to, below: true));
            on.DrawImage(pack, new Rect(0, 0, Wide, Tall));
            on.Pop();
            Edge(on, from, to);
        }
        if (!open) Sheen(on);
        on.Pop();
        on.Pop();
        if (tip > 0) Strip(on, from, to);
        if (!open && enter >= 0.99) Guide(on, from, to);
        on.Pop();
        on.Pop();
        on.Pop();
        on.Pop();
    }

    private static double Over2(double t) => ConsoleIntro.Over(t, 0, 0.62);

    // The five of them come out from behind the front of the pack and open like a fan.
    private void Cards(DrawingContext on)
    {
        for (var i = 0; i < 5; i++)
        {
            double rise = Out(after, 0.16 + i * 0.035, 0.66 + i * 0.035), fan = Part(after, 0.5, 1.05);
            if (rise <= 0) continue;
            double x = Wide / 2 + (i - 2) * 15 * fan, settled = Tall / 2 - 34 + Math.Abs(i - 2) * 3;
            var y = Between(Between(Tall / 2 + 20, Cut - 24, rise), settled, fan);
            on.PushTransform(new RotateTransform((i - 2) * 7 * fan, x, y));
            on.DrawImage(back, new Rect(x - CardWide / 2, y - CardTall / 2, CardWide, CardTall));
            on.Pop();
        }
    }

    // What has been cut: it lifts from the tip and, at the end, flies away.
    private void Strip(DrawingContext on, double from, double to)
    {
        var side = way < 0 ? -1 : 1;
        var gone = Math.Max(0, after);
        var alpha = 1 - Part(gone, 0.25, 0.7);
        if (alpha <= 0) return;
        on.PushOpacity(alpha);
        on.PushTransform(new TranslateTransform(side * gone * 260, gone * -330 + gone * gone * 420));
        on.PushTransform(new RotateTransform(side * (Math.Sqrt(tip) * 15 + gone * 210), Between(TipX, Wide / 2, Math.Min(1, gone * 4)), Cut));
        on.PushClip(Torn(from, to, below: false));
        on.DrawImage(pack, new Rect(0, 0, Wide, Tall));
        on.Pop();
        Edge(on, from, to);
        on.Pop();
        on.Pop();
        on.Pop();
        // What is still held on goes over the light.
        if (tip >= 1) return;
        Glow(on, new(TipX, Cut), 30, Color.FromRgb(0xFF, 0xF3, 0xC4), 0.95);
        Glow(on, new(TipX, Cut), 9, Colors.White, 1);
    }

    private static double EdgeAt(double x)
    {
        var step = Math.Clamp(x / 10, 0, 18);
        int one = (int)step, next = Math.Min(18, one + 1);
        return Cut + (Between(Chance(one, 77), Chance(next, 77), step - one) - 0.5) * 9;
    }

    private static IEnumerable<Point> EdgeOf(double from, double to)
    {
        yield return new(from, EdgeAt(from));
        for (var x = Math.Floor(from / 10) * 10 + 10; x < to; x += 10) yield return new(x, EdgeAt(x));
        yield return new(to, EdgeAt(to));
    }

    // Below: everything but the strip that was cut. If not, only that strip.
    private static StreamGeometry Torn(double from, double to, bool below)
    {
        var part = new StreamGeometry();
        using (var line = part.Open())
        {
            if (below)
            {
                line.BeginFigure(new(-10, Tall + 10), true, true);
                line.LineTo(new(-10, from <= 0 ? EdgeAt(0) : -10), false, false);
                if (from > 0) line.LineTo(new(from, -10), false, false);
                foreach (var at in EdgeOf(from, to)) line.LineTo(at, false, false);
                if (to < Wide) line.LineTo(new(to, -10), false, false);
                line.LineTo(new(Wide + 10, to < Wide ? -10 : EdgeAt(Wide)), false, false);
                line.LineTo(new(Wide + 10, Tall + 10), false, false);
            }
            else
            {
                line.BeginFigure(new(from, -10), true, true);
                foreach (var at in EdgeOf(from, to)) line.LineTo(at, false, false);
                line.LineTo(new(to, -10), false, false);
            }
        }
        part.Freeze();
        return part;
    }

    // The white of the torn paper.
    private static void Edge(DrawingContext on, double from, double to)
    {
        var edge = new StreamGeometry();
        using (var line = edge.Open())
        {
            line.BeginFigure(new(from, EdgeAt(from)), false, false);
            foreach (var at in EdgeOf(from, to)) line.LineTo(at, true, true);
        }
        edge.Freeze();
        on.DrawGeometry(null, Line(Colors.White, 0.85, 1.8), edge);
    }

    // From time to time, a gleam goes over the pack.
    private void Sheen(DrawingContext on)
    {
        var part = time % 3.4 / 0.9;
        if (part >= 1 || time < 0.6 || !Motion.Enabled) return;
        var at = -0.3 + part * 1.6;
        var sheen = new LinearGradientBrush { StartPoint = new(at - 0.2, 0), EndPoint = new(at + 0.2, 0.22) };
        foreach (var (alpha, stop) in new[] { ((byte)0, 0.0), ((byte)0x70, 0.5), ((byte)0, 1.0) }) sheen.GradientStops.Add(new(Color.FromArgb(alpha, 255, 255, 255), stop));
        sheen.Freeze();
        on.DrawRectangle(sheen, null, new Rect(3, 6, Wide - 6, Tall - 12));
    }

    // The dotted line, and a light that shows how to go along it.
    private void Guide(DrawingContext on, double from, double to)
    {
        var dots = new Pen(Ink(Colors.White, 0.95), 2.4) { DashStyle = new DashStyle([0.1, 2.6], 0), DashCap = PenLineCap.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dots.Freeze();
        double left = way > 0 ? to : -12, right = way < 0 ? from : Wide + 12;
        on.DrawLine(Line(Colors.Black, 0.28, 5), new(left, Cut), new(right, Cut));
        on.DrawLine(dots, new(left, Cut), new(right, Cut));
        if (goal > 0 || pressed || !Motion.Enabled) return;
        var part = Math.Min(1, time % 2.1 / 1.25);
        var alpha = Math.Min(Part(part, 0, 0.15), 1 - Part(part, 0.82, 1));
        for (var i = 7; i >= 0; i--)
        {
            var x = Between(-14, Wide + 14, Part(part - i * 0.022, 0, 1));
            Glow(on, new(x, Cut), 17 - i * 1.5, Colors.White, alpha * (0.85 - i * 0.1));
        }
    }
}
