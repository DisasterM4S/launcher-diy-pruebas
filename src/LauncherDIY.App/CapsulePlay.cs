using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// The machine in the middle of the screen: the token goes in, the player turns the handle until a capsule falls, and
// then pulls its two halves apart. With the arrows, little by little.
internal sealed class CapsulePlay : FrameworkElement
{
    public enum Moment { Token, Handle, Fall, Capsule, Open }

    private const double Whole = 360, Notch = 30, Foot = 96;
    private const double Falls = 1.05, Rises = 0.75, Opens = 0.62;

    private readonly CardRarity rarity;
    private readonly string machine;
    private readonly TokenKind token;
    private readonly Color light;
    private readonly Sparks sparks;
    private readonly DrawingVisual scene = new();
    private readonly FrameClock clock;
    private readonly TaskCompletionSource done = new();
    private Moment moment = Moment.Token;
    // Since the app of it began, and since this moment did.
    private double time, gone;
    // Of the handle: where it has to get to, where it is, and to which side it goes. Stir: how much it moves what is inside.
    private double goal, turn, stir;
    private int way = 1, notch;
    // Of the halves: how much they are pulled, and how much it shows.
    private double pull, gap;
    private bool pressed, alone;
    private Point from;

    public CapsulePlay(CardRarity rarity, string machine, TokenKind token, Sparks sparks)
    {
        (this.rarity, this.machine, this.token, this.sparks, light) = (rarity, machine, token, sparks, CardFace.ColorOf(rarity));
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
        Stylus.SetIsPressAndHoldEnabled(this, false);
        Stylus.SetIsFlicksEnabled(this, false);
        System.Windows.Automation.AutomationProperties.SetName(this, "Máquina de cápsulas. Gira la palanca con el ratón o con las flechas");
        AddVisualChild(scene);
        clock = new FrameClock(60, 40, Move);
        Loaded += (_, _) => { Draw(); if (Motion.Enabled) clock.Start(); else done.TrySetResult(); };
        Unloaded += (_, _) => clock.Stop();
        SizeChanged += (_, _) => Draw();
    }

    // When the capsule is open.
    public Task Done => done.Task;

    // Another thing is asked of the player, or nothing for a while.
    public event Action<Moment>? Came;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? scene : throw new ArgumentOutOfRangeException(nameof(index));
    // It can be reached from anywhere, not only over what is drawn.
    protected override HitTestResult HitTestCore(PointHitTestParameters hit) => new PointHitTestResult(this, hit.HitPoint);

    private bool Rare => rarity >= CardRarity.Epico;
    private double Scale => Math.Max(0.25, Math.Min(Math.Min((ActualHeight - Foot) * 0.9, 620) / CapsuleMachine.Tall, ActualWidth * 0.8 / CapsuleMachine.Wide));
    private Point Middle => new(ActualWidth / 2, (ActualHeight - Foot) / 2);
    private double Radius => Math.Clamp(Math.Min(ActualWidth, ActualHeight - Foot) * 0.2, 46, 150);
    private Point Outside(Point at) => new((at.X - CapsuleMachine.Wide / 2) * Scale + Middle.X, (at.Y - CapsuleMachine.Tall / 2) * Scale + Middle.Y);

    // What this moment asks for, done alone.
    public void Help()
    {
        if (moment is Moment.Token or Moment.Handle or Moment.Capsule) alone = true;
    }

    private void Go(Moment next)
    {
        (moment, gone, pressed, alone) = (next, 0, false, false);
        if (IsMouseCaptured) ReleaseMouseCapture();
        System.Windows.Automation.AutomationProperties.SetName(this, next == Moment.Capsule ? "Cápsula cerrada. Tira de sus dos mitades con el ratón o con las flechas" : "Máquina de cápsulas. Gira la palanca con el ratón o con las flechas");
        Came?.Invoke(next);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        if (moment is Moment.Handle or Moment.Capsule) (pressed, from) = (CaptureMouse(), e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!pressed) return;
        var at = e.GetPosition(this);
        if (moment == Moment.Handle)
        {
            Vector before = from - Outside(CapsuleMachine.Handle), now = at - Outside(CapsuleMachine.Handle);
            from = at;
            // Too near its middle, the smallest move would be half a turn.
            if (before.Length < 10 || now.Length < 10) return;
            var by = Vector.AngleBetween(before, now);
            // The side it is taken to first is the only one: the handle does not go back.
            if (goal < 4) way = by < 0 ? -1 : 1;
            if (by * way > 0) Turn(by * way);
        }
        else if (moment == Moment.Capsule) pull = Math.Clamp(Math.Abs(at.Y - from.Y) / (Radius * 1.25), 0, 1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!pressed) return;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        pressed = false;
        // The halves close again.
        if (moment == Moment.Capsule && pull < 1) pull = 0;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            Help();
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
        e.Handled = true;
        if (moment == Moment.Handle)
        {
            if (goal < 4) way = e.Key is Key.Left ? -1 : 1;
            Turn(45);
        }
        else if (moment == Moment.Capsule) pull = Math.Min(1, pull + 0.22);
    }

    private void Turn(double by) => goal = Math.Min(Whole, goal + by);

    private void Move(double passed)
    {
        time += passed;
        gone += passed;
        stir *= Math.Exp(-passed * 3.2);
        switch (moment)
        {
            case Moment.Token:
                if (gone - passed < 0.5 && gone >= 0.5) Sounds.Play(Sounds.Kind.Coin);
                if (gone < 0.85) break;
                var hurry = alone;
                Go(Moment.Handle);
                alone = hurry;
                break;
            case Moment.Handle:
                if (alone) Turn(passed * 420);
                var before = turn;
                turn += (goal - turn) * (1 - Math.Exp(-passed * 20));
                stir = Math.Min(1, stir + (turn - before) / 150);
                if ((int)(turn / Notch) > notch)
                {
                    notch = (int)(turn / Notch);
                    Sounds.Play(Sounds.Kind.Notch);
                }
                if (goal < Whole || Whole - turn > 2) break;
                turn = Whole;
                stir = 1;
                Go(Moment.Fall);
                break;
            case Moment.Fall:
                if (gone - passed < 0.42 && gone >= 0.42) { Sounds.Play(Sounds.Kind.Land); sparks.Burst(Outside(CapsuleMachine.Tray), light, 26, 420); }
                if (gone < Falls + Rises) break;
                if (Rare)
                {
                    Sounds.Play(Sounds.Kind.Gather);
                    sparks.Gather(Middle, light, rarity == CardRarity.Legendario ? 60 : 34, Radius * 2.6, 0.9);
                }
                Go(Moment.Capsule);
                break;
            case Moment.Capsule:
                if (alone) pull = Math.Min(1, pull + passed * 1.5);
                gap += (pull - gap) * (1 - Math.Exp(-passed * 18));
                if (pull < 1 || gap < 0.94) break;
                Sounds.Play(Sounds.Kind.Pop);
                sparks.Flash(Mix(light, Colors.White, 0.5), Rare ? 0.6 : 0.32);
                sparks.Burst(Middle, light, rarity switch { CardRarity.Comun => 40, CardRarity.Raro => 60, CardRarity.Epico => 100, _ => 160 }, Rare ? 900 : 640);
                if (Rare) for (var i = 0; i < 3; i++) sparks.Ring(Middle, light, Radius * (2.4 + i), i * 0.1);
                IsHitTestVisible = false;
                Go(Moment.Open);
                break;
            case Moment.Open:
                if (gone < Opens) break;
                clock.Stop();
                done.TrySetResult();
                break;
        }
        Draw();
    }

    private void Draw()
    {
        if (ActualWidth <= 0) return;
        using var on = scene.RenderOpen();
        var scale = Scale;
        // The machine comes down into its place, and goes away when the capsule comes out.
        double rise = moment == Moment.Fall ? Part(gone, Falls, Falls + Rises) : moment > Moment.Fall ? 1 : 0, enter = moment == Moment.Token ? Over(time, 0, 0.42) : 1;
        if (rise < 1)
        {
            on.PushOpacity(1 - rise);
            on.PushTransform(new TranslateTransform(Middle.X + Math.Sin(time * 46) * 2.4 * stir * (moment == Moment.Handle ? 1 : 0), Middle.Y - (1 - enter) * ActualHeight * 0.8 + rise * rise * 260));
            on.PushTransform(new ScaleTransform(scale, scale));
            on.PushTransform(new TranslateTransform(-CapsuleMachine.Wide / 2, -CapsuleMachine.Tall / 2));
            Glow(on, new(130, 190), 300, CardFace.Rgb(0x8E7BFF), 0.3);
            CapsuleMachine.Paint(on, machine, time, turn * way, stir, moment != Moment.Fall || rise > 0 ? null : () =>
            {
                var (at, spin) = Falling();
                Glow(on, at, 62, light, 0.85 * Part(gone, 0.25, 0.7));
                CapsuleMachine.Capsule(on, at, 25, spin, light);
            });
            if (moment == Moment.Token) Token(on);
            if (moment == Moment.Handle && goal < 40) Ask(on, Part(gone, 0.15, 0.5) * (1 - goal / 40));
            for (var i = 0; i < 4; i++) on.Pop();
        }
        if (moment == Moment.Fall && rise > 0)
        {
            var start = Outside(Falling().At);
            var at = new Point(Between(start.X, Middle.X, rise), Between(start.Y, Middle.Y, rise) - Math.Sin(rise * Math.PI) * 60);
            Glow(on, at, Radius * 2.2 * rise + 60, light, 0.5);
            CapsuleMachine.Capsule(on, at, Between(25 * scale, Radius, rise), rise * 360 + Falling().Turn * (1 - rise), light);
        }
        if (moment == Moment.Capsule) Closed(on);
        if (moment == Moment.Open)
        {
            var part = Out(gone, 0, Opens);
            Glow(on, Middle, Radius * (1.6 + part * 2.4), Mix(light, Colors.White, 0.5), 1 - Part(gone, 0.25, Opens));
            CapsuleMachine.Capsule(on, Middle, Radius, 0, light, 0.34 + part * 3.2, 1 - Part(gone, 0.25, Opens), part * 1.6);
        }
    }

    private (Point At, double Turn) Falling()
    {
        double fall = Math.Min(1, gone / 0.42), after = Math.Max(0, gone - 0.42);
        var hop = Math.Abs(Math.Sin(after / 0.2 * Math.PI)) * 20 * Math.Max(0, 1 - after / 0.45);
        return (new(CapsuleMachine.Tray.X, 236 + fall * fall * (CapsuleMachine.Tray.Y - 236) - hop), (1 - fall) * -200 - 14 * Math.Max(0, 1 - after / 0.5));
    }

    // It falls from above and goes through the slot.
    private void Token(DrawingContext on)
    {
        double down = Part(gone, 0.36, 0.72), y = Between(-70, 252, down * down);
        on.PushClip(new RectangleGeometry(new Rect(100, -400, 150, 632)));
        on.PushTransform(new ScaleTransform(Math.Max(0.12, Math.Abs(Math.Cos(gone * 9 * (1 - down)))), 1, CapsuleMachine.Slot.X, y));
        if (token != TokenKind.Normal) Glow(on, new(CapsuleMachine.Slot.X, y), 54, token == TokenKind.Oro ? CardFace.Rgb(0xFFD766) : Colors.White, 0.6);
        CapsuleMachine.Token(on, new(CapsuleMachine.Slot.X, y), 20, token);
        on.Pop();
        on.Pop();
    }

    // Around the handle, an arrow that goes where it has to go.
    private void Ask(DrawingContext on, double alpha)
    {
        if (alpha <= 0) return;
        on.PushOpacity(alpha * (0.65 + 0.35 * Math.Sin(time * 5)));
        on.PushTransform(new RotateTransform(time * 110 % 360, CapsuleMachine.Handle.X, CapsuleMachine.Handle.Y));
        const double far = 42;
        Point At(double degrees, double radius) => CapsuleMachine.Handle + new Vector(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180)) * radius;
        foreach (var start in new[] { 0.0, 180 })
        {
            var arc = new StreamGeometry();
            using (var line = arc.Open())
            {
                line.BeginFigure(At(start, far), false, false);
                line.ArcTo(At(start + 100, far), new(far, far), 0, false, SweepDirection.Clockwise, true, true);
                line.BeginFigure(At(start + 122, far), true, true);
                line.LineTo(At(start + 98, far + 11), false, false);
                line.LineTo(At(start + 98, far - 11), false, false);
            }
            arc.Freeze();
            on.DrawGeometry(Brushes.White, Line(Colors.White, 1, 5), arc);
        }
        on.Pop();
        on.Pop();
    }

    // In the middle, waiting to be pulled. The best ones cannot wait.
    private void Closed(DrawingContext on)
    {
        double wait = Rare ? rarity == CardRarity.Legendario ? 1 : 0.6 : 0, shake = wait * (0.35 + 0.65 * Math.Pow(Math.Abs(Math.Sin(time * 1.9)), 6)) + gap * 0.8;
        var at = Middle + new Vector(Math.Sin(time * 71) * 3.4 * shake, Math.Sin(time * 1.8) * 6 * (1 - gap) + Math.Cos(time * 63) * 2.4 * shake);
        Glow(on, at, Radius * (1.7 + gap * 0.9 + wait * 0.3), light, 0.34 + 0.2 * wait + 0.4 * gap);
        var open = 0.34 * gap + wait * 0.035 * (1 + Math.Sin(time * 23));
        // The light that comes out between the two.
        if (open > 0.01)
        {
            var rays = 16;
            for (var i = 0; i < rays; i++)
            {
                double side = i % 2 == 0 ? 0 : Math.PI, angle = side + (Chance(i, 5) - 0.5) * 0.9 + Math.Sin(time * 1.3 + i) * 0.08, far = Radius * (1.25 + Chance(i, 6) * 0.9) * (0.5 + Math.Max(gap, wait * 0.55));
                on.DrawLine(Line(Mix(light, Colors.White, 0.45), (0.2 + 0.5 * gap) * (0.6 + 0.4 * Math.Sin(time * 9 + i * 2)), 3 + Radius * 0.05 * Chance(i, 7)), at, at + new Vector(Math.Cos(angle), Math.Sin(angle)) * far);
            }
            on.DrawEllipse(Ink(Mix(light, Colors.White, 0.8)), null, at, Radius * 0.97, Radius * (open + 0.06));
        }
        CapsuleMachine.Capsule(on, at, Radius, Math.Sin(time * 1.3) * 5 * (1 - gap), light, open);
        // Which way to pull.
        var ask = Part(gone, 0.2, 0.6) * (1 - Math.Min(1, gap * 4));
        if (ask <= 0) return;
        foreach (var side in new[] { -1, 1 })
        {
            var y = at.Y + side * (Radius * 1.32 + 8 + 9 * Math.Sin(time * 4.4));
            foreach (var (row, alpha) in new[] { (0, 0.95), (1, 0.45) })
            {
                var arrow = new StreamGeometry();
                using (var line = arrow.Open())
                {
                    line.BeginFigure(new(at.X - 17, y + side * row * 15), false, false);
                    line.LineTo(new(at.X, y + side * (row * 15 + 13)), true, true);
                    line.LineTo(new(at.X + 17, y + side * row * 15), true, true);
                }
                arrow.Freeze();
                on.DrawGeometry(null, Line(Colors.White, alpha * ask, 5), arrow);
            }
        }
    }
}
