using System.Diagnostics;
using System.Text.Json;

namespace LauncherDIY.Core;

// SS Link (https://github.com/SamuelFriasNieto/ss-link): Pokémon X and Y with friends. It is another app, that the player installs.
public static class SsLinkApp
{
    public const string Name = "SS Link", Process = "ss-link", Page = "https://github.com/SamuelFriasNieto/ss-link/releases/latest";
    private const string FileName = Process + ".exe";

    // The tests have one of their own.
    private static readonly string? Apart = Environment.GetEnvironmentVariable("LAUNCHER_DIY_SSLINK");

    public static string Installation => Path.Combine(Apart ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sslink");
    public static string Data => Path.Combine(Apart ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Process);

    // It opens .3ds and .cci, and of the 3DS it only knows these two.
    public static bool Plays(string romPath) =>
        Path.GetExtension(romPath).ToLowerInvariant() is ".3ds" or ".cci" && PokemonGames.ByHeader(romPath) is "X" or "Y";

    public static bool Is(string? executable) => FileName.Equals(Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase);

    // The program of the newest version. The one outside of the folders of the versions only opens this one and leaves.
    public static string? Find(string? installation = null)
    {
        try
        {
            var folder = new DirectoryInfo(installation ?? Installation);
            return !folder.Exists ? null : folder.EnumerateDirectories("app-*")
                .Select(version => (Program: Path.Combine(version.FullName, FileName), Number: Version.TryParse(version.Name[4..].Split('-')[0], out var number) ? number : new Version(0, 0)))
                .Where(version => File.Exists(version.Program)).OrderByDescending(version => version.Number).Select(version => version.Program).FirstOrDefault();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Also without it installed: its name is enough to know that the save is not the one of Azahar.
    public static string Program => Find() ?? Path.Combine(Installation, FileName);

    // It only lets itself be opened once: asked again with another game, it comes to the front as it was.
    public static bool IsOpen()
    {
        var open = System.Diagnostics.Process.GetProcessesByName(Process);
        foreach (var process in open) process.Dispose();
        return open.Length > 0;
    }

    // Its core plays in the folder of Azahar, over the save there, when this one does not exist: SS Link only makes it
    // with its first save, which then never comes. So the game is not opened unless the folder is there.
    public static void MakeSaves(string? data = null) => Directory.CreateDirectory(Path.Combine(data ?? Data, "saves"));

    public static ProcessStartInfo StartInfo(string executable, string romPath) => new(executable)
    {
        ArgumentList = { "--rom=" + Path.GetFullPath(romPath) },
        WorkingDirectory = Path.GetDirectoryName(executable)!,
        UseShellExecute = false,
    };

    // The game that it has opened last.
    public static bool IsPlaying(string romPath, string? data = null) =>
        Read(Path.Combine(data ?? Data, "config.json"), config => config.TryGetProperty("lastRom", out var last) && last.ValueKind == JsonValueKind.String && Same(last.GetString()!, romPath));

    // Where it keeps the save of this game, or null while it has not opened it.
    public static string? SaveFile(string romPath, string? data = null)
    {
        string? name = null;
        Read(Path.Combine(data ?? Data, "rom-library.json"), games =>
        {
            foreach (var game in games.EnumerateArray())
                if (game.TryGetProperty("path", out var path) && Same(path.GetString() ?? "", romPath) && !(game.TryGetProperty("removed", out var removed) && removed.ValueKind == JsonValueKind.True) &&
                    game.TryGetProperty("save", out var save)) name = save.GetString();
            return true;
        });
        // A name, never a path.
        return string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name.Contains(':') ? null : Path.Combine(data ?? Data, "saves", name + ".sav");
    }

    private static bool Same(string one, string other)
    {
        try
        {
            return Path.GetFullPath(one).Equals(Path.GetFullPath(other), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static bool Read(string file, Func<JsonElement, bool> look)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream);
            return look(document.RootElement);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return false; // It is not installed, or it is writing it.
        }
    }
}
