using System.Globalization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Move Reminder panel: the randomized move data and level-up learnsets of a variant (sidecar written by the
// randomizer) and what each Pokémon of the party or the PC can remember at its current level.
public sealed class AzaharMoveReminder
{
    public sealed record Move(int Number, string Name, string Type, string Category, int Power, int Accuracy, int PP)
    {
        // Game type index (0 Normal … 17 Fairy), -1 when unknown.
        public int TypeIndex { get; init; } = -1;
        public bool Physical => Category == "Físico";
        public bool Special => Category == "Especial";
    }
    public sealed record Remindable(Move Move, int Level);

    internal static readonly string[] TypeOrder =
        ["NORMAL", "FIGHTING", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL",
         "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"];

    private readonly Dictionary<int, Move> moves = [];
    private readonly Dictionary<(int Species, int Form), (int Level, int Move)[]> learnsets = [];

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Movimientos.txt");

    public static AzaharMoveReminder? Load(string romPath)
    {
        var path = SidecarPath(romPath);
        return File.Exists(path) ? Parse(File.ReadAllLines(path), PokemonGames.IsBoundless(romPath)) : null;
    }

    public static AzaharMoveReminder Parse(IEnumerable<string> lines, bool boundless = false)
    {
        var strings = GameInfo.GetStrings("es");
        var result = new AzaharMoveReminder();
        foreach (var line in lines)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 7 && parts[0] == "M")
            {
                int number = Number(parts[1]);
                int type = Array.IndexOf(TypeOrder, parts[2]);
                result.moves[number] = new Move(number,
                    number < strings.Move.Count ? strings.Move[number] : $"Movimiento {number}",
                    type >= 0 && type < strings.Types.Count ? strings.Types[type] : "???",
                    parts[3] switch { "PHYSICAL" => "Físico", "SPECIAL" => "Especial", _ => "Estado" },
                    Number(parts[4]), Number(parts[5]), Number(parts[6])) { TypeIndex = type };
            }
            else if (parts.Length >= 3 && parts[0] == "L")
            {
                int species = boundless ? BoundlessNumbers.National(Number(parts[1])) : Number(parts[1]);
                if (boundless && species == 0) continue;
                result.learnsets[(species, Number(parts[2]))] = parts.Skip(3)
                    .Select(entry => entry.Split(':'))
                    .Select(pair => (Number(pair[0]), Number(pair[1])))
                    .ToArray();
            }
        }
        if (result.moves.Count == 0 || result.learnsets.Count == 0)
            throw new InvalidDataException("El archivo de movimientos está vacío o dañado.");
        return result;
    }

    // What a species and form learns by levelling up, in order. Level 0: when it evolves.
    public IReadOnlyList<(int Level, int Move)> Learnset(int species, int form) =>
        learnsets.TryGetValue((species, form), out var own) || learnsets.TryGetValue((species, 0), out own) ? own : [];

    public Move? Find(int number) => moves.GetValueOrDefault(number);

    // Like the game: level-up moves of the current species and form up to the current level, except the moves
    // it already knows; each move once, at its first level.
    public IReadOnlyList<Remindable> RemindableMoves(int species, int form, int level, IEnumerable<int> known)
    {
        if (!learnsets.TryGetValue((species, form), out var learnset) && !learnsets.TryGetValue((species, 0), out learnset))
            return [];
        var skip = new HashSet<int>(known);
        var result = new List<Remindable>();
        foreach (var (learnLevel, number) in learnset.OrderBy(entry => entry.Level))
        {
            if (learnLevel > level || !skip.Add(number) || !moves.TryGetValue(number, out var move)) continue;
            result.Add(new Remindable(move, learnLevel));
        }
        return result;
    }

    // Highest level allowed before the next gym in Omega Ruby (index = badges): the panel also shows what a
    // Pokémon learns up to it, so boxed Pokémon do not need to be levelled just to see their moves.
    public static int LevelCap(byte badges, string? romPath = null) => AzaharLevelCaps.Cap(romPath, badges);

    // Level-up moves above the current level and up to the cap, each once, without the known or remindable ones.
    public IReadOnlyList<Remindable> UpcomingMoves(int species, int form, int level, int cap, IEnumerable<int> known)
    {
        if (cap <= level ||
            (!learnsets.TryGetValue((species, form), out var learnset) && !learnsets.TryGetValue((species, 0), out learnset)))
            return [];
        var skip = new HashSet<int>(known);
        foreach (var entry in learnset)
            if (entry.Level <= level) skip.Add(entry.Move);
        var result = new List<Remindable>();
        foreach (var (learnLevel, number) in learnset.OrderBy(entry => entry.Level))
        {
            if (learnLevel <= level || learnLevel > cap || !skip.Add(number) || !moves.TryGetValue(number, out var move)) continue;
            result.Add(new Remindable(move, learnLevel));
        }
        return result;
    }

    public IReadOnlyList<Remindable> UpcomingMoves(PK6 pokemon, int cap) =>
        UpcomingMoves(pokemon.Species, pokemon.Form, pokemon.CurrentLevel, cap,
            [pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4]);

    public IReadOnlyList<Remindable> RemindableMoves(PK6 pokemon) =>
        RemindableMoves(pokemon.Species, pokemon.Form, pokemon.CurrentLevel,
            [pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4]);

    private static int Number(string text) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
}
