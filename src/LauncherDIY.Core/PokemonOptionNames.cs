namespace LauncherDIY.Core;

// Short names of the options of a variant, for its card.
public static class PokemonOptionNames
{
    private static readonly Dictionary<PokemonOption, string> Names = new()
    {
        [PokemonOption.Starters] = "Iniciales", [PokemonOption.WildEncounters] = "Salvajes", [PokemonOption.Trainers] = "Entrenadores",
        [PokemonOption.StaticPokemon] = "Pokémon fijos", [PokemonOption.Trades] = "Intercambios", [PokemonOption.Types] = "Tipos",
        [PokemonOption.ShuffleStats] = "Estadísticas", [PokemonOption.Abilities] = "Habilidades", [PokemonOption.Evolutions] = "Evoluciones",
        [PokemonOption.Learnsets] = "Movimientos por nivel", [PokemonOption.MovePower] = "Potencia", [PokemonOption.MoveAccuracy] = "Precisión",
        [PokemonOption.MoveType] = "Tipo de los ataques", [PokemonOption.MovePp] = "PP", [PokemonOption.MoveCategory] = "Categoría de los ataques",
        [PokemonOption.Tms] = "MT", [PokemonOption.Tutors] = "Tutores", [PokemonOption.FieldItems] = "Objetos del mapa", [PokemonOption.Shops] = "Tiendas",
        [PokemonOption.Pickup] = "Recogida", [PokemonOption.WildHeldItems] = "Objetos de salvajes", [PokemonOption.WildMegaStones] = "Megapiedras",
        [PokemonOption.StartingRareCandies] = "Caramelos al empezar", [PokemonOption.SimilarWild] = "Salvajes parecidos",
        [PokemonOption.SimilarTrainers] = "Entrenadores parecidos", [PokemonOption.NoWildLegendaries] = "Sin legendarios salvajes",
        [PokemonOption.NoTrainerLegendaries] = "Entrenadores sin legendarios", [PokemonOption.RivalStarter] = "Inicial del rival",
        [PokemonOption.TradeEvolutions] = "Evolución sin intercambio", [PokemonOption.LevelEvolutions] = "Evolución solo por nivel", [PokemonOption.EasierEvolutions] = "Evolución más temprana",
        [PokemonOption.EasierCatching] = "Captura fácil", [PokemonOption.UniversalHms] = "MO para todos", [PokemonOption.FastText] = "Texto rápido",
        [PokemonOption.IndoorRunning] = "Correr en interiores", [PokemonOption.LevelCap] = "Límite de nivel",
        [PokemonOption.TwoEvolutionStarters] = "Iniciales con dos evoluciones", [PokemonOption.WildEvolutionLevels] = "Salvajes según nivel",
        [PokemonOption.WildPowerCurve] = "Curva de salvajes", [PokemonOption.ItemEvolutions] = "Evolución por objeto", [PokemonOption.Permadeath] = "Muerte permanente",
        [PokemonOption.GymPowerCurve] = "Curva de gimnasios", [PokemonOption.ShowdownExport] = "Showdown", [PokemonOption.NuzlockeAssist] = "Nuzlocke asistido",
        [PokemonOption.NuzlockeDuplicates] = "Sin repetidos", [PokemonOption.HealingAfterOpponent] = "Curar tras el rival",
        [PokemonOption.TrainerRandomMoves] = "Ataques de entrenadores", [PokemonOption.FixedBattleStyle] = "Combate fijo", [PokemonOption.WonderTrades] = "Intercambio prodigioso",
        [PokemonOption.PoliticalNpcs] = "Personajes con humor", [PokemonOption.GiftItems] = "Regalos", [PokemonOption.TmCompatibility] = "Compatibilidad de MT",
        [PokemonOption.BossTeams] = "Equipos de jefes", [PokemonOption.HeartScales] = "Escamas Corazón", [PokemonOption.MartRareCandies] = "Caramelos en tiendas",
        [PokemonOption.ShinyRate] = "Más variocolores", [PokemonOption.WildVariety] = "Más variedad", [PokemonOption.SaveReminder] = "Aviso de guardado",
        [PokemonOption.FasterLevels] = "Niveles más rápidos", [PokemonOption.BothBikes] = "Las dos bicis", [PokemonOption.ForgetHms] = "Olvidar MO",
        [PokemonOption.FastEggs] = "Huevos rápidos", [PokemonOption.FieldHms] = "MO sin enseñarlas", [PokemonOption.NoStaticLegendaries] = "Sin legendarios fijos",
        [PokemonOption.LeagueRules] = "Reglas de la Liga", [PokemonOption.Vials] = "Viales",
        [PokemonOption.RotatingTeam] = "Equipo rotatorio", [PokemonOption.GymWheel] = "Ruleta de medallas", [PokemonOption.MedalCards] = "Cartas de medalla",
        [PokemonOption.EasyRivals] = "Rivales suaves", [PokemonOption.HardRivals] = "Rivales difíciles", [PokemonOption.ExtremeRivals] = "Rivales extremos",
        [PokemonOption.QuickBalls] = "Veloz Ball en tiendas", [PokemonOption.SsLink] = "Compatible con SS Link", [PokemonOption.NearbyPlaces] = "Zonas juntas",
        [PokemonOption.EvioliteNoEvolution] = "Mineral Evolutivo sin evolucionar",
    };

    public static string Of(PokemonOption option) => Names.GetValueOrDefault(option, option.ToString());

    // What is known of how a variant was made: its code or, in older ones, what the library noted.
    public static IReadOnlyList<string> OfVariant(GameEntry game)
    {
        if (PokemonRandomizationCode.OfVariant(game.FilePath) is { } code) return code.Options.Order().Select(Of).ToList();
        var noted = new List<PokemonOption>();
        if (game.NuzlockeAssist) noted.Add(PokemonOption.NuzlockeAssist);
        if (game.NuzlockeDuplicates) noted.Add(PokemonOption.NuzlockeDuplicates);
        if (game.ExportShowdown) noted.Add(PokemonOption.ShowdownExport);
        if (game.SaveReminder) noted.Add(PokemonOption.SaveReminder);
        if (game.BothBikes) noted.Add(PokemonOption.BothBikes);
        return noted.Select(Of).ToList();
    }
}
