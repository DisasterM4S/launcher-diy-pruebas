namespace LauncherDIY.Arceus;

internal sealed class Trainers(OpenGame game, Dex dex, Moves moves, IReadOnlySet<ArceusOption> options, long seed)
{
    private const string Folder = "bin/trainer";

    // Those with a name in the story: the rival, the clans, the Captain, the merchant and who comes back for another battle.
    private static bool IsBoss(string name) => name.StartsWith("trdata_trainer", StringComparison.Ordinal) && int.Parse(name.AsSpan(14, 2)) is 4 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or (>= 30 and <= 38);

    public void Apply()
    {
        bool random = options.Contains(ArceusOption.Trainers), faster = options.Contains(ArceusOption.FasterLevels), own = options.Contains(ArceusOption.TrainerRandomMoves);
        int percent = options.Contains(ArceusOption.EasyRivals) ? 90 : options.Contains(ArceusOption.HardRivals) ? 110 : options.Contains(ArceusOption.ExtremeRivals) ? 120 : 100;
        if (!random && !faster && !own && percent == 100) return;
        foreach (var file in game.List(Folder))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            // Giratina is the end of the story.
            bool legend = name.EndsWith("giratina01", StringComparison.Ordinal), boss = IsBoss(name);
            var trainer = game.Open($"{Folder}/{file}", "TrainerData", change: true);
            var team = trainer.List("Team");
            var dice = new Dice(seed, name);
            if (random && !legend) Change(team, boss, trainer["Field_21"] == 1, dice);
            foreach (var poke in team)
            {
                int level = poke.Int("Level");
                if (faster) level = Levels.Faster(level);
                poke["Level"] = Math.Clamp((level * percent + 50) / 100, 1, 100);
                if (percent == 90 || percent == 110 && boss || percent == 120)
                    foreach (var stat in new[] { "GV_HP", "GV_ATK", "GV_DEF", "GV_SPE", "GV_SPA", "GV_SPD" }) poke[stat] = percent == 90 ? 0 : 10;
                if (own && !legend) Teach(poke, moves.Four(dex.ByForm.GetValueOrDefault((poke.Int("Species"), poke.Int("Form"))), dice));
            }
        }
    }

    private void Change(List<FlatTable> team, bool boss, bool oneByOne, Dice dice)
    {
        bool similar = options.Contains(ArceusOption.SimilarTrainers), curve = boss && options.Contains(ArceusOption.GymPowerCurve);
        int top = team.Max(poke => poke.Int("Level"));
        // Only for those who send them one at a time: the others take them all out together, and it would be six against one.
        if (boss && oneByOne && options.Contains(ArceusOption.BossTeams))
        {
            int size = top < 15 ? 2 : top < 25 ? 3 : top < 45 ? 4 : 6;
            while (team.Count < size)
            {
                var more = team[0].Copy();
                more["Level"] = Math.Max(1, team.Min(poke => poke.Int("Level")));
                team.Insert(0, more);
            }
        }
        var used = new HashSet<Kind>();
        int legends = 0;
        foreach (var poke in team)
        {
            int level = poke.Int("Level");
            dex.ByForm.TryGetValue((poke.Int("Species"), poke.Int("Form")), out var was);
            bool allowed = !options.Contains(ArceusOption.NoTrainerLegendaries) && legends < 2 && level >= 40 && dice.Chance(curve && level >= 60 ? 15 : 3);
            var ones = dex.All.Where(kind => kind.IsLegend == allowed && kind.Species != 493 && !used.Contains(kind.First) && (allowed || kind.From <= level && kind.Next.All(next => next.From > level))).ToList();
            if (!allowed)
            {
                var (low, high) = Dex.Band(level);
                int Far(Kind kind) => similar && was is not null ? Math.Max(0, Math.Abs(kind.Total - was.Total) - 40) : curve ? Math.Max(0, (low + high) / 2 - kind.Total) : Math.Max(0, kind.Total - high);
                int near = ones.Select(Far).Order().ElementAt(Math.Min(ones.Count, 15) - 1);
                ones = ones.Where(kind => Far(kind) <= near).ToList();
            }
            var chosen = dice.Pick(ones);
            used.Add(chosen.First);
            if (chosen.IsLegend) legends++;
            poke["Species"] = chosen.Species;
            poke["Form"] = chosen.Form;
            poke["Gender"] = Dex.GenderOf(chosen) is >= 0 and var gender ? gender : chosen.Info["Gender"] switch { 0 => 0, 254 => 1, 255 => 2, _ => dice.Below(2) };
            Teach(poke, []);
        }
    }

    // With none, those that it knows at its level.
    private static void Teach(FlatTable poke, IReadOnlyList<int> four)
    {
        for (int place = 0; place < 4; place++)
        {
            var move = poke.Table($"Move_0{place + 1}");
            move["Move"] = place < four.Count ? four[place] : 0;
            move["Mastered"] = 0;
        }
    }
}
