using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace LauncherDIY.Core;

public enum CardRarity { Comun, Raro, Epico, Legendario }

// What is special about a card, from the plainest to the best.
public enum CardVersion { Normal, Variocolor, Completa, Dorada }

public enum MemoryKind { Campeon, Caido }

public enum AspectKind { Fondo, Marco, Pegatinas, Arranque, Color, Dorso, Sobre, Sonido, Paseo, Toque }

// The silver one brings something rare or better, and the gold one something epic or better.
public enum TokenKind { Normal, Plata, Oro }

// The cards and the capsules: what is won by playing, what comes out of it, and what the player keeps. Nothing here touches a game.
public sealed class CardAlbum(string path, Random? random = null)
{
    public const string FileName = "Cromos y cápsulas.json";
    public const int CardsInPack = 5, PacksPerLeague = 5, TokensPerLeague = 3, HoursPerToken = 2, BadgesPerSilver = 4, HoursPerSilver = 10;
    // Of what was played before there were silver and gold tokens, no more than these.
    public const int FirstSilver = 3, FirstGold = 2;
    // Without a legendary one in the packs before, the next brings it.
    public const int Patience = 15;
    // Of what was played before the cards existed, no more than this: hundreds of packs at once are not a prize.
    public const int FirstHours = 24;
    public const int WelcomePacks = 3, WelcomeTokens = 2;
    // Of each card. And how often a pack is a golden one: all of it epic or better, and the last, legendary.
    public const int ShinyOneIn = 50, FullOneIn = 30, GoldOneIn = 200, GoldenPackOneIn = 40;
    public const double GoldenLegendary = 0.2;
    public const int ShowcaseSize = 5;
    // What each of the first four can be, and what the last can; the rest up to the whole is legendary.
    public static readonly (double Common, double Rare, double Epic) Early = (0.72, 0.23, 0.042), Final = (0, 0.70, 0.23);

    // What was already paid of a run. Clave: the ROM, as in the hall. Entrenador is empty when only the hall knows of it.
    public sealed record Mark(string Clave, string Entrenador, string Juego, int Medallas, bool Liga);

    // One of a run: who won the League, or who fell on the way. There is no other like it. Nivel 0 or Lugar null: not known.
    public sealed record Memory(string Id, MemoryKind Tipo, int Especie, string Nombre, int Nivel, string? Lugar, string Clave, string Entrenador, string Juego, string Partida, DateTime Fecha);

    // One of the showcase: of the album or, with Recuerdo, of a run.
    public sealed record Shown(int Especie, CardVersion Version, string? Recuerdo = null);

    // Cromos: each one, and whether it is the shiny one. Puestos: the aspect in use of each kind.
    // Versiones: the full and golden ones. Lucidos: the version chosen to be seen in the album. Sobre: the last pack that was chosen.
    public sealed record State
    {
        public bool Empezado { get; init; }
        public int Sobres { get; init; }
        public int Fichas { get; init; }
        public int FichasPlata { get; init; }
        public int FichasOro { get; init; }
        // Whether what was played before there were silver and gold tokens has already been paid.
        public bool Metales { get; init; }
        // Packs that are golden for sure.
        public int Dorados { get; init; }
        public IReadOnlyList<string> Conjuntos { get; init; } = [];
        // The last machine that was played.
        public string? Maquina { get; init; }
        public int Polvos { get; init; }
        // Already spent on the other computer while both were offline.
        public ProfileBalance? Adelantos { get; init; }
        public int SinLegendario { get; init; }
        public int Abiertos { get; init; }
        public double Segundos { get; init; }
        public IReadOnlyList<Mark> Contado { get; init; } = [];
        public IReadOnlyDictionary<int, bool> Cromos { get; init; } = new Dictionary<int, bool>();
        public IReadOnlyList<string> Aspectos { get; init; } = [];
        public IReadOnlyDictionary<AspectKind, string> Puestos { get; init; } = new Dictionary<AspectKind, string>();
        // Of the games that do not follow the rest, by their place in the library.
        public IReadOnlyDictionary<Guid, IReadOnlyDictionary<AspectKind, string>> PorJuego { get; init; } = new Dictionary<Guid, IReadOnlyDictionary<AspectKind, string>>();
        public IReadOnlyDictionary<int, IReadOnlyList<CardVersion>> Versiones { get; init; } = new Dictionary<int, IReadOnlyList<CardVersion>>();
        public IReadOnlyDictionary<int, CardVersion> Lucidos { get; init; } = new Dictionary<int, CardVersion>();
        public IReadOnlyList<Memory> Recuerdos { get; init; } = [];
        public IReadOnlyList<Shown> Vitrina { get; init; } = [];
        public string? Sobre { get; init; }
        // The achievements, with the day of each one. Encargos: the errands already paid, each with its week. Derrotados: the rivals beaten once.
        public IReadOnlyDictionary<string, DateTime> Logros { get; init; } = new Dictionary<string, DateTime>();
        public CardMissions.Week? Semana { get; init; }
        public IReadOnlyList<string> Encargos { get; init; } = [];
        public IReadOnlyList<string> Derrotados { get; init; } = [];
        public int Victorias { get; init; }
        public Today? Combates { get; init; }
        // The last five that fought.
        public IReadOnlyList<Shown> Equipo { get; init; } = [];

        // Wins with a prize that are left.
        public int PaidLeft(DateOnly day) => CardBattle.PaidADay - (Combates is { } today && today.Dia == day ? Math.Min(today.Premiados, CardBattle.PaidADay) : 0);

        internal State Add(ProfileBalance prize) => this with { Sobres = Sobres + prize.Packs, Fichas = Fichas + prize.Tokens, FichasPlata = FichasPlata + prize.Silver, FichasOro = FichasOro + prize.Gold, Dorados = Dorados + prize.Golden, Polvos = Polvos + prize.Dust };

        public int Tokens(TokenKind kind) => kind switch { TokenKind.Plata => FichasPlata, TokenKind.Oro => FichasOro, _ => Fichas };

        internal State Spend(TokenKind kind) => kind switch { TokenKind.Plata => this with { FichasPlata = FichasPlata - 1 }, TokenKind.Oro => this with { FichasOro = FichasOro - 1 }, _ => this with { Fichas = Fichas - 1 } };

        public bool Has(int species, CardVersion version) => Cromos.TryGetValue(species, out var shiny) &&
            (version switch { CardVersion.Normal => true, CardVersion.Variocolor => shiny, _ => Versiones.GetValueOrDefault(species)?.Contains(version) == true });

        // The one that is seen in the album: the chosen one or, without choosing, the best.
        public CardVersion Seen(int species) => Lucidos.TryGetValue(species, out var chosen) && Has(species, chosen) ? chosen : Enum.GetValues<CardVersion>().LastOrDefault(version => Has(species, version));

        // Without those that are not there any more, as whoever fell in a save that was undone.
        public IReadOnlyList<Shown> Showcase() => Vitrina.Where(one => one.Recuerdo is { } id ? Recuerdos.Any(memory => memory.Id == id) : Has(one.Especie, one.Version)).ToList();

        internal State With(int species, CardVersion version)
        {
            var next = this with { Cromos = new SortedDictionary<int, bool>(Cromos.ToDictionary()) { [species] = version == CardVersion.Variocolor || Cromos.GetValueOrDefault(species) } };
            return version < CardVersion.Completa ? next
                : next with { Versiones = new SortedDictionary<int, IReadOnlyList<CardVersion>>(Versiones.ToDictionary()) { [species] = (Versiones.GetValueOrDefault(species) ?? []).Append(version).Distinct().Order().ToList() } };
        }
    }

    // Wins of a day that had a prize.
    public sealed record Today(DateOnly Dia, int Premiados);

    // Achievements just won, and errands of a week that ended without collecting them.
    public sealed record News(IReadOnlyList<Achievements.Achievement> Won, IReadOnlyList<CardMissions.Mission> Late);

    // Champions and Fallen: the cards of a run that are new.
    public sealed record Reward(int Packs, int Tokens, int Badges, int Leagues, int Hours, bool First, int Champions = 0, int Fallen = 0, int Silver = 0, int Gold = 0);

    // Dust: what a repeated one turned into.
    public sealed record Card(int Species, CardRarity Rarity, CardVersion Version, bool New, int Dust);

    public sealed record Pack(bool Golden, IReadOnlyList<Card> Cards);

    public sealed record Aspect(string Id, AspectKind Kind, string Name, CardRarity Rarity);

    // Each machine has only some kinds of prizes; the first one, all of them.
    public sealed record Machine(string Id, string Name, string About, IReadOnlyList<AspectKind> Kinds)
    {
        public IEnumerable<Aspect> Prizes => Aspects.Where(aspect => Kinds.Contains(aspect.Kind));
    }

    // Prizes that go together. With all of them, a pack that is golden for sure.
    public sealed record Set(string Id, string Name, IReadOnlyList<string> Prizes);

    // Sets: those that this prize completes.
    public sealed record Prize(Aspect Aspect, IReadOnlyList<Set> Sets);

    private readonly Random random = random ?? Random.Shared;
    private readonly Lock gate = new();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static readonly IReadOnlyList<Aspect> Aspects =
    [
        new("burbujas", AspectKind.Fondo, "Burbujas", CardRarity.Comun), new("nieve", AspectKind.Fondo, "Nieve", CardRarity.Comun), new("lluvia", AspectKind.Fondo, "Lluvia", CardRarity.Comun),
        new("estrellas", AspectKind.Fondo, "Noche estrellada", CardRarity.Comun), new("hojas", AspectKind.Fondo, "Otoño", CardRarity.Comun), new("petalos", AspectKind.Fondo, "Pétalos", CardRarity.Raro),
        new("pixeles", AspectKind.Fondo, "Píxeles", CardRarity.Raro), new("bolas", AspectKind.Fondo, "Poké Balls", CardRarity.Raro), new("luciernagas", AspectKind.Fondo, "Luciérnagas", CardRarity.Raro),
        new("rejilla", AspectKind.Fondo, "Rejilla ochentera", CardRarity.Epico), new("aurora", AspectKind.Fondo, "Aurora", CardRarity.Epico), new("galaxia", AspectKind.Fondo, "Galaxia", CardRarity.Legendario),
        new("brasas", AspectKind.Fondo, "Brasas", CardRarity.Comun), new("confeti", AspectKind.Fondo, "Confeti", CardRarity.Comun), new("corazones", AspectKind.Fondo, "Corazones", CardRarity.Raro),
        new("codigo", AspectKind.Fondo, "Lluvia de código", CardRarity.Raro), new("medusas", AspectKind.Fondo, "Medusas", CardRarity.Epico), new("fuegos", AspectKind.Fondo, "Fuegos artificiales", CardRarity.Legendario),

        new("marco-poke", AspectKind.Marco, "Poké Ball", CardRarity.Comun), new("marco-super", AspectKind.Marco, "Super Ball", CardRarity.Comun), new("marco-ultra", AspectKind.Marco, "Ultra Ball", CardRarity.Raro),
        new("marco-madera", AspectKind.Marco, "Madera", CardRarity.Comun), new("marco-plata", AspectKind.Marco, "Plata", CardRarity.Comun), new("marco-menta", AspectKind.Marco, "Menta", CardRarity.Comun),
        new("marco-hielo", AspectKind.Marco, "Hielo", CardRarity.Raro), new("marco-fuego", AspectKind.Marco, "Fuego", CardRarity.Raro), new("marco-neon", AspectKind.Marco, "Neón", CardRarity.Epico),
        new("marco-oro", AspectKind.Marco, "Oro", CardRarity.Epico), new("marco-arcoiris", AspectKind.Marco, "Arcoíris", CardRarity.Epico), new("marco-master", AspectKind.Marco, "Master Ball", CardRarity.Legendario),
        new("marco-safari", AspectKind.Marco, "Safari Ball", CardRarity.Comun), new("marco-honor", AspectKind.Marco, "Honor Ball", CardRarity.Comun), new("marco-caramelo", AspectKind.Marco, "Caramelo", CardRarity.Comun),
        new("marco-lujo", AspectKind.Marco, "Lujo Ball", CardRarity.Raro), new("marco-pixel", AspectKind.Marco, "Píxel", CardRarity.Raro), new("marco-hojas", AspectKind.Marco, "Enredadera", CardRarity.Raro), new("marco-galaxia", AspectKind.Marco, "Galaxia", CardRarity.Legendario),

        new("trio-kanto", AspectKind.Pegatinas, "Iniciales de Kanto", CardRarity.Comun), new("trio-johto", AspectKind.Pegatinas, "Iniciales de Johto", CardRarity.Comun), new("trio-hoenn", AspectKind.Pegatinas, "Iniciales de Hoenn", CardRarity.Comun),
        new("trio-sinnoh", AspectKind.Pegatinas, "Iniciales de Sinnoh", CardRarity.Comun), new("trio-teselia", AspectKind.Pegatinas, "Iniciales de Teselia", CardRarity.Comun), new("trio-kalos", AspectKind.Pegatinas, "Iniciales de Kalos", CardRarity.Comun),
        new("trio-alola", AspectKind.Pegatinas, "Iniciales de Alola", CardRarity.Comun), new("trio-galar", AspectKind.Pegatinas, "Iniciales de Galar", CardRarity.Comun), new("trio-paldea", AspectKind.Pegatinas, "Iniciales de Paldea", CardRarity.Comun),
        new("trio-eevee", AspectKind.Pegatinas, "Familia de Eevee", CardRarity.Raro), new("trio-fantasmas", AspectKind.Pegatinas, "Casa encantada", CardRarity.Raro), new("trio-dragones", AspectKind.Pegatinas, "Dragones", CardRarity.Raro),
        new("trio-aves", AspectKind.Pegatinas, "Aves legendarias", CardRarity.Epico), new("trio-perros", AspectKind.Pegatinas, "Perros legendarios", CardRarity.Epico), new("trio-singulares", AspectKind.Pegatinas, "Singulares", CardRarity.Legendario),
        new("trio-ratones", AspectKind.Pegatinas, "Roedores eléctricos", CardRarity.Comun), new("trio-gatos", AspectKind.Pegatinas, "Gatos", CardRarity.Comun), new("trio-perritos", AspectKind.Pegatinas, "Perritos", CardRarity.Comun),
        new("trio-dulces", AspectKind.Pegatinas, "Dulces", CardRarity.Raro), new("trio-fosiles", AspectKind.Pegatinas, "Fósiles", CardRarity.Raro), new("trio-lagos", AspectKind.Pegatinas, "Guardianes de los lagos", CardRarity.Epico),
        new("trio-clima", AspectKind.Pegatinas, "Trío del clima", CardRarity.Epico), new("trio-creacion", AspectKind.Pegatinas, "Trío de la creación", CardRarity.Epico), new("trio-geneticos", AspectKind.Pegatinas, "Creados en laboratorio", CardRarity.Legendario),

        new("arranque-ball", AspectKind.Arranque, "Captura", CardRarity.Raro), new("arranque-confeti", AspectKind.Arranque, "Confeti", CardRarity.Raro), new("arranque-combate", AspectKind.Arranque, "¡Un Pokémon salvaje!", CardRarity.Epico),
        new("arranque-evolucion", AspectKind.Arranque, "Evolución", CardRarity.Epico), new("arranque-salto", AspectKind.Arranque, "Hiperespacio", CardRarity.Legendario),
        new("arranque-telon", AspectKind.Arranque, "Telón", CardRarity.Comun), new("arranque-bloques", AspectKind.Arranque, "Bloques", CardRarity.Raro), new("arranque-ola", AspectKind.Arranque, "Gran ola", CardRarity.Raro), new("arranque-rayo", AspectKind.Arranque, "Rayo", CardRarity.Epico),

        new("color-chicle", AspectKind.Color, "Chicle", CardRarity.Comun), new("color-lima", AspectKind.Color, "Lima", CardRarity.Comun), new("color-arena", AspectKind.Color, "Desierto", CardRarity.Comun),
        new("color-laguna", AspectKind.Color, "Laguna", CardRarity.Raro), new("color-atardecer", AspectKind.Color, "Atardecer", CardRarity.Raro), new("color-ciber", AspectKind.Color, "Ciberpunk", CardRarity.Epico),
        new("color-gameboy", AspectKind.Color, "Consola clásica", CardRarity.Epico), new("color-oro", AspectKind.Color, "Oro negro", CardRarity.Legendario),
        new("color-cereza", AspectKind.Color, "Cereza", CardRarity.Comun), new("color-uva", AspectKind.Color, "Uva", CardRarity.Comun), new("color-cielo", AspectKind.Color, "Cielo", CardRarity.Raro), new("color-esmeralda", AspectKind.Color, "Esmeralda", CardRarity.Raro),
        new("color-lava", AspectKind.Color, "Lava", CardRarity.Epico), new("color-abismo", AspectKind.Color, "Abismo", CardRarity.Epico), new("color-psiquico", AspectKind.Color, "Psíquico", CardRarity.Legendario),

        new("dorso-super", AspectKind.Dorso, "Super Ball", CardRarity.Comun), new("dorso-ultra", AspectKind.Dorso, "Ultra Ball", CardRarity.Comun), new("dorso-rombos", AspectKind.Dorso, "Rombos", CardRarity.Comun),
        new("dorso-hojas", AspectKind.Dorso, "Bosque", CardRarity.Comun), new("dorso-pixel", AspectKind.Dorso, "Píxel", CardRarity.Raro), new("dorso-noche", AspectKind.Dorso, "Noche estrellada", CardRarity.Raro),
        new("dorso-holo", AspectKind.Dorso, "Holográfico", CardRarity.Epico), new("dorso-master", AspectKind.Dorso, "Master Ball", CardRarity.Legendario),
        new("dorso-safari", AspectKind.Dorso, "Safari Ball", CardRarity.Comun), new("dorso-caramelo", AspectKind.Dorso, "Caramelo", CardRarity.Comun), new("dorso-corazones", AspectKind.Dorso, "Corazones", CardRarity.Comun),
        new("dorso-lujo", AspectKind.Dorso, "Lujo Ball", CardRarity.Raro), new("dorso-circuito", AspectKind.Dorso, "Circuito", CardRarity.Raro), new("dorso-rayo", AspectKind.Dorso, "Tormenta", CardRarity.Epico), new("dorso-oro", AspectKind.Dorso, "Filigrana de oro", CardRarity.Legendario),

        new("sobre-rayas", AspectKind.Sobre, "Rayas", CardRarity.Comun), new("sobre-lunares", AspectKind.Sobre, "Lunares", CardRarity.Comun), new("sobre-olas", AspectKind.Sobre, "Olas", CardRarity.Comun),
        new("sobre-rombos", AspectKind.Sobre, "Rombos", CardRarity.Comun), new("sobre-llamas", AspectKind.Sobre, "Llamas", CardRarity.Raro), new("sobre-pixel", AspectKind.Sobre, "Píxel", CardRarity.Raro),
        new("sobre-galaxia", AspectKind.Sobre, "Galaxia", CardRarity.Epico), new("sobre-holo", AspectKind.Sobre, "Holográfico", CardRarity.Legendario),
        new("sobre-corazones", AspectKind.Sobre, "Corazones", CardRarity.Comun), new("sobre-estrellas", AspectKind.Sobre, "Estrellas", CardRarity.Comun), new("sobre-damero", AspectKind.Sobre, "Damero", CardRarity.Comun),
        new("sobre-nieve", AspectKind.Sobre, "Copos", CardRarity.Raro), new("sobre-hojas", AspectKind.Sobre, "Bosque", CardRarity.Raro), new("sobre-circuito", AspectKind.Sobre, "Circuito", CardRarity.Raro), new("sobre-rayos", AspectKind.Sobre, "Tormenta", CardRarity.Epico),

        new("sonido-8bits", AspectKind.Sonido, "Consola de 8 bits", CardRarity.Comun), new("sonido-xilofono", AspectKind.Sonido, "Xilófono", CardRarity.Comun), new("sonido-burbujas", AspectKind.Sonido, "Burbujas", CardRarity.Raro),
        new("sonido-caja", AspectKind.Sonido, "Caja de música", CardRarity.Raro), new("sonido-campanas", AspectKind.Sonido, "Campanas", CardRarity.Epico), new("sonido-espacio", AspectKind.Sonido, "Espacial", CardRarity.Epico),
        new("sonido-guitarra", AspectKind.Sonido, "Guitarra", CardRarity.Comun), new("sonido-flauta", AspectKind.Sonido, "Flauta", CardRarity.Comun), new("sonido-robot", AspectKind.Sonido, "Robot", CardRarity.Raro),
        new("sonido-organo", AspectKind.Sonido, "Órgano", CardRarity.Raro), new("sonido-coro", AspectKind.Sonido, "Coro", CardRarity.Legendario),

        new("paseo-54", AspectKind.Paseo, "Psyduck", CardRarity.Comun), new("paseo-133", AspectKind.Paseo, "Eevee", CardRarity.Comun), new("paseo-175", AspectKind.Paseo, "Togepi", CardRarity.Comun),
        new("paseo-831", AspectKind.Paseo, "Wooloo", CardRarity.Comun), new("paseo-25", AspectKind.Paseo, "Pikachu", CardRarity.Raro), new("paseo-39", AspectKind.Paseo, "Jigglypuff", CardRarity.Raro),
        new("paseo-778", AspectKind.Paseo, "Mimikyu", CardRarity.Raro), new("paseo-143", AspectKind.Paseo, "Snorlax", CardRarity.Raro), new("paseo-94", AspectKind.Paseo, "Gengar", CardRarity.Epico),
        new("paseo-448", AspectKind.Paseo, "Lucario", CardRarity.Epico), new("paseo-151", AspectKind.Paseo, "Mew", CardRarity.Legendario),
        new("paseo-1", AspectKind.Paseo, "Bulbasaur", CardRarity.Comun), new("paseo-4", AspectKind.Paseo, "Charmander", CardRarity.Comun), new("paseo-7", AspectKind.Paseo, "Squirtle", CardRarity.Comun),
        new("paseo-52", AspectKind.Paseo, "Meowth", CardRarity.Comun), new("paseo-258", AspectKind.Paseo, "Mudkip", CardRarity.Comun), new("paseo-393", AspectKind.Paseo, "Piplup", CardRarity.Comun), new("paseo-722", AspectKind.Paseo, "Rowlet", CardRarity.Comun),
        new("paseo-104", AspectKind.Paseo, "Cubone", CardRarity.Raro), new("paseo-129", AspectKind.Paseo, "Magikarp", CardRarity.Raro), new("paseo-132", AspectKind.Paseo, "Ditto", CardRarity.Raro), new("paseo-570", AspectKind.Paseo, "Zorua", CardRarity.Raro),
        new("paseo-149", AspectKind.Paseo, "Dragonite", CardRarity.Epico), new("paseo-282", AspectKind.Paseo, "Gardevoir", CardRarity.Epico), new("paseo-658", AspectKind.Paseo, "Greninja", CardRarity.Epico),
        new("paseo-150", AspectKind.Paseo, "Mewtwo", CardRarity.Legendario), new("paseo-385", AspectKind.Paseo, "Jirachi", CardRarity.Legendario),

        new("toque-chispas", AspectKind.Toque, "Chispas", CardRarity.Comun), new("toque-burbujas", AspectKind.Toque, "Burbujas", CardRarity.Comun), new("toque-corazones", AspectKind.Toque, "Corazones", CardRarity.Comun),
        new("toque-confeti", AspectKind.Toque, "Confeti", CardRarity.Raro), new("toque-pixeles", AspectKind.Toque, "Píxeles", CardRarity.Raro), new("toque-notas", AspectKind.Toque, "Notas musicales", CardRarity.Raro),
        new("toque-rayos", AspectKind.Toque, "Chispazo", CardRarity.Epico), new("toque-bolas", AspectKind.Toque, "Poké Balls", CardRarity.Epico), new("toque-fuegos", AspectKind.Toque, "Fuegos artificiales", CardRarity.Legendario),
    ];

    public static readonly IReadOnlyList<Machine> Machines =
    [
        new("clasica", "Clásica", "De todo un poco", Enum.GetValues<AspectKind>()),
        new("estilo", "Estilo", "Fondos, marcos y colores", [AspectKind.Fondo, AspectKind.Marco, AspectKind.Color]),
        new("cartas", "Cartas", "Dorsos y diseños de sobre", [AspectKind.Dorso, AspectKind.Sobre]),
        new("pokemon", "Pokémon", "Los que pasean y los de la barra", [AspectKind.Paseo, AspectKind.Pegatinas]),
        new("fiesta", "Fiesta", "Sonidos, arranques y toques", [AspectKind.Sonido, AspectKind.Arranque, AspectKind.Toque]),
    ];

    public static Machine MachineOf(string? id) => Machines.FirstOrDefault(machine => machine.Id == id) ?? Machines[0];

    public static readonly IReadOnlyList<Set> Sets =
    [
        new("balls", "Todas las Balls", ["bolas", "marco-poke", "marco-super", "marco-ultra", "marco-safari", "marco-honor", "marco-lujo", "marco-master", "toque-bolas"]),
        new("companeros", "Primeros compañeros", ["trio-kanto", "paseo-1", "paseo-4", "paseo-7"]),
        new("caramelo", "Tienda de dulces", ["color-chicle", "marco-caramelo", "dorso-caramelo", "trio-dulces"]),
        new("corazones", "Corazones", ["corazones", "dorso-corazones", "sobre-corazones", "toque-corazones"]),
        new("invierno", "Invierno", ["nieve", "marco-hielo", "sobre-nieve", "color-cielo"]),
        new("bosque", "Bosque", ["hojas", "marco-hojas", "dorso-hojas", "sobre-hojas", "color-esmeralda"]),
        new("volcan", "Volcán", ["brasas", "marco-fuego", "sobre-llamas", "color-lava"]),
        new("mar", "Fondo del mar", ["burbujas", "medusas", "sobre-olas", "arranque-ola", "color-laguna", "toque-burbujas"]),
        new("retro", "Retro", ["pixeles", "marco-pixel", "dorso-pixel", "sobre-pixel", "color-gameboy", "sonido-8bits", "toque-pixeles"]),
        new("tormenta", "Tormenta", ["lluvia", "dorso-rayo", "sobre-rayos", "arranque-rayo", "toque-rayos"]),
        new("fiesta", "Gran fiesta", ["confeti", "fuegos", "arranque-confeti", "toque-confeti", "toque-fuegos"]),
        new("espacio", "Espacio", ["estrellas", "galaxia", "marco-galaxia", "sobre-galaxia", "arranque-salto", "sonido-espacio"]),
    ];

    // What a game can wear of its own. For it, None is to go without any.
    public static readonly IReadOnlyList<AspectKind> OfOneGame = [AspectKind.Marco, AspectKind.Arranque];
    public const string None = "";

    public State Now
    {
        get { lock (gate) return Read(); }
    }

    // What has been won since the last time. Runs: those of PersonalDex.Together. Seconds: everything played, on any console.
    public Reward Count(IReadOnlyList<PersonalDex.Run> runs, double seconds, IReadOnlyList<RunHall.Entry>? hall = null)
    {
        lock (gate)
        {
            var now = Read();
            var marks = now.Contado.ToList();
            var memories = now.Recuerdos.ToList();
            int champions = 0, fallen = 0;
            int badges = 0, leagues = 0, silver = 0, gold = 0;
            // What was counted before they existed.
            if (!now.Metales) (silver, gold) = (marks.Sum(mark => mark.Medallas / BadgesPerSilver), marks.Count(mark => mark.Liga));
            foreach (var run in runs)
            {
                var league = run.Campeones.Count > 0;
                var at = marks.FindIndex(mark => mark.Entrenador == run.Entrenador && mark.Juego == run.Juego && (run.Entrenador.Length > 0 || mark.Clave == run.Clave));
                // It was only in the hall, and now its save has been read: it is still the same one, unless that of the hall goes on apart.
                if (at < 0 && run.Entrenador.Length > 0 && !runs.Any(other => other.Entrenador.Length == 0 && other.Clave == run.Clave && other.Juego == run.Juego))
                    at = marks.FindIndex(mark => mark.Entrenador.Length == 0 && mark.Clave == run.Clave && mark.Juego == run.Juego);
                var before = at < 0 ? new Mark(run.Clave, run.Entrenador, run.Juego, 0, false) : marks[at];
                badges += Math.Max(0, run.Medallas - before.Medallas);
                if (league && !before.Liga) leagues++;
                silver += Math.Max(0, run.Medallas / BadgesPerSilver - before.Medallas / BadgesPerSilver);
                var after = new Mark(run.Clave, run.Entrenador, run.Juego, Math.Max(run.Medallas, before.Medallas), league || before.Liga);
                if (at < 0) marks.Add(after);
                else marks[at] = after;
                if (run.Muertos is not null) fallen += Remember(memories, run, before);
            }
            foreach (var entry in (hall ?? []).OrderBy(entry => entry.Fecha)) champions += Crown(memories, entry);
            var first = !now.Empezado;
            int whole = Hours(seconds), counted = Hours(now.Segundos);
            var hours = first ? Math.Min(whole, FirstHours) : Math.Max(0, whole - counted);
            var tokens = first ? hours / HoursPerToken : Math.Max(0, whole / HoursPerToken - counted / HoursPerToken);
            gold += leagues;
            if (!now.Metales) (silver, gold) = (Math.Min(silver + whole / HoursPerSilver, FirstSilver), Math.Min(gold, FirstGold));
            else silver += Math.Max(0, whole / HoursPerSilver - counted / HoursPerSilver);
            var reward = new Reward(badges + leagues * PacksPerLeague + hours + (first ? WelcomePacks : 0), badges + leagues * TokensPerLeague + tokens + (first ? WelcomeTokens : 0), badges, leagues, hours, first, champions, fallen, silver, gold);
            // With less time than before, its file was lost and it starts from there again. Without any, it may be only that it could not be read now.
            var played = seconds > 0 ? seconds : now.Segundos;
            var next = now with { Empezado = true, Segundos = played, Contado = marks, Sobres = now.Sobres + reward.Packs, Fichas = now.Fichas + reward.Tokens, FichasPlata = now.FichasPlata + silver, FichasOro = now.FichasOro + gold, Metales = true, Recuerdos = memories };
            if (first || !now.Metales || !memories.SequenceEqual(now.Recuerdos) || played != now.Segundos || !marks.SequenceEqual(now.Contado)) Write(next);
            return reward;

            static int Hours(double played) => (int)(played / 3600);
        }
    }

    // After Count: begins the week when there is a new one, and gives the achievements that are done.
    public News Review(IReadOnlyList<PersonalDex.Run> runs, IReadOnlyList<PlayTime.Session> sessions, IReadOnlyList<RunHall.Entry> hall, DateTime at)
    {
        lock (gate)
        {
            var now = Read();
            var next = now;
            var late = new List<CardMissions.Mission>();
            var (captures, monday) = (runs.Sum(run => run.Tenidos.Count), CardMissions.MondayOf(DateOnly.FromDateTime(at)));
            if (next.Semana is { } week) next = next with { Semana = week with { Capturas = captures } };
            if (next.Semana?.Lunes != monday)
            {
                // What was done is not lost for not having collected it in time.
                foreach (var status in CardMissions.Of(next, sessions).Where(status => status.Ready).ToList())
                {
                    late.Add(status.Mission);
                    next = Pay(next, status.Mission);
                }
                next = next with { Semana = new(monday, CardMissions.MarksOf(next, captures), captures) };
            }
            var won = Achievements.Of(new(next, runs, hall, sessions)).Where(status => status.Won is null && status.Value >= status.Achievement.Goal).Select(status => status.Achievement).ToList();
            foreach (var one in won) next = next.Add(one.Prize) with { Logros = new Dictionary<string, DateTime>(next.Logros) { [one.Id] = at } };
            if (next != now) Write(next);
            return new(won, late);
        }
    }

    private static State Pay(State now, CardMissions.Mission mission) => now.Add(mission.Prize) with { Encargos = [.. now.Encargos, CardMissions.KeyOf(now.Semana!.Lunes, mission)] };

    // The prize of an errand of this week, once. Null: it is not done, or it was already paid.
    public ProfileBalance? Claim(string mission, IReadOnlyList<PlayTime.Session> sessions)
    {
        lock (gate)
        {
            var now = Read();
            if (CardMissions.Of(now, sessions).FirstOrDefault(status => status.Mission.Id == mission) is not { Ready: true } status) return null;
            Write(Pay(now, status.Mission));
            return status.Mission.Prize;
        }
    }

    // The five that are going to fight.
    public void Line(IReadOnlyList<Shown> team)
    {
        lock (gate)
        {
            var now = Read();
            if (!now.Equipo.SequenceEqual(team)) Write(now with { Equipo = team });
        }
    }

    // A combat of cards that was won. What it gives, which is nothing after the first ones of the day.
    public ProfileBalance Win(CardBattle.Rival rival, DateOnly day)
    {
        lock (gate)
        {
            var now = Read();
            var left = now.PaidLeft(day);
            var prize = new ProfileBalance(0, 0, 0, 0, 0, left > 0 ? rival.Dust : 0);
            var first = !now.Derrotados.Contains(rival.Id);
            if (first) prize += rival.First;
            Write(now.Add(prize) with { Victorias = now.Victorias + 1, Combates = new(day, CardBattle.PaidADay - Math.Max(0, left - 1)), Derrotados = first ? [.. now.Derrotados, rival.Id] : now.Derrotados });
            return prize;
        }
    }

    // Those who fell in a run, as its last save says: going back to a copy undoes them. Before: what was known of the same run.
    private static int Remember(List<Memory> memories, PersonalDex.Run run, Mark before)
    {
        bool Its(Memory memory) => memory.Tipo == MemoryKind.Caido && memory.Juego == run.Juego && memory.Entrenador == before.Entrenador && (before.Entrenador.Length > 0 || memory.Clave == before.Clave);
        var old = memories.Where(Its).ToList();
        var now = new List<Memory>();
        var added = 0;
        foreach (var gone in run.Muertos!.Where(gone => gone.Especie is >= 1 and <= PersonalDex.LastOfAll))
        {
            var known = old.FirstOrDefault(memory => memory.Especie == gone.Especie && memory.Nombre == gone.Nombre);
            if (known is null) added++;
            else old.Remove(known);
            now.Add(known is null ? new(NewId(), MemoryKind.Caido, gone.Especie, gone.Nombre, gone.Nivel, gone.Lugar, run.Clave, run.Entrenador, run.Juego, run.Nombre, run.Fecha)
                : known with { Nivel = Math.Max(known.Nivel, gone.Nivel), Lugar = gone.Lugar ?? known.Lugar, Clave = run.Clave, Entrenador = run.Entrenador, Partida = run.Nombre });
        }
        // What only the hall knows is not undone by any save.
        if (run.Entrenador.Length == 0) now.AddRange(old);
        var at = memories.FindIndex(Its);
        memories.RemoveAll(Its);
        memories.InsertRange(at < 0 ? memories.Count : at, now);
        return added;
    }

    // The team that won the League, once for each run although its entry of the hall is written again.
    private static int Crown(List<Memory> memories, RunHall.Entry entry)
    {
        var team = entry.Equipo.Where(member => member.Especie is >= 1 and <= PersonalDex.LastOfAll).Take(6).ToList();
        // The same run, although its team has changed a little since. Another one over the same game may start with the same Pokémon.
        var known = memories.Where(memory => memory.Tipo == MemoryKind.Campeon && memory.Clave == entry.Clave && memory.Juego == entry.Juego).GroupBy(memory => memory.Fecha)
            .FirstOrDefault(old => Shared(old) * 2 >= Math.Min(old.Count(), team.Count));
        int Shared(IEnumerable<Memory> old) => old.Count(memory => team.Any(member => member.Especie == memory.Especie && member.Nombre == memory.Nombre));
        if (entry.Final != RunEnd.Terminada)
        {
            // It was put as won by mistake.
            if (known?.ToList() is { } wrong && wrong.Count == team.Count && Shared(wrong) == team.Count) foreach (var memory in wrong) memories.Remove(memory);
            return 0;
        }
        if (known is not null) return 0;
        memories.AddRange(team.Select(member => new Memory(NewId(), MemoryKind.Campeon, member.Especie, member.Nombre, member.Nivel, null, entry.Clave, "", entry.Juego, entry.Nombre, entry.Fecha)));
        return team.Count;
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    // The best one of each pack comes the last. It is all kept before anything is shown. Sure: of those that are golden for sure.
    public IReadOnlyList<Pack> Open(int packs, PackTheme? theme = null, bool sure = false)
    {
        lock (gate)
        {
            var now = Read();
            packs = Math.Min(packs, sure ? now.Dorados : now.Sobres);
            if (packs < 1) return [];
            theme ??= PackThemes.Classic;
            var next = now;
            var (without, dust) = (now.SinLegendario, now.Polvos);
            var opened = new List<Pack>();
            for (var pack = 0; pack < packs; pack++)
            {
                var golden = sure || random.Next(GoldenPackOneIn) == 0;
                var kinds = Enumerable.Range(0, CardsInPack).Select(at => at < CardsInPack - 1 ? golden ? random.NextDouble() < GoldenLegendary ? CardRarity.Legendario : CardRarity.Epico : Roll(Early)
                    : golden || without + 1 >= Patience ? CardRarity.Legendario : Roll(Final)).ToList();
                var cards = new List<Card>();
                foreach (var kind in kinds.Order())
                {
                    var species = theme.Pick(kind, cards.Select(card => card.Species).ToList(), random);
                    var version = RollVersion();
                    var fresh = !next.Has(species, version);
                    var worth = fresh ? 0 : DustOf(RarityOf(species), version);
                    dust += worth;
                    if (fresh) next = next.With(species, version);
                    cards.Add(new(species, RarityOf(species), version, fresh, worth));
                }
                without = cards.Any(card => card.Rarity == CardRarity.Legendario) ? 0 : without + 1;
                opened.Add(new(golden, cards));
            }
            Write(next with { Sobres = now.Sobres - (sure ? 0 : packs), Dorados = now.Dorados - (sure ? packs : 0), Abiertos = now.Abiertos + packs, SinLegendario = without, Polvos = dust, Sobre = theme.Id });
            return opened;
        }
    }

    // Any version, from having another one or from nothing.
    public bool Make(int species, CardVersion version)
    {
        lock (gate)
        {
            var now = Read();
            var price = PriceOf(RarityOf(species), version);
            if (now.Polvos < price || now.Has(species, version)) return false;
            // The one just made is the one that is seen.
            Write(now.With(species, version) with { Polvos = now.Polvos - price, Lucidos = new Dictionary<int, CardVersion>(now.Lucidos) { [species] = version } });
            return true;
        }
    }

    // Which of the versions that are had is the one of the album.
    public void Choose(int species, CardVersion version)
    {
        lock (gate)
        {
            var now = Read();
            if (now.Has(species, version) && now.Seen(species) != version) Write(now with { Lucidos = new Dictionary<int, CardVersion>(now.Lucidos) { [species] = version } });
        }
    }

    // Puts one in the showcase or takes it out. False: it is full, or the player does not have it.
    public bool Display(Shown card, bool on)
    {
        lock (gate)
        {
            var now = Read();
            var others = now.Showcase().Where(one => one != card).ToList();
            var next = on ? now with { Vitrina = [.. others, card] } : now with { Vitrina = others };
            if (on && (others.Count >= ShowcaseSize || next.Showcase().Count != next.Vitrina.Count)) return false;
            if (!next.Vitrina.SequenceEqual(now.Vitrina) && now.Vitrina.Contains(card) != on) Write(next);
            return true;
        }
    }

    // What a token can bring from a machine: nothing repeated, and nothing worse than it promises unless there is nothing better left.
    public static IReadOnlyList<Aspect> Inside(State now, Machine machine, TokenKind token)
    {
        var left = machine.Prizes.Where(aspect => !now.Aspectos.Contains(aspect.Id)).ToList();
        if (left.Count == 0) return left;
        var least = (CardRarity)Math.Min((int)LeastOf(token), (int)left.Max(aspect => aspect.Rarity));
        return left.Where(aspect => aspect.Rarity >= least).ToList();
    }

    public static CardRarity LeastOf(TokenKind token) => token switch { TokenKind.Plata => CardRarity.Raro, TokenKind.Oro => CardRarity.Epico, _ => CardRarity.Comun };

    public static int WeightOf(CardRarity rarity) => rarity switch { CardRarity.Comun => 10, CardRarity.Raro => 6, CardRarity.Epico => 3, _ => 1 };

    // One that the player does not have. Null without tokens, or when there is nothing left in the machine.
    public Prize? Spin(string? machine = null, TokenKind token = TokenKind.Normal)
    {
        lock (gate)
        {
            var now = Read();
            var from = MachineOf(machine);
            var left = Inside(now, from, token);
            if (now.Tokens(token) < 1 || left.Count == 0) return null;
            var place = random.Next(left.Sum(aspect => WeightOf(aspect.Rarity)));
            var chosen = left.First(aspect => (place -= WeightOf(aspect.Rarity)) < 0);
            IReadOnlyList<string> own = [.. now.Aspectos, chosen.Id];
            var sets = Sets.Where(set => !now.Conjuntos.Contains(set.Id) && set.Prizes.All(own.Contains)).ToList();
            Write(now.Spend(token) with { Aspectos = own, Maquina = from.Id, Dorados = now.Dorados + sets.Count, Conjuntos = [.. now.Conjuntos, .. sets.Select(set => set.Id)] });
            return new(chosen, sets);
        }
    }

    // How many packs a token is worth when there is nothing left to win.
    public static int WorthOf(TokenKind token) => token switch { TokenKind.Plata => 2, TokenKind.Oro => 4, _ => 1 };

    // With every aspect already won, the tokens are worth packs. How many of them.
    public int Exchange()
    {
        lock (gate)
        {
            var now = Read();
            var packs = Enum.GetValues<TokenKind>().Sum(token => now.Tokens(token) * WorthOf(token));
            if (packs < 1 || Aspects.Any(aspect => !now.Aspectos.Contains(aspect.Id))) return 0;
            Write(now with { Fichas = 0, FichasPlata = 0, FichasOro = 0, Sobres = now.Sobres + packs });
            return packs;
        }
    }

    // Null: the one of the app.
    public void Wear(AspectKind kind, string? id)
    {
        lock (gate)
        {
            var now = Read();
            if (id is not null && (!now.Aspectos.Contains(id) || Aspects.All(aspect => aspect.Id != id || aspect.Kind != kind))) return;
            var worn = new Dictionary<AspectKind, string>(now.Puestos);
            if (id is null) worn.Remove(kind);
            else worn[kind] = id;
            Write(now with { Puestos = worn });
        }
    }

    // On one game only. Null: the same as the rest. None: without any.
    public void Wear(Guid game, AspectKind kind, string? id)
    {
        lock (gate)
        {
            var now = Read();
            if (!OfOneGame.Contains(kind) || (id is { Length: > 0 } && (!now.Aspectos.Contains(id) || Aspects.All(aspect => aspect.Id != id || aspect.Kind != kind)))) return;
            var worn = new Dictionary<AspectKind, string>(now.PorJuego.GetValueOrDefault(game) ?? new Dictionary<AspectKind, string>());
            if (id is null) worn.Remove(kind);
            else worn[kind] = id;
            var all = new Dictionary<Guid, IReadOnlyDictionary<AspectKind, string>>(now.PorJuego);
            if (worn.Count == 0) all.Remove(game);
            else all[game] = worn;
            Write(now with { PorJuego = all });
        }
    }

    private CardRarity Roll((double Common, double Rare, double Epic) odds)
    {
        var (common, rare, epic) = odds;
        var place = random.NextDouble();
        return place < common ? CardRarity.Comun : place < common + rare ? CardRarity.Raro : place < common + rare + epic ? CardRarity.Epico : CardRarity.Legendario;
    }

    private CardVersion RollVersion()
    {
        const double gold = 1.0 / GoldOneIn, shiny = gold + 1.0 / ShinyOneIn, full = shiny + 1.0 / FullOneIn;
        return random.NextDouble() switch { < gold => CardVersion.Dorada, < shiny => CardVersion.Variocolor, < full => CardVersion.Completa, _ => CardVersion.Normal };
    }

    public static int DustOf(CardRarity rarity, CardVersion version) => (rarity switch { CardRarity.Comun => 5, CardRarity.Raro => 15, CardRarity.Epico => 50, _ => 150 }) * (version switch { CardVersion.Normal => 1, CardVersion.Variocolor => 4, CardVersion.Completa => 3, _ => 10 });

    public static int PriceOf(CardRarity rarity, CardVersion version) => DustOf(rarity, version) * 8;

    private static readonly Lazy<CardRarity[]> Rarities = new(() => Enumerable.Range(0, PersonalDex.LastOfAll + 1).Select(species => species == 0 ? CardRarity.Comun : Judge((ushort)species)).ToArray());

    public static CardRarity RarityOf(int species) => Rarities.Value[species];

    public static int TypeOf(int species) => TypesOf(species).One;

    // The same twice when it has only one.
    public static (int One, int Other) TypesOf(int species) => Table(species)[(ushort)species] is var its ? (its.Type1, its.Type2) : default;

    // From 0 to 9, as the Pokédex sorts them.
    public static int ColorOf(int species) => (Table(species)[(ushort)species] as IPersonalMisc)?.Color ?? -1;

    // In centimetres.
    public static int HeightOf(int species) => (Table(species)[(ushort)species] as IPersonalMisc)?.Height ?? 0;

    private static IPersonalTable Table(int species) => new IPersonalTable[] { PersonalTable.SV, PersonalTable.SWSH, PersonalTable.LA, PersonalTable.USUM, PersonalTable.GG }.First(one => one.IsSpeciesInGame((ushort)species));

    // By what it is, and otherwise by the sum of its stats.
    private static CardRarity Judge(ushort species)
    {
        if (SpeciesCategory.IsLegendary(species) || SpeciesCategory.IsSubLegendary(species) || SpeciesCategory.IsMythical(species)) return CardRarity.Legendario;
        if (SpeciesCategory.IsUltraBeast(species) || SpeciesCategory.IsParadox(species)) return CardRarity.Epico;
        return Table(species)[species].GetBaseStatTotal() switch { >= 525 => CardRarity.Epico, >= 430 => CardRarity.Raro, _ => CardRarity.Comun };
    }

    public void RestoreProfile(State next) { lock (gate) Write(next); }

    private void Write(State next)
    {
        if (next.Adelantos is not null) next = ProfileBalance.Of(next).Apply(next);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next, Json));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    // A damaged file throws: writing over it would lose the collection.
    private State Read()
    {
        if (!File.Exists(path)) return new();
        try
        {
            return JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json) ?? new();
        }
        catch (JsonException error)
        {
            Trace.TraceWarning(error.Message);
            throw new IOException("El archivo de tus cromos está dañado.", error);
        }
    }
}
