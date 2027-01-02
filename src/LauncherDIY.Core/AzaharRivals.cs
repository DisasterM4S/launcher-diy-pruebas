using System.Globalization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// The teams of the Gym Leaders and the League of a Pokémon X, Y, Omega Ruby, Alpha Sapphire or Platinum ROM, read from the
// (randomized) game itself by the engine's "leaders" mode. "Mi partida" shows the ones of the next rival.
public sealed class AzaharRivals
{
    public sealed record Member(ushort Species, byte Form, int Level, int Item, IReadOnlyList<int> Moves)
    {
        internal EntityContext Context { get; init; } = EntityContext.Gen6;

        public string Name
        {
            get
            {
                var name = SpeciesName.GetSpeciesName(Species, (int)LanguageID.Spanish);
                if (Form == 0) return name;
                var strings = GameInfo.GetStrings("es");
                var forms = FormConverter.GetFormList(Species, strings.types, strings.forms, GameInfo.GenderSymbolUnicode, Context);
                return Form < forms.Length && forms[Form].Length > 0 ? $"{name} ({forms[Form]})" : name;
            }
        }

        public string ItemName => Item > 0 ? AzaharDeadItems.Name((ushort)Item) : "";

        public IReadOnlyList<string> MoveNames
        {
            get
            {
                var names = GameInfo.GetStrings("es").Move;
                return Moves.Select(move => move < names.Count ? names[move] : $"Movimiento {move}").ToList();
            }
        }
    }

    // Number: 1 to 8 the leaders by badge, 9 to 12 the Elite Four and 13 the Champion.
    public sealed record Rival(int Number, IReadOnlyList<Member> Team)
    {
        public int Weakest => Team.Min(member => member.Level);
        public int Strongest => Team.Max(member => member.Level);
        public bool Leader => Number <= 8;
    }

    private static readonly (string Name, string Place)[] Hoenn =
    [
        ("Petra", "Ciudad Férrica"), ("Marcial", "Pueblo Azuliza"), ("Erico", "Ciudad Malvalona"), ("Candela", "Pueblo Lavacalda"),
        ("Norman", "Ciudad Petalia"), ("Alana", "Ciudad Arborada"), ("Vito y Leti", "Ciudad Algaria"), ("Plubio", "Arrecípolis"),
    ];
    private static readonly (string Name, string Place)[] Kalos =
    [
        ("Violeta", "Ciudad Novarte"), ("Lino", "Ciudad Relieve"), ("Corelia", "Ciudad Yantra"), ("Amaro", "Ciudad Témpera"),
        ("Lem", "Ciudad Luminalia"), ("Valeria", "Ciudad Romantis"), ("Ástrid", "Ciudad Fluxus"), ("Édel", "Ciudad Fractal"),
    ];

    private static readonly (string Name, string Place)[] Sinnoh =
    [
        ("Roco", "Ciudad Pirita"), ("Gardenia", "Ciudad Vetusta"), ("Fantina", "Ciudad Corazón"), ("Brega", "Ciudad Rocavelo"),
        ("Mananti", "Ciudad Pradera"), ("Acerón", "Ciudad Canal"), ("Inverna", "Ciudad Puntaneva"), ("Lectro", "Ciudad Marina"),
    ];
    private static readonly string[] SinnohLeague = ["Alecrán", "Gaia", "Fausto", "Delos", "Cintia"];

    public const int Count = 13;

    public enum Region { Hoenn, Kalos, Sinnoh, Hisui }

    private AzaharRivals(IReadOnlyList<Rival> all) => All = all;

    public IReadOnlyList<Rival> All { get; }

    // From what the engine prints; its other lines are skipped. Null when a rival is missing.
    public static AzaharRivals? Parse(IEnumerable<string> lines)
    {
        var teams = new List<List<Member>>();
        foreach (var line in lines)
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            if (parts[0] == "DIY_RIVAL") teams.Add([]);
            if (parts[0] != "DIY_MEMBER" || teams.Count == 0) continue;
            var values = parts[1..].Select(part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? value : -1).ToArray();
            if (values.Length < 4 || values.Contains(-1) || values[0] is < 1 or > 721 || values[1] > 255 || values[2] is < 1 or > 100)
                return null;
            teams[^1].Add(new Member((ushort)values[0], (byte)values[1], values[2], values[3], values[4..]));
        }
        return teams.Count == Count && teams.All(team => team.Count > 0)
            ? new AzaharRivals(teams.Select((team, index) => new Rival(index + 1, team)).ToList()) : null;
    }

    // Leyendas Pokémon: Arceus: who waits in each milestone of its story, and at its end.
    internal static AzaharRivals? OfStory(IReadOnlyList<(IReadOnlyList<(int Species, int Form, int Level, int[] Moves)> Team, int Strongest)> story) =>
        story.Count != ArceusStory.Names.Count + 1 || story.Any(one => one.Team.Count == 0) ? null
            : new AzaharRivals([.. story.Select((one, index) => new Rival(index + 1, [.. one.Team.Select(member => new Member((ushort)member.Species, (byte)member.Form, member.Level, 0, member.Moves) { Context = EntityContext.Gen8a })]))]);

    // Platinum keeps the badges in the order of Diamond and Pearl, where Fantina's was the fifth: here, in the order they are won in.
    public static byte InOrder(byte badges) => (byte)(badges & 0b11100011 & ~0b10000 | (badges >> 4 & 1) << 2 | (badges & 0b1100) << 1);

    // The first leader whose badge is missing; with all of them the whole League, until it has been won.
    public IReadOnlyList<Rival> Next(byte badges, bool leagueWon, Region region = Region.Hoenn)
    {
        if (region == Region.Sinnoh) badges = InOrder(badges);
        for (int badge = 0; badge < 8; badge++)
            if ((badges >> badge & 1) == 0) return [All[badge]];
        return leagueWon ? [] : All.Skip(8).ToList();
    }

    private static (string Name, string Place)[] Leaders(Region region) => region switch { Region.Kalos => Kalos, Region.Sinnoh => Sinnoh, _ => Hoenn };

    public static string Name(int number, Region region) => region == Region.Hisui ? number <= 8 ? ArceusStory.Name(number) : ArceusStory.League : number <= 8 ? Leaders(region)[number - 1].Name
        : (region switch { Region.Kalos => AzaharLeague.KalosNames, Region.Sinnoh => SinnohLeague, _ => AzaharLeague.Names })[number - 9];

    public static string Place(int number, Region region) => number switch
    {
        _ when region == Region.Hisui => number <= 8 ? $"{number}.º hito" : "Templo de Sinnoh",
        <= 8 => Leaders(region)[number - 1].Place,
        13 => region == Region.Hoenn ? "Campeón" : "Campeona",
        _ => "Alto Mando",
    };
}
