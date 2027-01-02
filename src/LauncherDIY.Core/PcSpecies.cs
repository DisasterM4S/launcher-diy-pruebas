namespace LauncherDIY.Core;

// The species of a fan game that calls them by name, as it has them in Data/species.dat.
public sealed record PcSpecies(string Name, byte? Growth)
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<(string, DateTime), IReadOnlyDictionary<string, PcSpecies>> Known = [];

    // Empty when the game has no such file or it is not understood: its save can be read without it.
    public static IReadOnlyDictionary<string, PcSpecies> Of(string game)
    {
        try
        {
            var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(game))!, "Data", "species.dat");
            if (!File.Exists(file)) return new Dictionary<string, PcSpecies>();
            var key = (file, File.GetLastWriteTimeUtc(file));
            lock (Gate)
            {
                if (!Known.TryGetValue(key, out var all)) Known[key] = all = Read(file);
                return all;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new Dictionary<string, PcSpecies>();
        }
    }

    private static Dictionary<string, PcSpecies> Read(string file)
    {
        var all = new Dictionary<string, PcSpecies>();
        foreach (var (id, content) in RubyMarshal.ReadAll(PcSave.ReadShared(file)).FirstOrDefault() as List<KeyValuePair<object?, object?>> ?? [])
            if (id is string key && content is RubyMarshal.Thing species)
                all[key] = new(RubyMarshal.Text(species["@real_name"]), RubyMarshal.Text(species["@growth_rate"]) switch
                {
                    // In the order of PKHeX.
                    "Medium" => 0, "Erratic" => 1, "Fluctuating" => 2, "Parabolic" => 3, "Fast" => 4, "Slow" => 5, _ => null,
                });
        return all;
    }
}
