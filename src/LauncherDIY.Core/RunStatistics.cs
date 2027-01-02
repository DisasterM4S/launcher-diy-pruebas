using PKHeX.Core;

namespace LauncherDIY.Core;

// What all the runs of the player tell together: the ones of the hall and those still going on.
public sealed class RunStatistics
{
    // Final: null while the run goes on. Muertos: null when it is not known who fell, only how many (Caidos).
    public sealed record Run(string Juego, string Nombre, RunEnd? Final, int Medallas, int Huecos, double Segundos, IReadOnlyList<int> Equipo,
        IReadOnlyList<RunHall.Fallen>? Muertos, int Caidos, string? Verdugo);

    // A Pokémon with its evolutions, shown as the one of them seen most. Level: the average one, 0 when unknown.
    public sealed record Kin(int Species, int Count, int Level)
    {
        public string Name => SpeciesName.GetSpeciesName((ushort)Species, (int)LanguageID.Spanish);
    }

    public sealed record Tally(string Name, int Count);

    public sealed record GameTally(string Name, int Runs, int Won);

    public int Runs { get; private init; }
    public int Won { get; private init; }
    public int Lost { get; private init; }
    public int Abandoned { get; private init; }
    public int Going { get; private init; }
    public double Seconds { get; private init; }
    public int Deaths { get; private init; }
    // Of the runs won, when their time is known.
    public double? AverageWon { get; private init; }
    public Run? Fastest { get; private init; }
    public IReadOnlyList<Kin> Used { get; private init; } = [];
    public IReadOnlyList<Kin> Fallen { get; private init; } = [];
    public IReadOnlyList<Tally> Places { get; private init; } = [];
    public IReadOnlyList<Tally> Killers { get; private init; } = [];
    public IReadOnlyList<GameTally> Games { get; private init; } = [];
    // Runs lost with each number of badges, from none to the most that any of the games has.
    public IReadOnlyList<int> LostAt { get; private init; } = [];

    // Of the runs that got to an end, how many were won.
    public double? WonShare => Won + Lost == 0 ? null : (double)Won / (Won + Lost);

    public static RunStatistics Of(IReadOnlyList<Run> runs)
    {
        var won = runs.Where(run => run is { Final: RunEnd.Terminada, Segundos: >= 60 }).ToList();
        // Alola has no badges to count.
        var lost = runs.Where(run => run is { Final: RunEnd.Perdida, Huecos: > 0 }).ToList();
        var dead = runs.SelectMany(run => run.Muertos ?? []).ToList();
        return new RunStatistics
        {
            Runs = runs.Count,
            Won = runs.Count(run => run.Final == RunEnd.Terminada),
            Lost = runs.Count(run => run.Final == RunEnd.Perdida),
            Abandoned = runs.Count(run => run.Final == RunEnd.Abandonada),
            Going = runs.Count(run => run.Final is null),
            Seconds = runs.Sum(run => run.Segundos),
            Deaths = runs.Sum(run => Math.Max(run.Caidos, run.Muertos?.Count ?? 0)),
            AverageWon = won.Count == 0 ? null : won.Average(run => run.Segundos),
            Fastest = won.MinBy(run => run.Segundos),
            // Once for each run, although two of the family were in it.
            Used = Families(runs.SelectMany((run, index) => run.Equipo.Select(species => (Species: species, Level: 0, Run: index)).DistinctBy(member => Base(member.Species)))),
            Fallen = Families(dead.Select((member, index) => (member.Especie, member.Nivel, index))),
            Places = Count(dead.Select(member => member.Lugar)),
            Killers = Count(runs.Select(run => run.Verdugo)),
            Games = runs.GroupBy(run => run.Juego).Select(game => new GameTally(game.Key, game.Count(), game.Count(run => run.Final == RunEnd.Terminada)))
                .OrderByDescending(game => game.Runs).ThenBy(game => game.Name, StringComparer.CurrentCulture).ToList(),
            LostAt = lost.Count == 0 ? [] : Enumerable.Range(0, Math.Max(8, lost.Max(run => run.Medallas)) + 1).Select(badges => lost.Count(run => run.Medallas == badges)).ToList(),
        };
    }

    private static IReadOnlyList<Kin> Families(IEnumerable<(int Species, int Level, int Run)> members) => members.Where(member => member.Species > 0)
        .GroupBy(member => Base(member.Species))
        .Select(kin =>
        {
            var levels = kin.Where(member => member.Level > 0).ToList();
            // Between two seen as often, the later one of the line.
            var shown = kin.GroupBy(member => member.Species).OrderByDescending(same => same.Count()).ThenByDescending(same => Stage(same.Key)).First().Key;
            return new Kin(shown, kin.Count(), levels.Count == 0 ? 0 : (int)Math.Round(levels.Average(member => member.Level)));
        })
        .OrderByDescending(kin => kin.Count).ThenBy(kin => kin.Species).ToList();

    private static IReadOnlyList<Tally> Count(IEnumerable<string?> names) => names.Where(name => !string.IsNullOrWhiteSpace(name))
        .GroupBy(name => name!.Trim(), StringComparer.CurrentCultureIgnoreCase).Select(same => new Tally(same.First()!.Trim(), same.Count()))
        .OrderByDescending(tally => tally.Count).ThenBy(tally => tally.Name, StringComparer.CurrentCulture).ToList();

    private static readonly EvolutionTree Tree = EvolutionTree.GetEvolutionTree(EntityContext.Gen7);
    // Those that Leyendas Pokémon: Arceus added.
    private static EvolutionTree? TreeOf(int species) => species switch { >= 1 and <= 809 => Tree, >= 899 and <= 905 => EvolutionTree.Evolves8a, _ => null };

    internal static int Base(int species) => TreeOf(species)?.GetBaseSpeciesForm((ushort)species, 0).Species ?? species;

    internal static int Stage(int species) => TreeOf(species)?.Reverse.GetPreEvolutions((ushort)species, 0).Count() ?? 0;
}
