using PKHeX.Core;

namespace LauncherDIY.Core;

// A save of a fan game made with Pokémon Essentials: its team, its badges and the time played. Only read, never written.
public sealed record PcSave(string File, DateTime SavedAt, string Trainer, long Money, int Boxed, PokemonProgress Progress)
{
    public int Slot => PcGame.Slot(File);
    public bool Automatic => PcGame.IsAutomatic(File);

    private const int Largest = 64 << 20, DexEntry = 76, DexGrowth = 20;

    // The one written last, which is where the player is.
    public static PcSave? Latest(string game)
    {
        foreach (var file in PcGame.SaveFiles(game).OrderByDescending(System.IO.File.GetLastWriteTimeUtc))
            if (Read(game, file) is { } save) return save;
        return null;
    }

    // Null when it is being written, it is damaged or it is from another kind of game.
    public static PcSave? Read(string game, string file)
    {
        try
        {
            var when = System.IO.File.GetLastWriteTime(file);
            return Of(game, file, ReadShared(file), when);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static byte[] ReadShared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > Largest) throw new InvalidDataException("El guardado es demasiado grande.");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    public static PcSave? Of(string game, string file, byte[] data, DateTime when)
    {
        try
        {
            var parts = RubyMarshal.ReadAll(data);
            return parts is [List<KeyValuePair<object?, object?>> named] ? Named(game, file, named, when) : Numbered(game, file, parts, when);
        }
        // Like in PokemonProgress: a damaged save can fail anywhere, and the card only does without it.
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    // Up to Essentials 18: its parts one after another, and a number for each species.
    private static PcSave? Numbered(string game, string file, List<object?> parts, DateTime when)
    {
        if (parts.OfType<RubyMarshal.Thing>().FirstOrDefault(IsTrainer) is not { } trainer) return null;
        var growth = Growth(game);
        var team = Pokemon(trainer["@party"]).Where(member => RubyMarshal.Number(member["@eggsteps"]) <= 0).Select(member =>
        {
            var species = (int)RubyMarshal.Number(member["@species"]);
            var level = species <= growth.Count && growth[species - 1] is <= 5 and var rate ? Level(member, rate) : 0;
            return new PokemonProgress.Member(species, RubyMarshal.Text(member["@name"]), level, PcGame.Icon(game, species, (int)RubyMarshal.Number(member["@form"])));
        }).ToList();
        // How many times the screen has been drawn: 60 a second, or 40 in the games with the program of RPG Maker itself.
        var frames = parts.Count > 1 && parts[1] is long drawn ? drawn : 0;
        var rate = System.IO.File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(game))!, "mkxp.json")) ? 60 : 40;
        return Make(file, when, trainer, parts.OfType<RubyMarshal.Thing>().FirstOrDefault(thing => thing["@boxes"] is List<object?>), team, frames / (double)rate);
    }

    // From Essentials 19 on: a single table, and a name for each species.
    private static PcSave? Named(string game, string file, List<KeyValuePair<object?, object?>> parts, DateTime when)
    {
        RubyMarshal.Thing? Part(string name) => parts.FirstOrDefault(part => part.Key is string key && key == name).Value as RubyMarshal.Thing;
        if (Part("player") is not { } trainer || !IsTrainer(trainer)) return null;
        var known = PcSpecies.Of(game);
        var team = Pokemon(trainer["@party"]).Where(member => RubyMarshal.Number(member["@steps_to_hatch"]) <= 0).Select(member =>
        {
            var key = RubyMarshal.Text(member["@species"]);
            var species = known.GetValueOrDefault(key);
            var level = RubyMarshal.Number(member["@level"]) is > 0 and <= 1000 and var told ? (int)told : species?.Growth is { } rate ? Level(member, rate) : 0;
            var name = RubyMarshal.Text(member["@name"]) is { Length: > 0 } given ? given : species?.Name is { Length: > 0 } own ? own : key;
            return new PokemonProgress.Member(0, name, level, PcGame.Icon(game, key, (int)RubyMarshal.Number(member["@form"])), key);
        }).ToList();
        var seconds = Part("stats")?["@play_time"] switch { double exact => exact, long whole => whole, _ => 0 };
        return Make(file, when, trainer, Part("storage_system"), team, double.IsFinite(seconds) && seconds > 0 ? seconds : 0);
    }

    private static bool IsTrainer(RubyMarshal.Thing thing) => thing["@party"] is List<object?> && thing["@badges"] is List<object?>;

    private static int Level(RubyMarshal.Thing member, byte rate) => Experience.GetLevel((uint)Math.Clamp(RubyMarshal.Number(member["@exp"]), 0, 2_000_000), rate);

    private static PcSave Make(string file, DateTime when, RubyMarshal.Thing trainer, RubyMarshal.Thing? storage, List<PokemonProgress.Member> team, double seconds)
    {
        var badges = (List<object?>)trainer["@badges"]!;
        var flags = 0;
        for (var i = 0; i < Math.Min(32, badges.Count); i++) if (badges[i] is true) flags |= 1 << i;
        var boxed = (storage?["@boxes"] as List<object?> ?? []).OfType<RubyMarshal.Thing>().Sum(box => Pokemon(box["@pokemon"]).Count());
        return new(file, when, RubyMarshal.Text(trainer["@name"]), RubyMarshal.Number(trainer["@money"]), boxed,
            new PokemonProgress(team, flags, Math.Min(32, badges.Count), seconds, 0));
    }

    private static IEnumerable<RubyMarshal.Thing> Pokemon(object? list) =>
        (list as List<object?> ?? []).OfType<RubyMarshal.Thing>().Where(one => one["@species"] is long and > 0 or string { Length: > 0 });

    // How fast each species grows: the save has the experience but not the level. Empty when this game keeps it in another way.
    private static IReadOnlyList<byte> Growth(string game)
    {
        var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(game))!, "Data", "dexdata.dat");
        if (!System.IO.File.Exists(file)) return [];
        var data = ReadShared(file);
        if (data.Length == 0 || data.Length % DexEntry != 0) return [];
        return Enumerable.Range(0, data.Length / DexEntry).Select(species => data[species * DexEntry + DexGrowth]).ToList();
    }
}
