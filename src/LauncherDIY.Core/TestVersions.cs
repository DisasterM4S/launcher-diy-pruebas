namespace LauncherDIY.Core;

// The versions that the player and their friends try before anyone else, in a repository of their own. Whoever installs
// one by hand has a version newer than the public one, and from then on the button «Actualizar» offers the next ones.
// It can be turned off in the settings, and then only the public ones are offered. The others never see any of this.
public static class TestVersions
{
    public const string Repository = "DisasterM4S/launcher-diy-pruebas";
    private const string Yes = "sí", No = "no";

    private static string PathIn(string dataRoot) => Path.Combine(dataRoot, "Versiones de prueba.txt");

    // Null when this computer has never had one.
    public static bool? Read(string dataRoot)
    {
        try
        {
            var path = PathIn(dataRoot);
            return File.Exists(path) ? File.ReadAllText(path).Trim() == Yes : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Write(string dataRoot, bool on)
    {
        try
        {
            Directory.CreateDirectory(dataRoot);
            File.WriteAllText(PathIn(dataRoot), on ? Yes : No);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    // Whether this computer gets them, once the newest public version is known (null: GitHub did not answer).
    public static bool Joins(bool? now, Version? published, Version current) => now ?? (published is not null && current > published);

    // The newest of both. The same version in both is the same file, and here the changes from the last one tried are there.
    public static AppUpdates.Release? Newest(AppUpdates.Release? published, AppUpdates.Release? test) =>
        test is null || published is not null && published.Version > test.Version ? published : test;
}
