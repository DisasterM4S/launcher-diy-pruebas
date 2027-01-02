using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LauncherDIY.Arceus;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Where every Pokémon of a game is found, as DiyPokemonPlaces.java reads it from the game itself: in a variant, the
// randomized ones. It comes with the place names of the randomizer, in English, which here become the official ones.
public sealed class WildAtlas
{
    // When: empty for the whole day.
    public sealed record Spot(int Species, string Place, string How, string When, int Low, int High)
    {
        public string Levels => Low == High ? $"Nv. {Low}" : $"Nv. {Low}–{High}";
    }

    public sealed record Fixed(int Species, int Level);
    public sealed record Trade(int Wanted, int Given);

    public IReadOnlyList<Spot> Spots { get; private init; } = [];
    public IReadOnlyList<Fixed> Unique { get; private init; } = [];
    public IReadOnlyList<int> Starters { get; private init; } = [];
    public IReadOnlyList<Trade> Trades { get; private init; } = [];
    private ILookup<int, int> Before { get; init; } = Array.Empty<int>().ToLookup(one => one);

    // Places in the order of the game.
    public IEnumerable<string> Places => Spots.Select(spot => spot.Place).Distinct();

    public IEnumerable<int> Species => Spots.Select(spot => spot.Species).Concat(Unique.Select(one => one.Species)).Concat(Starters).Concat(Trades.Select(one => one.Given)).Distinct();

    public bool Has(int species) => Spots.Any(spot => spot.Species == species) || Unique.Any(one => one.Species == species) || Starters.Contains(species) || Trades.Any(one => one.Given == species);

    // The nearest earlier stages that can be had, for a species that is not found anywhere.
    public IReadOnlyList<int> ComesFrom(int species)
    {
        var (seen, now) = (new HashSet<int> { species }, new List<int> { species });
        while (now.Count > 0)
        {
            now = now.SelectMany(one => Before[one]).Where(seen.Add).ToList();
            if (now.Where(Has).ToList() is { Count: > 0 } found) return found;
        }
        return [];
    }

    // Null when the reading is not complete.
    public static WildAtlas? Parse(IEnumerable<string> lines)
    {
        var generation = 0;
        var complete = false;
        List<(string Name, List<(int Species, int Low, int High)> Mons)> sets = [];
        Dictionary<int, int[]> water = [];
        List<Fixed> unique = [];
        List<int> starters = [];
        List<Trade> trades = [];
        List<(int From, int To)> steps = [];
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("DIY_WILD\t", StringComparison.Ordinal))
            {
                var parts = line.Split('\t');
                if (parts.Length < 3) return null;
                sets.Add((parts[1].Trim(), parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(one => Numbers(one, ':')).Where(one => one.Length == 4)
                    .Select(one => (one[0], one[2], one[3])).ToList()));
                continue;
            }
            if (!line.StartsWith("DIY_", StringComparison.Ordinal)) continue;
            var space = line.IndexOf(' ');
            var values = space < 0 ? [] : Numbers(line[(space + 1)..], ' ');
            switch (space < 0 ? line : line[..space])
            {
                case "DIY_GEN" when values.Length == 1: generation = values[0]; break;
                case "DIY_FISH" when values.Length > 1: water[values[0]] = values[1..]; break;
                case "DIY_FIXED" when values.Length == 2: unique.Add(new(values[0], values[1])); break;
                case "DIY_STARTER" when values.Length == 1: starters.Add(values[0]); break;
                case "DIY_TRADE" when values.Length == 2: trades.Add(new(values[0], values[1])); break;
                case "DIY_EVO" when values.Length == 2: steps.Add((values[0], values[1])); break;
                case "DIY_END": complete = true; break;
            }
        }
        if (!complete || generation is < 1 or > 7) return null;

        var names = new PlaceNames(generation);
        // The groups of places of the second generation also count those without water: only where one can surf is there any.
        var wet = sets.Where(set => set.Name.EndsWith(" Surfing", StringComparison.Ordinal)).Select(set => names.Of(set.Name[..^8])).ToHashSet();
        var spots = new List<Spot>();
        foreach (var (name, mons) in sets)
        {
            var (places, how, when) = Read(name, generation, names, water, wet);
            foreach (var place in places)
                spots.AddRange(mons.Where(mon => mon.Species > 0).Select(mon => new Spot(mon.Species, place, how, when, mon.Low, mon.High)));
        }
        return new()
        {
            Spots = Join(spots),
            Unique = unique.Where(one => one.Species > 0).Distinct().ToList(),
            Starters = starters.Distinct().ToList(),
            Trades = trades.Distinct().ToList(),
            Before = steps.Distinct().ToLookup(step => step.To, step => step.From),
        };
    }

    private static int[] Numbers(string text, char mark) => text.Split(mark, StringSplitOptions.RemoveEmptyEntries)
        .Select(one => int.TryParse(one, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : 0).ToArray();

    // The same Pokémon in the same place and way is one line, with all its levels and its times of the day.
    private static List<Spot> Join(List<Spot> spots)
    {
        var order = new Dictionary<string, int>();
        foreach (var spot in spots) order.TryAdd(spot.Place, order.Count);
        string[] day = ["mañana", "día", "tarde", "noche"];
        var times = spots.Select(spot => spot.When).Where(when => day.Contains(when)).ToHashSet();
        return spots.GroupBy(spot => (spot.Species, spot.Place, spot.How)).Select(group =>
        {
            var seen = group.Select(spot => spot.When).ToHashSet();
            var when = seen.Contains("") || times.IsSubsetOf(seen) ? "" : Words(day.Where(seen.Contains).ToList());
            return new Spot(group.Key.Species, group.Key.Place, group.Key.How, when, group.Min(spot => spot.Low), group.Max(spot => spot.High));
        }).OrderBy(spot => order[spot.Place]).ToList();
    }

    private static string Words(List<string> times) => times.Count < 2 ? string.Concat(times) : string.Join(", ", times.SkipLast(1)) + " y " + times[^1];

    // Those of Leyendas Pokémon: Arceus.
    internal static WildAtlas Of(WildReport report)
    {
        var names = GameInfo.GetStrings("es").Gen8a.Met0;
        return new()
        {
            Spots = Join(report.Spots.Select(spot => new Spot(spot.Species, names[spot.Place], spot.How, spot.When, spot.Low, spot.High)).ToList()),
            Unique = report.Gifts.Select(one => new Fixed(one.Species, one.Level)).Distinct().ToList(),
            Starters = report.Starters.Distinct().ToList(),
            Before = report.Steps.ToLookup(step => step.To, step => step.From),
        };
    }

    private static readonly (string End, string How, string When)[] Methods =
    [
        ("Morning Grass/Cave", "Hierba o cueva", "mañana"), ("Day Grass/Cave", "Hierba o cueva", "día"), ("Night Grass/Cave", "Hierba o cueva", "noche"),
        ("Grass/Cave (Morning)", "Hierba o cueva", "mañana"), ("Grass/Cave (Day)", "Hierba o cueva", "día"), ("Grass/Cave (Night)", "Hierba o cueva", "noche"),
        ("Rough Terrain/Tall Grass", "Hierba alta", ""), ("Doubles Grass", "Hierba oscura (dobles)", ""), ("Long Grass", "Hierba alta", ""), ("Grass/Cave", "Hierba o cueva", ""),
        ("Yellow Flowers", "Flores amarillas", ""), ("Purple Flowers", "Flores moradas", ""), ("Red Flowers", "Flores rojas", ""),
        ("Shaking Spots", "Hierba que se mueve o polvo", ""), ("Surfing Spots", "Surf en agua agitada", ""), ("Fishing Spots", "Pesca en agua agitada", ""),
        ("Night Fishing Replacement", "Pesca", "noche"), ("Fishing Swarm", "Pesca en día de aparición masiva", ""),
        ("Old Rod", "Caña Vieja", ""), ("Good Rod", "Caña Buena", ""), ("Super Rod", "Supercaña", ""), ("Fishing", "Pesca", ""), ("Surfing", "Surf", ""), ("Surf", "Surf", ""),
        ("Rock Smash", "Golpe Roca", ""), ("Headbutt", "Golpe Cabeza", ""), ("Swarm/Radar/GBA", "Aparición masiva, Poké Radar o cartucho de GBA", ""), ("Swarms", "Aparición masiva", ""),
        ("Hoenn/Sinnoh Radio", "Con la radio (música de Hoenn o Sinnoh)", ""), ("Common Horde", "Horda", ""), ("Uncommon Horde", "Horda", ""), ("Rare Horde", "Horda", ""),
        ("Rustling Bush Encounter", "Arbusto que se agita", ""),
        ("DexNav Foreign Encounter", "Solo con el DexNav", ""), ("Ceiling Encounter", "Cae del techo", ""), ("Sky Encounter", "Ataca desde el cielo", ""),
        ("Pokemon (via Mr. Backlot)", "Jardín Trofeo, según el día", ""), ("Pokemon (Pre-National Dex)", "Gran Pantano, según el día", ""), ("Pokemon (Post-National Dex)", "Gran Pantano, según el día (con la Pokédex Nacional)", ""),
    ];

    private static (IReadOnlyList<string> Places, string How, string When) Read(string name, int generation, PlaceNames names, Dictionary<int, int[]> water, HashSet<string> wet)
    {
        if (Regex.Match(name, @"^(.+), Table \d+ \((Day|Night)\)$") is { Success: true } alola)
        {
            var berries = alola.Groups[1].Value.EndsWith(", Berry Fields", StringComparison.Ordinal);
            var where = berries ? alola.Groups[1].Value[..^14] : alola.Groups[1].Value;
            return (where.Split(" / ").Select(names.Of).Distinct().ToList(), berries ? "Montones de bayas" : "Salvaje", alola.Groups[2].Value == "Day" ? "día" : "noche");
        }
        if (name.StartsWith("Bug Catching Contest", StringComparison.Ordinal))
            return (["Parque Nacional"], "Concurso de Captura de Bichos" + (name.Contains("Post-National", StringComparison.Ordinal) ? " (con la Pokédex Nacional)" : ""), "");
        if (Regex.Match(name, @"^Fishing Group (\d+)$") is { Success: true } group)
        {
            var places = water.GetValueOrDefault(int.Parse(group.Groups[1].Value, CultureInfo.InvariantCulture), []).Select(names.At).Where(wet.Contains).Distinct().ToList();
            return (places.Count > 0 ? places : ["Pescando en varias zonas"], "Pesca", "");
        }
        if (name.StartsWith("Time-Specific Fishing", StringComparison.Ordinal)) return (["Pescando en varias zonas"], "Pesca, según la hora", "");
        if (name.StartsWith("Headbutt Trees", StringComparison.Ordinal)) return (["Árboles de Johto y Kanto"], "Golpe Cabeza", "");
        if (generation == 1)
        {
            if (Regex.Match(name, @"^(.+?) on (.+)$") is { Success: true } kanto)
                return (kanto.Groups[2].Value.Split(", ").Select(names.Of).Distinct().ToList(), How(kanto.Groups[1].Value.Replace(" Fishing", "", StringComparison.Ordinal)), "");
            if (name.EndsWith("Rod Fishing", StringComparison.Ordinal)) return (["En cualquier agua"], How(name[..^8]), "");
        }
        if (Regex.Match(name, @"^Honey Tree Group (\d+)$") is { Success: true } honey) return (["Árboles de miel"], $"Con miel (grupo {honey.Groups[1].Value})", "");
        // "Route 7 Ceiling Encounter #3"
        var plain = Regex.Replace(name, @" #\d+$", "").Replace("Inside 2 Encounter", "Inside 2", StringComparison.Ordinal);
        foreach (var (end, how, when) in Methods)
            if (plain.EndsWith(end, StringComparison.Ordinal))
                return ([names.Of(plain[..^end.Length].Trim())], how, when);
        return ([names.Of(plain)], "Salvaje", "");

        static string How(string words) => Methods.FirstOrDefault(method => method.End == words).How ?? words;
    }

    // From the English name of a place to the Spanish one, with the tables that also name where each Pokémon was met.
    private sealed class PlaceNames
    {
        private readonly Dictionary<string, string> known = [];
        private readonly string[] spanish;

        public PlaceNames(int generation)
        {
            static string[] Table(string language, int generation)
            {
                var all = GameInfo.GetStrings(language);
                return generation switch { 2 => all.Gen2.Met0, 1 or 3 => all.Gen3.Met0, 4 => all.Gen4.Met0, 5 => all.Gen5.Met0, 6 => all.Gen6.Met0, _ => all.Gen7.Met0 };
            }
            var english = Table("en", generation);
            spanish = Table("es", generation);
            // Whole names first; then those of the place alone, without the part in brackets.
            foreach (var whole in new[] { true, false })
                for (var i = 0; i < Math.Min(english.Length, spanish.Length); i++)
                    if (Fold(whole ? english[i] : Clean(english[i])) is { Length: > 2 } key && spanish[i].Length > 0) known.TryAdd(key, Clean(spanish[i]));
        }

        public string At(int index) => index >= 0 && index < spanish.Length ? Clean(spanish[index]) : "";

        // Rooms and floors go under the name of their place: the last words are left out until there is one.
        public string Of(string name)
        {
            var words = Regex.Replace(name, @"\(.*?\)", "").Replace("[pk]", "Pokémon", StringComparison.Ordinal).Replace("\\c", "", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var start = 0; start < Math.Min(2, words.Length); start++)
                for (var end = words.Length; end > start; end--)
                    if (known.TryGetValue(Fold(string.Concat(words[start..end])), out var found)) return found;
            return name.Contains('?') || words.Length == 0 ? "Zona sin nombre" : string.Join(' ', words);
        }

        private static string Clean(string name) => Regex.Replace(name, @"\s*\([^)]*\)$", "").Trim().Replace("Alm. ", "Almacenes ", StringComparison.Ordinal);

        private static string Fold(string name) => string.Concat(name.Normalize(NormalizationForm.FormD).Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
    }
}
