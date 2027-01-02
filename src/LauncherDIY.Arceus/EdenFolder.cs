namespace LauncherDIY.Arceus;

// Where an Eden keeps its things: beside it, if it has a folder "user" there, or in that of the user of Windows.
public sealed class EdenFolder(string executable)
{
    public string User { get; } = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "user") is var beside && Directory.Exists(beside) ? beside
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "eden");

    public string Settings => Path.Combine(User, "config", "qt-config.ini");
    public string Keys => Path.Combine(User, "keys");
    public string Nand => Place("nand_directory") ?? Path.Combine(User, "nand");
    // Where it keeps the saves of the games.
    public string Saves => Path.Combine(Place("save_directory") is { } own ? Path.Combine(own, "user") : Path.Combine(Nand, "user"), "save");

    public static bool Is(string? executable) => string.Equals(Path.GetFileName(executable), "eden.exe", StringComparison.OrdinalIgnoreCase);

    // Null when it is the usual one.
    private string? Place(string setting)
    {
        if (!File.Exists(Settings)) return null;
        string? value = null;
        foreach (var line in File.ReadLines(Settings))
            if (line.StartsWith(setting + "\\default=true", StringComparison.Ordinal)) return null;
            else if (line.StartsWith(setting + "=", StringComparison.Ordinal)) value = line[(setting.Length + 1)..].Trim().Trim('"');
        return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
    }

    // Writes where the folders are. What is not there yet is added.
    public static void SetPlaces(string settings, IReadOnlyDictionary<string, string> places)
    {
        const string section = "[Data%20Storage]";
        var lines = File.Exists(settings) ? File.ReadAllLines(settings).ToList() : [];
        foreach (var (name, place) in places)
        {
            lines.RemoveAll(line => line.StartsWith(name + "=", StringComparison.Ordinal) || line.StartsWith(name + "\\default=", StringComparison.Ordinal));
            int at = lines.IndexOf(section);
            if (at < 0)
            {
                lines.Add(section);
                at = lines.Count - 1;
            }
            lines.InsertRange(at + 1, [name + "\\default=false", $"{name}={place.Replace('\\', '/')}"]);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllLines(settings, lines);
    }
}
