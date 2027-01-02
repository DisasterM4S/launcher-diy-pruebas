using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// Where the emulator of each console keeps the save of a Pokémon game.
public static partial class PokemonSaves
{
    // The file of the save, or where it would be written. Null when the game is not a Pokémon one.
    public static string? SaveFile(Platform platform, string romPath, string? emulator, string store3ds)
    {
        return PokemonGames.Recognize(romPath) is null ? null : AnySaveFile(platform, romPath, emulator, store3ds);
    }

    // The same for any game of the consoles whose emulator keeps one save per game. Null for the others.
    public static string? AnySaveFile(Platform platform, string romPath, string? emulator, string store3ds)
    {
        if (platform.Id == "switch") return PokemonGames.Recognize(romPath) == "Arceus" ? ArceusEden.SaveFile(romPath, emulator) : null;
        if (platform.Id is not ("gb" or "gbc" or "gba" or "ds" or "dsi" or "3ds")) return null;
        if (SsLinkApp.Is(emulator)) return SsLinkApp.SaveFile(romPath);
        if (platform.Id == "3ds") return AzaharSaves.SaveFile(emulator, romPath, store3ds);
        var beside = PokemonProgress.SaveBeside(romPath);
        // A save beside the game counts only while the emulator has not been told to keep them in another folder.
        return SaveFolder(platform, emulator) is { } folder ? Path.Combine(folder, Path.GetFileName(beside)) : beside;
    }

    public static string? FindSave(Platform platform, string romPath, string? emulator, string store3ds) =>
        SaveFile(platform, romPath, emulator, store3ds) is { } file && File.Exists(file) ? file : null;

    // The folder chosen for the saves in the settings of mGBA or melonDS, if any.
    private static string? SaveFolder(Platform platform, string? emulator)
    {
        var (name, setting) = platform.Engine switch { "mGBA" => ("config.ini", MgbaFolder()), "melonDS" => ("melonDS.toml", MelonFolder()), _ => ("", null) };
        if (setting is null) return null;
        var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), platform.Engine, name);
        var portable = emulator is null ? null : Path.Combine(Path.GetDirectoryName(emulator)!, name);
        var settings = portable is not null && File.Exists(portable) ? portable : roaming;
        try
        {
            if (!File.Exists(settings)) return null;
            var match = setting.Match(File.ReadAllText(settings));
            var folder = match.Success ? match.Groups[1].Value.Trim().Replace(@"\\", @"\") : "";
            return folder.Length > 0 && Path.IsPathFullyQualified(folder) && Directory.Exists(folder) ? folder : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^\s*savegamePath\s*=(.*)$", RegexOptions.Multiline)]
    private static partial Regex MgbaFolder();

    [GeneratedRegex(@"^\s*SaveFilePath\s*=\s*[""'](.*?)[""']\s*$", RegexOptions.Multiline)]
    private static partial Regex MelonFolder();

    // An open emulator would write over a save that is put back.
    public static bool EmulatorOpen(Platform platform, string? emulator) => SsLinkApp.Is(emulator) ? SsLinkApp.IsOpen() : EmulatorOpen(platform);

    public static bool EmulatorOpen(Platform platform)
    {
        if (platform.RunsAlone) return PcGame.AnyOpen();
        var running = Process.GetProcessesByName(platform.Engine);
        foreach (var process in running) process.Dispose();
        return running.Length > 0;
    }

    public static string EmulatorName(Platform platform, string? emulator) => SsLinkApp.Is(emulator) ? SsLinkApp.Name : platform.Engine;
}
