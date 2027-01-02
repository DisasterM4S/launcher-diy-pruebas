using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// LB and RB slow down and speed up the games of mGBA and melonDS, a step each time or step by step while they are held, as in Azahar.
internal static class GameSpeed
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(600), Rate = TimeSpan.FromMilliseconds(450);
    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Sin velocidad con el mando.txt");
        Enabled = !File.Exists(mark);
    }

    public static void Turn(bool on)
    {
        Enabled = on;
        try
        {
            if (on) File.Delete(mark);
            else File.WriteAllText(mark, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Before the emulator opens: it reads its keys then. Null when it cannot be done with it.
    public static EmulatorSpeed? Prepare(string platformId, string executable)
    {
        if (!Enabled || !EmulatorSpeed.Supports(platformId)) return null;
        try { return EmulatorSpeed.Prepare(platformId, executable, EmulatorUpdateCatalog.IsRunning(executable)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
            return null;
        }
    }

    public static Task WatchAsync(int processId, EmulatorSpeed speed, CancellationToken cancellation)
    {
        var pad = new GamePad();
        var screen = Dispatcher.CurrentDispatcher;
        return Task.Run(() => Watch(pad, screen, processId, speed, cancellation), CancellationToken.None);
    }

    private static async Task Watch(GamePad pad, Dispatcher screen, int processId, EmulatorSpeed speed, CancellationToken cancellation)
    {
        Label? label = null;
        try
        {
            using var process = Process.GetProcessById(processId);
            var (now, side) = (speed.Normal, 0);
            // What is already down when the game opens does not count until it is let go.
            var next = DateTime.MaxValue;
            while (!process.HasExited)
            {
                await Task.Delay(30, cancellation).ConfigureAwait(false);
                var held = pad.Held();
                var (slower, faster) = speed.Triggers ? pad.Triggers() : (held.Contains(PadButton.Previous), held.Contains(PadButton.Next));
                // The player may have chosen them for leaving the game.
                if (GameExit.Asking(held)) slower = faster = true;
                var way = slower == faster ? 0 : faster ? 1 : -1;
                if (way == 0)
                {
                    // Both at once is for the game, until the two are let go.
                    (side, next) = (0, slower ? DateTime.MaxValue : DateTime.MinValue);
                    continue;
                }
                if (way != side && next != DateTime.MaxValue) next = DateTime.MinValue;
                var front = GetForegroundWindow();
                // Windows tells no window in front in the separate desktop of the tests.
                if (front == IntPtr.Zero && GamePad.Simulated)
                {
                    process.Refresh();
                    front = process.MainWindowHandle;
                }
                if (DateTime.UtcNow < next || GetWindowThreadProcessId(front, out var owner) == 0 || owner != processId) continue;
                next = DateTime.UtcNow + (side == way ? Rate : Delay);
                side = way;
                var to = Math.Clamp(now + way, 0, speed.Steps.Count - 1);
                foreach (var key in speed.Keys(now, to)) await Press(front, key).ConfigureAwait(false);
                now = to;
                await screen.InvokeAsync(() => (label ??= new Label()).Tell(front, speed.Steps[now].Name));
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _ = screen.BeginInvoke(() => label?.Close());
        try { if (!cancellation.IsCancellationRequested) speed.Restore(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.TraceWarning(error.Message); }
    }

    // melonDS looks at the keys once in each frame: a shorter press would be lost.
    private static async Task Press(IntPtr window, ushort key)
    {
        var scan = MapVirtualKey(key, 0) << 16;
        PostMessage(window, 0x100, key, (nint)(1 | scan));
        await Task.Delay(80).ConfigureAwait(false);
        PostMessage(window, 0x101, key, unchecked((nint)(int)(1 | scan | 0xC0000000)));
    }

    // The new speed, for a moment, over the game: neither the keyboard nor the mouse notice it.
    private sealed class Label : Window
    {
        private readonly TextBlock words = new() { FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
        private readonly DispatcherTimer away = new() { Interval = TimeSpan.FromMilliseconds(1100) };

        public Label()
        {
            (Title, WindowStyle, AllowsTransparency, Background) = ("Velocidad", WindowStyle.None, true, Brushes.Transparent);
            (ShowInTaskbar, ShowActivated, Topmost, Focusable, IsHitTestVisible, SizeToContent) = (false, false, true, false, false, SizeToContent.WidthAndHeight);
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Content = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x15, 0x24)), CornerRadius = new CornerRadius(12), Padding = new Thickness(20, 9, 20, 11), Child = words };
            // Never in front, never under the mouse and out of Alt+Tab.
            SourceInitialized += (_, _) => { var own = new WindowInteropHelper(this).Handle; SetWindowLong(own, -20, GetWindowLong(own, -20) | 0x08000000 | 0x20 | 0x80); };
            away.Tick += (_, _) => { away.Stop(); Hide(); };
        }

        public void Tell(IntPtr game, string text) => OverGame.InPixels(() =>
        {
            words.Text = text;
            Show();
            UpdateLayout();
            if (GetWindowRect(game, out var place))
            {
                var window = new WindowInteropHelper(this).Handle;
                // First to its screen, which may have another scale.
                SetWindowPos(window, -1, (place.Left + place.Right) / 2, (place.Top + place.Bottom) / 2, 0, 0, 0x11);
                UpdateLayout();
                GetWindowRect(window, out var own);
                SetWindowPos(window, -1, (place.Left + place.Right - (own.Right - own.Left)) / 2, place.Top + (place.Bottom - place.Top) / 8, 0, 0, 0x11);
            }
            away.Stop();
            away.Start();
        });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Place { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Place place);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr window, uint message, nuint first, nint second);

    [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint code, uint kind);
}
