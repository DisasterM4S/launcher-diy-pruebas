using System.Globalization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Evolution panel: the evolutions of a variant as they are in its ROM (randomized species, trade and item
// evolutions already replaced by the randomizer options), written by the randomizer next to the variant.
public sealed class AzaharEvolutions
{
    public sealed record Stage(int Species, int Form, string Name, IReadOnlyList<Branch> Next);
    // Level is set when the evolution happens just by levelling up (with or without a side condition).
    public sealed record Branch(Stage Target, string Method, int? Level);
    // A Mega Evolution of a species: its form, its name (Mega Charizard X) and how to trigger it.
    public sealed record Mega(int Form, string Name, string Method);

    private sealed record Edge(int FromSpecies, int FromForm, int ToSpecies, int ToForm, string Type, int Extra);

    private readonly List<Edge> edges = [];
    private readonly Dictionary<(int Species, int Form), int[]> abilities = [];
    private readonly Dictionary<(int Species, int Form), int[]> baseStats = [];
    private readonly List<(int Species, int Form, int Method, int Argument)> megas = [];
    private int version;
    // Only when it is read from any game (SpeciesAtlas): the numbers of the items and the places are those of each generation.
    private int generation;
    private bool sinnoh;
    private bool Hisui => generation == 8;
    // Leyendas Pokémon: Arceus: without abilities, and the player chooses when they evolve.
    public bool IsLegends => Hisui;
    // The numbers of its species are changed when it is read; those of the abilities and the items stay as in the game.
    private bool boundless;

    // Older variants were written without abilities or Mega Evolutions: their sidecar is read again from the variant.
    public bool IsCurrent => version >= 4;
    public bool HasAbilities => abilities.Count > 0;
    private readonly GameStrings strings = GameInfo.GetStrings("es");

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Evoluciones.txt");

    public static AzaharEvolutions? Load(string romPath)
    {
        var path = SidecarPath(romPath);
        if (!File.Exists(path)) return null;
        var result = Parse(File.ReadAllLines(path), PokemonGames.IsBoundless(romPath));
        if (PokemonGames.IsPlatinum(romPath)) (result.generation, result.sinnoh) = (4, true);
        return result;
    }

    public static AzaharEvolutions Parse(IEnumerable<string> lines, bool boundless = false)
    {
        var result = new AzaharEvolutions { boundless = boundless };
        // 0: nobody.
        int Species(string text) => boundless ? BoundlessNumbers.National(Number(text)) : Number(text);
        bool header = false;
        foreach (var line in lines)
        {
            // With the name the app had when the game was randomized.
            if (line.StartsWith("# Launcher DIY evoluciones", StringComparison.Ordinal) || line.StartsWith("# Emulador DIY evoluciones", StringComparison.Ordinal))
            {
                header = true;
                result.version = int.TryParse(line["# Launcher DIY evoluciones".Length..].Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var number) ? number : 1;
            }
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0] == "DIY_GEN") result.generation = Number(parts[1]);
            if (boundless && parts.Length > 5 && parts[0] is "E" or "A" or "B" && Species(parts[1]) == 0) continue;
            if (parts.Length == 7 && parts[0] == "E")
                result.edges.Add(new Edge(Species(parts[1]), Number(parts[2]), Species(parts[3]), Number(parts[4]),
                    parts[5], parts[5] == "LEVEL_WITH_OTHER" ? Species(parts[6]) : Number(parts[6])));
            else if (parts.Length == 6 && parts[0] == "A")
                result.abilities[(Species(parts[1]), Number(parts[2]))] = [Number(parts[3]), Number(parts[4]), Number(parts[5])];
            else if (parts.Length == 9 && parts[0] == "B")
                result.baseStats[(Species(parts[1]), Number(parts[2]))] = parts[3..].Select(Number).ToArray();
            else if (parts.Length == 6 && parts[0] == "G")
                result.megas.Add((Number(parts[1]), Number(parts[3]), Number(parts[4]), Number(parts[5])));
        }
        if (!header) throw new InvalidDataException("El archivo de evoluciones está vacío o dañado.");
        return result;
    }

    // Normal abilities (one or two) and the hidden one of a species and form in this variant; empty if unknown.
    public (IReadOnlyList<int> Normal, int Hidden) Abilities(int species, int form)
    {
        if (!abilities.TryGetValue((species, form), out var slots) && !abilities.TryGetValue((species, 0), out slots))
            return ([], 0);
        var normal = slots.Take(2).Where(ability => ability > 0).Distinct().ToList();
        return (normal, slots[2] > 0 && !normal.Contains(slots[2]) ? slots[2] : 0);
    }

    // Base stats (HP, Attack, Defense, Sp. Atk, Sp. Def, Speed) of a species and form in this variant; for
    // sidecars written before they were listed, the original game's.
    public int[] BaseStats(int species, int form)
    {
        if (baseStats.TryGetValue((species, form), out var stats) || baseStats.TryGetValue((species, 0), out stats))
            return stats;
        var info = PersonalTable.AO.GetFormEntry((ushort)species, (byte)form);
        return [info.HP, info.ATK, info.DEF, info.SPA, info.SPD, info.SPE];
    }

    // Charizard and Mewtwo have two (X and Y), told apart by the order of their forms.
    public IReadOnlyList<Mega> Megas(int species)
    {
        var own = megas.Where(mega => mega.Species == species).DistinctBy(mega => mega.Form).OrderBy(mega => mega.Form).ToList();
        return own.Select((mega, index) => new Mega(mega.Form,
            $"Mega {SpeciesName(species)}{(own.Count == 2 ? (index == 0 ? " X" : " Y") : "")}",
            mega.Method == 2 ? $"Conocer {MoveName(mega.Argument > 0 ? mega.Argument : 620)}" : $"Llevar {ItemName(mega.Argument)}")).ToList();
    }

    public string AbilityName(int ability) => boundless ? BoundlessNumbers.AbilityName(ability) :
        ability > 0 && ability < strings.Ability.Count ? strings.Ability[ability] : $"habilidad {ability}";

    public string NatureName(int nature) =>
        nature >= 0 && nature < strings.Natures.Count ? strings.Natures[nature] : $"naturaleza {nature}";

    public string SpeciesName(int species) =>
        PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.Spanish);

    // The whole line of a species, from its first stage; the stage of the given species is part of it.
    public Stage Line(int species, int form)
    {
        var root = First(species, form);
        // The current form decides the branches of its own stage (Floette's flower, for example).
        return Build(root.Species, root.Species == species ? form : root.Form, [], (species, form));
    }

    // Where its line starts.
    internal (int Species, int Form) First(int species, int form = 0)
    {
        var seen = new HashSet<int> { species };
        (int Species, int Form) root = (species, form);
        while (edges.FirstOrDefault(edge => edge.ToSpecies == root.Species) is { } previous && seen.Add(previous.FromSpecies))
            root = (previous.FromSpecies, previous.FromForm);
        return root;
    }

    private Stage Build(int species, int form, HashSet<int> path, (int Species, int Form) current)
    {
        path.Add(species);
        var from = edges.Where(edge => edge.FromSpecies == species && edge.FromForm == form).ToList();
        if (from.Count == 0 && form != 0) from = edges.Where(edge => edge.FromSpecies == species && edge.FromForm == 0).ToList();
        var branches = new List<Branch>();
        foreach (var group in from.Where(edge => !path.Contains(edge.ToSpecies)).GroupBy(edge => edge.ToSpecies))
        {
            var first = group.First();
            int nextForm = first.ToSpecies == current.Species ? current.Form : first.ToForm;
            var target = Build(first.ToSpecies, nextForm, [.. path], current);
            var methods = group.Select(Describe).Distinct().ToList();
            branches.Add(new Branch(target, Merge(methods), group.Select(LevelOf).Min()));
        }
        return new Stage(species, form, SpeciesName(species), branches);
    }

    // What the species evolves into, without going further.
    public IReadOnlyList<(int Species, string Method)> Next(int species, int form)
    {
        var from = edges.Where(edge => edge.FromSpecies == species && edge.FromForm == form).ToList();
        if (from.Count == 0) from = edges.Where(edge => edge.FromSpecies == species && edge.FromForm == 0).ToList();
        return from.GroupBy(edge => edge.ToSpecies).Select(group => (group.Key, Merge(group.Select(Describe).Distinct().ToList()))).ToList();
    }

    // Where it can end when it has nothing left to evolve into; itself, if it does not evolve. Gender: 0 male, 1 female.
    public IReadOnlyList<(int Species, int Form)> Ends(int species, int form, int gender)
    {
        var ends = new List<(int Species, int Form)>();
        var seen = new HashSet<(int Species, int Form)>();
        void Follow(int one, int its)
        {
            if (!seen.Add((one, its))) return;
            var from = edges.Where(edge => edge.FromSpecies == one && edge.FromForm == its).ToList();
            if (from.Count == 0) from = edges.Where(edge => edge.FromSpecies == one && edge.FromForm == 0).ToList();
            from.RemoveAll(edge => gender == 0 && edge.Type.Contains("_FEMALE") || gender == 1 && edge.Type.Contains("_MALE"));
            if (from.Count == 0) ends.Add((one, its));
            foreach (var edge in from) Follow(edge.ToSpecies, edge.ToForm);
        }
        Follow(species, form);
        // Only a variant whose evolutions go round in circles has no end.
        return ends.Count > 0 ? [.. ends.Distinct()] : [(species, form)];
    }

    // Lowest level at which the species evolves just by levelling up, if any.
    public int? NextLevel(int species, int form) =>
        Line(species, form) is var line && Find(line, species) is { } stage
            ? stage.Next.Select(branch => branch.Level).Where(level => level is not null).Min() : null;

    public static Stage? Find(Stage stage, int species)
    {
        if (stage.Species == species) return stage;
        foreach (var branch in stage.Next)
            if (Find(branch.Target, species) is { } found) return found;
        return null;
    }

    private static int? LevelOf(Edge edge) => edge.Type switch
    {
        "LEVEL" or "LEVEL_ATTACK_HIGHER" or "LEVEL_DEFENSE_HIGHER" or "LEVEL_ATK_DEF_SAME" or "LEVEL_LOW_PV" or
            "LEVEL_HIGH_PV" or "LEVEL_CREATE_EXTRA" or "LEVEL_IS_EXTRA" or "LEVEL_MALE_ONLY" or "LEVEL_FEMALE_ONLY" or
            "LEVEL_WITH_DARK" or "LEVEL_UPSIDE_DOWN" or "LEVEL_RAIN" or "LEVEL_DAY" or "LEVEL_NIGHT" or
            "LEVEL_FEMALE_ESPURR" or "LEVEL_DUSK" or "LEVEL_SNOWY" or "LEVEL_GAME" or "LEVEL_DAY_GAME" or
            "LEVEL_NIGHT_GAME" or "LEVEL_NIGHT_ULTRA" when edge.Extra > 0 => edge.Extra,
        _ => null,
    };

    // Day and night (Gligar with Razor Fang) or male and female (Espurr) versions of the same method read as one.
    private static string Merge(List<string> methods)
    {
        foreach (var (first, second) in new[] { (" (de día)", " (de noche)"), (", solo machos", ", solo hembras") })
        {
            var plain = methods.Select(method => method.Replace(first, "").Replace(second, "")).Distinct().ToList();
            if (plain.Count == 1 && methods.Any(method => method.EndsWith(first, StringComparison.Ordinal)) &&
                methods.Any(method => method.EndsWith(second, StringComparison.Ordinal)))
                return plain[0];
        }
        return string.Join(" o ", methods);
    }

    private string Describe(Edge edge)
    {
        string level = $"Nv. {edge.Extra}";
        return edge.Type switch
        {
            "LEVEL" or "LEVEL_CREATE_EXTRA" => level,
            "LEVEL_IS_EXTRA" => $"{level}, con un hueco libre en el equipo y una Poké Ball",
            "LEVEL_ATTACK_HIGHER" => $"{level}, con más Ataque que Defensa",
            "LEVEL_DEFENSE_HIGHER" => $"{level}, con más Defensa que Ataque",
            "LEVEL_ATK_DEF_SAME" => $"{level}, con el mismo Ataque que Defensa",
            "LEVEL_LOW_PV" or "LEVEL_HIGH_PV" => $"{level} (al azar)",
            "LEVEL_MALE_ONLY" => $"{level}, solo machos",
            "LEVEL_FEMALE_ONLY" or "LEVEL_FEMALE_ESPURR" => $"{level}, solo hembras",
            "LEVEL_WITH_DARK" => $"{level}, con un Pokémon de tipo Siniestro en el equipo",
            "LEVEL_UPSIDE_DOWN" => $"{level}, con la consola boca abajo",
            "LEVEL_RAIN" => $"{level}, con lluvia{(Hisui ? "" : " o niebla")}",
            "LEVEL_DAY" => $"{level} (de día)",
            "LEVEL_NIGHT" => $"{level} (de noche)",
            // Only in Leyendas Pokémon: Arceus, where nobody evolves by itself: the player chooses when.
            "HAPPINESS" when Hisui => "Mucha amistad",
            "HAPPINESS_DAY" when Hisui => "Mucha amistad (de día)",
            "HAPPINESS_NIGHT" when Hisui => "Mucha amistad (de noche)",
            "LEVEL_WITH_MOVE" when Hisui => $"Sabiendo {MoveName(edge.Extra)}",
            "LEVEL_WITH_OTHER" when Hisui => $"Con {SpeciesName(edge.Extra)} en el equipo",
            "LEVEL_ELECTRIFIED_AREA" when Hisui => "En la Ladera Corona",
            "LEVEL_MOSS_ROCK" when Hisui => "Cerca de una roca musgo",
            "LEVEL_ICY_ROCK" when Hisui => "Cerca de una roca helada",
            "HAPPINESS_MOVE_TYPE" => $"Mucha amistad y un movimiento de tipo {(edge.Extra < strings.Types.Count ? strings.Types[edge.Extra] : "Hada")}",
            "STONE_DAY" => $"Usar {ItemName(edge.Extra)} (de día)",
            "STONE_NIGHT" => $"Usar {ItemName(edge.Extra)} (de noche)",
            "STONE_FULL_MOON" => $"Usar {ItemName(edge.Extra)} con luna llena",
            "AGILE_STYLE" => $"Usar {edge.Extra} veces Barrera Psíquica (estilo rápido)",
            "STRONG_STYLE" => $"Usar {edge.Extra} veces Mil Púas Tóxicas (estilo fuerte)",
            "RECOIL_MALE_ONLY" => "Perder 294 PS por el retroceso de sus movimientos sin debilitarse, solo machos",
            "RECOIL_FEMALE_ONLY" => "Perder 294 PS por el retroceso de sus movimientos sin debilitarse, solo hembras",
            "STONE" => $"Usar {ItemName(edge.Extra)}",
            "STONE_MALE_ONLY" => $"Usar {ItemName(edge.Extra)}, solo machos",
            "STONE_FEMALE_ONLY" => $"Usar {ItemName(edge.Extra)}, solo hembras",
            "HAPPINESS" => "Subir de nivel con mucha amistad",
            "HAPPINESS_DAY" => "Subir de nivel con mucha amistad (de día)",
            "HAPPINESS_NIGHT" => "Subir de nivel con mucha amistad (de noche)",
            "FAIRY_AFFECTION" => "Subir de nivel con 2 corazones de afecto y un movimiento de tipo Hada",
            "LEVEL_ITEM_DAY" => $"Subir de nivel equipado con {ItemName(edge.Extra)} (de día)",
            "LEVEL_ITEM_NIGHT" => $"Subir de nivel equipado con {ItemName(edge.Extra)} (de noche)",
            "LEVEL_WITH_MOVE" => $"Subir de nivel sabiendo {MoveName(edge.Extra)}",
            "LEVEL_WITH_OTHER" => $"Subir de nivel con {SpeciesName(edge.Extra)} en el equipo",
            "LEVEL_HIGH_BEAUTY" => "Subir de nivel con mucha belleza",
            "LEVEL_ELECTRIFIED_AREA" => sinnoh ? "Subir de nivel en el Monte Corona" : generation > 0 ? "Subir de nivel en una zona con campo magnético" : "Subir de nivel en Nueva Malvalona",
            "LEVEL_MOSS_ROCK" => sinnoh ? "Subir de nivel cerca de la Roca Musgo (Bosque Vetusto)" : generation > 0 ? "Subir de nivel cerca de una Roca Musgo" : "Subir de nivel cerca de la Roca Musgo (Bosque Petalia)",
            "LEVEL_ICY_ROCK" => sinnoh ? "Subir de nivel cerca de la Roca Hielo (Ruta 217)" : generation > 0 ? "Subir de nivel cerca de una Roca Hielo" : "Subir de nivel cerca de la Roca Hielo (Cueva Cardumen)",
            "TRADE" => "Intercambio",
            "TRADE_ITEM" => $"Intercambio equipado con {ItemName(edge.Extra)}",
            "TRADE_SPECIAL" => "Intercambio por Karrablast o Shelmet",
            _ => edge.Extra > 0 ? level : "Método especial",
        };
    }

    private string ItemName(int item)
    {
        if (boundless) return BoundlessNumbers.ItemName(item);
        items ??= generation > 0 ? strings.GetItemStrings(Hisui ? EntityContext.Gen8a : (EntityContext)generation) : strings.Item;
        return item > 0 && item < items.Count && items[item].Length > 0 ? items[item] : $"objeto {item}";
    }

    private IReadOnlyList<string>? items;

    private string MoveName(int move) =>
        move > 0 && move < strings.Move.Count ? strings.Move[move] : $"movimiento {move}";

    private static int Number(string text) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
}
