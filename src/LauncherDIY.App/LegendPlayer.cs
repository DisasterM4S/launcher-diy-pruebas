using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace LauncherDIY.App;

// Moves the cover legend of a game in an Image: the 3DS ones have frames; the pixel sprites give two little hops.
internal sealed class LegendPlayer
{
    private static readonly Dictionary<string, WeakReference<IReadOnlyList<BitmapSource>>> Loaded = [];
    private readonly Image image;
    // The frames were drawn at this pace.
    private const double Pace = 30;
    private readonly FrameClock clock;
    private GameLook? look;
    private IReadOnlyList<BitmapSource> frames = [];
    private double place;
    private int shown;
    private int revision;

    public LegendPlayer(Image image)
    {
        this.image = image;
        // Looked at more often than they change, so that each one comes in on time.
        clock = new FrameClock(4 * Pace, Pace, gone =>
        {
            place = (place + gone * Pace) % frames.Count;
            // By the time, not one after another: late or early, each gesture lasts what it has to.
            var now = (int)place;
            if (now == shown) return;
            shown = now;
            image.SetCurrentValue(Image.SourceProperty, frames[now]);
        });
        image.Unloaded += (_, _) => Stop();
    }

    // Starts, or goes on from where it was.
    public async void Play(GameLook wanted)
    {
        if (!Motion.Enabled) return;
        if (wanted.IsPixelArt)
        {
            Stop();
            Hop();
            return;
        }
        var turn = ++revision;
        if (look != wanted)
        {
            clock.Stop();
            var read = await Task.Run(() => Frames(wanted));
            if (turn != revision) return;
            (look, frames, place, shown) = (wanted, read, 0, 0);
        }
        if (frames.Count > 1 && image.IsLoaded) clock.Start();
    }

    public void Stop()
    {
        revision++;
        clock.Stop();
    }

    private void Hop()
    {
        var jump = new TranslateTransform();
        image.RenderTransform = jump;
        jump.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -8, TimeSpan.FromMilliseconds(130))
        {
            AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private static IReadOnlyList<BitmapSource> Frames(GameLook look)
    {
        lock (Loaded)
        {
            if (Loaded.TryGetValue(look.Legend, out var known) && known.TryGetTarget(out var frames)) return frames;
            frames = look.LegendFrames();
            Loaded[look.Legend] = new(frames);
            return frames;
        }
    }
}
