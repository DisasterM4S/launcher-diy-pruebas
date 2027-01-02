using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Statistics of a run, kept next to the ROM while the game is open from Launcher DIY: time played, every
// Pokémon that was in the team, deaths (Pokémon reaching the Muertos box) and where they happened. Beating the
// League writes a summary next to the ROM.
public sealed class AzaharStats
{
    // Caida: it fell in a battle where the game leaves it in the team; the time that the save had then.
    public sealed record Entry(ushort Especie, string Mote, double Desde, double? Muerte, string? Lugar, int Nivel = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Caida = null);

    private sealed record State(double Segundos, Dictionary<uint, Entry> Pokemon, int Liga);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string romPath;
    private readonly string path;
    private readonly string summaryPath;
    private readonly string journalPath;
    private State state;
    private bool dirty;

    public AzaharStats(string romPath)
    {
        var stem = Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath));
        this.romPath = romPath;
        path = stem + " - Estadísticas.json";
        summaryPath = stem + " - Resumen de la partida.txt";
        journalPath = stem + " - Nuzlocke.json";
        state = File.Exists(path)
            ? JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json) ?? new State(0, [], -1)
            : new State(0, [], -1);
        // Older versions could record a half-written trade record (PID 0).
        state.Pokemon.Remove(0);
    }

    public string SummaryPath => summaryPath;
    public double Seconds => state.Segundos;
    public IReadOnlyDictionary<uint, Entry> Pokemon => state.Pokemon;

    // A run that was already going when the statistics began, with the time that its save says.
    public void Begin(double seconds)
    {
        if (state.Segundos > 0 || state.Pokemon.Count > 0) return;
        state = state with { Segundos = seconds };
        dirty = true;
    }

    // The same Pokémon with another number: in Platinum a change of nature gives it one.
    public void Rename(uint before, uint after)
    {
        if (before == after || state.Pokemon.ContainsKey(after) || !state.Pokemon.Remove(before, out var entry)) return;
        state.Pokemon[after] = entry;
        dirty = true;
    }

    public void AddTime(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero) return;
        // A paused or minimized emulator stops the watcher's loop: long gaps do not count.
        state = state with { Segundos = state.Segundos + Math.Min(elapsed.TotalSeconds, 5) };
        dirty = true;
    }

    // Registers the Pokémon of the team the first time they are seen.
    public void SeeTeam(IEnumerable<PK6> team)
    {
        foreach (var pokemon in team)
        {
            // A record read in the middle of a trade can be half written (PID 0): skip it.
            if (!pokemon.ChecksumValid || pokemon.PID == 0 || pokemon.IsEgg || pokemon.Species is 0 or > 905) continue;
            if (state.Pokemon.TryGetValue(pokemon.PID, out var known))
            {
                // In the team again: it was brought back to life, or the save before its death was loaded.
                if (known is { Muerte: not null, Caida: null })
                {
                    state.Pokemon[pokemon.PID] = known = known with { Muerte = null, Lugar = null, Nivel = 0 };
                    dirty = true;
                }
                // Keep the species and nickname current: it evolves or gets a nickname after it joined.
                if (known.Muerte is null && pokemon.Nickname.Length > 0 &&
                    (known.Especie != pokemon.Species || known.Mote != pokemon.Nickname))
                {
                    state.Pokemon[pokemon.PID] = known with { Especie = pokemon.Species, Mote = pokemon.Nickname };
                    dirty = true;
                }
                continue;
            }
            state.Pokemon[pokemon.PID] = new Entry(pokemon.Species, pokemon.Nickname, state.Segundos, null, null);
            dirty = true;
        }
    }

    // The ones that fell and that nothing takes out of the team: they stay dead there.
    public void SeeFallen(IReadOnlyCollection<PK6> fallen, string? place, int saved)
    {
        SeeDead(fallen, place);
        foreach (var pokemon in fallen)
            if (state.Pokemon.TryGetValue(pokemon.PID, out var known)) state.Pokemon[pokemon.PID] = known with { Caida = saved };
    }

    // A save is loaded: the ones that fell after it was made did not.
    public void SeeLoaded(int saved)
    {
        foreach (var (pid, known) in state.Pokemon.ToArray())
        {
            if (known.Caida is not { } then || saved > then) continue;
            state.Pokemon[pid] = known with { Muerte = null, Lugar = null, Nivel = 0, Caida = null };
            dirty = true;
        }
    }

    // Pokémon in the Muertos box are dead; returns the names of the new ones. Without a place, they died before the
    // statistics existed.
    public List<string> SeeDead(IEnumerable<PK6> dead, string? place)
    {
        var names = new List<string>();
        foreach (var pokemon in dead)
        {
            if (pokemon.Species is 0 or > 905) continue;
            var entry = state.Pokemon.TryGetValue(pokemon.PID, out var known)
                ? known
                : new Entry(pokemon.Species, pokemon.Nickname, state.Segundos, null, null);
            if (entry.Muerte is not null) continue;
            state.Pokemon[pokemon.PID] = entry with { Muerte = state.Segundos, Lugar = place, Nivel = pokemon.CurrentLevel };
            names.Add(entry.Mote);
            dirty = true;
        }
        return names;
    }

    // Returns the summary path when this hall count means a new League victory.
    public string? ObserveHall(int hallCount, IReadOnlyList<PK6> team)
    {
        if (state.Liga < 0 || hallCount < state.Liga)
        {
            state = state with { Liga = hallCount };
            dirty = true;
            return null;
        }
        if (hallCount == state.Liga) return null;
        state = state with { Liga = hallCount };
        dirty = true;
        File.WriteAllText(summaryPath, Summary(team), Encoding.UTF8);
        Save();
        return summaryPath;
    }

    public string Summary(IReadOnlyList<PK6> team)
    {
        var text = new StringBuilder();
        text.AppendLine($"Resumen de la partida · {Path.GetFileNameWithoutExtension(summaryPath).Replace(" - Resumen de la partida", "")}");
        text.AppendLine($"Fecha: {DateTime.Now.ToString("d 'de' MMMM 'de' yyyy, HH:mm", new CultureInfo("es-ES"))}");
        text.AppendLine($"Tiempo jugado (registrado por Launcher DIY): {Duration(state.Segundos)}");
        text.AppendLine();

        if (File.Exists(journalPath))
        {
            var places = new PokemonNuzlockeJournal(journalPath).Places;
            int caught = places.Count(place => place.Estado == NuzlockeCaptureStatus.Capturado);
            text.AppendLine($"Capturas: {caught} de {places.Count} oportunidades registradas " +
                $"({places.Count - caught} gastadas sin capturar).");
        }
        else if (Caught() is { } zones)
            text.AppendLine($"Capturas: {zones.Caught} de {zones.All} zonas gastadas ({zones.All - zones.Caught} sin capturar).");
        text.AppendLine($"Pokémon distintos en el equipo: {state.Pokemon.Count}");

        var dead = state.Pokemon.Values.Where(entry => entry.Muerte is not null).ToList();
        text.AppendLine($"Muertes: {dead.Count}");
        foreach (var group in dead.GroupBy(entry => entry.Lugar ?? "Lugar desconocido").OrderByDescending(g => g.Count()))
            text.AppendLine($"  · {group.Key}: {group.Count()} ({string.Join(", ", group.Select(Name))})");
        text.AppendLine();

        if (state.Pokemon.Count > 0)
        {
            var longest = state.Pokemon.Values
                .OrderByDescending(entry => (entry.Muerte ?? state.Segundos) - entry.Desde).First();
            var lasted = (longest.Muerte ?? state.Segundos) - longest.Desde;
            text.AppendLine($"Pokémon que más ha durado: {Name(longest)}, {Duration(lasted)}" +
                (longest.Muerte is null ? " y sigue vivo." : longest.Lugar is null ? "." : $"; murió en {longest.Lugar}."));
        }
        if (team.Count > 0)
        {
            text.AppendLine("Equipo campeón:");
            foreach (var pokemon in team.Where(pokemon => !pokemon.IsEgg))
                text.AppendLine($"  · {Name(new Entry(pokemon.Species, pokemon.Nickname, 0, null, null))} Nv. {pokemon.Stat_Level}");
        }
        return text.ToString();
    }

    // Where there is no journal of the live game, what the saves have told.
    private (int Caught, int All)? Caught()
    {
        try
        {
            var zones = RunDiary.Open(romPath).Zones;
            return zones.Count == 0 ? null : (zones.Values.Count(zone => zone.Clave.Length > 0), zones.Count);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    public void Save()
    {
        if (!dirty) return;
        File.WriteAllText(path, JsonSerializer.Serialize(state, Json));
        dirty = false;
    }

    private static string Name(Entry entry)
    {
        var species = Species(entry.Especie);
        return entry.Mote.Length == 0 || IsSpecies(entry.Mote, species) ? species : $"{entry.Mote} ({species})";
    }

    // The fourth generation writes the names of the species in capitals.
    internal static bool IsSpecies(string nickname, string species) => nickname.Equals(species, StringComparison.OrdinalIgnoreCase);

    private static string Species(ushort species) => SpeciesName.GetSpeciesName(species, (int)LanguageID.Spanish);

    private static string Duration(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{time.Minutes} min";
    }
}
