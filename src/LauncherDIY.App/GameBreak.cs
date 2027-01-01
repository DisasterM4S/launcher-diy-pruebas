using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Launcher DIY over any game: the button on the left of the middle, held for a moment, stops the game and brings the app in front.
// The same button goes back to it.
internal static class GameBreak
{
    // Pressed for less than this it belongs to the game.
    private static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(650);
    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    public static void Start(string dataRoot)
    {
        mark = System.IO.Path.Combine(dataRoot, "Sin abrir sobre el juego.txt");
        Enabled = !File.Exists(mark);
        GameFreeze.Start(dataRoot);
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

    // The game that waits, and what is over it.
    private sealed class Waiting(int processId, IntPtr game, string name, BreakWindow window)
    {
        public readonly int ProcessId = processId;
        public readonly IntPtr Game = game;
        public readonly string Name = name;
        public readonly BreakWindow Window = window;
        public readonly Stopwatch Shown = Stopwatch.StartNew();
        public Task<GameFreeze?> Stopping = Task.FromResult<GameFreeze?>(null);
        public bool Leaving;
    }

    private static volatile Waiting? waiting;

    public static bool On => waiting is not null;

    // The whole app is being used while that game waits. Null when it is over.
    public static event Action<string?>? InLibrary;

    // Until the emulator closes. Open: makes the window, with the one of the game and the controller in use.
    public static Task WatchAsync(int processId, Func<IntPtr, PadKind, Task> open, CancellationToken cancellation)
    {
        var pad = new GamePad();
        var screen = Dispatcher.CurrentDispatcher;
        return Task.Run(() => Watch(pad, screen, processId, open, cancellation), CancellationToken.None);
    }

    private static async Task Watch(GamePad pad, Dispatcher screen, int processId, Func<IntPtr, PadKind, Task> open, CancellationToken cancellation)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            Stopwatch? held = null;
            // It has to be let go before counting again.
            var spent = false;
            while (!process.HasExited)
            {
                await Task.Delay(held is null ? 110 : 40, cancellation).ConfigureAwait(false);
                var front = GetForegroundWindow();
                if (waiting is { } one)
                {
                    (held, spent) = (null, true);
                    // The player has gone to the game by another way, such as Alt+Tab.
                    if (one.ProcessId == processId && one.Shown.ElapsedMilliseconds > 900 && one.Stopping.IsCompleted && (OwnerOf(front) == processId || IsGhost(front)))
                        await screen.InvokeAsync(Return);
                    continue;
                }
                var down = pad.Held();
                if (!Enabled || !down.Contains(PadButton.Sofa))
                {
                    (held, spent) = (null, false);
                    continue;
                }
                // With another button it is a shortcut of the game, or the way to leave it. A stick may be off its centre.
                if (down.Any(button => button > PadButton.Down && button != PadButton.Sofa)) spent = true;
                if (spent || OwnerOf(front) != processId)
                {
                    held = null;
                    continue;
                }
                held ??= Stopwatch.StartNew();
                if (held.Elapsed < Hold) continue;
                (held, spent) = (null, true);
                await await screen.InvokeAsync(() => open(front, pad.Kind));
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally
        {
            _ = screen.BeginInvoke(() => { if (waiting?.ProcessId == processId) Drop(); });
        }
    }

    // The window goes in front first: a game that has stopped does not give its place away.
    public static async Task Begin(int processId, IntPtr game, string name, BreakWindow window)
    {
        var one = waiting = new Waiting(processId, game, name, window);
        window.LeaveRequested += Return;
        PadGuide.Take();
        OverGame.Show(window, game, 0.94);
        one.Stopping = GameFreeze.TryAsync(processId);
        window.Stopped(await one.Stopping is not null);
    }

    public static async void Return()
    {
        if (waiting is not { Leaving: false } one) return;
        one.Leaving = true;
        // It may be in front already.
        if (OwnerOf(GetForegroundWindow()) == Environment.ProcessId)
        {
            Sounds.Play(Sounds.Kind.Back);
            await OverGame.Released();
        }
        (await one.Stopping)?.Dispose();
        if (ReferenceEquals(waiting, one)) await OverGame.Give(one.Game, () => End(one));
    }

    // From the small window to the whole app, with the game still waiting.
    public static void OpenLibrary(MainWindow main)
    {
        if (waiting is not { Leaving: false } one) return;
        main.ComeBack();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        main.Activate();
        one.Window.Leave();
        InLibrary?.Invoke(one.Name);
    }

    // Without going back to the game: it closed, another one is going to open or the app is closing.
    public static void Drop()
    {
        if (waiting is not { } one) return;
        End(one);
        if (one.Stopping.IsCompletedSuccessfully) one.Stopping.Result?.Dispose();
        else one.Stopping.ContinueWith(stopping => stopping.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
    }

    private static void End(Waiting one)
    {
        if (ReferenceEquals(waiting, one)) waiting = null;
        one.Window.Leave();
        InLibrary?.Invoke(null);
    }

    private static int OwnerOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return 0;
        _ = GetWindowThreadProcessId(window, out var owner);
        return owner;
    }

    // What Windows puts in the place of a window that does not answer.
    private static bool IsGhost(IntPtr window)
    {
        var name = new StringBuilder(16);
        return GetClassName(window, name, name.Capacity) > 0 && name.ToString() == "Ghost";
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
}
