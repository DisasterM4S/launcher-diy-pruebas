using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// The machine of the capsules, still. CapsulePlay is the one that is played with.
internal sealed class CapsuleMachine : FrameworkElement
{
    public const double Wide = 260, Tall = 380;
    // Where its handle turns, where the token goes in and where the capsule comes out.
    public static readonly Point Handle = new(76, 246), Slot = new(174, 232), Tray = new(175, 316);
    private static readonly Color[] Paints = [CardFace.Rgb(0xFF5B6E), CardFace.Rgb(0xFFB33F), CardFace.Rgb(0x5FDC7C), CardFace.Rgb(0x4FB4FF), CardFace.Rgb(0xB07BFF), CardFace.Rgb(0xFF7AC6)];

    // Round: the corners of its glass. Trim: its rim and its handle.
    private sealed record Look(Color Top, Color Low, Color Dark, Color Trim, double Round, Color[] Paints);

    private static readonly Look Classic = new(CardFace.Rgb(0xF0575F), CardFace.Rgb(0xB12A3D), CardFace.Rgb(0x7E1B2C), Colors.White, 88, Paints);
    private static readonly Dictionary<string, Look> Looks = new()
    {
        ["estilo"] = new(CardFace.Rgb(0x9B6BFF), CardFace.Rgb(0x5A34B8), CardFace.Rgb(0x36207A), CardFace.Rgb(0xF1E9FF), 56, [CardFace.Rgb(0xC79BFF), CardFace.Rgb(0xFF9BD8), CardFace.Rgb(0x8FD0FF), CardFace.Rgb(0x9BF0CF), CardFace.Rgb(0xFFD79B), CardFace.Rgb(0xB9A8FF)]),
        ["cartas"] = new(CardFace.Rgb(0x3F9BF0), CardFace.Rgb(0x1F5AAE), CardFace.Rgb(0x123A75), CardFace.Rgb(0xFFE59A), 24, [CardFace.Rgb(0x4FB4FF), CardFace.Rgb(0xFFD24F), CardFace.Rgb(0x4FE0D2), CardFace.Rgb(0xE8EEFF), CardFace.Rgb(0x6F8BFF), CardFace.Rgb(0xFFB14F)]),
        ["pokemon"] = new(CardFace.Rgb(0xFFCB3D), CardFace.Rgb(0xE8912A), CardFace.Rgb(0x8A4A10), CardFace.Rgb(0xFFFBEA), 95, [CardFace.Rgb(0xE63E45), CardFace.Rgb(0x2F7FD8), CardFace.Rgb(0x3A3C49), CardFace.Rgb(0x7B3FC4), CardFace.Rgb(0x5B9A3C), CardFace.Rgb(0xE63E45)]),
        ["fiesta"] = new(CardFace.Rgb(0x2FC7A6), CardFace.Rgb(0x15806F), CardFace.Rgb(0x0B4F47), CardFace.Rgb(0xFFD6EC), 72, [CardFace.Rgb(0xFF7AC6), CardFace.Rgb(0xF7E85C), CardFace.Rgb(0x5FDC7C), CardFace.Rgb(0x4FB4FF), CardFace.Rgb(0xFF9A4F), CardFace.Rgb(0xB07BFF)]),
    };

    private readonly string machine;

    public CapsuleMachine(string machine) => (this.machine, IsHitTestVisible) = (machine, false);

    protected override Size MeasureOverride(Size available) => new(Wide, Tall);

    public Color Accent => (Looks.GetValueOrDefault(machine) ?? Classic).Top;

    private static readonly DependencyProperty ArrivalProperty = DependencyProperty.Register("Arrival",typeof(double),
        typeof(CapsuleMachine),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));

    public void Settle()
    {
        if (!Motion.Enabled) return;
        Loaded += Begin;
        void Begin(object sender, RoutedEventArgs args)
        {
            Loaded -= Begin;
            if (Motion.Enabled) BeginAnimation(ArrivalProperty, new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(720)) { FillBehavior = FillBehavior.Stop });
        }
    }

    protected override void OnRender(DrawingContext on)
    {
        var t = (double)GetValue(ArrivalProperty);
        Paint(on, machine, (t-1)*.72, 0, .55 * Math.Sin(Math.PI*t) * (1-t));
    }

    // Turn: that of the handle, in degrees. Stir: how much the capsules jump, from 0 to 1. Inside: what is seen in the tray.
    public static void Paint(DrawingContext on, string machine, double time, double turn, double stir, Action? inside = null)
    {
        var look = Looks.GetValueOrDefault(machine) ?? Classic;
        // The glass, with everything that is inside.
        var glass = new Rect(28, 8, 204, 190);
        on.DrawRoundedRectangle(CoverRing.Fade(60, Color.FromRgb(0x33, 0x3A, 0x66), Color.FromRgb(0x1D, 0x21, 0x40)), null, glass, look.Round, look.Round);
        on.PushClip(new RectangleGeometry(glass, look.Round, look.Round));
        Sign(on, machine, time);
        for (var i = 0; i < 27; i++)
        {
            int row = i / 7, column = i % 7;
            var jump = Math.Abs(Math.Sin(time * (6 + Chance(i, 1) * 4) + i)) * (14 + Chance(i, 2) * 44) * stir;
            Capsule(on, new(47 + column * 28 + row % 2 * 13, 180 - row * 26 - jump), 16, i * 47 + turn * (0.2 + Chance(i, 3) * 0.5) + jump * 2, look.Paints[i % 6]);
        }
        on.DrawEllipse(Ink(Colors.White, 0.17), null, new(82, 58), 34, 17);
        on.Pop();
        on.DrawRoundedRectangle(null, Line(Color.FromRgb(0xDF, 0xE6, 0xFF), 0.75, 4), glass, look.Round, look.Round);
        // Its body.
        on.DrawRoundedRectangle(CoverRing.Fade(90, look.Top, look.Low), null, new Rect(20, 186, 220, 172), 18, 18);
        on.DrawRoundedRectangle(Ink(look.Trim, 0.95), null, new Rect(12, 180, 236, 18), 9, 9);
        on.DrawRoundedRectangle(Ink(look.Dark), null, new Rect(36, 356, 188, 14), 6, 6);
        on.DrawEllipse(Ink(look.Trim), Line(look.Dark, 1, 3), Handle, 30, 30);
        for (var i = 0; i < 12; i++)
        {
            var angle = i * Math.PI / 6;
            on.DrawEllipse(Ink(Color.FromRgb(0xB9, 0xBF, 0xD4)), null, Handle + new Vector(Math.Cos(angle), Math.Sin(angle)) * 25.5, 1.4, 1.4);
        }
        on.PushTransform(new RotateTransform(turn, Handle.X, Handle.Y));
        on.DrawRoundedRectangle(CoverRing.Fade(0, Color.FromRgb(0x55, 0x59, 0x74), Color.FromRgb(0x2E, 0x31, 0x44)), null, new Rect(Handle.X - 8, Handle.Y - 27, 16, 54), 7, 7);
        on.DrawEllipse(Ink(look.Top), null, new(Handle.X, Handle.Y - 19), 4, 4);
        on.Pop();
        on.DrawRoundedRectangle(Ink(Color.FromRgb(0x3A, 0x3D, 0x52)), null, new Rect(128, 226, 92, 12), 5, 5);
        var tray = new Rect(134, 268, 82, 76);
        on.DrawRoundedRectangle(Ink(Color.FromRgb(0x15, 0x16, 0x24)), Line(look.Dark, 1, 4), tray, 14, 14);
        if (inside is null) return;
        tray.Inflate(-2, -2);
        on.PushClip(new RectangleGeometry(tray, 12, 12));
        inside();
        on.Pop();
    }

    // Inside the glass, over the capsules: what this one has.
    private static void Sign(DrawingContext on, string machine, double time)
    {
        var at = new Point(130, 54 + Math.Sin(time * 1.6) * 2);
        Glow(on, at, 74, Colors.White, 0.16);
        switch (machine)
        {
            case "estilo":
                // A fan of colours.
                for (var i = 0; i < 5; i++)
                {
                    on.PushTransform(new RotateTransform((i - 2) * 24, at.X, at.Y + 30));
                    on.DrawRoundedRectangle(CoverRing.Fade(90, Mix(Paints[i], Colors.White, 0.35), Paints[i]), Line(Colors.White, 0.9, 1.6), new Rect(at.X - 9, at.Y - 28, 18, 54), 5, 5);
                    on.Pop();
                }
                break;
            case "cartas":
                foreach (var (turn, color) in new[] { (-15.0, 0x4FB4FFu), (12.0, 0xFFC94Au) })
                {
                    on.PushTransform(new RotateTransform(turn, at.X, at.Y + 20));
                    on.DrawRoundedRectangle(CoverRing.Fade(60, Mix(CardFace.Rgb(color), Colors.White, 0.45), CardFace.Rgb(color)), Line(Colors.White, 1, 2.4), new Rect(at.X - 21, at.Y - 29, 42, 58), 5, 5);
                    CardFace.Spark(on, at, 13, Colors.White, 0.95);
                    on.Pop();
                }
                break;
            case "pokemon": Ball(on, at.X, at.Y, 29, -12 + Math.Sin(time * 2.2) * 6); break;
            case "fiesta":
                foreach (var (x, y, size, color) in new[] { (-34.0, 6.0, 13.0, 0xFFF08Au), (0.0, -6.0, 25.0, 0xFF7AC6u), (34.0, 8.0, 13.0, 0x7DF5E1u) }) Patterns.Star(on, at + new Vector(x, y), size, Math.Sin(time * 2 + x) * 12, CardFace.Rgb(color), 1);
                break;
        }
    }

    // A token with its star, face on. Bronze for the plain one.
    public static void Token(DrawingContext on, Point at, double radius, TokenKind kind)
    {
        var (light, main, dark) = kind switch { TokenKind.Plata => (0xFFFFFFu, 0xAEB9CEu, 0x5B6680u), TokenKind.Oro => (0xFFF1B0u, 0xE8AE34u, 0x9A6412u), _ => (0xFFD9B8u, 0xC9814Bu, 0x74401Cu) };
        on.DrawEllipse(CoverRing.Fade(50, CardFace.Rgb(light), CardFace.Rgb(main), Mix(CardFace.Rgb(light), CardFace.Rgb(main), 0.4)), Line(CardFace.Rgb(dark), 1, radius * 0.12), at, radius, radius);
        on.DrawEllipse(null, Line(CardFace.Rgb(dark), 0.7, radius * 0.08), at, radius * 0.7, radius * 0.7);
        if (kind == TokenKind.Normal) CardFace.Spark(on, at, radius * 0.5, CardFace.Rgb(dark), 0.8);
        else Patterns.Star(on, at, radius * 0.46, 0, CardFace.Rgb(dark), 0.85);
    }

    // Two halves, the upper one of glass. Apart: how far each one is from its place, in radii.
    public static void Capsule(DrawingContext on, Point at, double radius, double turn, Color color, double apart = 0, double alpha = 1, double lean = 0)
    {
        if (alpha <= 0.004) return;
        on.PushOpacity(Math.Min(1, alpha));
        on.PushTransform(new TranslateTransform(at.X, at.Y));
        on.PushTransform(new RotateTransform(turn));
        foreach (var side in new[] { 1, -1 })
        {
            var half = new StreamGeometry();
            using (var line = half.Open())
            {
                line.BeginFigure(new(-radius, 0), true, true);
                line.ArcTo(new(radius, 0), new(radius, radius), 0, false, side < 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
            }
            half.Freeze();
            on.PushTransform(new TranslateTransform(side * lean * radius * 0.3, side * apart * radius));
            on.PushTransform(new RotateTransform(side * lean * 40));
            on.DrawGeometry(side < 0 ? CoverRing.Fade(75, Mix(color, Colors.White, 0.5), color, Mix(color, Colors.Black, 0.28)) : CoverRing.Fade(90, Color.FromRgb(0xD7, 0xDB, 0xE8), Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xB4, 0xBA, 0xCF)), Line(Mix(color, Colors.Black, 0.62), 0.9, radius * 0.045), half);
            // Its rim, where one half closes over the other.
            on.DrawRoundedRectangle(Ink(side < 0 ? Mix(color, Colors.Black, 0.2) : Color.FromRgb(0xA5, 0xAC, 0xC4)), null, new Rect(-radius * 1.03, side < 0 ? -radius * 0.09 : 0, radius * 2.06, radius * 0.09), radius * 0.04, radius * 0.04);
            if (side < 0)
            {
                on.PushTransform(new RotateTransform(-32));
                on.DrawEllipse(Ink(Colors.White, 0.6), null, new(-radius * 0.08, -radius * 0.7), radius * 0.26, radius * 0.1);
                on.Pop();
            }
            on.Pop();
            on.Pop();
        }
        on.Pop();
        on.Pop();
        on.Pop();
    }
}
