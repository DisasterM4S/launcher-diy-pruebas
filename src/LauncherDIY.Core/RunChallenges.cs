using System.Text.Json;
using System.Text.Json.Serialization;
using PKHeX.Core;

namespace LauncherDIY.Core;

public enum Challenge { Monotipo, SinRepetirTipo, UnaPorZona, SinLegendarios, SinCaidos, SinObjetos, SinCentros }

// Rules that the player sets for a run. The first five are checked in each save; the others only the player knows.
public sealed class RunChallenges
{
    // Tipo: the type of Monotipo, as PKHeX numbers them.
    public sealed record Chosen(Challenge Reto, int Tipo = -1);

    public sealed record Break(string Motivo, double Segundos);

    private sealed record State(List<Chosen> Elegidos, Dictionary<Challenge, Break> Roturas);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private readonly string path;
    private State state;

    private RunChallenges(string path, State state) => (this.path, this.state) = (path, state);

    public IReadOnlyList<Chosen> All => state.Elegidos;
    public Break? BreakOf(Challenge challenge) => state.Roturas.GetValueOrDefault(challenge);

    public static IReadOnlyList<string> Types { get; } = GameInfo.GetStrings("es").types.Take(18).ToArray();

    public static string Title(Chosen chosen) => chosen.Reto switch
    {
        Challenge.Monotipo => $"Monotipo {Types[chosen.Tipo]}", Challenge.SinRepetirTipo => "Sin repetir tipo", Challenge.UnaPorZona => "Una captura por zona",
        Challenge.SinLegendarios => "Sin legendarios", Challenge.SinCaidos => "Sin perder a nadie", Challenge.SinObjetos => "Sin objetos en combate", _ => "Sin Centros Pokémon",
    };

    public static string Rule(Challenge challenge) => challenge switch
    {
        Challenge.Monotipo => "Todo tu equipo comparte el tipo que elijas.", Challenge.SinRepetirTipo => "Dos Pokémon del equipo no pueden tener un tipo en común.",
        Challenge.UnaPorZona => "Un solo Pokémon capturado en cada zona.", Challenge.SinLegendarios => "Ni legendarios ni singulares en el equipo.",
        Challenge.SinCaidos => "Todos llegan vivos al final.", Challenge.SinObjetos => "Ninguna poción ni otro objeto durante los combates.", _ => "Solo te curas con objetos o descansando.",
    };

    // The types of a variant that changes them are not those of the original game, and its save does not tell them.
    public static bool Checks(Challenge challenge, bool changedTypes) => challenge switch
    {
        Challenge.SinObjetos or Challenge.SinCentros => false,
        Challenge.Monotipo or Challenge.SinRepetirTipo => !changedTypes,
        _ => true,
    };

    // Renegade gives other types to many Pokémon, also without the option.
    public static bool ChangesTypes(string romPath) => PokemonRandomizationCode.OfVariant(romPath)?.Options.Contains(PokemonOption.Types) == true ||
        PokemonGames.IsRenegadeVariant(romPath) || PokemonGames.IsRenegade(romPath);

    public static string PathOf(string romPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath))!, Path.GetFileNameWithoutExtension(romPath) + " - Retos.json");

    public static RunChallenges Open(string romPath)
    {
        var path = PathOf(romPath);
        if (!File.Exists(path)) return new(path, new([], []));
        var read = JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json);
        if (read is not { Elegidos: not null, Roturas: not null } || read.Elegidos.Any(chosen => chosen.Reto == Challenge.Monotipo && chosen.Tipo is < 0 or >= 18))
            throw new InvalidDataException("El archivo de los retos está dañado.");
        return new(path, read);
    }

    // A rule that was already there keeps its break; a new one, or another type, starts clean.
    public void Choose(IEnumerable<Chosen> chosen)
    {
        var next = chosen.ToList();
        Save(new(next, state.Roturas.Where(broken => next.Any(rule => rule.Reto == broken.Key && state.Elegidos.Contains(rule))).ToDictionary()));
    }

    // Only the player knows it, or says that a break should not count.
    public void Mark(Challenge challenge, bool broken, double seconds)
    {
        var next = new Dictionary<Challenge, Break>(state.Roturas);
        if (broken) next[challenge] = new("Lo has marcado tú", seconds);
        else next.Remove(challenge);
        Save(state with { Roturas = next });
    }

    // After each save. A break stays even if the team changes afterwards, unless the player goes back to an older save.
    internal static void Check(string romPath, SaveFile save, RunDiary diary)
    {
        if (!File.Exists(PathOf(romPath))) return;
        var rules = Open(romPath);
        if (rules.All.Count == 0) return;
        double now = save.PlayedHours * 3600.0 + save.PlayedMinutes * 60 + save.PlayedSeconds;
        var breaks = rules.state.Roturas.Where(broken => broken.Value.Segundos <= now).ToDictionary();
        var changed = ChangesTypes(romPath);
        // In SS Link it only tells, so there the save has the last word.
        var link = PokemonRandomizationCode.OfVariant(romPath)?.Options.Contains(PokemonOption.SsLink) == true;
        var live = File.Exists(Path.ChangeExtension(romPath, null) + " - Nuzlocke.json") && !link || RunDiary.ClosesPlaces(romPath);
        var team = save.PartyData.Where(member => member is { Species: > 0, IsEgg: false }).ToList();
        foreach (var rule in rules.All)
            // With Nuzlocke asistido the game itself refuses the second catch, and each floor of some caves has its own.
            if (!breaks.ContainsKey(rule.Reto) && !(rule.Reto == Challenge.UnaPorZona && live) && Checks(rule.Reto, changed) && Broken(rule, team, diary, WildPlaces.Of(PokemonGames.Recognize(romPath))) is { } reason)
                breaks[rule.Reto] = new(reason, now);
        if (breaks.Count != rules.state.Roturas.Count || breaks.Any(broken => rules.BreakOf(broken.Key) != broken.Value)) rules.Save(rules.state with { Roturas = breaks });
    }

    private static string? Broken(Chosen rule, List<PKM> team, RunDiary diary, WildPlaces? places)
    {
        switch (rule.Reto)
        {
            case Challenge.Monotipo:
                return team.FirstOrDefault(member => !TypesOf(member).Contains(rule.Tipo)) is { } other ? $"{Name(other)} no es de tipo {Types[rule.Tipo]}" : null;
            case Challenge.SinRepetirTipo:
                for (int i = 0; i < team.Count; i++)
                    for (int j = i + 1; j < team.Count; j++)
                        if (TypesOf(team[i]).Intersect(TypesOf(team[j])).ToList() is [var shared, ..]) return $"{Name(team[i])} y {Name(team[j])} son de tipo {Types[shared]}";
                return null;
            case Challenge.UnaPorZona:
                return diary.Zones.FirstOrDefault(zone => zone.Value.Mas.Count > 0) is { Value: { } many } spent
                    ? $"{many.Mas.Count + 1} capturas en {places?.Names.GetValueOrDefault(spent.Key) ?? "la misma zona"}" : null;
            case Challenge.SinLegendarios:
                return team.FirstOrDefault(member => SpeciesCategory.IsLegendary(member.Species) || SpeciesCategory.IsSubLegendary(member.Species) || SpeciesCategory.IsMythical(member.Species))
                    is { } legend ? $"{Name(legend)} está en tu equipo" : null;
            case Challenge.SinCaidos:
                return diary.Buried.Count > 0 ? $"Has perdido a {diary.Buried[0]}"
                    : diary.Dead.Count > 0 ? $"Has perdido a {(diary.Dead.Values.First() is { Mote.Length: > 0 } named ? named.Mote : Species(diary.Dead.Values.First().Especie))}" : null;
            default:
                return null;
        }
    }

    public static IReadOnlyList<int> TypesOf(PKM pokemon)
    {
        // The first two generations numbered the types in another way.
        int Type(byte raw) => (int)((MoveType)raw).GetMoveTypeGeneration(pokemon.Format);
        return new[] { Type(pokemon.PersonalInfo.Type1), Type(pokemon.PersonalInfo.Type2) }.Distinct().ToArray();
    }

    private static string Name(PKM pokemon) => pokemon.IsNicknamed ? pokemon.Nickname : Species(pokemon.Species);
    private static string Species(int species) => SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.Spanish);

    private void Save(State next)
    {
        if (next.Elegidos.Count == 0) File.Delete(path);
        else
        {
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next, Json));
            File.Move(path + ".tmp", path, overwrite: true);
        }
        state = next;
    }
}
