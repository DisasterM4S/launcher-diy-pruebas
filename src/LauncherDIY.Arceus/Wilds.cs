namespace LauncherDIY.Arceus;

// Which Pokémon are found in the five areas. What a legendary, a noble, an event or the tutorial puts there stays as it is.
internal sealed class Wilds(OpenGame game, Dex dex, IReadOnlySet<ArceusOption> options, long seed)
{
    public static readonly string[] Areas = ["ha_area01", "ha_area02", "ha_area03", "ha_area04", "ha_area05"];
    public static string PathOf(string area) => $"bin/encount/{area}/encount_data.bin";

    private const ulong Nothing = 0xCBF29CE484222645;
    // The one of the quest of Dusclops, which is looked for there.
    private const ulong Quest = 7663383561364099763;

    private readonly Dice dice = new(seed, "salvajes");
    private readonly Dictionary<Kind, int> uses = dex.Lines.ToDictionary(line => line, _ => 0);

    private sealed record Spot(FlatTable Table, FlatTable Slot, Kind Was, string Place);

    private enum Place { Land, Water, Sky }

    private static bool Changes(FlatTable table, FlatTable slot) =>
        slot["ShinyLock"] == 0 && slot.Id("SlotID") == Nothing && slot["Species"] is > 0 and not 201 && table.Id("TableID") != Quest;

    private static int LevelOf(FlatTable table, FlatTable slot)
    {
        int low = slot["OverrideMinLevel"] > 0 ? slot.Int("OverrideMinLevel") : table.Int("MinLevel"), high = slot["OverrideMaxLevel"] > 0 ? slot.Int("OverrideMaxLevel") : table.Int("MaxLevel");
        return (low + Math.Max(low, high)) / 2;
    }

    private static bool IsAlpha(FlatTable slot) => slot.Table("Oybn")["Oybn1"] != 0 || slot.Table("Oybn")["Oybn2"] != 0;

    public void Randomize()
    {
        bool byTable = options.Contains(ArceusOption.WildVariety);
        // The tables that hang from something: those of the trees and the rocks have one each, and those in the sky need something that flies.
        var (sky, marks) = (new HashSet<ulong>(), new HashSet<ulong>());
        foreach (var area in game.Field("bin/field/resident/AreaSettings.bin", "AreaSettingsTable").List("Table").Where(area => Areas.Any(area.Text("Name").StartsWith)))
        {
            foreach (var spawner in Rows(area, "Spawners", "PlacementSpawnerArchive").Where(spawner => spawner["IsSky"] != 0))
                sky.UnionWith(spawner.List("Field_20").Select(one => one.Id("EncounterTableID")));
            marks.UnionWith(Rows(area, "LandmarkItemSpawns", "LandmarkItemSpawnTable").Select(one => one.Id("EncounterTableID")));
        }

        // What the level of the game asks of each one, before anything else is moved.
        var tables = Areas.ToDictionary(area => area, area => game.Field(PathOf(area), "EncounterDataArchive", change: true).List("Table"));
        foreach (var area in Areas)
        {
            // Without more variety, a species becomes always the same one in all its area, as its swarms and its alphas.
            var groups = tables[area].SelectMany(table => table.List("Table").Where(slot => Changes(table, slot)).Select(slot => (Table: table, Slot: slot, Was: dex.ByForm.GetValueOrDefault((slot.Int("Species"), slot.Int("Form"))))))
                .Where(spot => spot.Was is not null)
                .GroupBy(spot => (Table: byTable ? spot.Table.Id("TableID") : 0, Was: spot.Was!, Place: sky.Contains(spot.Table.Id("TableID")) ? Place.Sky : Dex.IsFish(spot.Was!) ? Place.Water : Place.Land)).ToList();
            foreach (var group in dice.Shuffle(groups))
            {
                var levels = group.Select(spot => LevelOf(spot.Table, spot.Slot)).Order().ToList();
                var pick = Choose(group.Key.Was, group.Key.Place, levels[levels.Count / 2]);
                foreach (var (table, slot, _) in group) Fill(slot, MemberAt(pick, LevelOf(table, slot)));
            }
            if (byTable)
                foreach (var table in tables[area].Where(table => !marks.Contains(table.Id("TableID")) && !sky.Contains(table.Id("TableID")))) Widen(table);
        }
        Complete(tables, sky, marks);

        // Those of the night or of the rain would not be seen where they are now the only ones.
        foreach (var one in game.Open("bin/pokemon/data/poke_encount.bin", "EncounterMultiplierArchive", change: true).List("Table"))
            foreach (var when in one.Names().Where(name => name.Contains("Multiplier")))
                if (one.Real(when) == 0) one.SetReal(when, -1);
    }

    private IEnumerable<FlatTable> Rows(FlatTable area, string field, string root) =>
        area.Text(field) is { Length: > 0 } path && game.HasField(path) ? game.Field(path, root).List("Table") : [];

    // Without the rule of the levels, any of its line; the chosen one goes in the first place of the pair.
    private (Kind Line, Kind? Fixed) Choose(Kind was, Place place, int level)
    {
        bool Fits(Kind kind) => place switch { Place.Sky => Dex.Flies(kind), Place.Water => Dex.Swims(kind), _ => !Dex.IsFish(kind) };
        bool grown = options.Contains(ArceusOption.WildEvolutionLevels), curve = options.Contains(ArceusOption.WildPowerCurve), similar = options.Contains(ArceusOption.SimilarWild);
        if (place != Place.Water && !options.Contains(ArceusOption.NoWildLegendaries) && dice.Below(60) == 0
            && dex.WildLegends.Where(Fits).ToList() is { Count: > 0 } legends) return (dice.Pick(legends), null);

        var ones = new List<(Kind Kind, int Far)>();
        foreach (var line in dex.Lines)
            foreach (var kind in grown ? [Dex.AtLevel(line, level, dice)] : line.Line.ToList())
                if (Fits(kind) && kind.First == line) ones.Add((kind, similar ? Math.Max(0, Math.Abs(kind.Total - was.Total) - 40) : curve ? Dex.Distance(kind, level) : 0));
        // First what suits it, and of that, what has been seen the least: in the end all of them are somewhere.
        int near = Math.Max(0, ones.Select(one => one.Far).Order().ElementAt(Math.Min(ones.Count, 12) - 1));
        var suited = ones.Where(one => one.Far <= near).ToList();
        int least = suited.Min(one => uses[one.Kind.First]);
        var chosen = dice.Pick(suited.Where(one => uses[one.Kind.First] == least).ToList()).Kind;
        uses[chosen.First]++;
        return (chosen.First, grown ? null : chosen);
    }

    private Kind MemberAt((Kind Line, Kind? Fixed) pick, int level) => pick.Fixed ?? Dex.AtLevel(pick.Line, level, dice);

    private static void Fill(FlatTable slot, Kind kind)
    {
        slot["Species"] = kind.Species;
        slot["Form"] = kind.Form;
        slot["Gender"] = Dex.GenderOf(kind);
        slot["HasMoveset"] = 0;
        for (int move = 1; move <= 4; move++) { slot[$"Move{move}"] = 0; slot[$"Move{move}Mastered"] = 0; }
    }

    // Two more in the tables that already have several. The ones of a single species are swarms.
    private void Widen(FlatTable table)
    {
        var slots = table.List("Table");
        var plain = slots.Where(slot => Changes(table, slot) && !IsAlpha(slot) && slot["BaseProbability"] > 0).ToList();
        if (plain.Select(slot => slot["Species"]).Distinct().Count() < 3) return;
        for (int more = 0; more < 2; more++)
        {
            var like = dice.Pick(plain);
            if (dex.ByForm.GetValueOrDefault((like.Int("Species"), like.Int("Form"))) is not { } was) continue;
            var pick = Choose(was, Dex.IsFish(was) ? Place.Water : Place.Land, LevelOf(table, like));
            var slot = like.Copy();
            Fill(slot, MemberAt(pick, LevelOf(table, slot)));
            slots.Add(slot);
        }
        table.SetList("Table", slots);
    }

    // There are no eggs in this game: the first one of each line has to be somewhere, or the Pokédex could not be completed.
    private void Complete(Dictionary<string, List<FlatTable>> tables, HashSet<ulong> sky, HashSet<ulong> marks)
    {
        var found = new HashSet<Kind>();
        var spots = new List<(FlatTable Table, FlatTable Slot, int Level, bool Water)>();
        foreach (var table in tables.Values.SelectMany(area => area))
            foreach (var slot in table.List("Table").Where(slot => Changes(table, slot) && !IsAlpha(slot) && slot["BaseProbability"] > 0))
                if (dex.ByForm.TryGetValue((slot.Int("Species"), slot.Int("Form")), out var kind))
                {
                    if (Reached(table, slot)) found.Add(kind);
                    if (!sky.Contains(table.Id("TableID")) && !marks.Contains(table.Id("TableID")) && Reached(table, slot)) spots.Add((table, slot, LevelOf(table, slot), Dex.IsFish(kind)));
                }
        var taken = new HashSet<FlatTable>();
        foreach (var line in dice.Shuffle(dex.Lines.Where(line => !found.Contains(line))))
        {
            int last = line.Next.Count == 0 ? 100 : line.Next.Min(next => next.From) - 1;
            var free = spots.Where(spot => spot.Water == Dex.IsFish(line) && !taken.Contains(spot.Table)).ToList();
            var place = dice.Pick(free.Where(spot => spot.Level <= last).ToList() is { Count: > 0 } low ? low : free);
            taken.Add(place.Table);
            var slot = place.Slot.Copy();
            Fill(slot, line);
            slot["BaseProbability"] = Math.Max(1, place.Table.List("Table").Sum(one => one["BaseProbability"]) / 8);
            place.Table.List("Table").Add(slot);
        }
    }

    // Of a table with no condition of its own: the swarms of after the story could take too long.
    private static bool Reached(FlatTable table, FlatTable slot) => slot["OverrideMinLevel"] == 0 && slot.Table("Eligibility").Id("ConditionTypeID") == Nothing && table.List("Table").Count > 1;
}
