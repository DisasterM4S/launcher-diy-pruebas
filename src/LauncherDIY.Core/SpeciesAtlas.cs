using System.Globalization;
using PKHeX.Core;

namespace LauncherDIY.Core;

// What each species is like in a game, as DiyPokemonSpecies.java reads it from the game itself: in a variant, as the
// randomizer left them. Two of them can be compared, to tell what a variant changed from its original.
public sealed class SpeciesAtlas
{
    [Flags]
    public enum Part { None = 0, Types = 1, Stats = 2, Abilities = 4, Evolutions = 8, Moves = 16, Machines = 32 }

    // Name: «MT05», «MO02».
    public sealed record Machine(string Name, AzaharMoveReminder.Move Move);
    public sealed record Shape(int Form, string Name);

    private readonly Dictionary<(int Species, int Form), int[]> types = [];
    private readonly Dictionary<(int Species, int Form), string[]> uses = [];
    private readonly Dictionary<string, Machine> machines = [];

    public int Generation { get; private set; }
    public AzaharEvolutions Evolutions { get; private init; } = null!;
    public AzaharMoveReminder Moves { get; private init; } = null!;
    public IReadOnlyList<int> Species { get; private set; } = [];

    // Null when the reading is not complete.
    public static SpeciesAtlas? Parse(IEnumerable<string> lines)
    {
        var all = lines.Select(line => line.TrimEnd('\r')).ToList();
        if (!all.Contains("DIY_END")) return null;
        SpeciesAtlas atlas;
        try
        {
            atlas = new() { Evolutions = AzaharEvolutions.Parse(all), Moves = AzaharMoveReminder.Parse(all) };
        }
        catch (InvalidDataException)
        {
            return null;
        }
        foreach (var line in all)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0] == "DIY_GEN") atlas.Generation = Number(parts[1]);
            else if (parts.Length == 5 && parts[0] == "T")
                atlas.types[(Number(parts[1]), Number(parts[2]))] = parts[3..].Select(name => Array.IndexOf(AzaharMoveReminder.TypeOrder, name)).Where(type => type >= 0).Distinct().ToArray();
            else if (parts.Length == 4 && parts[0] == "N" && atlas.Moves.Find(Number(parts[3])) is { } move)
                atlas.machines[parts[1] + parts[2]] = new((parts[1] == "TM" ? "MT" : "MO") + Number(parts[2]).ToString("00", CultureInfo.InvariantCulture), move);
            else if (parts.Length >= 3 && parts[0] == "C") atlas.uses[(Number(parts[1]), Number(parts[2]))] = parts[3..];
        }
        atlas.Species = atlas.types.Keys.Select(key => key.Species).Distinct().Order().ToList();
        return atlas.Generation is >= 1 and <= 8 && atlas.Species.Count > 0 ? atlas : null;
    }

    // Leyendas Pokémon: Arceus, where a tutor teaches what the machines of other games do.
    public bool IsLegends => Generation == 8;

    // One or two, by their number (0 Normal … 17 Fairy).
    public IReadOnlyList<int> Types(int species, int form) => Of(types, species, form) ?? [];

    // Null for a species that is not in this game.
    public int[]? Stats(int species, int form) => types.ContainsKey((species, 0)) ? Evolutions.BaseStats(species, form) : null;

    // Every TM of the game and the number of what it teaches.
    public IReadOnlyList<(int Number, int Move)> TechnicalMachines =>
        [.. machines.Where(one => one.Key.StartsWith("TM", StringComparison.Ordinal)).Select(one => (Number(one.Key[2..]), one.Value.Move.Number)).Order()];

    // The machines it can use, in their order.
    public IReadOnlyList<Machine> Machines(int species, int form) =>
        (Of(uses, species, form) ?? []).Select(name => machines.GetValueOrDefault(name)).OfType<Machine>().ToList();

    private static T? Of<T>(Dictionary<(int, int), T> all, int species, int form) where T : class =>
        all.GetValueOrDefault((species, form)) ?? all.GetValueOrDefault((species, 0));

    // The forms that are really different, not only in their looks. One alone when there are no others.
    public IReadOnlyList<Shape> Forms(int species)
    {
        var megas = Evolutions.Megas(species);
        var found = new List<Shape>();
        var seen = new HashSet<string>();
        foreach (var form in types.Keys.Where(key => key.Species == species).Select(key => key.Form).Order())
        {
            var (normal, hidden) = Evolutions.Abilities(species, form);
            var what = string.Join("|", string.Join(",", Types(species, form)), string.Join(",", Evolutions.BaseStats(species, form)), string.Join(",", normal), hidden,
                string.Join(",", Moves.Learnset(species, form)));
            if (!seen.Add(what)) continue;
            var name = megas.FirstOrDefault(mega => mega.Form == form)?.Name ?? FormConverter.GetStringFromForm((ushort)species, (byte)form, GameInfo.GetStrings("es"), IsLegends ? EntityContext.Gen8a : (EntityContext)Generation);
            found.Add(new(form, form == 0 && (name.Length == 0 || megas.Count > 0) ? "Normal" : name.Length > 0 ? name : $"Forma {form + 1}"));
        }
        return found;
    }

    // What is not as in the other game, for a species that is in both.
    public Part Changed(SpeciesAtlas other, int species, int form)
    {
        if (!types.ContainsKey((species, 0)) || !other.types.ContainsKey((species, 0))) return Part.None;
        var changed = Part.None;
        if (!Types(species, form).Order().SequenceEqual(other.Types(species, form).Order())) changed |= Part.Types;
        if (!Evolutions.BaseStats(species, form).SequenceEqual(other.Evolutions.BaseStats(species, form))) changed |= Part.Stats;
        var (normal, hidden) = Evolutions.Abilities(species, form);
        var (before, hiddenBefore) = other.Evolutions.Abilities(species, form);
        if (hidden != hiddenBefore || !normal.Order().SequenceEqual(before.Order())) changed |= Part.Abilities;
        if (!Evolutions.Next(species, form).Order().SequenceEqual(other.Evolutions.Next(species, form).Order())) changed |= Part.Evolutions;
        if (!Moves.Learnset(species, form).Order().SequenceEqual(other.Moves.Learnset(species, form).Order())) changed |= Part.Moves;
        if (!Machines(species, form).Select(one => (one.Name, one.Move.Number)).SequenceEqual(other.Machines(species, form).Select(one => (one.Name, one.Move.Number)))) changed |= Part.Machines;
        return changed;
    }

    private static int Number(string text) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
}
