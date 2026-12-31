using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LauncherDIY.App;

// Marks the pace of what moves all the time. It goes with the screen: one of every so many of its frames, always the same, so
// nothing stutters, on battery too. Only with the battery saver of Windows on, a slower timer lets the computer rest.
internal sealed class FrameClock
{
    private readonly DispatcherTimer timer = new();
    private readonly double wanted;
    private readonly Action<double> tick;
    private TimeSpan last;
    // How long a frame of the screen takes, in seconds, and how many have gone by since the last that counted.
    private double frame;
    private double waited;
    private int passed;
    private bool withScreen;

    // Wanted and saving: times per second normally and with the battery saver on. The tick receives the seconds since the one before.
    public FrameClock(double wanted, double saving, Action<double> tick)
    {
        (this.wanted, this.tick) = (wanted, tick);
        timer.Interval = TimeSpan.FromSeconds(1 / saving);
        timer.Tick += (_, _) =>
        {
            tick(Gone(Stopwatch.GetElapsedTime(0)));
            if (!Saving && IsRunning) Follow();
        };
    }

    public bool IsRunning { get; private set; }

    private static long asked = long.MinValue;
    private static bool saving;

    // Asked to Windows every two seconds at most: this is read in every frame.
    private static bool Saving
    {
        get
        {
            var now = Environment.TickCount64;
            if (asked != long.MinValue && now - asked < 2000) return saving;
            asked = now;
            return saving = GetSystemPowerStatus(out var status) && status.Saver == 1;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte Line, Battery, Percent, Saver;
        public int Left, Whole;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    public void Start()
    {
        if (IsRunning) return;
        IsRunning = true;
        Follow();
    }

    public void Stop()
    {
        if (!IsRunning) return;
        IsRunning = false;
        Leave();
    }

    private void Follow()
    {
        Leave();
        (last, frame, waited, passed) = (TimeSpan.Zero, 0, 0, 0);
        withScreen = !Saving;
        if (withScreen) CompositionTarget.Rendering += OnFrame;
        else timer.Start();
    }

    private void Leave()
    {
        timer.Stop();
        if (withScreen) CompositionTarget.Rendering -= OnFrame;
        withScreen = false;
    }

    // After a pause everything goes on from where it was, without a jump.
    private double Gone(TimeSpan now)
    {
        var gone = last == TimeSpan.Zero ? 0 : (now - last).TotalSeconds;
        last = now;
        return Math.Clamp(gone, 0, 0.25);
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        // The same frame can be announced twice.
        if (now == last) return;
        var gone = Gone(now);
        if (gone > 0) frame = frame == 0 ? gone : frame + (gone - frame) * 0.1;
        waited += gone;
        passed++;
        if (passed < Math.Round(1 / wanted / Math.Max(frame, 0.001))) return;
        var since = waited;
        (waited, passed) = (0, 0);
        tick(since);
        if (Saving && IsRunning) Follow();
    }
}
