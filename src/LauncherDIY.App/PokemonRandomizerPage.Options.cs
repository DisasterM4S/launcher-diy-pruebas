using LauncherDIY.Core;
using Wpf.Ui.Controls;
using static LauncherDIY.Core.PokemonOption;

namespace LauncherDIY.App;

// What each option is called, what it does, what it needs and which games have it.
public partial class PokemonRandomizerPage
{
    private static readonly Category[] Categories =
    [
        new("Encuentros", SymbolRegular.LeafThree24, "#7AC74C", "Qué Pokémon salen: iniciales, salvajes, entrenadores, fijos y, si los hay, intercambios.",
            [Starters, WildEncounters, Trainers, StaticPokemon, Trades]),
        new("Pokémon", SymbolRegular.AnimalRabbit24, "#F95587", "Tipos, estadísticas, habilidades y evoluciones de cada especie.",
            [Types, ShuffleStats, Abilities, Evolutions, LevelEvolutions, EasierEvolutions]),
        new("Movimientos", SymbolRegular.Flash24, "#EE8130", "Movimientos por nivel, datos de cada ataque, MT y tutores.",
            [Learnsets, MovePower, MoveAccuracy, MoveType, MovePp, MoveCategory, Tms, TmCompatibility, Tutors]),
        new("Objetos", SymbolRegular.Backpack24, "#F7D02C", "Objetos del mapa, regalos, tiendas y lo que llevas al empezar.",
            [FieldItems, GiftItems, Shops, Pickup, WildHeldItems, WildMegaStones, HeartScales, MartRareCandies,
             QuickBalls, StartingRareCandies]),
        new("Dificultad", SymbolRegular.DataTrending24, "#6390F0", "Equilibrio de salvajes, entrenadores y líderes, y el ritmo de niveles.",
            [HardRivals, LevelCap, FasterLevels, WildEvolutionLevels, WildPowerCurve, WildVariety, SimilarWild, NoWildLegendaries,
             TwoEvolutionStarters, SimilarTrainers, BossTeams, TrainerRandomMoves, GymPowerCurve, NoTrainerLegendaries,
             NoStaticLegendaries, LeagueRules, RivalStarter, EasierCatching]),
        new("Nuzlocke", SymbolRegular.HeartPulse24, "#C86BC6", "Reglas y ayudas para jugar un Nuzlocke.",
            [NuzlockeAssist, NuzlockeDuplicates, NearbyPlaces, Permadeath, HealingAfterOpponent, Vials, RotatingTeam, GymWheel, MedalCards, FixedBattleStyle,
             SaveReminder, ShowdownExport]),
        new("Comodidades", SymbolRegular.Sparkle24, "#96D9D6", "Atajos y mejoras de calidad de vida que no cambian la dificultad.",
            [BothBikes, FieldHms, ForgetHms, UniversalHms, FastEggs, ShinyRate, WonderTrades, FastText, IndoorRunning,
             EvioliteNoEvolution, PoliticalNpcs, SsLink]),
    ];

    // Quick setting: random Pokémon, trainers and items with the balance rules and Nuzlocke help that work best
    // together. Options the edition does not have are skipped.
    private static readonly PokemonOption[] Recommended =
    [
        Starters, WildEncounters, Trainers, StaticPokemon, Trades, LevelEvolutions, Tms, FieldItems,
        GiftItems, Shops, QuickBalls, WildHeldItems, WildMegaStones, HeartScales, LevelCap, FasterLevels, WildEvolutionLevels,
        WildPowerCurve, WildVariety, NoWildLegendaries, TwoEvolutionStarters, SimilarTrainers, BossTeams,
        TrainerRandomMoves, GymPowerCurve, NoTrainerLegendaries, NuzlockeAssist, NuzlockeDuplicates, SaveReminder,
        ShowdownExport, BothBikes, FieldHms, ForgetHms, FastEggs, ShinyRate, WonderTrades, FastText, IndoorRunning,
        EvioliteNoEvolution,
    ];

    // The options that work on top of others. Turning one on also turns on what it needs. Any: one of them is enough.
    private sealed record Need(bool Any, params PokemonOption[] Options);

    private static readonly Dictionary<PokemonOption, Need> Needs = new()
    {
        [SimilarWild] = new(false, WildEncounters), [WildEvolutionLevels] = new(false, WildEncounters), [WildPowerCurve] = new(false, WildEncounters),
        [WildVariety] = new(false, WildEncounters), [NoWildLegendaries] = new(false, WildEncounters), [TwoEvolutionStarters] = new(false, Starters),
        [SimilarTrainers] = new(false, Trainers), [GymPowerCurve] = new(false, Trainers), [TrainerRandomMoves] = new(false, Trainers),
        [BossTeams] = new(false, Trainers), [NoTrainerLegendaries] = new(false, Trainers), [FasterLevels] = new(false, WildEncounters, Trainers),
        [NuzlockeDuplicates] = new(false, NuzlockeAssist), [NearbyPlaces] = new(false, NuzlockeAssist), [LeagueRules] = new(false, LevelCap), [RivalStarter] = new(true, Starters, Trainers),
    };

    // What comes on with each of the main ones, because it plays better so. It can be turned off.
    private static readonly Dictionary<PokemonOption, PokemonOption[]> Companions = new()
    {
        [WildEncounters] = [WildEvolutionLevels, WildPowerCurve], [Starters] = [TwoEvolutionStarters], [Trainers] = [GymPowerCurve, TrainerRandomMoves],
    };

    // The games that have each option, for those that are not in all of them.
    private const string Full = "X, Y, Rubí Omega, Zafiro Alfa, Platino (USA) y Boundless Black 2", Most = "X, Y, Rubí Omega, Zafiro Alfa, Diamante, Perla, Platino, HeartGold, Negro, Blanco, Negro 2 y Blanco 2 (USA) y Boundless Black 2", Machines = "X, Y, Rubí Omega, Zafiro Alfa, Diamante, Perla, Platino y HeartGold (USA)", Teams = "los juegos de Game Boy Advance, Nintendo DS y Nintendo 3DS y Leyendas Pokémon: Arceus";
    private static readonly Dictionary<PokemonOption, string> OnlyIn = new()
    {
        [Permadeath] = "Leyendas Pokémon: Arceus, Esmeralda, " + Most, [LevelCap] = "ediciones verificadas, de Game Boy a Nintendo 3DS, y Leyendas Pokémon: Arceus", [StartingRareCandies] = "ediciones verificadas, de Game Boy a Nintendo 3DS, y Leyendas Pokémon: Arceus",
        [WildMegaStones] = "los juegos de Nintendo 3DS con megaevoluciones y Boundless Black 2", [BothBikes] = "Rubí Omega y Zafiro Alfa", [TrainerRandomMoves] = Teams, [BossTeams] = Teams,
        [GiftItems] = "Leyendas Pokémon: Arceus, " + Most, [HeartScales] = Most, [MartRareCandies] = "Leyendas Pokémon: Arceus, " + Most, [ShinyRate] = "Leyendas Pokémon: Arceus (con su actualización 1.1.1), " + Most, [Vials] = "Leyendas Pokémon: Arceus, " + Most, [LeagueRules] = "Leyendas Pokémon: Arceus, " + Most, [FieldHms] = "ediciones verificadas, de Game Boy a Nintendo 3DS (Alola no tiene MO)", [ForgetHms] = Machines, [FastEggs] = Most,
        [WonderTrades] = "Leyendas Pokémon: Arceus, " + Most, [PoliticalNpcs] = "Leyendas Pokémon: Arceus, " + Most, [NuzlockeAssist] = "Leyendas Pokémon: Arceus, " + Most, [NuzlockeDuplicates] = "Leyendas Pokémon: Arceus, " + Most, [HealingAfterOpponent] = Most, [FixedBattleStyle] = Most, [ShowdownExport] = "Leyendas Pokémon: Arceus, " + Full,
        [SaveReminder] = "Leyendas Pokémon: Arceus, " + Full, [RotatingTeam] = "Leyendas Pokémon: Arceus, " + Full, [GymWheel] = "Leyendas Pokémon: Arceus, " + Full, [MedalCards] = "Leyendas Pokémon: Arceus, " + Full, [QuickBalls] = "Leyendas Pokémon: Arceus, " + Most, [SsLink] = "Pokémon Y (USA)",
        [NearbyPlaces] = "Leyendas Pokémon: Arceus", [EvioliteNoEvolution] = "los juegos que tienen Mineral Evolutivo, de Pokémon Negro y Blanco a Ultrasol y Ultraluna",
    };

    // Those that Boundless already brings, whatever is chosen here.
    private static readonly Dictionary<PokemonOption, string> InBoundless = new()
    {
        [FieldHms] = "basta con llevar la MO en la mochila; Vuelo se usa desde el mapa y Destello, con la MT70", [ForgetHms] = "las MO se olvidan como los demás movimientos",
        [LevelCap] = "tiene el suyo, según tus medallas y la historia",
    };

    private void RegisterOptions(GameLook? look, bool is3ds, bool boundless)
    {
        var place = look is null ? "" : $" de {look.Region}";
        // The games with everything. Some numbers and places change from one to the other.
        var (omega, y, platinum) = (look?.Title is "Pokémon Rubí Omega" or "Pokémon Zafiro Alfa", look?.Title is "Pokémon X" or "Pokémon Y", look?.Title is "Pokémon Platino" or "Pokémon Diamante" or "Pokémon Perla" or "Pokémon HeartGold");
        var (heartGold, first, sequel) = (look?.Title == "Pokémon HeartGold", look?.Title is "Pokémon Negro" or "Pokémon Blanco", !boundless && look?.Title is "Pokémon Negro 2" or "Pokémon Blanco 2");
        var unova = first || sequel;
        // Without a game chosen, what is said is what most of the full ones do.
        var megas = look is null || is3ds || boundless;
        // The DS ones have it in the game itself; the others need Launcher DIY, except for what is shown in a window.
        bool ds = platinum || boundless || unova;
        var follow = ds ? "" : " Abre el juego desde Launcher DIY para que funcione.";
        Register(
        [
            (Starters, "Pokémon iniciales", look is null ? "Cambia los Pokémon que puedes elegir al empezar."
                : look.Starters.Length == 1 ? $"Cambia a {look.StarterNames}, el Pokémon con el que empiezas."
                : $"Cambia a {look.StarterNames}, los Pokémon que puedes elegir al empezar."),
            (WildEncounters, "Encuentros salvajes", $"Cambia las especies de cada zona{place}. Evita las familias de los iniciales, regalos, fósiles, huevos e intercambios."),
            (Trainers, "Equipos de entrenadores", look is null ? "Cambia los Pokémon de entrenadores y líderes, con sus niveles originales. El Alto Mando y el Campeón no llevan movimientos inútiles."
                : $"Cambia los Pokémon de los entrenadores{place}, también {look.Leaders}, con sus niveles originales." +
                    (look.Platform == "Game Boy" ? "" : " El Alto Mando y el Campeón no llevan movimientos inútiles, como Gruñido o Salpicadura.")),
            (StaticPokemon, "Encuentros fijos", look is null ? "Cambia los Pokémon fijos y mantiene separados legendarios y normales. En 3DS, los que pueden megaevolucionar llevan su megapiedra."
                : $"Cambia los Pokémon fijos, como {look.Legendaries}, y mantiene separados legendarios y normales." + (look.Region == "Alola" ? " También los dominantes y sus aliados, por otros de fuerza similar." : "")),
            (Trades, "Intercambios con personajes", "Cambia el Pokémon que te piden y el que recibes."),
        ]);
        Register(
        [
            (Types, "Tipos de Pokémon", "Asigna tipos al azar respetando las líneas evolutivas."),
            (ShuffleStats, "Estadísticas base", "Baraja los valores de cada Pokémon y conserva su total de estadísticas."),
            (Abilities, "Habilidades", "Cambia las habilidades de cada especie. Superguarda no sale nunca."),
            (Evolutions, "Especies de evolución", "Cambia en qué Pokémon evoluciona cada especie."),
        ]);
        Register(
        [
            (Learnsets, "Movimientos aprendidos por nivel", "Movimientos al azar al subir de nivel, siempre con algún ataque. " + (is3ds ? "Entre los niveles 50 y 60, uno es siempre de su tipo. Aprenden un 50 % más de movimientos." : "Si aprenden alguno entre los niveles 50 y 60, uno es de su tipo.")),
            (MovePower, "Potencia", "Cambia la potencia de los movimientos que causan daño."),
            (MoveAccuracy, "Precisión", "Cambia la probabilidad de acertar."),
            (MoveType, "Tipo de los movimientos", "Asigna nuevos tipos a los ataques."),
            (MovePp, "Puntos de poder (PP)", "Cambia el número de usos de cada movimiento."),
            (MoveCategory, "Categoría física o especial", "Baraja la categoría de los ataques que causan daño."),
            (Tms, "Movimientos de las MT", "Cambia lo que enseña cada MT y conserva los movimientos de campo."),
            (TmCompatibility, "Compatibilidad de MT aleatoria", "Cada Pokémon puede aprender cada MT con un 50 % de probabilidad, sin importar su tipo."),
            (Tutors, "Movimientos de los tutores", "Cambia lo que enseñan los tutores y conserva los movimientos de campo."),
        ]);
        Register(
        [
            (FieldItems, "Objetos del mapa", "Cambia los objetos que encuentras por el mapa. Sin flautas y con pocas bayas, solo las útiles. En ninguna variante hay objetos que revivan."),
            (GiftItems, "Regalos de los vecinos", "Los objetos y MT que regalan vecinos y líderes pasan a ser aleatorios. Se mantienen los objetos clave, MO, Poké Balls, bayas, megapiedras, fósiles y orbes."),
            (Shops, "Inventario de tiendas", "Cambia lo que se vende en las tiendas" + (omega ? ", también en las de MT de Portual, Malvalona y Calagua." : y ? ", también en las cuatro de MT de Kalos." : ".") + " Sin bayas ni Master Balls."),
            (Pickup, "Objetos de Recogida", "Cambia los objetos obtenidos con la habilidad Recogida."),
            (WildHeldItems, "Objetos de Pokémon salvajes", "Cambia los objetos que pueden llevar los Pokémon salvajes."),
            (WildMegaStones, "Megapiedras en Pokémon salvajes", "Los salvajes cuya línea puede megaevolucionar llevan su megapiedra, también en fases previas. " + (boundless ? "" : "Las que dependen del sexo (Gardevoir y Gallade) necesitan que abras el juego desde Launcher DIY.")),
            (HeartScales, "Empezar con 999 Escamas Corazón", "Al empezar una partida nueva tienes 999 Escamas Corazón para el Recordador de movimientos."),
            (MartRareCandies, ds ? "Caramelos Raros en las tiendas" : "Caramelos Raros gratis en las tiendas", "Las Tiendas Pokémon venden Caramelos Raros desde el principio, de 99 en 99, " + (y || ds ? "a 10 ₽." : "gratis.")),
            (QuickBalls, "Veloz Ball en las tiendas", "Desde la tercera medalla, todas las Tiendas Pokémon venden Veloz Ball, además de lo de siempre."),
            (StartingRareCandies, "Empezar con 999 Caramelos Raros", "Se añaden a la mochila al empezar una partida nueva."),
        ]);
        RegisterDifficulty(look);
        Register(
        [
            (Permadeath, "Muerte permanente", is3ds || ds
                ? "Los Pokémon debilitados van a la caja Muertos al acabar el combate. Si cae todo el equipo, vuelves al título sin guardar. Requiere una partida nueva."
                : "Los Pokémon debilitados van a la caja Muertos y no se pueden revivir. Si la caja se llena o te quedas sin Pokémon, la partida termina. Requiere una partida nueva."),
            (LevelCap, "Límite de nivel por medallas", "Tus Pokémon no suben por encima del nivel del próximo líder o Pokémon dominante. El tope sube a medida que avanzas." + (is3ds && look?.Region is "Kalos" or "Hoenn" ? " Los intercambiados te obedecen siempre hasta el tope." : "")),
            (SimilarWild, "Salvajes de fuerza similar", "Cada salvaje se cambia por otro con unas estadísticas parecidas a las del original."),
            (FasterLevels, "Progresión más rápida", "Sube los niveles de entrenadores, salvajes y regalos a medida que avanzas" + (omega || y || boundless || look?.Title == "Pokémon Platino" ? $": el primer líder llega a {(boundless ? 17 : 16)}, el octavo a {(y ? 78 : boundless ? 70 : 68)} y el Campeón a 90." : ", poco al principio y mucho más hacia la Liga.") + " El límite de nivel sube igual."),
            (WildEvolutionLevels, "Respetar el nivel de evolución", "Ningún Pokémon aparece evolucionado antes de su nivel de evolución, y si ya lo ha alcanzado, aparece evolucionado. Las evoluciones sin nivel cuentan desde el 30."),
            (WildPowerCurve, "Aumentar la fuerza de los salvajes con el progreso", "Cada zona tiene especies acordes a su nivel, así que los salvajes se hacen más fuertes a medida que avanzas."),
            (WildVariety, "Más variedad por zona", "Más especies distintas en hierba, cuevas, agua y pesca, sin pasar del máximo que admite el juego."),
            (TwoEvolutionStarters, "Iniciales con dos evoluciones", "Los iniciales son siempre la primera forma de una línea de tres etapas."),
            (SimilarTrainers, "Equipos de fuerza similar", "Cada Pokémon se cambia por otro con unas estadísticas parecidas a las del original."),
            (BossTeams, "Equipos completos para líderes y personajes principales", "Líderes, rivales, jefes villanos, Alto Mando y Campeón llevan equipos más grandes: 4 Pokémon al principio y 6 desde el tercer gimnasio."),
            (TrainerRandomMoves, "Movimientos aleatorios de entrenadores", "Los Pokémon de los entrenadores llevan cuatro movimientos al azar, siempre con algún ataque."),
            (GymPowerCurve, "Ajustar la fuerza de los líderes y de la Liga", $"Los líderes usan especies más fuertes en cada gimnasio{(megas ? " y megaevolucionan desde el quinto" : "")}. El Alto Mando y el Campeón usan Pokémon fuertes, con dos legendarios como mucho{(megas ? ", y cada uno megaevoluciona a su Pokémon más fuerte" : "")}."),
            (BothBikes, "Las dos bicis a la vez", "Al recibir una bici tienes también la otra y puedes usar cualquiera. Abre el juego desde Launcher DIY para que funcione."),
            (SaveReminder, "Aviso de guardado cada 15 minutos", "Si llevas 15 minutos sin guardar, aparece un aviso para que guardes. En este juego sale aunque lo quites en Ajustes. Abre el juego desde Launcher DIY para que funcione."),
            (ShowdownExport, "Exportar el equipo para Pokémon Showdown", "Guarda tu equipo tal como estaba al empezar el combate contra cada líder, y contra el Campeón cuando ganas la Liga: con los que caen y los objetos que gastas en ese combate. Abre el juego desde Launcher DIY para que funcione."),
            (NuzlockeAssist, "Nuzlocke asistido", "Registra el primer encuentro de cada zona y bloquea las Poké Balls donde ya gastaste tu oportunidad. " + (ds ? "Combates" : "Hordas, combates") + " dobles y shinies no cuentan." + (ds ? " Al entrar en cada zona, un cartel dice si aún da captura." : "") + follow),
            (WonderTrades, "Intercambios prodigiosos", (y ? "Un Montañero, en la casa del noroeste de Ciudad Novarte," : heartGold ? "Un niño, en una casa de Ciudad Malva," : platinum ? "Una niña de Ciudad Pirita" : first ? "Un hombre del Centro Pokémon de Ciudad Gres" : boundless || sequel ? "Un hombre del Centro Pokémon de Ciudad Engobe" : "Un niño de Ciudad Férrica") + " cambia cualquier Pokémon por otro sorpresa, de nivel acorde a tu avance. Dos intercambios por medalla; cuantas más medallas, más probables las especies raras." + follow),
            (PoliticalNpcs, "Vecinos y entrenadores politizados", "Vecinos y entrenadores dicen frases satíricas de política española, de todos los colores." + (ds ? " Salen en español aunque el juego esté en inglés." : " Solo en partidas en español.")),
            (FixedBattleStyle, "Estilo de combate Fijo obligatorio", "No se ofrece cambiar de Pokémon cuando debilitas al del rival." + (boundless ? " En Normal y Desafío el juego ya es así; con esta opción, también en Fácil." : "")),
            (HealingAfterOpponent, "Curaciones tras el rival", "En combate solo puedes usar un objeto curativo después de que el rival use uno, y de su mismo nivel o inferior (tras una Superpoción, una Poción o una Superpoción)." + (boundless ? " También cuentan las bayas curativas que se coma: en este juego los entrenadores no llevan pociones. Una Zidra permite hasta una Superpoción. En Normal y Desafío, donde el juego no deja abrir la mochila contra entrenadores, se abre solo para esto." : "")),
            (ShinyRate, boundless ? "Más shiny en regalos y Huevos" : $"Probabilidad de shiny 1/{(unova ? 512 : 1024)}", boundless ? "Los Huevos y los Pokémon que te regalan salen shiny 1 de cada 512 veces, como ya hacen los salvajes en este juego." : $"Los shiny salen 1 de cada {(unova ? 512 : 1024)} veces en lugar de 1 de cada {(ds ? 8192 : 4096)}."),
            (NearbyPlaces, "Juntar lugares cercanos", "Los lugares que están cerca comparten una sola captura."),
            (NuzlockeDuplicates, "Perdonar familias repetidas", "Encontrar una familia que ya tienes no gasta la oportunidad de la zona: puedes huir sin perderla o capturarlo, y entonces cuenta como la captura de la zona."),
            (NoWildLegendaries, "Excluir legendarios y singulares de encuentros salvajes", "No salen legendarios ni singulares en estado salvaje. Sin esta opción, aparecen en muy pocas zonas."),
            (NoTrainerLegendaries, "Excluir legendarios de entrenadores", "Ningún entrenador lleva legendarios ni singulares, tampoco en la Liga. Sin esta opción, son raros, sobre todo al principio."),
            (NoStaticLegendaries, "Eventos sin legendarios", "Los combates de evento y regalos con un legendario o singular traen otro Pokémon fuerte, no legendario (estadísticas base de 480 a 599)."),
            (Vials, "Viales curativos", $"Empiezas con 2 Viales en el Botiquín. Úsalo desde la Bolsa, fuera de combate{(ds ? "" : ", en un Pokémon que lo necesite")}: cura los PS, el estado y los PP de todo el equipo. Se recargan al curarte en un Centro Pokémon." + follow),
            (RotatingTeam, "Equipo rotatorio", "Tras cada medalla, cambias a dos Pokémon de tu equipo por otros dos de tus cajas. Los que salen descansan hasta que ganes dos medallas más; los de las dos últimas, hasta que seas Campeón. Abre el juego desde Launcher DIY para que funcione."),
            (GymWheel, "Ruleta de medallas", "Tras cada medalla puedes girar una ruleta o pasar. Puede darte una Master Ball, un Huevo o una MT útil, mejorar a uno de tu equipo o resucitar a un muerto; pero también matar o lesionar a uno, robarle su objeto o darle una naturaleza pésima. Abre el juego desde Launcher DIY para que funcione."),
            (MedalCards, "Cartas de medalla", "Tras cada medalla te salen tres cartas y puedes quedarte con una o dejarlas pasar. Cada carta trae algo bueno y algo malo, y las dos cosas ocurren: por ejemplo, una Master Ball, pero tu tope de nivel baja 2 hasta la siguiente medalla. Salen boca abajo y tienen de 1 a 5 estrellas: cuantas más, más ganas y más pierdes. En algunas eliges tú a quién le toca, y otras cambian las cartas de la siguiente medalla. Abre el juego desde Launcher DIY para que funcione."),
            (LeagueRules, "Reglas de la Liga", "Con 8 medallas, el tope de nivel es el del próximo rival de la Liga +3 (Alto Mando y Campeón) hasta que ganes la Liga." + (y || ds ? " Cuenta el rival de la sala en la que entras." : "") + " Restaurar Todo deja de venderse en las tiendas y, como el Elíxir Máximo, solo se compra en la Liga, a 10 ₽." + follow),
            (RivalStarter, "El rival conserva su inicial", "El rival lleva durante toda la aventura el inicial que eligió, y lo va evolucionando."),
            (LevelEvolutions, "Evolucionar solo por nivel", "Basta con subir de nivel: sin amistad, intercambios, objetos, lugares, horas ni movimientos. Si un Pokémon puede evolucionar a varios, como Eevee, conserva lo justo para elegir: una piedra, el sexo, las estadísticas o la hora."),
            (EasierEvolutions, "Evolucionar antes", "Baja los niveles más altos: ninguna evolución pasa del 40, ni del 30 si aún queda otra después. Las que siguen siendo por amistad piden menos."),
            (EasierCatching, "Facilitar capturas", "Ningún Pokémon es muy difícil de capturar: todos tienen una probabilidad mínima."),
            (UniversalHms, "MO compatibles con todos", "Permite que cualquier Pokémon aprenda movimientos de MO."),
            (FieldHms, "MO sin enseñarlas", "Usa las MO fuera de combate sin enseñarlas: basta con la MO" + (unova ? "" : ", su medalla") + " y un Pokémon compatible en el equipo." +
                (y ? " Golpe Roca usa la MT94." : platinum ? " Volar, Destello y Despejar se usan desde el menú de ese Pokémon." : unova ? " Vuelo y Destello, que aquí es la MT70, se usan desde el menú de ese Pokémon."
                    : look?.Title is "Pokémon Rojo" or "Pokémon Azul" or "Pokémon Amarillo" ? " Se usan desde el menú de ese Pokémon." : look?.Platform is "Game Boy Color" or "Game Boy Advance" ? " Vuelo y Destello se usan desde el menú de ese Pokémon; las demás, también al hablar con el obstáculo." : "")),
            (ForgetHms, "Olvidar MO libremente", "Las MO se olvidan como cualquier otro movimiento, sin ir al Quitamovimientos."),
            (FastEggs, "Huevos en 100 pasos", "Los huevos se abren a los 100 pasos, o a los 50 con Cuerpo Llama o Escudo Magma en el equipo."),
            (FastText, "Texto rápido", "Los textos salen a la velocidad más alta que permite el juego."),
            (SsLink, "Compatible con SS Link", "Prepara la variante para jugar en cooperativo con SS Link. Se abre allí al pulsar Jugar si lo tienes instalado; si no, actívalo en el menú del juego, «Archivo». Se guarda como .3ds, y los dos necesitáis la misma: comparte tu código. En SS Link, deja apagado su límite de nivel. El Nuzlocke asistido solo funciona jugando en SS Link, y allí avisa sin bloquear las Poké Balls. Los Viales también funcionan. Se desactivan la ruleta, las cartas, el equipo rotatorio y el aviso de guardado incluido. Las Reglas de la Liga se quedan sin tienda especial ni topes por rival."),
            (EvioliteNoEvolution, "El Mineral Evolutivo evita evolucionar", "Un Pokémon con el Mineral Evolutivo equipado no evoluciona al subir de nivel ni por intercambio, como con la Piedra Eterna: no tienes que cancelar cada vez. Quítaselo para que evolucione. En los juegos de Nintendo DS, las piedras evolutivas siguen funcionando; en los de 3DS, tampoco evoluciona con ellas."),
            (IndoorRunning, "Correr en interiores", "Permite usar las deportivas dentro de edificios."),
        ]);
    }
}
