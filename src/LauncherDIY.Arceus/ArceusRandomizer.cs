namespace LauncherDIY.Arceus;

// Makes the files that change of the game: the rest is still that of the original. The same seed and options give the same ones, byte for byte.
public static class ArceusRandomizer
{
    public static SortedDictionary<string, byte[]> Generate(IGameFiles files, long seed, IReadOnlySet<ArceusOption> options, CancellationToken cancellation = default)
    {
        bool Has(ArceusOption option) => options.Contains(option);
        var game = new OpenGame(files);
        var dex = new Dex(game);
        var moves = new Moves(game);
        void Step(bool on, Action action)
        {
            cancellation.ThrowIfCancellationRequested();
            if (on) action();
        }

        Step(Has(ArceusOption.WildEncounters), () => new Wilds(game, dex, options, seed).Randomize());
        Step(Has(ArceusOption.Starters), () => Statics.RandomizeStarters(game, dex, options, seed));
        Step(Has(ArceusOption.StaticPokemon), () => Statics.RandomizeEvents(game, dex, seed));
        Step(Has(ArceusOption.FasterLevels), () => Levels.Raise(game));

        // The types come before the moves, since each one learns some of its own.
        Step(Has(ArceusOption.Types), () => Traits.ChangeTypes(game, dex, seed));
        Step(Has(ArceusOption.ShuffleStats), () => Traits.ShuffleStats(game, dex, seed));
        Step(Has(ArceusOption.EasierCatching), () => Traits.EaseCatching(game));
        Step(Has(ArceusOption.LevelEvolutions), () => Traits.EvolveByLevel(game, dex));
        Step(Has(ArceusOption.EasierEvolutions), () => Traits.EvolveEarlier(game, dex));
        Step(Has(ArceusOption.Evolutions), () => Traits.ChangeEvolutions(game, dex, seed));
        Step(true, () => moves.ChangeNumbers(options, seed));
        Step(Has(ArceusOption.Learnsets), () => moves.ChangeLearned(dex, seed));
        Step(Has(ArceusOption.Tutors), () => moves.ChangeTaught(seed));
        Step(Has(ArceusOption.TmCompatibility), () => Moves.ChangeWhoCanLearn(game, seed));
        Step(true, () => new Trainers(game, dex, moves, options, seed).Apply());

        Step(Has(ArceusOption.FieldItems), () => Things.ChangeField(game, seed));
        Step(Has(ArceusOption.WildHeldItems), () => Things.ChangeDrops(game, seed));
        Step(Has(ArceusOption.GiftItems), () => Things.ChangeGifts(game, seed));
        Step(Has(ArceusOption.Shops), () => Things.ChangeShops(game, seed));
        Step(Has(ArceusOption.MartRareCandies), () => Things.SellCandies(game));
        Step(Has(ArceusOption.StartingRareCandies), () => Things.StartWithCandies(game));
        Step(Has(ArceusOption.QuickBalls), () => Things.SellJets(game));
        Step(Has(ArceusOption.LeagueRules), () => Things.StopSelling(game, 23, 41));
        Step(Has(ArceusOption.Vials), () => Things.MakeVials(game));
        Step(Has(ArceusOption.PoliticalNpcs), () => Neighbours.Talk(game, seed));
        return game.Changed();
    }
}
