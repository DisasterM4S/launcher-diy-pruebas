namespace LauncherDIY.Arceus;

// A species, with its form, as the game has it before changing anything.
internal sealed class Kind(FlatTable info)
{
    public FlatTable Info { get; } = info;
    public int Species { get; } = info.Int("DexIndexNational");
    public int Form { get; } = info.Int("Form");
    public int Total { get; } = Dex.Stats.Sum(stat => info.Int(stat));
    public bool IsLegend => Dex.Legends.Contains(Species);
    public Kind? Previous { get; set; }
    public List<Kind> Next { get; } = [];
    // The level from which it is found already evolved.
    public int From { get; set; }
    public Kind First => Previous?.First ?? this;
    // How many evolutions are left, by its longest way.
    public int Left => Next.Count == 0 ? 0 : 1 + Next.Max(next => next.Left);
    public IEnumerable<Kind> Line => Next.SelectMany(next => next.Line).Prepend(this);
    public string Key => $"{Species}-{Form}";
    public bool IsType(int type) => Info["Type1"] == type || Info["Type2"] == type;
}

internal sealed class Dex
{
    public static readonly string[] Stats = ["Stat_HP", "Stat_ATK", "Stat_DEF", "Stat_SPA", "Stat_SPD", "Stat_SPE"];
    public static readonly HashSet<int> Legends = [480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 641, 642, 645, 905];
    // The ones that can be met anywhere with no story of their own.
    private static readonly HashSet<int> LooseLegends = [489, 490, 491, 492];
    // Forms of a battle, of an event or of a noble, that are not to be caught; and those with all their own places (Unown).
    private static readonly HashSet<(int, int)> NotToCatch = [(59, 2), (101, 2), (549, 2), (713, 2), (900, 1), (421, 1), (483, 1), (484, 1), (487, 1), (492, 1)];

    // They only swim: never on dry land.
    private static readonly HashSet<int> Fish = [72, 73, 129, 130, 211, 223, 226, 339, 340, 456, 457, 458, 550, 902, 904];
    // And these are at home both on land and in the water.
    private static readonly HashSet<int> Swimmers = [54, 55, 224, 363, 364, 365, 393, 394, 395, 418, 419, 501, 502, 503, 399, 400, 489, 490];
    private static readonly HashSet<int> Flyers = [41, 42, 169, 81, 82, 462, 92, 93, 176, 468, 193, 469, 198, 430, 200, 429, 207, 472, 267, 269, 414, 415, 416, 396, 397, 398, 425, 426, 441, 437, 479, 627, 628, 476, 123, 478];

    public List<Kind> All { get; }
    public IReadOnlyDictionary<(int Species, int Form), Kind> ByForm { get; }
    // The first ones of each line of evolution that can be caught, legends apart.
    public List<Kind> Lines { get; }
    public List<Kind> WildLegends { get; }

    public Dex(OpenGame game)
    {
        var rows = game.Open("bin/pml/personal/personal_data_total.perbin", "PersonalTable").List("Table").Where(row => row["IsPresentInGame"] != 0).ToList();
        All = rows.Select(row => new Kind(row)).Where(kind => kind.Species != 201 && !NotToCatch.Contains((kind.Species, kind.Form))
            && !(kind.Species == 479 && kind.Form > 0)).ToList();
        ByForm = All.ToDictionary(kind => (kind.Species, kind.Form));
        foreach (var set in game.Open("bin/pml/evolution/evolution_data_total.evobin", "EvolutionTable").List("Table"))
        {
            if (!ByForm.TryGetValue((set.Int("Species"), set.Int("Form")), out var from)) continue;
            foreach (var way in set.List("Table"))
                if (ByForm.TryGetValue((way.Int("Species"), way.Int("Form")), out var to) && !from.Next.Contains(to))
                {
                    from.Next.Add(to);
                    // Mothim is that of the three Burmy.
                    to.Previous ??= from;
                    to.From = way.Int("Level");
                }
        }
        foreach (var first in All.Where(kind => kind.Previous is null)) Settle(first);
        Lines = All.Where(kind => kind.Previous is null && !kind.IsLegend).ToList();
        WildLegends = All.Where(kind => LooseLegends.Contains(kind.Species)).ToList();
    }

    // Those that do not evolve by level count from the 30, or from the 20 if there is another one after it.
    private static void Settle(Kind kind)
    {
        foreach (var next in kind.Next)
        {
            if (next.Previous != kind) continue;
            if (next.From == 0) next.From = Math.Max(next.Left > 0 ? 20 : 30, kind.From);
            Settle(next);
        }
    }

    public static bool IsFish(Kind kind) => Fish.Contains(kind.Species);
    public static bool Swims(Kind kind) => Fish.Contains(kind.Species) || Swimmers.Contains(kind.Species);
    public static bool Flies(Kind kind) => Flyers.Contains(kind.Species);

    // The one of its line that is found at a level. Of several, one at random.
    public static Kind AtLevel(Kind kind, int level, Dice dice)
    {
        var at = kind.First;
        while (at.Next.Where(next => next.From <= level).ToList() is { Count: > 0 } ready) at = dice.Pick(ready);
        return at;
    }

    // How strong are the ones that suit a level.
    public static (int Low, int High) Band(int level)
    {
        int at = Math.Min(level, 55);
        return (180 + 5 * at, 330 + 5 * at + at / 5);
    }

    public static int Distance(Kind kind, int level)
    {
        var (low, high) = Band(level);
        return kind.Total < low ? low - kind.Total : Math.Max(0, kind.Total - high);
    }

    // 0 to 2: that of the game for each one, or the only one that a form can have.
    public static int GenderOf(Kind kind) => kind.Species == 902 ? kind.Form : -1;
}
