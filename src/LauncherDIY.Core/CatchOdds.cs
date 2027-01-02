using PKHeX.Core;

namespace LauncherDIY.Core;

public enum CatchBall { Poke, Super, Ultra, Master, Malla, Nido, Buceo, Acopio, Turno, Ocaso, Veloz, Ente }

// Paralizado stands for burnt and poisoned as well; Dormido, for frozen.
public enum CatchState { Sano, Dormido, Paralizado }

// How likely a capture is with each Poké Ball, with the formula of the generation of the game. The catch rates are those of
// the original game, and the bag and the Pokédex those of the last save.
public sealed class CatchOdds
{
    // Health: part of the HP that is left; 0 stands for a single HP. Turn: the one in which the ball is thrown, from 1.
    public sealed record Target(ushort Species, int Level, double Health, CatchState State = CatchState.Sano, int Turn = 1, bool Dark = false, bool Water = false, bool Owned = false);

    // Have: how many are in the bag, when it is known.
    public sealed record Chance(CatchBall Ball, string Name, string Note, double Each, int? Have);

    private static readonly Dictionary<CatchBall, (string Name, ushort Id, ushort Gen2, ushort Gen1, int From)> Balls = new()
    {
        [CatchBall.Poke] = ("Poké Ball", 4, 5, 4, 1), [CatchBall.Super] = ("Super Ball", 3, 4, 3, 1), [CatchBall.Ultra] = ("Ultra Ball", 2, 2, 2, 1), [CatchBall.Master] = ("Master Ball", 1, 1, 1, 1),
        [CatchBall.Malla] = ("Malla Ball", 6, 0, 0, 3), [CatchBall.Buceo] = ("Buceo Ball", 7, 0, 0, 3), [CatchBall.Nido] = ("Nido Ball", 8, 0, 0, 3), [CatchBall.Acopio] = ("Acopio Ball", 9, 0, 0, 3),
        [CatchBall.Turno] = ("Turno Ball", 10, 0, 0, 3), [CatchBall.Ocaso] = ("Ocaso Ball", 13, 0, 0, 4), [CatchBall.Veloz] = ("Veloz Ball", 15, 0, 0, 4), [CatchBall.Ente] = ("Ente Ball", 851, 0, 0, 7),
    };

    // The legendaries of the randomizer engine, whose minimum with «Facilitar capturas» is lower.
    private static readonly HashSet<int> EngineLegends = [144, 145, 146, 150, 151, 243, 244, 245, 249, 250, 251, .. Enumerable.Range(377, 10), .. Enumerable.Range(480, 15), .. Enumerable.Range(638, 12),
        .. Enumerable.Range(716, 6), 772, 773, .. Enumerable.Range(785, 8), 800, 801, 802, 807];
    private const int EasyRate = 75, EasyLegendRate = 37;

    private readonly IPersonalTable table;
    private readonly HashSet<ushort> owned = [];
    private readonly Dictionary<CatchBall, int> bag = [];
    private readonly int caught;

    private CatchOdds(string game, SaveFile? save, bool easier, bool changedTypes)
    {
        (Generation, table) = game switch
        {
            "Red" or "Green" or "Blue" => (1, (IPersonalTable)PersonalTable.RB), "Yellow" => (1, PersonalTable.Y),
            "Gold" or "Silver" => (2, PersonalTable.GS), "Crystal" => (2, PersonalTable.C),
            "Ruby" or "Sapphire" => (3, PersonalTable.RS), "Emerald" => (3, PersonalTable.E), "FireRed" => (3, PersonalTable.FR), "LeafGreen" => (3, PersonalTable.LG),
            "Diamond" or "Pearl" => (4, PersonalTable.DP), "Platinum" => (4, PersonalTable.Pt), "HeartGold" or "SoulSilver" => (4, PersonalTable.HGSS),
            "Black" or "White" => (5, PersonalTable.BW), "Black2" or "White2" => (5, PersonalTable.B2W2),
            "X" or "Y" => (6, PersonalTable.XY), "OmegaRuby" or "AlphaSapphire" => (6, PersonalTable.AO),
            "Sun" or "Moon" => (7, PersonalTable.SM), "UltraSun" or "UltraMoon" => (7, PersonalTable.USUM),
            _ => throw new ArgumentException("Juego desconocido.", nameof(game)),
        };
        (Easier, ChangedTypes) = (easier, changedTypes);
        if (save is null) return;
        for (ushort species = 1; species <= table.MaxSpeciesID; species++)
            if (save.GetCaught(species)) owned.Add(species);
        caught = owned.Count;
        var held = save.Inventory.Pouches.Where(pouch => pouch.Type != InventoryType.PCItems).SelectMany(pouch => pouch.Items).Where(item => item.Count > 0).ToLookup(item => item.Index, item => item.Count);
        foreach (var ball in Available) bag[ball] = held[IdOf(ball)].Sum();
        BagKnown = true;
    }

    public int Generation { get; }
    public int LastSpecies => table.MaxSpeciesID;
    public bool Easier { get; }
    // The variant changes the types of the Pokémon: whether a Malla Ball helps is not known.
    public bool ChangedTypes { get; }
    public bool BagKnown { get; }

    // Null when the game is not a Pokémon one, or is caught without fighting. Without a save, or with one that cannot be read, only the bag is missing.
    public static CatchOdds? Open(string romPath, string? saveFile)
    {
        if (PokemonGames.Recognize(romPath) is not { } game || game == "Arceus") return null;
        var options = PokemonRandomizationCode.OfVariant(romPath)?.Options;
        bool easier = options?.Contains(PokemonOption.EasierCatching) == true, types = RunChallenges.ChangesTypes(romPath);
        try
        {
            if (saveFile is not null && File.Exists(saveFile) && AzaharRun.OpenAny(romPath, saveFile) is { } save) return new CatchOdds(game, save, easier, types);
        }
        // A damaged save can fail anywhere inside the reader.
        catch (Exception error) when (error is not OutOfMemoryException) { }
        return new CatchOdds(game, null, easier, types);
    }

    public static CatchOdds Of(string game, bool easier = false, SaveFile? save = null) => new(game, save, easier, false);

    public bool Owns(ushort species) => owned.Contains(species);

    public int RateOf(ushort species)
    {
        int rate = ((PersonalInfo)table[species, 0]).CatchRate;
        return Easier ? Math.Max(rate, EngineLegends.Contains(species) ? EasyLegendRate : EasyRate) : rate;
    }

    private IEnumerable<CatchBall> Available => Balls.Where(ball => ball.Value.From <= Generation).Select(ball => ball.Key);

    private int IdOf(CatchBall ball) => Generation switch { 1 => Balls[ball].Gen1, 2 => Balls[ball].Gen2, _ => Balls[ball].Id };

    // The best first; the Master Ball, which never fails, at the end.
    public IReadOnlyList<Chance> Of(Target target) => Available.Select(ball =>
        {
            var (times, note) = Bonus(ball, target);
            return new Chance(ball, Balls[ball].Name, note, ball == CatchBall.Master ? 1 : Odds(ball, times, target), BagKnown ? bag[ball] : null);
        }).OrderBy(chance => chance.Ball == CatchBall.Master).ThenByDescending(chance => Math.Round(chance.Each, 4)).ThenBy(chance => chance.Ball).ToList();

    private (double Times, string Note) Bonus(CatchBall ball, Target target)
    {
        // Nothing but its own ball is of use with an Ultra Beast.
        bool beast = Generation == 7 && target.Species is >= 793 and <= 799 or >= 803 and <= 806;
        if (ball == CatchBall.Ente) return beast ? (5, "Ultraente") : (0.1, "solo sirve con Ultraentes");
        if (ball == CatchBall.Master) return (255, "no falla nunca");
        if (beast) return (0.1, "casi inútil con Ultraentes");
        var info = (PersonalInfo)table[target.Species, 0];
        int elapsed = Math.Max(0, target.Turn - 1);
        // Type 6 is Bug and 10 is Water from the third generation on.
        bool netted = info.Type1 is 6 or 10 || info.Type2 is 6 or 10;
        switch (ball)
        {
            case CatchBall.Super: return (1.5, "");
            case CatchBall.Ultra: return (2, "");
            case CatchBall.Malla:
                return ChangedTypes ? (1, "mejor si es Agua o Bicho; esta variante cambia los tipos") : netted ? (Generation == 7 ? 3.5 : 3, "por su tipo") : (1, "mejor con Agua y Bicho");
            case CatchBall.Buceo:
                return target.Water ? (3.5, Generation == 3 ? "buceando" : "en el agua") : (1, Generation == 3 ? "mejor buceando" : "mejor en el agua");
            case CatchBall.Nido:
                double nest = Generation <= 4 ? Math.Max(1, (40 - target.Level) / 10.0) : Generation == 7 && target.Level >= 30 ? 1 : Math.Max(1, (41 - target.Level) / 10.0);
                return (nest, nest > 1 ? "por su nivel bajo" : "mejor con niveles bajos");
            case CatchBall.Acopio:
                return target.Owned ? (Generation == 7 ? 3.5 : 3, "ya lo tienes") : (1, "mejor si ya lo tienes");
            case CatchBall.Turno:
                double timer = Generation <= 4 ? Math.Min(4, 1 + elapsed / 10.0) : Math.Min(4, 1 + elapsed * 1229 / 4096.0);
                return (timer, timer > 1 ? $"en el turno {target.Turn}" : "mejora con los turnos");
            case CatchBall.Ocaso:
                return target.Dark ? (Generation == 7 ? 3 : 3.5, "de noche o en cueva") : (1, "mejor de noche y en cuevas");
            case CatchBall.Veloz:
                return target.Turn <= 1 ? (Generation == 4 ? 4 : 5, "en el primer turno") : (1, "solo en el primer turno");
            default: return (1, "");
        }
    }

    // With average IVs, and without training.
    private (int Most, int Now) HitPoints(Target target)
    {
        int own = ((PersonalInfo)table[target.Species, 0]).HP, level = target.Level;
        // Shedinja.
        int most = own == 1 ? 1 : Generation <= 2 ? (own + 8) * 2 * level / 100 + level + 10 : (own * 2 + 15) * level / 100 + level + 10;
        return (most, Math.Clamp((int)Math.Round(most * target.Health), 1, most));
    }

    private double Odds(CatchBall ball, double times, Target target)
    {
        var (most, now) = HitPoints(target);
        int rate = RateOf(target.Species);
        if (Generation == 1)
        {
            int range = ball switch { CatchBall.Super => 200, CatchBall.Ultra => 150, _ => 255 };
            int help = target.State switch { CatchState.Dormido => 25, CatchState.Paralizado => 12, _ => 0 };
            int weak = Math.Min(255, most * 255 / (ball == CatchBall.Super ? 8 : 12) / Math.Max(1, now / 4));
            return Math.Min(1, (help + Math.Max(0, Math.Min(rate, range - help) + 1) * (weak + 1) / 256.0) / (range + 1));
        }
        if (Generation == 2)
        {
            int three = most * 3, two = now * 2;
            if (three > 255) (three, two) = (three / 4, two / 4);
            int chance = Math.Max(1, (three - two) * Math.Min(255, (int)(rate * times)) / Math.Max(1, three));
            // Its games forget to count the other states.
            return (Math.Min(255, chance + (target.State == CatchState.Dormido ? 10 : 0)) + 1) / 256.0;
        }
        double state = target.State switch { CatchState.Dormido => Generation >= 5 ? 2.5 : 2, CatchState.Paralizado => 1.5, _ => 1 };
        double value = Generation <= 4 ? Math.Floor(Math.Floor(Math.Floor(rate * times) * (3 * most - 2 * now) / (3 * most)) * state)
            : (3 * most - 2 * now) * rate * times / (3 * most) * state;
        if (Generation <= 4) value = Math.Max(1, value);
        if (value >= 255) return 1;
        if (Generation <= 4)
        {
            // The game takes both roots without decimals.
            double shake = Math.Floor(1048560 / Math.Floor(Math.Sqrt(Math.Floor(Math.Sqrt(Math.Floor(16711680 / value))))));
            return Math.Pow(Math.Min(1, shake / 65536), 4);
        }
        // Three shakes, or four that are easier: the same. A critical capture, more common with a fuller Pokédex, needs one.
        double all = Math.Pow(value / 255, 0.75), one = Math.Pow(value / 255, Generation == 5 ? 0.25 : 0.1875);
        double luck = caught switch { > 600 => 2.5, > 450 => 2, > 300 => 1.5, > 150 => 1, > 30 => 0.5, _ => 0 };
        double critical = Math.Min(1, Math.Floor(value * luck / 6) / 256);
        return critical * one + (1 - critical) * all;
    }
}
