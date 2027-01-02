using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LauncherDIY.App;

// Putting a window of the app over the one of a game, and giving the place back.
internal static class OverGame
{
    // In the middle of the screen of the game, as big as that part of it, with that shape if there is one, and with the keyboard and the controller.
    public static void Show(Window window, IntPtr game, double part, double? shape = null, bool always = false)
    {
        InPixels(() => Place(window, game, part, shape, always));
        Take(new WindowInteropHelper(window).Handle);
        window.Activate();
    }

    // With the real pixels of each screen. Otherwise Windows takes a new window for one of the screen where the launcher is, and if that
    // one has another scale it puts it out of place and bigger than it should, even out of sight. The window has to be shown for the first time inside.
    public static void InPixels(Action act)
    {
        var usual = SetThreadDpiAwarenessContext(EachScreen);
        try { act(); }
        finally { if (usual != 0) SetThreadDpiAwarenessContext(usual); }
    }

    private static void Place(Window window, IntPtr game, double part, double? shape, bool always)
    {
        window.Show();
        var handle = new WindowInteropHelper(window).Handle;
        var info = new Screen { Size = Marshal.SizeOf<Screen>() };
        if (GetMonitorInfo(MonitorFromWindow(game == IntPtr.Zero ? handle : game, 2), ref info))
        {
            var (width, height) = (info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top);
            var (w, h) = ((int)(width * part), (int)(height * part));
            if (shape is { } wide) (w, h) = ((int)Math.Min(w, h * wide), (int)Math.Min(h, w / wide));
            var (x, y) = (info.Work.Left + (width - w) / 2, info.Work.Top + (height - h) / 2);
            // Twice: the first one may take it to a screen with another scale.
            SetWindowPos(handle, -1, x, y, w, h, 0x40);
            SetWindowPos(handle, -1, x, y, w, h, 0x40);
            // Over the game, but not over whatever comes after.
            if (!always) SetWindowPos(handle, -2, 0, 0, 0, 0, 0x43);
        }
    }

    public static void Take(IntPtr window)
    {
        // Windows only lets the program in front give its place away: for a moment both share it.
        var front = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var mine = GetCurrentThreadId();
        var together = front != 0 && front != mine && AttachThreadInput(mine, front, true);
        SetForegroundWindow(window);
        if (together) AttachThreadInput(mine, front, false);
    }

    // The button that closed it is not for the game.
    public static async Task Released()
    {
        var pad = new GamePad();
        for (var waited = 0; waited < 1500 && pad.Held().Count > 0; waited += 30) await Task.Delay(30);
    }

    // While a window of the app is still in front, it can choose who comes after it: that one closes in between.
    public static async Task Give(IntPtr game, Action close)
    {
        SetForegroundWindow(game);
        close();
        for (var waited = 0; waited < 1000 && GetForegroundWindow() != game; waited += 50) await Task.Delay(50);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Screen { public int Size; public Edges All, Work; public uint Flags; }

    private const nint EachScreen = -4;

    [DllImport("user32.dll")]
    private static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint which);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref Screen info);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint from, uint to, bool together);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
