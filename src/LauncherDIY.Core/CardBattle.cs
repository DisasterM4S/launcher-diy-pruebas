using static LauncherDIY.Core.CardAlbum;

namespace LauncherDIY.Core;

// Five cards against the five of a leader, one by one: the first to win three duels wins. What counts is the type, how rare the card is and its version.
public sealed class CardBattle
{
    public const int Hand = 5, ToWin = 3;
    // Wins with a prize each day.
    public const int PaidADay = 3;

    // Rung: how far in its region, from 0; the last one is the champion. The last of its team is its star.
    public sealed record Rival(string Id, string Name, string Region, int Rung, IReadOnlyList<int> Team)
    {
        public bool Champion => Rung == Gyms;
        public int Star => Team[^1];
        // The dust of each win, and what it gives only the first time.
        public int Dust => 15 + Rung * 5;
        public ProfileBalance First => Champion ? new(0, 0, 0, 0, 1, 0) : new(0, 1, 0, 0, 0, 0);
    }

    // Won: a draw is for the player.
    public sealed record Duel(int Mine, int Its, double MyEdge, double ItsEdge)
    {
        public bool Won => Mine >= Its;
    }

    private const int Gyms = 8;

    public static readonly IReadOnlyList<Rival> Rivals = [.. Region("Kanto",
        ("Brock", [74, 111, 138, 140, 95]), ("Misty", [54, 118, 116, 120, 121]), ("Lt. Surge", [100, 81, 25, 125, 26]), ("Erika", [43, 70, 114, 71, 45]), ("Koga", [48, 109, 49, 89, 110]),
        ("Sabrina", [64, 97, 80, 122, 65]), ("Blaine", [58, 77, 126, 78, 59]), ("Giovanni", [51, 31, 28, 34, 112]), ("Azul", [18, 103, 130, 59, 65])),
        .. Region("Johto",
        ("Pegaso", [16, 22, 164, 227, 17]), ("Antón", [11, 14, 12, 214, 123]), ("Blanca", [190, 203, 40, 36, 241]), ("Morti", [92, 200, 198, 93, 94]), ("Aníbal", [57, 107, 237, 68, 62]),
        ("Yasmina", [81, 205, 82, 227, 208]), ("Fredo", [86, 124, 215, 87, 221]), ("Débora", [147, 148, 142, 130, 230]), ("Lance", [142, 130, 6, 248, 149])),
        .. Region("Hoenn",
        ("Petra", [74, 75, 345, 337, 299]), ("Marcial", [66, 307, 296, 308, 297]), ("Erico", [100, 81, 309, 82, 310]), ("Candela", [218, 322, 323, 219, 324]), ("Norman", [327, 264, 294, 288, 289]),
        ("Alana", [277, 279, 357, 227, 334]), ("Vito y Leti", [326, 178, 344, 337, 338]), ("Galano", [370, 340, 342, 364, 230]), ("Máximo", [227, 344, 346, 306, 376])),
        .. Region("Sinnoh",
        ("Roco", [74, 95, 408, 76, 409]), ("Gardenia", [420, 387, 388, 421, 407]), ("Brega", [307, 67, 308, 68, 448]), ("Mananti", [418, 456, 195, 130, 419]), ("Fantina", [425, 93, 426, 94, 429]),
        ("Acerón", [410, 437, 82, 208, 411]), ("Inverna", [459, 215, 308, 478, 460]), ("Lectro", [404, 26, 405, 135, 466]), ("Cintia", [468, 442, 350, 448, 445]))];

    public static IReadOnlyList<string> Regions { get; } = Rivals.Select(rival => rival.Region).Distinct().ToList();

    private static IEnumerable<Rival> Region(string name, params (string Name, int[] Team)[] all) =>
        all.Select((one, rung) => new Rival($"{name}-{rung}".ToLowerInvariant(), one.Name, name, rung, one.Team));

    // Each region from its first leader, one after another.
    public static bool Open(State now, Rival rival) => rival.Rung == 0 || now.Derrotados.Contains($"{rival.Region}-{rival.Rung - 1}".ToLowerInvariant());

    internal static ProfileBalance PrizeOf(string id) => Rivals.FirstOrDefault(rival => rival.Id == id)?.First ?? ProfileBalance.Zero;

    // Who attacks, by rows, and who defends, in the order of PKHeX. 5 is a half.
    private static readonly string[] Chart =
    [
        "111115105111111111", "215512502111152125", "121115215112511111", "111555150112111112", "110212512215211111", "152151215211112111",
        "155511155512121125", "011111121111121151", "111112115551512112", "111115212552112511", "111122111255111511", "115522515525111511",
        "112101111125511511", "121211115111151101", "112121115552115211", "111111115111111210", "151111121111121155", "121511115511111221",
    ];

    // Looked up thousands of times to advise a team.
    private static readonly Lazy<(int One, int Other)[]> Types = new(() => Enumerable.Range(0, PersonalDex.LastOfAll + 1).Select(species => species == 0 ? default : TypesOf(species)).ToArray());

    public static double Against(int attack, int defence) => Chart[attack][defence] switch { '0' => 0, '5' => 0.5, '2' => 2, _ => 1 };

    // The best of the types of one against the other: 0, 0.25, 0.5, 1, 2 or 4.
    public static double Edge(int attacker, int defender)
    {
        var (mine, its) = (Types.Value[attacker], Types.Value[defender]);
        double Of(int type) => Against(type, its.One) * (its.Other == its.One ? 1 : Against(type, its.Other));
        return Math.Max(Of(mine.One), Of(mine.Other));
    }

    // Softer than in the games, so that a rare card is still worth something.
    private static double Weight(double edge) => edge switch { >= 4 => 2, >= 2 => 1.5, >= 1 => 1, >= 0.5 => 0.7, _ => 0.5 };

    public static int ForceOf(int species, CardVersion version) => (RarityOf(species) switch { CardRarity.Comun => 40, CardRarity.Raro => 52, CardRarity.Epico => 66, _ => 84 }) +
        (version switch { CardVersion.Normal => 0, CardVersion.Completa => 8, CardVersion.Variocolor => 12, _ => 20 });

    // The strongest of those that are had.
    public static CardVersion BestOf(State now, int species) => Enum.GetValues<CardVersion>().Where(version => now.Has(species, version)).DefaultIfEmpty().MaxBy(version => ForceOf(species, version));

    public static Duel Try(Shown mine, Rival rival, int its)
    {
        double my = Edge(mine.Especie, its), other = Edge(its, mine.Especie);
        return new((int)Math.Round(ForceOf(mine.Especie, mine.Version) * Weight(my)), (int)Math.Round(ForceOf(its, CardVersion.Normal) * (1.2 + rival.Rung * 0.13) * Weight(other)), my, other);
    }

    // How good a card is against a whole team: the duels it wins, and by how much.
    public static double Worth(Shown card, Rival rival) => rival.Team.Select(its => Try(card, rival, its)).Sum(duel => (duel.Won ? 1000 : 0) + Math.Clamp(duel.Mine - duel.Its, -100, 100));

    public static IReadOnlyList<Shown> Ranked(State now, Rival rival) => now.Cromos.Keys.Select(species => new Shown(species, BestOf(now, species)))
        .OrderByDescending(card => Worth(card, rival)).ThenBy(card => card.Especie).ToList();

    // A team that answers to each one of theirs, and not five that answer to the same one.
    public static IReadOnlyList<Shown> Advise(State now, Rival rival)
    {
        var ranked = Ranked(now, rival);
        var team = new List<Shown>();
        foreach (var its in rival.Team.OrderByDescending(its => ForceOf(its, CardVersion.Normal)))
            if (ranked.Except(team).MaxBy(card => Try(card, rival, its) is var duel ? duel.Mine - duel.Its : 0) is { } card) team.Add(card);
        return team;
    }

    public Rival Foe { get; }
    public IReadOnlyList<Shown> Mine { get; }
    // In the order in which they come out.
    public IReadOnlyList<int> Its { get; }
    private readonly HashSet<int> used = [];
    public int Won { get; private set; }
    public int Lost { get; private set; }

    public CardBattle(Rival rival, IReadOnlyList<Shown> mine, Random? random = null)
    {
        if (mine.Count != Hand || mine.Select(card => card.Especie).Distinct().Count() != Hand) throw new ArgumentException("Hacen falta cinco cromos distintos.", nameof(mine));
        (Foe, Mine) = (rival, mine);
        var order = rival.Team.ToArray();
        (random ?? Random.Shared).Shuffle(order);
        Its = order;
    }

    public bool Over => Won == ToWin || Lost == ToWin;
    public bool Victory => Won == ToWin;
    public int Turn => Won + Lost;
    // The one that waits for an answer.
    public int Current => Its[Turn];
    public bool Used(int at) => used.Contains(at);
    public Duel Look(int at) => Try(Mine[at], Foe, Current);

    public Duel Play(int at)
    {
        if (Over || !used.Add(at)) throw new InvalidOperationException();
        var duel = Look(at);
        if (duel.Won) Won++;
        else Lost++;
        return duel;
    }
}
