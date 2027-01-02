namespace LauncherDIY.Arceus;

// «Progresión más rápida»: almost the same at the beginning, and the last ones of the story at 90.
internal static class Levels
{
    private static readonly (int From, int To)[] Points = [(1, 1), (5, 5), (10, 11), (18, 20), (36, 46), (46, 60), (58, 78), (65, 90), (70, 92), (75, 95), (100, 100)];

    public static int Faster(int level)
    {
        for (int at = 1; at < Points.Length; at++)
            if (level <= Points[at].From)
            {
                var (low, high) = (Points[at - 1], Points[at]);
                return low.To + ((level - low.From) * (high.To - low.To) * 2 + high.From - low.From) / ((high.From - low.From) * 2);
            }
        return 100;
    }

    // All that is met in the field and in the events. Those of the trainers go in their teams.
    public static void Raise(OpenGame game)
    {
        foreach (var area in Wilds.Areas)
            foreach (var table in game.Field(Wilds.PathOf(area), "EncounterDataArchive", change: true).List("Table"))
            {
                table["MinLevel"] = Faster(table.Int("MinLevel"));
                table["MaxLevel"] = Faster(table.Int("MaxLevel"));
                foreach (var slot in table.List("Table"))
                    foreach (var level in new[] { "OverrideMinLevel", "OverrideMaxLevel" })
                        if (slot[level] > 0) slot[level] = Faster(slot.Int(level));
            }
        foreach (var one in game.Open(Statics.Events, "EventEncountArchive", change: true).List("Table").SelectMany(one => one.List("Table")))
            one["Level"] = Faster(one.Int("Level"));
        foreach (var one in game.Open(Statics.Gifts, "PokeAddArchive", change: true).List("Table")) one["Level"] = Faster(one.Int("Level"));
    }
}
