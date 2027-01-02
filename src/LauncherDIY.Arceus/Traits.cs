namespace LauncherDIY.Arceus;

// What each species is like: types, numbers, how hard it is to catch and how it evolves.
internal static class Traits
{
    public const string Personal = "bin/pml/personal/personal_data_total.perbin";
    private const string Evolutions = "bin/pml/evolution/evolution_data_total.evobin";
    private const int ByLevel = 4, AsMale = 23, AsFemale = 24;

    private static List<FlatTable> Rows(OpenGame game) => game.Open(Personal, "PersonalTable", change: true).List("Table");

    public static void ChangeTypes(OpenGame game, Dex dex, long seed)
    {
        Rows(game);
        foreach (var line in dex.All.Where(kind => kind.Previous is null))
        {
            var dice = new Dice(seed, "tipos " + line.Key);
            Give(line, dice.Below(18), dice.Chance(50) ? dice.Below(18) : -1, dice);
        }

        // A line keeps its type; sometimes one gets another when it evolves, or changes the second.
        static void Give(Kind kind, int first, int second, Dice dice)
        {
            kind.Info["Type1"] = first;
            kind.Info["Type2"] = second < 0 ? first : second;
            foreach (var next in kind.Next.Where(next => next.Previous == kind)) Give(next, first, dice.Chance(second < 0 ? 35 : 15) ? dice.Below(18) : second, dice);
        }
    }

    public static void ShuffleStats(OpenGame game, Dex dex, long seed)
    {
        Rows(game);
        // The same change of places for all its line.
        foreach (var line in dex.All.Where(kind => kind.Previous is null))
        {
            var order = new Dice(seed, "estadísticas " + line.Key).Shuffle(Dex.Stats);
            foreach (var kind in line.Line.Where(kind => kind.First == line))
            {
                var values = order.ConvertAll(stat => kind.Info[stat]);
                foreach (var (stat, value) in Dex.Stats.Zip(values)) kind.Info[stat] = value;
            }
        }
    }

    public static void EaseCatching(OpenGame game)
    {
        foreach (var row in Rows(game).Where(row => row["IsPresentInGame"] != 0)) row["CatchRate"] = Math.Max(row["CatchRate"], 120);
    }

    private static IEnumerable<(Kind From, List<FlatTable> Ways)> Ways(OpenGame game, Dex dex) => game.Open(Evolutions, "EvolutionTable", change: true).List("Table")
        .Where(set => set.List("Table").Count > 0 && dex.ByForm.ContainsKey((set.Int("Species"), set.Int("Form")))).Select(set => (dex.ByForm[(set.Int("Species"), set.Int("Form"))], set.List("Table")));

    // Each one evolves into another of its own step, so all of them still come from some other and no line goes back.
    public static void ChangeEvolutions(OpenGame game, Dex dex, long seed)
    {
        var dice = new Dice(seed, "evoluciones");
        var evolved = dex.All.Where(kind => kind.Previous is not null).ToList();
        var into = evolved.GroupBy(kind => (kind.Left, kind.First == kind.Previous)).SelectMany(step => step.Zip(dice.Shuffle(step))).ToDictionary(pair => pair.First, pair => pair.Second);
        foreach (var way in Ways(game, dex).SelectMany(one => one.Ways))
            if (dex.ByForm.TryGetValue((way.Int("Species"), way.Int("Form")), out var to) && into.TryGetValue(to, out var other))
            {
                way["Species"] = other.Species;
                way["Form"] = other.Form;
            }
    }

    public static void EvolveByLevel(OpenGame game, Dex dex)
    {
        foreach (var (from, ways) in Ways(game, dex))
        {
            var targets = ways.GroupBy(way => (way["Species"], way["Form"])).ToList();
            bool IsLevel(FlatTable way) => way["Level"] > 0 && way["Method"] is not (17 or 18);
            if (ways.All(IsLevel)) continue;
            int level = from.Next.Count > 0 ? from.Next.Max(next => next.From) : 30;
            void Set(FlatTable way, int method, int at) { way["Method"] = method; way["Argument"] = 0; way["Level"] = at; }

            if (targets.Count == 1)
            {
                Set(ways[0], ByLevel, level);
                ways.RemoveRange(1, ways.Count - 1);
            }
            // By its sex: the one of the Dawn Stone, and the two of Basculin.
            else if (targets.Count == 2 && ways.Exists(way => way["Method"] is 17 or 18 or 53))
            {
                int female = ways.Exists(way => way["Method"] == 18) ? 1 : ways.Exists(way => way["Method"] == 53) ? 1 : 0;
                // Ralts and Snorunt: those of the other sex go by the level they had.
                if (ways[0]["Method"] == 53) { Set(ways[0], AsMale, level); Set(ways[1], AsFemale, level); }
                else { Set(ways[0], female == 1 ? AsMale : AsFemale, ways[0].Int("Level")); Set(ways[1], female == 1 ? AsFemale : AsMale, ways[1].Int("Level")); }
            }
            // Eevee and Scyther choose with what each one is given: what they need is a stone, or the hour of the day.
        }
    }

    public static void EvolveEarlier(OpenGame game, Dex dex)
    {
        foreach (var (from, ways) in Ways(game, dex))
            foreach (var way in ways.Where(way => way["Level"] > 0))
                way["Level"] = Math.Min(way.Int("Level"), from.Left > 1 ? 30 : 40);
    }
}
