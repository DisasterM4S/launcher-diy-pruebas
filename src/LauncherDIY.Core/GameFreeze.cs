using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace LauncherDIY.Core;

// A game stopped just as it was while the player looks at something else. The whole emulator stops: from behind, most of them still
// listen to the controller. Disposing it makes the game go on.
public sealed class GameFreeze : IDisposable
{
    private static readonly Lock gate = new();
    private static readonly HashSet<GameFreeze> all = [];
    private static string? mark;
    private readonly IntPtr process;
    private readonly IDisposable quiet;
    private bool over;

    private GameFreeze(IntPtr process, IDisposable quiet) => (this.process, this.quiet) = (process, quiet);

    // A game must never stay stopped because Launcher DIY is gone: it goes on when the app closes and, if there was no time for that, the next time it opens.
    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Juego en pausa.txt");
        Recover(mark);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ReleaseAll();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => ReleaseAll();
    }

    public static void Recover(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            // The number of a process is used again by others: it also has to have started then.
            if (File.ReadAllText(path).Split(' ') is [var id, var started] && int.TryParse(id, out var processId) && StartOf(processId) is { } start && start == started.Trim() &&
                OpenProcess(SuspendResume, false, processId) is var left && left != IntPtr.Zero)
            {
                _ = NtResumeProcess(left);
                CloseHandle(left);
            }
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
        }
    }

    // Null when Windows does not let it: then the game goes on behind.
    public static async Task<GameFreeze?> TryAsync(int processId)
    {
        if (!OperatingSystem.IsWindows() || StartOf(processId) is not { } start) return null;
        var process = OpenProcess(SuspendResume, false, processId);
        if (process == IntPtr.Zero) return null;
        var quiet = await AzaharShowdownSession.KeepQuietAsync(processId).ConfigureAwait(false);
        try
        {
            if (mark is not null) File.WriteAllText(mark, $"{processId} {start}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
        }
        var freeze = new GameFreeze(process, quiet);
        lock (gate) all.Add(freeze);
        if (NtSuspendProcess(process) >= 0) return freeze;
        freeze.Dispose();
        return null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (over) return;
            over = true;
            all.Remove(this);
        }
        _ = NtResumeProcess(process);
        CloseHandle(process);
        quiet.Dispose();
        try
        {
            if (mark is not null) File.Delete(mark);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
        }
    }

    // For the instant that something takes: the process has to be open with SuspendResume. Null when Windows does not let it.
    internal static bool? WhileStopped(IntPtr process, Func<bool> work)
    {
        if (NtSuspendProcess(process) < 0) return null;
        try
        {
            return work();
        }
        finally
        {
            _ = NtResumeProcess(process);
        }
    }

    public static void ReleaseAll()
    {
        GameFreeze[] left;
        lock (gate) left = [.. all];
        foreach (var one in left) one.Dispose();
    }

    private static string? StartOf(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    internal const uint SuspendResume = 0x0800;

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr process);
}
