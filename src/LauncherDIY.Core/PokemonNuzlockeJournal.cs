using System.Text.Json;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace LauncherDIY.Core;

public enum NuzlockeEncounterDecision
{
    Eligible,
    Spent,
    DuplicateFamily,
}

public enum NuzlockeCaptureStatus
{
    Capturado,
    SinCaptura,
}

public sealed record NuzlockeCapture(string Lugar, ushort Especie, string Pokemon, NuzlockeCaptureStatus Estado)
{
    // Only in the ones read from the saves (RunDiary): number of the place, and how many more were caught in it.
    [JsonIgnore]
    public int Zona { get; init; } = -1;
    [JsonIgnore]
    public int Mas { get; init; }
    [JsonIgnore]
    public string Clave { get; init; } = "";
}

public sealed class PokemonNuzlockeJournal
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string path;
    private State state;

    public PokemonNuzlockeJournal(string path)
    {
        this.path = Path.GetFullPath(path);
        state = File.Exists(this.path)
            ? JsonSerializer.Deserialize<State>(File.ReadAllText(this.path), Json)
              ?? throw new InvalidDataException("El registro de Nuzlocke está vacío.")
            : new State([], [], false);
    }

    internal bool CapturesEnabled => state.CapturasHabilitadas;
    internal bool IsSpent(int location) => state.Lugares.ContainsKey(location);
    public IReadOnlyCollection<NuzlockeCapture> Places => state.Lugares.Values;

    // A wild Pokémon may be caught only while its place keeps its opportunity. With the duplicates clause an
    // already caught family does not spend the place unless the player catches it anyway.
    public NuzlockeEncounterDecision CaptureDecision(int location, ushort species, bool duplicatesClause) =>
        state.Lugares.ContainsKey(location) ? NuzlockeEncounterDecision.Spent
        : duplicatesClause && species is > 0 and <= 721 && state.Familias.Contains(Family(species))
            ? NuzlockeEncounterDecision.DuplicateFamily
            : NuzlockeEncounterDecision.Eligible;

    internal void EnableCaptures()
    {
        if (!CapturesEnabled)
            Save(state with { CapturasHabilitadas = true });
    }

    public void RegisterOwned(IEnumerable<ushort> species)
    {
        var owned = state.Familias.Concat(species.Where(id => id is > 0 and <= 721).Select(Family)).ToHashSet();
        if (owned.Count != state.Familias.Count)
            Save(state with { Familias = owned });
    }

    public NuzlockeEncounterDecision Record(int location, string label, ushort species, bool caught, bool duplicatesClause)
    {
        if (species is 0 or > 721)
            throw new ArgumentOutOfRangeException(nameof(species));
        if (state.Lugares.ContainsKey(location))
            return NuzlockeEncounterDecision.Spent;
        if (duplicatesClause && !caught && state.Familias.Contains(Family(species)))
            return NuzlockeEncounterDecision.DuplicateFamily;

        var capture = new NuzlockeCapture(label, species, SpeciesName.GetSpeciesName(species, (int)LanguageID.Spanish),
            caught ? NuzlockeCaptureStatus.Capturado : NuzlockeCaptureStatus.SinCaptura);
        var locations = new Dictionary<int, NuzlockeCapture>(state.Lugares) { [location] = capture };
        var owned = new HashSet<ushort>(state.Familias);
        if (caught) owned.Add(Family(species));
        Save(state with { Lugares = locations, Familias = owned });
        return NuzlockeEncounterDecision.Eligible;
    }

    // Replaces the generic "Zona N" labels of stored places with the name the labeler gives (null keeps it).
    public void Relabel(Func<int, string?> labeler)
    {
        var locations = new Dictionary<int, NuzlockeCapture>(state.Lugares);
        bool changed = false;
        foreach (var (location, capture) in state.Lugares)
        {
            if (!capture.Lugar.StartsWith("Zona ", StringComparison.Ordinal)) continue;
            if (labeler(location) is not { Length: > 0 } label || label == capture.Lugar) continue;
            locations[location] = capture with { Lugar = label };
            changed = true;
        }
        if (changed)
            Save(state with { Lugares = locations });
    }

    private void Save(State next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
            File.Move(temporary, path, overwrite: true);
            state = next;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static ushort Family(ushort species) => EvolutionTree.Evolves6.GetBaseSpeciesForm(species, 0).Species;

    private sealed record State(Dictionary<int, NuzlockeCapture> Lugares, HashSet<ushort> Familias,
                                bool CapturasHabilitadas);
}
