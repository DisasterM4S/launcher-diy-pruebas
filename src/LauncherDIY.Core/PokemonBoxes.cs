using LauncherDIY.Arceus;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Every Pokémon of a run, team and boxes, and what can be asked of them: «Tus cajas».
public sealed class PokemonBoxes
{
    // Id: its place in All. Species 0: an egg, that does not tell what it holds. Ivs: PS, Ataque, Defensa, At. Esp., Def. Esp. and Velocidad, as the base stats.
    // Gender 0 male, 1 female, −1 none. Nature −1 and Ability 0: the game has none, or it is not known. Slot: that of its ability, 2 the hidden one.
    // HiddenPower: the type that this move has with its IVs, −1 if there is none.
    public sealed record Mon(int Id, string Place, int Species, int Form, string Name, string Kind, int Level, int Gender, bool Shiny, int Nature, int Ability, int Slot,
        string Item, IReadOnlyList<int> Ivs, IReadOnlyList<int> Moves, IReadOnlyList<int> Types, int HiddenPower, bool Fallen)
    {
        public bool Egg => Species == 0;
        // As Ivs. Before the third generation, the same one for both Specials.
        public IReadOnlyList<int> Evs { get; init; } = [];
        // Where it is in the save: its box, −1 the team and −2 nowhere, and its place in it.
        public int Box { get; init; } = -2;
        public int Seat { get; init; }
        public string Key { get; init; } = "";
    }

    public sealed record Place(string Name, int Count);

    public enum Order { Box, Level, Ivs, Number, Name }

    // Least: the IV that the stats of Stats have to reach. Nature: −1 any. Raises: the stat (its place in Ivs) that its nature raises; 0, the neutral ones.
    public sealed record Filter
    {
        public string Words { get; init; } = "";
        public string? Place { get; init; }
        public IReadOnlySet<int> Types { get; init; } = new HashSet<int>();
        public int Nature { get; init; } = -1;
        public int? Raises { get; init; }
        public IReadOnlySet<int> Stats { get; init; } = new HashSet<int>();
        public int Least { get; init; } = 31;
        public bool Living { get; init; }

        // Whether it asks for something that an egg does not tell.
        internal bool Asks => Words.Trim().Length > 0 || Types.Count > 0 || Nature >= 0 || Raises is not null || Stats.Count > 0;
    }

    public const string Team = "Equipo";
    private static readonly GameStrings Strings = GameInfo.GetStrings("es");
    private static readonly CompareInfo Spanish = CultureInfo.GetCultureInfo("es-ES").CompareInfo;
    // Attack, Defense, Speed, Sp. Atk and Sp. Def, in the order in which the natures raise them, by their place in Ivs.
    private static readonly int[] NatureStats = [1, 2, 5, 3, 4];

    public int Generation { get; private init; }
    public IReadOnlyList<Mon> All { get; private init; } = [];
    // The team and the boxes with somebody in them, in the order of the game.
    public IReadOnlyList<Place> Places { get; private init; } = [];
    // Null: as the game that is open has them now.
    public DateTime? SavedAt { get; private init; }
    // False: the game was changed, and the types of its Pokémon have to be read from it (With).
    public bool KnowsTypes { get; private init; }

    public bool HasNatures => Generation >= 3;
    // In Leyendas Pokémon: Arceus there are no abilities, although its save has a place for them, and the EVs are its effort levels.
    public bool IsLegends { get; private init; }
    public bool HasAbilities => Generation >= 3 && !IsLegends;
    public int EvRules => IsLegends ? PokemonEvs.Legends : Generation;
    public bool HasItems => Generation >= 2;
    public int HighestIv => Generation >= 3 ? 31 : 15;
    // The stats that have an IV of their own: before the third generation there is one Special.
    public IReadOnlyList<int> IvStats => Generation >= 3 ? [0, 1, 2, 3, 4, 5] : [0, 1, 2, 3, 5];
    public int TotalOf(Mon mon) => mon.Egg ? 0 : IvStats.Sum(stat => mon.Ivs[stat]);
    public int HighestTotal => HighestIv * IvStats.Count;

    // Changed: the ROM is not the original one. Live: those of the game that is open, which may have more than its save.
    // Null when there is nothing to read, or it cannot be read.
    public static PokemonBoxes? Read(string romPath, string? saveFile, bool changed, AzaharShowdownSession.Collection? live = null)
    {
        try
        {
            if (live is { Pokemon.Count: > 0, Places: { } places, Originals: { } own })
                return OfLegends(Of(own.Zip(places, (one, place) => (one, place, -2, 0)), 8, PersonalTable.LA, Fallen(romPath), null, false), ArceusVariant.Types(romPath));
            if (live is { Pokemon.Count: > 0 }) return Of(live, PokemonGames.IsPlatinum(romPath), PokemonGames.Recognize(romPath) is "X" or "Y", Fallen(romPath), changed);
            if (saveFile is null || !File.Exists(saveFile) || AzaharRun.OpenAny(romPath, saveFile) is not { } save) return null;
            if (save is SAV8LA) return OfLegends(save, Fallen(romPath), File.GetLastWriteTime(saveFile), ArceusVariant.Types(romPath)) is { All.Count: > 0 } those ? those : null;
            return Of(save, Fallen(romPath), File.GetLastWriteTime(saveFile), changed) is { All.Count: > 0 } found ? found : null;
        }
        // A damaged save can fail anywhere inside the reader.
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Trace.TraceWarning(error.Message);
            return null;
        }
    }

    // Those that the player noted by hand, or that the diary saw in the graveyard.
    private static HashSet<string> Fallen(string romPath)
    {
        try
        {
            return [.. RunDiary.Open(romPath).Dead.Keys];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return [];
        }
    }

    // Those of Platinum come as if they were of the sixth generation.
    internal static PokemonBoxes Of(AzaharShowdownSession.Collection live, bool platinum, bool kalos, IReadOnlySet<string> fallen, bool changed) =>
        Of(live.Pokemon.Select(one => ((PKM)one.Pokemon, one.Place, -2, 0)).Concat(live.Dead.Select(one => ((PKM)one, RunDiary.DeadBoxName, -2, 0))),
            platinum ? 4 : 6, platinum ? PersonalTable.Pt : kalos ? PersonalTable.XY : PersonalTable.AO, fallen, null, changed);

    // Its randomized copies say themselves which types they have.
    internal static PokemonBoxes OfLegends(SaveFile save, IReadOnlySet<string> fallen, DateTime savedAt, IReadOnlyDictionary<(int Species, int Form), int[]>? types)
    {
        return OfLegends(Of(save, fallen, savedAt, false), types);
    }

    private static PokemonBoxes OfLegends(PokemonBoxes all, IReadOnlyDictionary<(int Species, int Form), int[]>? types)
    {
        return new()
        {
            Generation = all.Generation, Places = all.Places, SavedAt = all.SavedAt, KnowsTypes = true, IsLegends = true,
            All = all.All.Select(mon => mon with { Ability = 0, Types = types is not null && types.TryGetValue((mon.Species, mon.Form), out var own) ? own : mon.Types }).ToList(),
        };
    }

    internal static PokemonBoxes Of(SaveFile save, IReadOnlySet<string> fallen, DateTime savedAt, bool changed)
    {
        var all = new List<(PKM, string, int, int)>();
        all.AddRange(save.PartyData.Select((member, slot) => (member, Team, -1, slot)).Where(one => one.member is { Species: > 0, ChecksumValid: true }));
        var names = new HashSet<string> { Team };
        for (int box = 0; box < save.BoxCount; box++)
        {
            var name = NameOf(save is IBoxDetailNameRead boxes ? boxes.GetBoxName(box) : "", box);
            // Two with the same name are still two.
            if (name != RunDiary.DeadBoxName && !names.Add(name)) names.Add(name = $"{name} (caja {box + 1})");
            for (int slot = 0; slot < save.BoxSlotCount; slot++)
                if (save.GetBoxSlotAtIndex(box, slot) is { Species: > 0, ChecksumValid: true } stored) all.Add((stored, name, box, slot));
        }
        return Of(all, save.Generation, save.Personal, fallen, savedAt, changed);
    }

    private static PokemonBoxes Of(IEnumerable<(PKM Pokemon, string Place, int Box, int Seat)> all, int generation, IPersonalTable table, IReadOnlySet<string> fallen, DateTime? savedAt, bool changed)
    {
        var items = Strings.GetItemStrings((EntityContext)generation);
        var list = all.Select((one, id) => Describe(id, one.Pokemon, one.Place, generation, table, items, one.Place == RunDiary.DeadBoxName || fallen.Contains(RunDiary.KeyOf(one.Pokemon)), changed)
            with { Box = one.Box, Seat = one.Seat }).ToList();
        return new() { Generation = generation, All = list, SavedAt = savedAt, KnowsTypes = !changed, Places = list.GroupBy(mon => mon.Place).Select(place => new Place(place.Key, place.Count())).ToList() };
    }

    // Those that nobody has renamed have the name that the game gives them in its language.
    internal static string NameOf(string name, int box)
    {
        var own = name.Trim();
        if (own.Equals(RunDiary.DeadBoxName, StringComparison.OrdinalIgnoreCase)) return RunDiary.DeadBoxName;
        var words = own.TrimEnd(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']).TrimEnd();
        var plain = own.Length == 0 || words.ToUpperInvariant() is "BOX" or "CAJA" or "BOÎTE" or "BOITE" or "ボックス" && own[words.Length..].Trim() == (box + 1).ToString(CultureInfo.InvariantCulture);
        return plain || own.Equals(Team, StringComparison.OrdinalIgnoreCase) ? $"Caja {box + 1}" : own;
    }

    private static Mon Describe(int id, PKM pokemon, string place, int generation, IPersonalTable table, IReadOnlyList<string> items, bool fallen, bool changed)
    {
        if (pokemon.IsEgg) return new(id, place, 0, 0, "Huevo", "Huevo", 0, -1, false, -1, 0, 0, "", [], [], [], -1, false);
        var kind = SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish);
        var nickname = pokemon.IsNicknamed ? pokemon.Nickname.Trim() : "";
        var item = generation >= 2 ? pokemon.HeldItem : 0;
        int slot = generation < 3 ? 0 : pokemon.AbilityNumber switch { 4 => 2, 2 => 1, _ => 0 };
        return new(id, place, pokemon.Species, pokemon.Form, nickname.Length == 0 || AzaharStats.IsSpecies(nickname, kind) ? kind : nickname, kind,
            // In the team it is written; in the boxes it comes from its experience.
            place == Team && pokemon.Stat_Level > 0 ? pokemon.Stat_Level : pokemon.CurrentLevel,
            generation >= 2 && pokemon.Gender is 0 or 1 ? pokemon.Gender : -1, generation >= 2 && pokemon.IsShiny,
            // The mints of the last games change this one.
            generation >= 3 ? (int)pokemon.StatAlignment : -1,
            // The third generation keeps only which of the two it is, and those of a changed game are others.
            generation < 3 || generation == 3 && changed ? 0 : pokemon.Ability, slot,
            item <= 0 ? "" : item < items.Count && items[item].Length > 0 ? items[item] : $"objeto {item}",
            [pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE],
            new int[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 }.Where(move => move > 0).ToList(),
            changed ? [] : TypesOf(table, pokemon.Species, pokemon.Form, generation), generation >= 2 ? pokemon.HPType + 1 : -1, fallen) { Evs = EvsOf(pokemon), Key = RunDiary.KeyOf(pokemon) };
    }

    internal static int[] EvsOf(PKM pokemon) => pokemon is PA8 hisui ?
        [.. new[] { (hisui.GV_HP, hisui.IV_HP), (hisui.GV_ATK, hisui.IV_ATK), (hisui.GV_DEF, hisui.IV_DEF), (hisui.GV_SPA, hisui.IV_SPA), (hisui.GV_SPD, hisui.IV_SPD), (hisui.GV_SPE, hisui.IV_SPE) }
            .Select(one => Math.Min(10, one.Item1 + ArceusStory.Effort(0, one.Item2)))] : [pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE];

    private static List<int> TypesOf(IPersonalTable table, ushort species, byte form, int generation)
    {
        var info = table.GetFormEntry(species, form);
        return new[] { info.Type1, info.Type2 }.Select(type => (int)((MoveType)type).GetMoveTypeGeneration((byte)generation)).Where(type => type is >= 0 and < 18).Distinct().ToList();
    }

    // With the types and the abilities that the game itself says. From the fourth generation on, each Pokémon keeps the number of its ability.
    public PokemonBoxes With(SpeciesAtlas atlas) => new()
    {
        Generation = Generation, Places = Places, SavedAt = SavedAt, KnowsTypes = true, IsLegends = IsLegends,
        All = All.Select(mon => mon.Egg ? mon : mon with { Types = atlas.Types(mon.Species, mon.Form) is { Count: > 0 } types ? types : mon.Types, Ability = Generation == 3 ? AbilityOf(atlas, mon) : mon.Ability }).ToList(),
    };

    private static int AbilityOf(SpeciesAtlas atlas, Mon mon) =>
        atlas.Evolutions.Abilities(mon.Species, mon.Form).Normal is { Count: > 0 } abilities ? abilities[Math.Min(mon.Slot, abilities.Count - 1)] : mon.Ability;

    // Whether everybody has the same types and abilities as there.
    public bool SameAs(PokemonBoxes other) => KnowsTypes == other.KnowsTypes && All.Count == other.All.Count &&
        All.Zip(other.All).All(pair => pair.First.Ability == pair.Second.Ability && pair.First.Types.SequenceEqual(pair.Second.Types));

    public static string NatureName(int nature) => nature >= 0 && nature < Strings.Natures.Count ? Strings.Natures[nature] : "";

    public static string AbilityName(int ability) => ability > 0 && ability < Strings.Ability.Count ? Strings.Ability[ability] : "";

    public static string MoveName(int move) => move > 0 && move < Strings.Move.Count ? Strings.Move[move] : $"movimiento {move}";

    // The stats (their place in Ivs) that a nature raises and lowers. Null when it changes nothing.
    public static (int Up, int Down)? Effect(int nature) => nature is < 0 or > 24 || nature / 5 == nature % 5 ? null : (NatureStats[nature / 5], NatureStats[nature % 5]);

    // By number, 0 Normal … 17 Hada. −1 when it is not known.
    public int TypeOf(int move) => move <= 0 || move >= Strings.Move.Count ? -1 : MoveInfo.GetType((ushort)move, (EntityContext)Generation) is < 18 and var type ? type : -1;

    public IReadOnlyList<Mon> Find(Filter filter, Order order = Order.Box)
    {
        var found = All.Where(mon => Fits(mon, filter));
        return (order switch
        {
            Order.Level => found.OrderByDescending(mon => mon.Level),
            Order.Ivs => found.OrderByDescending(TotalOf),
            Order.Number => found.OrderBy(mon => mon.Egg ? int.MaxValue : mon.Species).ThenBy(mon => mon.Form).ThenByDescending(mon => mon.Level),
            Order.Name => found.OrderBy(mon => mon.Name, Comparer<string>.Create((a, b) => Spanish.Compare(a, b, CompareOptions.IgnoreCase))),
            _ => found,
        }).ToList();
    }

    private bool Fits(Mon mon, Filter filter)
    {
        if (filter.Place is { } place && mon.Place != place) return false;
        if (filter.Living && mon.Fallen) return false;
        if (mon.Egg) return !filter.Asks;
        if (filter.Types.Count > 0 && !mon.Types.Any(filter.Types.Contains)) return false;
        if (filter.Nature >= 0 && mon.Nature != filter.Nature) return false;
        if (filter.Raises is { } raised && (mon.Nature < 0 || (Effect(mon.Nature)?.Up ?? 0) != raised)) return false;
        if (filter.Stats.Any(stat => mon.Ivs[stat] < filter.Least)) return false;
        var words = filter.Words.Trim();
        if (words.Length == 0) return true;
        if (int.TryParse(words, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return mon.Species == number;
        bool Says(string text) => Spanish.IndexOf(text, words, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
        return Says(mon.Name) || Says(mon.Kind) || Says(mon.Item) || Says(AbilityName(mon.Ability)) || mon.Moves.Any(move => Says(MoveName(move)));
    }
}
