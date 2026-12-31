using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LauncherDIY.Core;

public enum RunEnd { Terminada, Perdida, Abandonada }

// Runs that ended, to compare them. They stay here even when the variant is deleted.
public sealed class RunHall(string path)
{
    public sealed record Member(int Especie, string Nombre, int Nivel);

    // Clave: the ROM it was played with, so each run is here once. Aviso: added by the app, not by the player.
    public sealed record Entry(string Clave, DateTime Fecha, string Juego, string Nombre, RunEnd Final, int Medallas, int Huecos,
        double Segundos, IReadOnlyList<Member> Equipo, int Caidos, string? Verdugo = null, long? Semilla = null, bool Automatica = false,
        IReadOnlyList<Rule>? Retos = null, IReadOnlyList<Fallen>? Muertos = null);

    // Nivel 0 or Lugar null: not known.
    public sealed record Fallen(int Especie, string Nombre, int Nivel, string? Lugar);

    // A rule that the player had set for the run, and whether it held until the end.
    public sealed record Rule(string Nombre, bool Cumplido);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private static readonly Lock Gate = new();

    // Newest first.
    public IReadOnlyList<Entry> Entries
    {
        get { lock (Gate) return Read().OrderByDescending(entry => entry.Fecha).ToList(); }
    }

    public Entry? Of(string romPath)
    {
        var key = AzaharSaves.Key(romPath);
        return Entries.FirstOrDefault(entry => entry.Clave == key);
    }

    public static Entry Describe(string romPath, string game, string name, AzaharRun run, RunEnd end, string? killer = null, bool automatic = false) =>
        new(AzaharSaves.Key(romPath), DateTime.Now, game, name, end, run.Badges, run.BadgeSlots, run.Seconds,
            run.Team.Where(member => !member.Egg).Select(member => new Member(member.Species, member.Name, member.Level)).ToList(),
            run.Deaths.Count, string.IsNullOrWhiteSpace(killer) ? null : killer.Trim(), PokemonRandomizationCode.OfVariant(romPath)?.Seed, automatic, RulesOf(romPath), FallenOf(run));

    public static IReadOnlyList<Fallen> FallenOf(AzaharRun run) =>
        run.Deaths.Select(death => new Fallen(death.Pokemon.Species, death.Pokemon.Name, death.Pokemon.Level, death.Place)).ToList();

    private static IReadOnlyList<Rule>? RulesOf(string romPath)
    {
        try
        {
            var rules = RunChallenges.Open(romPath);
            return rules.All.Count == 0 ? null : rules.All.Select(rule => new Rule(RunChallenges.Title(rule), rules.BreakOf(rule.Reto) is null)).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    // Takes the place of what there was of the same run.
    public void ReplaceProfile(IEnumerable<Entry> incoming) => Change(entries => { entries.Clear(); entries.AddRange(incoming); });

    public void Put(Entry entry) => Change(entries => { entries.RemoveAll(other => other.Clave == entry.Clave); entries.Add(entry); });

    public void Remove(string key) => Change(entries => entries.RemoveAll(entry => entry.Clave == key));

    // A won League goes in by itself, unless the player has already put that run in the hall.
    public bool PutIfWon(string romPath, string game, string name, AzaharRun run)
    {
        if (!run.LeagueWon || run.Team.Count == 0 || Of(romPath) is not null) return false;
        Put(Describe(romPath, game, name, run, RunEnd.Terminada, automatic: true));
        return true;
    }

    private void Change(Action<List<Entry>> change)
    {
        lock (Gate)
        {
            var entries = Read();
            change(entries);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(entries, Json));
            File.Move(path + ".tmp", path, overwrite: true);
        }
    }

    // A damaged file throws: writing over it would lose the runs.
    private List<Entry> Read()
    {
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path), Json) ?? [];
        }
        catch (JsonException error)
        {
            Trace.TraceWarning(error.Message);
            throw new IOException("El archivo del salón está dañado.", error);
        }
    }
}
