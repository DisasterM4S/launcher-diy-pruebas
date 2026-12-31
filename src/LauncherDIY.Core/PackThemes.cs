using PKHeX.Core;

namespace LauncherDIY.Core;

public enum PackKind { Clasico, Region, Tipo, Juego, Color, Especial }

// What a pack can bring: everything, or only the Pokémon of a region, a type, a colour, a game or something else that they share. All of them cost the same.
public sealed class PackTheme(string id, string name, PackKind kind, IEnumerable<int> species, int type = -1, string about = "")
{
    private readonly Lazy<Dictionary<CardRarity, List<int>>> groups = new(() => species.GroupBy(CardAlbum.RarityOf).ToDictionary(group => group.Key, group => group.ToList()));

    public string Id => id;
    public string Name => name;
    public PackKind Kind => kind;
    // Of the pack of a type; -1 in the rest.
    public int Type => type;
    // Of the special ones: who comes in it.
    public string About => about;
    public IEnumerable<int> Species => groups.Value.Values.SelectMany(group => group);
    public int Count => groups.Value.Values.Sum(group => group.Count);

    // One of that rarity that is not in the pack yet, or of the nearest one that has any left.
    internal int Pick(CardRarity rarity, IReadOnlyCollection<int> taken, Random random)
    {
        foreach (var near in Enum.GetValues<CardRarity>().OrderBy(one => Math.Abs(one - rarity)).ThenBy(one => one))
        {
            var left = groups.Value.GetValueOrDefault(near)?.Where(one => !taken.Contains(one)).ToList();
            if (left is { Count: > 0 }) return left[random.Next(left.Count)];
        }
        throw new InvalidOperationException($"El sobre «{name}» no tiene bastantes Pokémon.");
    }
}

public static class PackThemes
{
    // In the order of their numbers.
    private static readonly string[] TypeNames = ["Normal", "Lucha", "Volador", "Veneno", "Tierra", "Roca", "Bicho", "Fantasma", "Acero", "Fuego", "Agua", "Planta", "Eléctrico", "Psíquico", "Hielo", "Dragón", "Siniestro", "Hada"];

    private static readonly Dictionary<string, GameVersion> Games = new()
    {
        ["Pokémon Rojo"] = GameVersion.RD, ["Pokémon Azul"] = GameVersion.BU, ["Pokémon Amarillo"] = GameVersion.YW, ["Pokémon Oro"] = GameVersion.GD, ["Pokémon Plata"] = GameVersion.SI, ["Pokémon Cristal"] = GameVersion.C,
        ["Pokémon Rubí"] = GameVersion.R, ["Pokémon Zafiro"] = GameVersion.S, ["Pokémon Esmeralda"] = GameVersion.E, ["Pokémon Rojo Fuego"] = GameVersion.FR, ["Pokémon Verde Hoja"] = GameVersion.LG,
        ["Pokémon Diamante"] = GameVersion.D, ["Pokémon Perla"] = GameVersion.P, ["Pokémon Platino"] = GameVersion.Pt, ["Pokémon HeartGold"] = GameVersion.HG, ["Pokémon SoulSilver"] = GameVersion.SS,
        ["Pokémon Negro"] = GameVersion.B, ["Pokémon Blanco"] = GameVersion.W, ["Pokémon Negro 2"] = GameVersion.B2, ["Pokémon Blanco 2"] = GameVersion.W2,
        ["Pokémon X"] = GameVersion.X, ["Pokémon Y"] = GameVersion.Y, ["Pokémon Rubí Omega"] = GameVersion.OR, ["Pokémon Zafiro Alfa"] = GameVersion.AS,
        ["Pokémon Sol"] = GameVersion.SN, ["Pokémon Luna"] = GameVersion.MN, ["Pokémon Ultrasol"] = GameVersion.US, ["Pokémon Ultraluna"] = GameVersion.UM,
    };

    private static readonly Dictionary<string, PackTheme?> Known = [];
    private static readonly Lock Gate = new();

    public static readonly PackTheme Classic = new("clasico", "Clásico", PackKind.Clasico, Enumerable.Range(1, PersonalDex.LastOfAll));

    // Hisui has only seven of its own: they go with the ones of Sinnoh, which is the same place.
    public static readonly IReadOnlyList<PackTheme> Regions = PersonalDex.Regions.Where(region => region.Region != "Hisui")
        .Select(region => new PackTheme($"region-{region.Region}", region.Region == "Sinnoh" ? "Sinnoh e Hisui" : region.Region, PackKind.Region,
            PersonalDex.Regions.Where(one => one == region || region.Region == "Sinnoh" && one.Region == "Hisui").SelectMany(one => Enumerable.Range(one.First, one.Last - one.First + 1)).ToList())).ToList();

    public static readonly IReadOnlyList<PackTheme> Types = TypeNames
        .Select((name, type) => new PackTheme($"tipo-{type}", name, PackKind.Tipo, Enumerable.Range(1, PersonalDex.LastOfAll).Where(species => CardAlbum.TypesOf(species) is var (one, other) && (one == type || other == type)), type)).ToList();

    // As the Pokédex sorts them.
    public static readonly IReadOnlyList<PackTheme> Colors = new[] { "Rojo", "Azul", "Amarillo", "Verde", "Negro", "Marrón", "Morado", "Gris", "Blanco", "Rosa" }
        .Select((name, color) => new PackTheme($"color-{color}", name, PackKind.Color, Enumerable.Range(1, PersonalDex.LastOfAll).Where(species => CardAlbum.ColorOf(species) == color), color)).ToList();

    public static readonly IReadOnlyList<PackTheme> Specials =
    [
        new("especial-iniciales", "Iniciales", PackKind.Especial, new[] { 1, 152, 252, 387, 495, 650, 722, 810, 906 }.SelectMany(first => Enumerable.Range(first, 9)), about: "Los compañeros con los que se empieza y sus evoluciones"),
        new("especial-colosos", "Colosos", PackKind.Especial, new[] { 147, 246, 371, 374, 443, 633, 704, 782, 885, 996 }.SelectMany(first => Enumerable.Range(first, 3)), about: "Los que empiezan débiles y acaban siendo temibles, como Dragonite o Garchomp"),
        new("especial-fosiles", "Fósiles", PackKind.Especial, [.. Enumerable.Range(138, 5), .. Enumerable.Range(345, 4), .. Enumerable.Range(408, 4), .. Enumerable.Range(564, 4), .. Enumerable.Range(696, 4), .. Enumerable.Range(880, 4)], about: "Los que han vuelto de la prehistoria"),
        new("especial-mascotas", "Gatos y perros", PackKind.Especial, [52, 53, 863, 300, 301, 431, 432, 509, 510, 667, 668, 677, 678, 725, 726, 727, 906, 907, 908, 403, 404, 405, 58, 59, 209, 210, 228, 229, 235, 261, 262, 309, 310, 506, 507, 508, 676, 744, 745, 835, 836, 926, 927, 942, 943, 971, 972], about: "Felinos y canes de todas las regiones"),
        new("especial-gigantes", "Gigantes", PackKind.Especial, Enumerable.Range(1, PersonalDex.LastOfAll).Where(species => CardAlbum.HeightOf(species) >= 150), about: "Miden metro y medio o más"),
        new("especial-diminutos", "Diminutos", PackKind.Especial, Enumerable.Range(1, PersonalDex.LastOfAll).Where(species => CardAlbum.HeightOf(species) is > 0 and <= 30), about: "Miden treinta centímetros o menos"),
    ];

    // Title: as in GameLook. The Pokémon that the game gives without randomizing it: caught, given, traded or evolved.
    public static PackTheme? OfGame(string title)
    {
        lock (Gate)
        {
            if (Known.TryGetValue(title, out var known)) return known;
            return Known[title] = Games.TryGetValue(title, out var version) && Obtainable(version) is { Count: > 50 } species ? new($"juego-{title}", title.Replace("Pokémon ", ""), PackKind.Juego, species) : null;
        }
    }

    public static PackTheme Of(string? id) => id is null ? Classic
        : Regions.Concat(Types).Concat(Colors).Concat(Specials).FirstOrDefault(theme => theme.Id == id) ?? (id.StartsWith("juego-", StringComparison.Ordinal) ? OfGame(id["juego-".Length..]) : null) ?? Classic;

    private static List<int> Obtainable(GameVersion version)
    {
        // Without the eggs, which would let everything in.
        var before = EncounterMovesetGenerator.PriorityList;
        try
        {
            EncounterMovesetGenerator.PriorityList = [EncounterTypeGroup.Slot, EncounterTypeGroup.Static, EncounterTypeGroup.Trade];
            var found = new List<int>();
            var last = version.Generation switch { 1 => 151, 2 => 251, 3 => 386, 4 => 493, 5 => 649, 6 => 721, _ => PersonalDex.Last };
            for (ushort species = 1; species <= last; species++)
            {
                var one = EntityBlank.GetBlank(version.Generation);
                (one.Species, one.CurrentLevel, one.Version) = (species, 100, version);
                if (EncounterMovesetGenerator.GenerateEncounters(one, Array.Empty<ushort>(), version).Any(met => met.Species > 0)) found.Add(species);
            }
            return found;
        }
        finally
        {
            EncounterMovesetGenerator.PriorityList = before;
        }
    }
}
