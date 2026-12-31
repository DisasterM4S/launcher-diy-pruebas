using System.Diagnostics;

namespace LauncherDIY.Core;

// Where the app keeps the library, the covers, the copies… Until 0.3.43 it was called Emulador DIY, and so was this folder.
public static class AppFolders
{
    public const string Name = "Launcher DIY", OldName = "Emulador DIY";

    // Another place for the data, in the tests or in a copy of the app with its own library.
    public static string? Custom =>
        new[] { "LAUNCHER_DIY_DATA_DIR", "EMULADOR_DIY_DATA_DIR" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(folder => !string.IsNullOrWhiteSpace(folder)) is { } custom ? Path.GetFullPath(custom) : null;

    private static string Parent => Environment.GetEnvironmentVariable("LAUNCHER_DIY_LOCAL") is { Length: > 0 } test ? test : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    private static string? settled;

    public static string Root => Custom ?? settled ?? Path.Combine(Parent, Name);

    public static string OldRoot => Custom ?? Path.Combine(Parent, OldName);

    // Once, when the app starts and before anything is read.
    public static void Prepare()
    {
        if (Custom is null) settled = Settle(Parent, TimeSpan.FromSeconds(3));
    }

    // Gives the folder its new name, whole or not at all. If something has it open, the old one goes on being used until the next time.
    public static string Settle(string parent, TimeSpan patience)
    {
        var (old, now) = (Path.Combine(parent, OldName), Path.Combine(parent, Name));
        if (!Directory.Exists(old)) return now;
        // Never over a library, and never leaving one behind.
        if (Directory.Exists(now)) return File.Exists(Path.Combine(old, "biblioteca.json")) && !File.Exists(Path.Combine(now, "biblioteca.json")) ? old : now;
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(200))
        {
            try
            {
                Directory.Move(old, now);
                return now;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (clock.Elapsed < patience) continue;
                Trace.TraceWarning(error.Message);
                return old;
            }
        }
    }
}
