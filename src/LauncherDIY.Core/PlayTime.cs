using System.Diagnostics;
using System.Text.Json;

namespace LauncherDIY.Core;

// Time played to each game through Launcher DIY, one record for each time its emulator was open.
public sealed class PlayTime(string path)
{
    public sealed record Session(Guid Juego, string Nombre, string Consola, DateTime Inicio, double Segundos);

    // Shorter than this it was not a game, but a mistake or an emulator that failed.
    private const double Shortest = 30;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Lock gate = new();
    private List<Session>? sessions;

    public IReadOnlyList<Session> Sessions
    {
        get { lock (gate) return Load().ToList(); }
    }

    public double Total(Guid game) => Sessions.Where(session => session.Juego == game).Sum(session => session.Segundos);

    public void Import(IEnumerable<Session> incoming, bool replace = false)
    {
        lock (gate)
        {
            var known = Load();
            if (sessions is null) throw new IOException("No se pudo leer el tiempo de juego.");
            var merged = PlayerProfile.SessionsOf(replace ? incoming : known.Concat(incoming));
            if (known.SequenceEqual(merged)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(merged, Json));
            File.Move(path + ".tmp", path, overwrite: true);
            sessions = merged;
        }
    }

    // Adds the session, or updates it while it goes on.
    public void Record(Session session)
    {
        if (session.Segundos < Shortest) return;
        lock (gate)
        {
            var known = Load();
            known.RemoveAll(other => other.Juego == session.Juego && other.Inicio == session.Inicio);
            known.Add(session);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(known, Json));
                File.Move(path + ".tmp", path, overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(error.Message);
            }
        }
    }

    // Counts while the emulator is open, and notes it every minute in case Launcher DIY is closed first.
    public async Task WatchAsync(int processId, Guid game, string name, string console, CancellationToken cancellation)
    {
        var session = new Session(game, name, console, DateTime.Now, 0);
        double noted = 0;
        try
        {
            using var process = Process.GetProcessById(processId);
            var clock = Stopwatch.StartNew();
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellation).ConfigureAwait(false);
                // A sleeping computer does not play.
                session = session with { Segundos = session.Segundos + Math.Min(clock.Elapsed.TotalSeconds, 15) };
                clock.Restart();
                if (session.Segundos - noted < 60) continue;
                noted = session.Segundos;
                Record(session);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally
        {
            Record(session);
        }
    }

    // Seconds of each of the last seven days, today the last one.
    public static IReadOnlyList<(DateTime Day, double Seconds)> Week(IEnumerable<Session> sessions, DateTime today)
    {
        var days = sessions.GroupBy(session => session.Inicio.Date).ToDictionary(day => day.Key, day => day.Sum(session => session.Segundos));
        return Enumerable.Range(-6, 7).Select(offset => today.Date.AddDays(offset)).Select(day => (day, days.GetValueOrDefault(day))).ToList();
    }

    private List<Session> Load()
    {
        if (sessions is not null) return sessions;
        try
        {
            return sessions = File.Exists(path) ? JsonSerializer.Deserialize<List<Session>>(File.ReadAllText(path), Json) ?? [] : [];
        }
        catch (JsonException)
        {
            // Kept aside rather than written over.
            try { File.Move(path, path + ".dañado", overwrite: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.TraceWarning(error.Message); }
            return sessions = [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Not remembered as empty: the next time it may be readable.
            Trace.TraceWarning(error.Message);
            return [];
        }
    }
}
