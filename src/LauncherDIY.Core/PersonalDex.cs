using System.Diagnostics;
using System.Text.Json;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Every Pokémon that the player has had, in all their runs. What each save tells stays here, although the run is started again or deleted.
public sealed class PersonalDex(string path)
{
    // The ones that the games of the app have, up to the seventh generation.
    public const int Last = 809;
    // All the ones there are: the saves that are read cannot have those after Last.
    public const int LastOfAll = 1025;
    public static readonly IReadOnlyList<(string Region, int First, int Last)> Regions =
        [("Kanto", 1, 151), ("Johto", 152, 251), ("Hoenn", 252, 386), ("Sinnoh", 387, 493), ("Teselia", 494, 649), ("Kalos", 650, 721), ("Alola", 722, 809),
            ("Galar", 810, 898), ("Hisui", 899, 905), ("Paldea", 906, LastOfAll)];

    // Clave: the ROM, as in the hall. Equipo: the highest level of each one in the team, 0 when it is not known. Campeones: the team that won the League.
    // Muertos: the same as Caidos with their names; null when it was written down before they were kept.
    public sealed record Run(string Clave, string Entrenador, string Juego, string Nombre, DateTime Fecha, double Segundos, int Medallas, IReadOnlyList<int> Tenidos,
        IReadOnlyDictionary<int, int> Equipo, IReadOnlyList<int> Caidos, IReadOnlyList<int> Variocolores, IReadOnlyList<int> Campeones, IReadOnlyList<RunHall.Fallen>? Muertos = null);

    // Runs: those where it was had, newest first. The rest are numbers of runs, but Deaths.
    public sealed record Mon(int Species, IReadOnlyList<string> Runs, int InTeam, int Won, int Deaths, int Level, bool Shiny);

    // A Pokémon with its evolutions, shown as the last of them that was used. Alive: runs of the team where none of them fell.
    public sealed record Kin(int Species, int InTeam, int Alive, int Won, int Level);

    public sealed record Book(int Runs, IReadOnlyDictionary<int, Mon> Had, IReadOnlyList<Kin> Best);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private static readonly Lock Gate = new();

    // What a save tells. Null when there is no run in it.
    public static Run? Read(string romPath, string saveFile, string game, string name)
    {
        if (AzaharRun.OpenAny(romPath, saveFile) is not { ChecksumsValid: true } save) return null;
        var run = AzaharRun.Load(romPath, saveFile);
        if (run.Team.Count == 0) return null;
        var own = RunDiary.Owned(save).Select(one => one.Pokemon).Where(one => !one.IsEgg).ToList();
        var had = own.Select(one => (int)one.Species).ToHashSet();
        // Its own Pokédex remembers also the ones released, traded or evolved.
        for (ushort species = 1; species <= Math.Min(save.MaxSpeciesID, (ushort)Last); species++)
            if (save.GetCaught(species)) had.Add(species);
        var team = new Dictionary<int, int>();
        void See(int species, int level) { if (species > 0) team[species] = Math.Max(level, team.GetValueOrDefault(species)); }
        foreach (var member in run.Milestones.SelectMany(milestone => milestone.Team).Concat(run.Team).Where(member => !member.Egg)) See(member.Species, member.Level);
        var dead = run.Deaths.Select(death => (int)death.Pokemon.Species).Where(species => species > 0).ToList();
        // Whoever fell had fought.
        foreach (var death in run.Deaths) See(death.Pokemon.Species, death.Pokemon.Level);
        had.UnionWith(team.Keys);
        var champions = run.Milestones.Where(milestone => milestone.Title.StartsWith("Liga", StringComparison.Ordinal)).SelectMany(milestone => milestone.Team).Where(member => !member.Egg).Select(member => (int)member.Species);
        return new(AzaharSaves.Key(romPath), RunDiary.TrainerOf(save), game, name, File.GetLastWriteTime(saveFile), run.Seconds, run.Badges, Known(had), team, dead, Known(own.Where(one => one.IsShiny).Select(one => (int)one.Species)), Known(champions), RunHall.FallenOf(run));
    }

    private static List<int> Known(IEnumerable<int> species) => species.Where(one => one is >= 1 and <= Last).Distinct().Order().ToList();

    // Writes down what the saves tell. A damaged file throws: writing over it would lose the runs.
    public IReadOnlyList<Run> Note(IReadOnlyList<Run> seen, bool keep = true)
    {
        lock (Gate)
        {
            var before = File.Exists(path) ? File.ReadAllText(path) : "[]";
            List<Run> runs;
            try
            {
                runs = JsonSerializer.Deserialize<List<Run>>(before, Json) ?? [];
            }
            catch (JsonException error)
            {
                Trace.TraceWarning(error.Message);
                throw new IOException("El archivo de tu Pokédex está dañado.", error);
            }
            foreach (var run in seen)
            {
                // The same trainer in the same game is the same run, wherever the ROM is now.
                var at = runs.FindIndex(one => one.Entrenador == run.Entrenador && one.Juego == run.Juego);
                if (at < 0) runs.Add(run);
                else runs[at] = Join(runs[at], run);
            }
            var after = JsonSerializer.Serialize(runs, Json);
            if (!keep || after == before || runs.Count == 0) return runs;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", after);
            File.Move(path + ".tmp", path, overwrite: true);
            return runs;
        }
    }

    // The fallen are those of the last save: going back to a copy undoes them.
    public void ReplaceProfile(IEnumerable<Run> runs)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(runs, Json));
            File.Move(path + ".tmp", path, true);
        }
    }

    internal static Run Join(Run old, Run now)
    {
        var (first, last) = old.Fecha <= now.Fecha ? (old, now) : (now, old);
        return last with
        {
            Segundos = Math.Max(old.Segundos, now.Segundos), Medallas = Math.Max(old.Medallas, now.Medallas),
            Tenidos = Known(first.Tenidos.Concat(last.Tenidos)), Variocolores = Known(first.Variocolores.Concat(last.Variocolores)), Campeones = Known(first.Campeones.Concat(last.Campeones)),
            Equipo = first.Equipo.Concat(last.Equipo).GroupBy(member => member.Key).OrderBy(same => same.Key).ToDictionary(same => same.Key, same => same.Max(member => member.Value)),
            Muertos = last.Muertos ?? first.Muertos,
        };
    }

    // With the runs of the hall: some of them ended before this was written down, and only their last team is known.
    public static IReadOnlyList<Run> Together(IReadOnlyList<Run> noted, IReadOnlyList<RunHall.Entry> hall)
    {
        var runs = noted.ToList();
        foreach (var entry in hall)
        {
            var team = entry.Equipo.GroupBy(member => member.Especie).ToDictionary(same => same.Key, same => same.Max(member => member.Nivel));
            var dead = (entry.Muertos ?? []).Select(fallen => fallen.Especie).ToList();
            foreach (var fallen in entry.Muertos ?? []) team[fallen.Especie] = Math.Max(fallen.Nivel, team.GetValueOrDefault(fallen.Especie));
            var ended = new Run(entry.Clave, "", entry.Juego, entry.Nombre, entry.Fecha, entry.Segundos, entry.Medallas, Known(team.Keys), team, dead, [], entry.Final == RunEnd.Terminada ? Known(entry.Equipo.Select(member => member.Especie)) : [], entry.Muertos);
            // The one that is still in its ROM, unless another run was started there: then it would have less time.
            var at = runs.FindIndex(run => run.Entrenador.Length > 0 && run.Clave == entry.Clave && run.Juego == entry.Juego && run.Segundos >= entry.Segundos - 60 && run.Medallas >= entry.Medallas);
            if (at < 0) runs.Add(ended);
            else runs[at] = Join(runs[at], ended) with { Clave = entry.Clave, Nombre = runs[at].Nombre, Caidos = runs[at].Caidos.Count >= dead.Count ? runs[at].Caidos : dead,
                Muertos = runs[at].Muertos is { } known && known.Count >= dead.Count ? known : entry.Muertos ?? runs[at].Muertos };
        }
        return runs.OrderByDescending(run => run.Fecha).ToList();
    }

    public static Book Of(IReadOnlyList<Run> noted, IReadOnlyList<RunHall.Entry> hall)
    {
        var runs = Together(noted, hall);
        var had = new Dictionary<int, Mon>();
        foreach (var species in Known(runs.SelectMany(run => run.Tenidos)))
        {
            var its = runs.Where(run => run.Tenidos.Contains(species)).ToList();
            had[species] = new(species, its.Select(run => run.Nombre).ToList(), its.Count(run => run.Equipo.ContainsKey(species)), its.Count(run => run.Campeones.Contains(species)),
                its.Sum(run => run.Caidos.Count(one => one == species)), its.Max(run => run.Equipo.GetValueOrDefault(species)), its.Any(run => run.Variocolores.Contains(species)));
        }

        var best = runs.SelectMany((run, index) => run.Equipo.Where(member => member.Key is >= 1 and <= Last).Select(member => (Species: member.Key, Level: member.Value, Run: run, Index: index)))
            .GroupBy(member => RunStatistics.Base(member.Species)).Select(kin =>
            {
                var its = kin.GroupBy(member => member.Index).Select(same => same.First().Run).ToList();
                bool Of(int species) => RunStatistics.Base(species) == kin.Key;
                var shown = kin.OrderByDescending(member => RunStatistics.Stage(member.Species)).ThenByDescending(member => member.Level).First().Species;
                return new Kin(shown, its.Count, its.Count(run => !run.Caidos.Any(Of)), its.Count(run => run.Campeones.Any(Of)), kin.Max(member => member.Level));
            })
            // Won Leagues first; then those that hold on in more runs; then the ones that got further.
            .Where(kin => kin.Alive > 0).OrderByDescending(kin => kin.Won).ThenByDescending(kin => kin.Alive).ThenBy(kin => kin.InTeam - kin.Alive).ThenByDescending(kin => kin.Level).ThenBy(kin => kin.Species).ToList();
        return new(runs.Count, had, best);
    }
}
