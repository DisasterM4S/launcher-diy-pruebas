using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;

namespace LauncherDIY.App;

// Leaving a game with the controller: the two buttons of the middle, held for a while over the emulator, close it as its own X would.
internal static class GameExit
{
    // Before this it may be only the game being played.
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);
    // The warning is read while they are held. Letting go is enough to stay.
    public static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    // What the emulators call the button that does close, in the languages they are likely to be in. Not «Cerrar»: it is also the X of the question, which means no.
    private static readonly HashSet<string> Yes = new(StringComparer.CurrentCultureIgnoreCase) { "Sí", "Si", "Yes", "OK", "Aceptar", "Salir", "Exit", "Quit", "Detener", "Stop", "Oui", "Ja", "Sim", "Sì" };
    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Sin salir con el mando.txt");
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

    // Until the emulator closes. True when it was closed from here.
    public static Task<bool> WatchAsync(int processId, string emulator, CancellationToken cancellation)
    {
        var pad = new GamePad();
        var screen = Dispatcher.CurrentDispatcher;
        return Task.Run(() => Watch(pad, screen, processId, emulator, cancellation), CancellationToken.None);
    }

    private static async Task<bool> Watch(GamePad pad, Dispatcher screen, int processId, string emulator, CancellationToken cancellation)
    {
        GameExitNotice? notice = null;
        void Show(Action<GameExitNotice> what) => screen.BeginInvoke(() => what(notice ??= new GameExitNotice()));
        void Hide() => screen.BeginInvoke(() => { notice?.Leave(); notice = null; });
        var asked = false;
        // When it did not close: for a while, asking again is to force it.
        Stopwatch? refused = null;
        try
        {
            using var process = Process.GetProcessById(processId);
            Stopwatch? held = null;
            var (warned, spent) = (false, false);
            while (!process.HasExited)
            {
                await Task.Delay(held is null ? 110 : 40, cancellation).ConfigureAwait(false);
                var window = GetForegroundWindow();
                var both = Enabled && OwnerOf(window) == processId && Both(pad.Held());
                if (!both)
                {
                    if (warned) Hide();
                    (held, warned, spent) = (null, false, false);
                    continue;
                }
                // They have to be let go before counting again.
                if (spent) continue;
                held ??= Stopwatch.StartNew();
                if (!warned && held.Elapsed >= Quiet)
                {
                    warned = true;
                    var (kind, force) = (pad.Kind, refused?.Elapsed < TimeSpan.FromMinutes(1));
                    Show(one => one.Ask(window, kind, emulator, force));
                }
                if (held.Elapsed < Quiet + Hold) continue;
                (warned, spent) = (false, true);
                if (refused?.Elapsed < TimeSpan.FromMinutes(1)) process.Kill();
                asked = true;
                Show(one => one.Say(window, $"Cerrando {emulator}…", ""));
                if (await Close(process, cancellation).ConfigureAwait(false)) break;
                refused = Stopwatch.StartNew();
                Show(one => one.Say(window, $"{emulator} no se cierra", "Puede que esté preguntando algo. Si no responde, mantén otra vez los dos botones para forzar el cierre."));
                await Task.Delay(4500, cancellation).ConfigureAwait(false);
                Hide();
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally
        {
            Hide();
        }
        return asked && !cancellation.IsCancellationRequested;
    }

    // Only those two: with others it is a shortcut of the game, such as the one that restarts it. A stick may be off its centre.
    private static bool Both(IReadOnlySet<PadButton> down) => down.Contains(PadButton.Search) && down.Contains(PadButton.Sofa) && down.All(button => button is PadButton.Search or PadButton.Sofa or <= PadButton.Down);

    // As with the X of its window, so that it puts everything in its place. Some ask first, and the player has already answered.
    private static async Task<bool> Close(Process process, CancellationToken cancellation)
    {
        var clock = Stopwatch.StartNew();
        var again = TimeSpan.Zero;
        while (clock.Elapsed < Patience)
        {
            if (process.HasExited) return true;
            process.Refresh();
            // Some stop the game first and need to be told again to close.
            if (clock.Elapsed >= again && process.CloseMainWindow()) again = clock.Elapsed + TimeSpan.FromSeconds(3);
            try
            {
                Answer(process.Id, process.MainWindowHandle);
            }
            catch (Exception error) when (error is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException or COMException or TimeoutException)
            {
                Trace.TraceWarning(error.Message);
            }
            await Task.Delay(150, cancellation).ConfigureAwait(false);
        }
        return process.HasExited;
    }

    private static void Answer(int processId, IntPtr main)
    {
        var windows = new List<IntPtr>();
        EnumWindows((window, _) =>
        {
            // The question belongs to the window of the game, and has it waiting.
            if (window != main && IsWindowVisible(window) && OwnerOf(window) == processId && GetWindow(window, 4) is var over && over != IntPtr.Zero && !IsWindowEnabled(over)) windows.Add(window);
            return true;
        }, IntPtr.Zero);
        foreach (var window in windows)
            foreach (AutomationElement button in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
            {
                if (!Yes.Contains(button.Current.Name.Replace("&", "").Trim()) || !button.TryGetCurrentPattern(InvokePattern.Pattern, out var press)) continue;
                ((InvokePattern)press).Invoke();
                return;
            }
    }

    public static bool InFront(int processId) => OwnerOf(GetForegroundWindow()) == processId;

    private static int OwnerOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(window, out var owner);
        return (int)owner;
    }

    private delegate bool Each(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Each each, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint which);
}
