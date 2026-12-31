using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// A card face down, that turns over when it is pressed. Under the pointer it leans and its light tells how good it is.
internal sealed class TurnCard : Button
{
    private readonly CardAlbum.Card card;
    private readonly CardFace face;
    private readonly Sparks front, behind;
    private readonly UIElement said;
    private readonly string told;
    private readonly System.Windows.Shapes.Ellipse aura;
    private readonly Viewport3D space = new() { IsHitTestVisible = false };
    private readonly AxisAngleRotation3D turn = new(new(0, 1, 0), 0), leanAcross = new(new(0, 1, 0), 0), leanDown = new(new(1, 0, 0), 0);
    private readonly TranslateTransform3D lift = new();
    private readonly GeometryModel3D behindIt = new(), ofIt = new();
    private readonly TaskCompletionSource done = new();

    // Said: what is written under it, hidden until then. Told: the same and its name, for who listens to it.
    public TurnCard(CardAlbum.Card card, string hidden, string told, UIElement said, Sparks front, Sparks behind)
    {
        (this.card, this.front, this.behind, this.said, this.told) = (card, front, behind, said, told);
        face = new CardFace(card.Species, card.Version, alive: true) { Visibility = Visibility.Hidden };
        said.Opacity = 0;
        aura = new() { Opacity = 0, IsHitTestVisible = false, Margin = new Thickness(-44), Fill = new RadialGradientBrush { GradientStops = { new(Fade(0xF0), 0), new(Fade(0xB0), 0.55), new(Fade(0), 1) } } };
        AutomationProperties.SetName(this, hidden);
        var look = new FrameworkElementFactory(typeof(ContentPresenter));
        Template = new ControlTemplate(typeof(Button)) { VisualTree = look };
        (Padding, Margin, MinWidth, MinHeight, Cursor) = (default, default, 0, 0, Cursors.Hand);
        Content = new Grid { Background = Brushes.Transparent, Children = { aura, face, space } };

        // Leaning goes after turning, so that it is always towards the pointer.
        var moves = new Transform3DGroup { Children = { new RotateTransform3D(turn), new RotateTransform3D(leanAcross), new RotateTransform3D(leanDown), lift } };
        space.Children.Add(new ModelVisual3D { Content = new Model3DGroup { Children = { new AmbientLight(Colors.White), behindIt, ofIt } }, Transform = moves });
        face.SizeChanged += (_, e) => Place(e.NewSize);
        MouseMove += (_, e) => Lean(e.GetPosition(face));
        MouseEnter += (_, _) => Shine(true);
        MouseLeave += (_, _) => { Lean(null); Shine(false); };
        GotKeyboardFocus += (_, _) => Shine(ByKeys);
        LostKeyboardFocus += (_, _) => Shine(IsMouseOver);
    }

    public bool Turned { get; private set; }
    public Task Done => done.Task;
    public bool Great => Special || card.Rarity == CardRarity.Legendario;
    private bool Special => card.Version != CardVersion.Normal;
    // Something great landed.
    public event Action? Landed;

    public static bool ByKeys => InputManager.Current.MostRecentInputDevice is KeyboardDevice;

    private Color Tone => CardFace.ColorOf(card.Rarity, card.Version);
    private Color Fade(byte alpha) => Color.FromArgb(alpha, Tone.R, Tone.G, Tone.B);

    private static DiffuseMaterial Paper(ImageSource picture)
    {
        var brush = new ImageBrush(picture);
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        return new DiffuseMaterial(brush);
    }

    // One unit of the space is one of the screen, where the card rests.
    private void Place(Size size)
    {
        if (size.Width <= 0) return;
        double across = size.Width / 2 + CardFace.Edge * size.Width / CardFace.Wide, down = size.Height / 2 + CardFace.Edge * size.Width / CardFace.Wide;
        // Room around it, for when it comes nearer.
        space.Margin = new Thickness(-size.Width * 0.6, -size.Height * 0.5, -size.Width * 0.6, -size.Height * 0.5);
        double far = size.Width * 4.2, wide = size.Width * 2.2;
        space.Camera = new PerspectiveCamera(new Point3D(0, 0, far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), Math.Atan(wide / 2 / far) * 2 * 180 / Math.PI);
        behindIt.Material = Paper(CardFace.BackPicture(Detail(size.Width)));
        behindIt.Geometry = Sheet(-across, across, down, 0);
        ofIt.Geometry = Sheet(across, -across, down, -0.2);
    }

    private static MeshGeometry3D Sheet(double from, double to, double down, double deep) => new()
    {
        Positions = [new(from, down, deep), new(from, -down, deep), new(to, -down, deep), new(to, down, deep)],
        TextureCoordinates = [new(0, 0), new(0, 1), new(1, 1), new(1, 0)],
        TriangleIndices = [0, 1, 2, 0, 2, 3],
    };

    private void Lean(Point? at)
    {
        if (Turned || !Motion.Enabled || face.ActualWidth <= 0) return;
        var time = TimeSpan.FromMilliseconds(at is null ? 260 : 110);
        double x = at is { } one ? Math.Clamp(one.X / face.ActualWidth - 0.5, -0.5, 0.5) : 0, y = at is { } other ? Math.Clamp(other.Y / face.ActualHeight - 0.5, -0.5, 0.5) : 0;
        leanAcross.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(x * 34, time));
        leanDown.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(y * 26, time));
    }

    private void Shine(bool on)
    {
        if (Turned) return;
        Above(on);
        if (on) Sounds.Play(Sounds.Kind.Move);
        Aura(on ? card.Rarity >= CardRarity.Epico || Special ? 0.95 : 0.6 : 0, 180);
        Lift(on ? 0.32 : 0, 200);
    }

    private void Aura(double to, int milliseconds) => aura.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(Motion.Enabled ? milliseconds : 0)));

    private void Lift(double to, int milliseconds)
    {
        if (Motion.Enabled) lift.BeginAnimation(TranslateTransform3D.OffsetZProperty, new DoubleAnimation(to * face.ActualWidth, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // Over the ones beside it.
    private void Above(bool on)
    {
        if (VisualTreeHelper.GetParent(this) is UIElement parent) Panel.SetZIndex(parent, on ? 2 : 0);
    }

    protected override void OnClick()
    {
        base.OnClick();
        _ = Turn(false);
    }

    // How a card is turned. The better it is, the longer it gathers strength, the more it spins and the more light it gives.
    // Wait and Time: milliseconds. Jump: in widths of the card.
    private sealed record Show(int Wait, double Shake, double Spin, int Time, double Jump, int Sparks, double Force, int Rings);

    private static Show ShowOf(CardAlbum.Card card)
    {
        Show show = card.Rarity switch
        {
            CardRarity.Comun => new(0, 0, 180, 400, 0.45, 0, 0, 1),
            CardRarity.Raro => new(170, 3, 180, 540, 0.8, 26, 420, 1),
            CardRarity.Epico => new(620, 8, 540, 820, 1.1, 64, 640, 2),
            _ => new(1250, 13, 900, 1250, 1.55, 130, 980, 3),
        };
        // A golden one is the best that there is.
        if (card.Version == CardVersion.Dorada) return new(1500, 14, 1260, 1500, 1.7, 220, 1100, 5);
        // Any other special one is always worth waiting for, and one that was already good gets better.
        return card.Version == CardVersion.Normal ? show : show with { Wait = Math.Max(900, show.Wait + 150), Shake = Math.Max(10, show.Shake), Spin = Math.Max(540, show.Spin), Time = Math.Max(950, show.Time), Jump = Math.Max(1.25, show.Jump), Sparks = show.Sparks + 70, Force = Math.Max(800, show.Force), Rings = show.Rings + 2 };
    }

    // Quick: without making it wait, when all of them are turned at once.
    public async Task Turn(bool quick)
    {
        if (Turned) return;
        Turned = true;
        Cursor = null;
        Above(true);
        var best = Special || card.Rarity >= CardRarity.Epico;
        var show = ShowOf(card);
        // The shiny and the full ones, in all the colours.
        Color[] tones = card.Version switch { CardVersion.Normal => [Tone], CardVersion.Dorada => [Tone, Colors.White, CardFace.Rgb(0xFFA62E)], _ => CardFace.Rainbow[..^1] };
        var wide = face.ActualWidth;
        if (Motion.Enabled && IsLoaded)
        {
            ofIt.Material = Paper(CardFace.Picture(new CardFace(card.Species, card.Version), Detail(wide)));
            leanDown.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
            var wait = quick ? show.Wait / 2 : show.Wait;
            if (Great && !quick) Alone(true);
            if (wait == 0) leanAcross.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
            else
            {
                // It gathers strength before it turns.
                Aura(1, wait);
                Lift(best ? 0.55 : 0.4, wait);
                var seconds = wait / 1000.0;
                if (best) foreach (var tone in tones) front.Gather(At(front), tone, (Great ? 90 : 40) / tones.Length, wide * (Great ? 1.9 : 1.3), seconds);
                if (Great) behind.Rays(At(behind), Tone, wide * 2.4, seconds + 3);
                if (best) Sounds.Play(Sounds.Kind.Gather);
                var times = Math.Max(6, wait / 45);
                var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(wait) };
                for (var i = 0; i <= times; i++) shake.KeyFrames.Add(new LinearDoubleKeyFrame(i == 0 || i == times ? 0 : (i % 2 == 0 ? 1 : -1) * show.Shake * i / times, KeyTime.FromPercent((double)i / times)));
                leanAcross.BeginAnimation(AxisAngleRotation3D.AngleProperty, shake);
                await Task.Delay(wait);
            }
            var time = quick ? show.Time * 3 / 4 : show.Time;
            Sounds.Play(Sounds.Kind.Flip);
            if (card.Rarity == CardRarity.Legendario || card.Version == CardVersion.Dorada) behind.Pillar(At(behind), Tone, wide * 1.7, time / 1000.0 + 0.5);
            turn.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(0, show.Spin, TimeSpan.FromMilliseconds(time)) { EasingFunction = new BackEase { Amplitude = 45 / show.Spin, EasingMode = EasingMode.EaseOut } });
            var jump = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(time) };
            jump.KeyFrames.Add(new EasingDoubleKeyFrame(wide * show.Jump, KeyTime.FromPercent(0.4), new SineEase { EasingMode = EasingMode.EaseOut }));
            // The best ones let themselves be seen before they come down.
            jump.KeyFrames.Add(new LinearDoubleKeyFrame(wide * show.Jump, KeyTime.FromPercent(best ? 0.72 : 0.4)));
            jump.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseIn }));
            lift.BeginAnimation(TranslateTransform3D.OffsetZProperty, jump);
            var middle = (int)(time * (best ? 0.5 : 0.4));
            await Task.Delay(middle);
            if (best) foreach (var tone in tones) front.Burst(At(front), tone, show.Sparks / tones.Length, show.Force);
            if (Great) front.Flash(Tone, 0.42);
            await Task.Delay(time - middle + 30);
        }
        // The real one, whose gleam moves.
        face.Visibility = Visibility.Visible;
        space.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(this, told);
        for (var i = 0; i < show.Rings; i++) front.Ring(At(front), tones[i % tones.Length], wide * (0.85 + 0.35 * i), i * 0.1);
        if (show.Sparks > 0) foreach (var tone in tones) front.Burst(At(front), tone, show.Sparks / (best ? 2 : 1) / tones.Length, show.Force * 0.8, around: !Great);
        if (Great)
        {
            Alone(false);
            Landed?.Invoke();
        }
        Sounds.Play(card.Version == CardVersion.Dorada ? Sounds.Kind.Gold : Great ? Sounds.Kind.Medal : best ? Sounds.Kind.Epic : card.Rarity == CardRarity.Raro ? Sounds.Kind.Choose : Sounds.Kind.Land);
        Aura(Great ? 0.75 : best ? 0.5 : 0, 420);
        said.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Motion.Enabled ? 240 : 0)));
        Above(false);
        done.TrySetResult();
    }

    // The ones around it go dark while everybody looks at this one.
    private void Alone(bool on)
    {
        if (VisualTreeHelper.GetParent(this) is not UIElement mine || VisualTreeHelper.GetParent(mine) is not Panel all) return;
        foreach (UIElement other in all.Children)
            if (other != mine) other.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 0.28 : 1, TimeSpan.FromMilliseconds(on ? 380 : 300)));
    }

    // As sharp as it is going to be seen, and no more: with too much, the thin lines break.
    private double Detail(double wide) => Math.Clamp(Math.Ceiling(wide / CardFace.Wide * VisualTreeHelper.GetDpi(this).PixelsPerDip * 1.25 * 4) / 4, 0.5, 4);

    private Point At(UIElement layer) => face.TranslatePoint(new(face.ActualWidth / 2, face.ActualHeight / 2), layer);
}
