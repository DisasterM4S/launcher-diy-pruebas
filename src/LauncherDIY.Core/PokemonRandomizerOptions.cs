namespace LauncherDIY.Core;

// Shared codes store these by position (PokemonRandomizationCode): add new ones at the end and never reorder or remove.
// TradeEvolutions and ItemEvolutions are now LevelEvolutions: only older variants, codes and profiles have them.
public enum PokemonOption
{
    Starters, WildEncounters, Trainers, StaticPokemon, Trades,
    Types, ShuffleStats, Abilities, Evolutions,
    Learnsets, MovePower, MoveAccuracy, MoveType, MovePp, MoveCategory, Tms, Tutors,
    FieldItems, Shops, Pickup, WildHeldItems, WildMegaStones, StartingRareCandies,
    SimilarWild, SimilarTrainers, NoWildLegendaries, NoTrainerLegendaries, RivalStarter,
    TradeEvolutions, EasierEvolutions, EasierCatching, UniversalHms, FastText, IndoorRunning, LevelCap,
    TwoEvolutionStarters, WildEvolutionLevels, WildPowerCurve, ItemEvolutions,
    Permadeath, GymPowerCurve, ShowdownExport, NuzlockeAssist, NuzlockeDuplicates, HealingAfterOpponent,
    TrainerRandomMoves, FixedBattleStyle, WonderTrades, PoliticalNpcs, GiftItems,
    TmCompatibility, BossTeams, HeartScales, MartRareCandies, ShinyRate, WildVariety, SaveReminder, FasterLevels, BothBikes, ForgetHms, FastEggs, FieldHms,
    NoStaticLegendaries, LeagueRules, Vials, RotatingTeam, GymWheel,
    EasyRivals, HardRivals, ExtremeRivals, MedalCards, QuickBalls, LevelEvolutions, SsLink, EvioliteNoEvolution, NearbyPlaces,
}

public sealed record PokemonRandomizerOptions(long Seed, IReadOnlySet<PokemonOption> Selected)
{
    public PokemonRandomizerOptions(long seed, bool starters, bool wildEncounters)
        : this(seed, LegacyOptions(starters, wildEncounters)) { }

    // They need Launcher DIY next to the game: they cannot work in SS Link, which plays it in its own Azahar. The
    // adapter has the same list (NOT_IN_SS_LINK). «Nuzlocke asistido» does go: there it only tells (NuzlockeWatch); and so do the Vials (QuietVials).
    public static readonly IReadOnlySet<PokemonOption> NotInSsLink = new HashSet<PokemonOption>
    {
        PokemonOption.SaveReminder, PokemonOption.BothBikes, PokemonOption.RotatingTeam, PokemonOption.GymWheel, PokemonOption.MedalCards,
    };

    // Options saved by an older version, with those that were replaced as they are today.
    public static IEnumerable<PokemonOption> Current(IEnumerable<PokemonOption> options) => options
        .Select(option => option is PokemonOption.TradeEvolutions or PokemonOption.ItemEvolutions ? PokemonOption.LevelEvolutions : option).Distinct();

    private static HashSet<PokemonOption> LegacyOptions(bool starters, bool wildEncounters)
    {
        var selected = new HashSet<PokemonOption>();
        if (starters)
            selected.Add(PokemonOption.Starters);
        if (wildEncounters)
            selected.UnionWith([PokemonOption.WildEncounters, PokemonOption.NoWildLegendaries]);
        return selected;
    }
}

public sealed record PokemonRandomizerInspection(PokemonRandomizerResult Result, IReadOnlySet<PokemonOption> Available);
