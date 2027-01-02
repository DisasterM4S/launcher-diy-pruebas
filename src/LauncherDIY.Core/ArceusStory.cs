using LauncherDIY.Arceus;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Leyendas Pokémon: Arceus has no badges: the five frenzied nobles and the great battles of the end of its story count as them.
public static class ArceusStory
{
    // Of each one, the marks that the game writes in its save; any of them is enough.
    private static readonly (string Name, string[] Marks)[] Steps =
    [
        ("Señorial de la Pradera Obsidiana", ["FSYS_NS_01_CLEARED"]),
        ("Señorial del Pantanal Carmesí", ["FSYS_NS_02_CLEARED"]),
        ("Señorial de la Costa Cobalto", ["FSYS_NS_03_CLEARED"]),
        ("Señorial de la Ladera Corona", ["FSYS_NS_04_CLEARED"]),
        ("Señorial de la Tundra Alba", ["FSYS_NS_05_CLEARED"]),
        ("Batalla contra Kamado", ["FEVE_EV085010_END"]),
        ("El primer dragón de la Columna Lanza", ["FEVE_EV087010_END"]),
        // Which one of them comes first depends on the clan that the player chose.
        ("Forma Origen", ["FSYS_NS_D_CLEARED", "FSYS_NS_P_CLEARED"]),
    ];

    public const string League = "Volo y Giratina";
    internal const string LeagueMark = "FEVE_EV108020_END";

    public static IReadOnlyList<string> Names { get; } = [.. Steps.Select(step => step.Name)];
    public static string Name(int number) => number >= 1 && number <= Steps.Length ? Steps[number - 1].Name : $"{number}.º hito";

    // How what it counts is called: its milestones, or the badges of the other games.
    public static string Marks(int count, bool story) => (story ? "hito" : "medalla") + (count == 1 ? "" : "s");

    public static int Flags(SAV8LA save)
    {
        int flags = 0;
        for (int step = 0; step < Steps.Length; step++)
            if (Steps[step].Marks.Any(mark => Has(save, mark))) flags |= 1 << step;
        return flags;
    }

    // The same, from the running game. Null: some of them cannot be read.
    internal static int? Flags(Func<string, bool?> has)
    {
        int flags = 0;
        for (int step = 0; step < Steps.Length; step++)
            foreach (var mark in Steps[step].Marks)
                if (has(mark) is not { } on) return null;
                else if (on) flags |= 1 << step;
        return flags;
    }

    public static bool LeagueWon(SAV8LA save) => Has(save, LeagueMark);

    private static bool Has(SAV8LA save, string mark) => save.Accessor.TryGetBlock(GameText.BlockKey(mark), out var block) && block.Type == SCTypeCode.Bool2;

    // --- Its Pokémon, as those of the sixth generation that the pages and the rules know ---

    // The same level, whatever the experience that each game asks for it: the sixth generation has no number for the newest species.
    internal static uint Experience6(PKM old, PK6 to)
    {
        byte mine = old.PersonalInfo.EXPGrowth, its = to.PersonalInfo.EXPGrowth;
        if (mine == its) return old.EXP;
        byte level = old.CurrentLevel;
        if (level >= 100) return Experience.GetEXP(100, its);
        uint low = Experience.GetEXP(level, mine), high = Experience.GetEXP((byte)(level + 1), mine);
        uint from = Experience.GetEXP(level, its), until = Experience.GetEXP((byte)(level + 1), its);
        return from + (uint)((ulong)(old.EXP - low) * (until - from) / (high - low));
    }

    // Its effort levels go from 0 to 10.
    internal const int EffortStep = 25;

    public static PK6 ToSixth(PA8 old)
    {
        var pokemon = new PK6
        {
            EncryptionConstant = old.EncryptionConstant, PID = old.PID, TID16 = old.TID16, SID16 = old.SID16, Species = old.Species, Form = old.Form, Gender = old.Gender,
            Nature = old.StatAlignment, Ability = 0, AbilityNumber = 1, IsNicknamed = old.IsNicknamed, Language = old.Language, Version = old.Version, Ball = old.Ball,
            MetLevel = old.MetLevel, MetLocation = old.MetLocation, MetDate = old.MetDate, OriginalTrainerFriendship = old.CurrentFriendship,
            Move1 = old.Move1, Move2 = old.Move2, Move3 = old.Move3, Move4 = old.Move4, Move1_PP = old.Move1_PP, Move2_PP = old.Move2_PP, Move3_PP = old.Move3_PP, Move4_PP = old.Move4_PP,
            IV_HP = old.IV_HP, IV_ATK = old.IV_ATK, IV_DEF = old.IV_DEF, IV_SPA = old.IV_SPA, IV_SPD = old.IV_SPD, IV_SPE = old.IV_SPE,
            EV_HP = old.GV_HP * EffortStep, EV_ATK = old.GV_ATK * EffortStep, EV_DEF = old.GV_DEF * EffortStep, EV_SPA = old.GV_SPA * EffortStep, EV_SPD = old.GV_SPD * EffortStep, EV_SPE = old.GV_SPE * EffortStep,
            Status_Condition = old.Status_Condition, Stat_Level = old.Stat_Level, Stat_HPMax = old.Stat_HPMax, Stat_HPCurrent = old.Stat_HPCurrent,
            Stat_ATK = old.Stat_ATK, Stat_DEF = old.Stat_DEF, Stat_SPA = old.Stat_SPA, Stat_SPD = old.Stat_SPD, Stat_SPE = old.Stat_SPE,
            Nickname = old.Nickname, OriginalTrainerName = old.OriginalTrainerName, OriginalTrainerGender = old.OriginalTrainerGender,
        };
        pokemon.EXP = Experience6(old, pokemon);
        if (pokemon.IsShiny != old.IsShiny) pokemon.PID = old.PID ^ 0x10000000;
        pokemon.RefreshChecksum();
        return pokemon;
    }

    // What an effort level shows in the game: the one it was given and the one it was born with.
    public static int Effort(int ev, int iv) => Math.Min(10, ev / EffortStep + iv switch { 31 => 3, >= 26 => 2, >= 20 => 1, _ => 0 });

    internal static AzaharShowdownSession.Collection Collect(SAV8LA save) => Collect([.. RunDiary.Owned(save).Select(one => (one.Pokemon, one.Box))], (byte)Flags(save));

    internal static AzaharShowdownSession.Collection Collect(IReadOnlyList<(PKM Pokemon, string Box)> all, byte badges) => new(
        all.Where(one => one.Box != RunDiary.DeadBoxName).Select(one => new AzaharShowdownSession.StoredPokemon(one.Box.Length == 0 ? "Equipo" : one.Box, ToSixth((PA8)one.Pokemon))).ToList(), badges)
        {
            Dead = all.Where(one => one.Box == RunDiary.DeadBoxName).Select(one => ToSixth((PA8)one.Pokemon)).ToList(), Originals = all.Select(one => one.Pokemon).ToList(), Places = all.Select(one => one.Box.Length == 0 ? "Equipo" : one.Box).ToList(),
        };
}
