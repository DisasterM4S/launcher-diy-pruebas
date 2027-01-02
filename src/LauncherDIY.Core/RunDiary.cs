using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PKHeX.Core;

namespace LauncherDIY.Core;

// What the saves of a Pokémon run tell, kept next to the ROM: the first Pokémon caught in each place (each one
// remembers where it was met), the team that won each badge, and what the player notes by hand: the fallen and the
// places spent without a capture. The games watched live (Nuzlocke asistido) have their own journal.
public sealed class RunDiary
{
    // Clave: the Pokémon, or empty when the place was spent without catching it. Mas: others caught there later.
    public sealed record Zone(string Clave, int Especie, IReadOnlyList<string> Mas);

    public sealed record Fallen(int Especie, string Mote, int Nivel, double? Segundos, bool EnCaja);

    public sealed record Member(int Especie, string Mote, int Nivel);

    public sealed record Stage(int Numero, DateTime Fecha, double Segundos, IReadOnlyList<Member> Equipo);

    // Fuera: Pokémon that the player says do not spend their place. Regalos: who took each gift (WildPlaces.Gifts).
    private sealed record State(string Entrenador, Dictionary<int, Zone> Zonas, Dictionary<string, Fallen> Caidos, HashSet<string> Fuera, Dictionary<string, string> Regalos, List<Stage> Etapas)
    {
        // The number that each one had when it was first noted, if a rule of the variant has given it another one since (Platinum).
        public Dictionary<string, string>? Antes { get; set; }

        public string First(string key) => Antes?.GetValueOrDefault(key) ?? key;
    }

    public const string FileName = "Diario.json";
    // The box that this name has is the graveyard, as in the variants with Permadeath.
    public const string DeadBoxName = "Muertos";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly Lock Gate = new();

    private readonly string path, romPath;
    private State state;

    private RunDiary(string romPath, State state) => (this.romPath, path, this.state) = (romPath, PathOf(romPath), state);

    public IReadOnlyDictionary<int, Zone> Zones => state.Zonas;
    public IReadOnlyDictionary<string, Fallen> Dead => state.Caidos;
    public IReadOnlyList<Stage> Stages => state.Etapas;
    // In the graveyard box of the last save seen.
    internal IReadOnlyList<string> Buried { get; private set; } = [];

    // A damaged diary throws: writing over it would lose what was noted by hand.
    public static RunDiary Open(string romPath)
    {
        var path = PathOf(romPath);
        if (!File.Exists(path)) return new(romPath, Empty(""));
        var read = JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json);
        return read is { Entrenador: not null, Zonas: not null, Caidos: not null, Fuera: not null, Regalos: not null, Etapas: not null }
            ? new(romPath, read) : throw new InvalidDataException("El diario de la partida está dañado.");
    }

    public static string PathOf(string romPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath))!, Path.GetFileNameWithoutExtension(romPath) + " - " + FileName);

    private static State Empty(string trainer) => new(trainer, [], [], [], [], []);

    // The notes of a trainer: another one is another run. Those made before the first save are of whoever saves first.
    private State Of(string trainer) => IsAnother(trainer) ? Empty(trainer) : Copy(state) with { Entrenador = trainer };

    private bool IsAnother(string trainer) => state.Entrenador.Length > 0 && state.Entrenador != trainer;

    private static State Copy(State from) => new(from.Entrenador, new(from.Zonas), new(from.Caidos), [.. from.Fuera], new(from.Regalos), [.. from.Etapas]) { Antes = from.Antes is null ? null : new(from.Antes) };

    // Which Pokémon it is, the same after it evolves. The second generation has no such number: what it was born with stands in for it.
    public static string KeyOf(PKM pokemon) => pokemon.Format >= 3
        ? (pokemon.PID != 0 ? pokemon.PID : pokemon.EncryptionConstant).ToString("X8", CultureInfo.InvariantCulture)
        : pokemon is GBPKM old ? $"{old.TID16:X4}-{old.DV16:X4}-{EvolutionTree.GetEvolutionTree(EntityContext.Gen2).GetBaseSpeciesForm(old.Species, 0).Species}" : "";

    // Platinum's Nuzlocke asistido writes in the save which places have given their chance: there nothing has to be guessed.
    public static bool ClosesPlaces(string romPath) =>
        PokemonGames.IsPlatinum(romPath) && PokemonRandomizationCode.OfVariant(romPath)?.Options.Contains(PokemonOption.NuzlockeAssist) == true;

    private static HashSet<int>? Closed(string romPath, SaveFile save) => save is SAV4Pt platinum && ClosesPlaces(romPath)
        ? Enumerable.Range(0, MelonGame.Zones).Where(zone => platinum.GetEventFlag(MelonGame.ZoneFlag + zone)).ToHashSet() : null;

    // Told by whoever follows the game: the same Pokémon has another number from now on.
    internal static void Rename(string romPath, uint before, uint after)
    {
        string Text(uint number) => number.ToString("X8", CultureInfo.InvariantCulture);
        try
        {
            Open(romPath).Change(next => (next.Antes ??= [])[Text(after)] = next.First(Text(before)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { }
    }

    // Reads a save, notes what is new in it and writes it down. Null when there is nothing to read.
    public static RunDiary? Refresh(string romPath, string? saveFile)
    {
        if (saveFile is null || !File.Exists(saveFile) || PokemonGames.Recognize(romPath) is not { } game) return null;
        // Half written, it could look like another run.
        if (AzaharRun.OpenAny(romPath, saveFile) is not { ChecksumsValid: true } save) return null;
        lock (Gate)
        {
            var diary = Open(romPath);
            diary.See(save, game, File.GetLastWriteTime(saveFile), Closed(romPath, save));
            RunChallenges.Check(romPath, save, diary);
            return diary;
        }
    }

    internal static string TrainerOf(SaveFile save) => $"{save.TID16:X4}{(save.Generation >= 3 ? save.SID16.ToString("X4", CultureInfo.InvariantCulture) : "")} {save.OT}";

    // Closed: the places that the game itself says have been spent.
    public void See(SaveFile save, string game, DateTime saved, IReadOnlySet<int>? closed = null)
    {
        var trainer = TrainerOf(save);
        var next = Of(trainer);

        double seconds = save.PlayedHours * 3600.0 + save.PlayedMinutes * 60 + save.PlayedSeconds;
        var graves = new HashSet<string>();
        var living = new HashSet<string>();
        var names = new List<string>();
        var met = new List<PKM>();
        foreach (var (pokemon, box) in Owned(save))
        {
            var key = KeyOf(pokemon);
            if (box == DeadBoxName)
            {
                graves.Add(key);
                names.Add(pokemon.Nickname);
                // The sixth generation has its own record of the dead (AzaharStats).
                if (save.Generation != 6 && !next.Caidos.ContainsKey(key)) next.Caidos[key] = new(pokemon.Species, Nickname(pokemon), pokemon.CurrentLevel, seconds, true);
            }
            else living.Add(key);
            if (IsCatch(trainer, pokemon)) met.Add(pokemon);
        }
        // Taken out of the graveyard in the game: it was not dead. The ones marked by hand stay.
        foreach (var (key, fallen) in next.Caidos.ToList())
            if (fallen.EnCaja && living.Contains(key) && !graves.Contains(key)) next.Caidos.Remove(key);

        if (PlacesOf(game) is { } places)
        {
            Catch(next, places, met, Spared(game));
            if (closed is not null) Close(next, places, closed);
        }
        Stagings(next, save, saved, seconds);
        Buried = names;
        Save(next);
    }

    // A chance lost, and a capture that did not spend it (a shiny, a gift).
    private static void Close(State next, WildPlaces places, IReadOnlySet<int> closed)
    {
        foreach (var place in closed.Where(places.Names.ContainsKey)) next.Zonas.TryAdd(place, new("", 0, []));
        foreach (var place in next.Zonas.Keys.Except(closed).ToList()) next.Zonas.Remove(place);
    }

    // The places that would be spent if the game were saved now, with these Pokémon in it, and whether it would be another run. Nothing is written down.
    internal (IReadOnlySet<int> Places, bool Another) SpentWith(string game, IReadOnlyList<PKM> owned, IReadOnlySet<int>? closed = null)
    {
        if (owned.Count == 0 || PlacesOf(game) is not { } places) return (state.Zonas.Keys.ToHashSet(), false);
        // Most of them are of the one who plays; another than that of the diary is another run.
        var trainer = owned.GroupBy(TrainerOf).MaxBy(group => group.Count())!.Key;
        var next = Of(trainer);
        Catch(next, places, owned.Where(pokemon => IsCatch(trainer, pokemon)).ToList(), Spared(game));
        if (closed is not null) Close(next, places, closed);
        return (next.Zonas.Keys.ToHashSet(), IsAnother(trainer));
    }

    // The oldest of each place is its encounter. What is already noted stays, although it is released later.
    private WildPlaces? PlacesOf(string game) => game == "Arceus" ? WildPlaces.OfGame(romPath) ?? WildPlaces.Of(game) : WildPlaces.Of(game);

    // What «Nuzlocke asistido» of Arceus said, while it was caught, that spends nothing.
    private IReadOnlySet<uint> Spared(string game) => game == "Arceus" ? EdenRules.Spared(romPath) : new HashSet<uint>();

    private static void Catch(State next, WildPlaces places, List<PKM> met, IReadOnlySet<uint> spared)
    {
        foreach (var pokemon in met.OrderBy(pokemon => spared.Contains(pokemon.EncryptionConstant)).ThenBy(pokemon => pokemon.MetDate ?? DateOnly.MinValue).ThenBy(pokemon => pokemon.MetLevel))
        {
            int place = places.At(pokemon.MetLocation);
            if (!places.Names.ContainsKey(place)) continue;
            var key = next.First(KeyOf(pokemon));
            if (next.Fuera.Contains(key) || next.Regalos.ContainsValue(key)) continue;
            var known = next.Zonas.GetValueOrDefault(place);
            if (known is null && spared.Contains(pokemon.EncryptionConstant)) continue;
            if (known is not null && (known.Clave == key || known.Mas.Contains(key))) continue;
            // The first of the right level in a plain Poké Ball: a starter or another gift, which spends nothing.
            if (places.Gifts.Contains((place, pokemon.MetLevel)) && (pokemon.Format < 3 || pokemon.Ball is (byte)Ball.Poke or (byte)Ball.LAPoke) && next.Regalos.TryAdd($"{place}@{pokemon.MetLevel}", key)) continue;
            next.Zonas[place] = known is null || known.Clave.Length == 0 ? new(key, pokemon.Species, []) : known with { Mas = [.. known.Mas, key] };
        }
    }

    // Caught by this player in this game, not hatched, traded or brought from another one.
    private static bool IsCatch(string trainer, PKM pokemon)
    {
        if (pokemon.IsEgg || TrainerOf(pokemon) != trainer) return false;
        if (pokemon.Format < 3) return pokemon is PK2 { MetLevel: > 1 };
        return pokemon.MetLevel > 0 && pokemon.EggLocation == 0 && pokemon.Generation == pokemon.Format;
    }

    private static string TrainerOf(PKM pokemon) => $"{pokemon.TID16:X4}{(pokemon.Format >= 3 ? pokemon.SID16.ToString("X4", CultureInfo.InvariantCulture) : "")} {pokemon.OriginalTrainerName}";

    internal static IEnumerable<(PKM Pokemon, string Box)> Owned(SaveFile save)
    {
        foreach (var member in save.PartyData)
            if (member is { Species: > 0, ChecksumValid: true }) yield return (member, "");
        for (int box = 0; box < save.BoxCount; box++)
        {
            var name = save is IBoxDetailNameRead boxes ? boxes.GetBoxName(box).Trim() : "";
            if (name.Equals(DeadBoxName, StringComparison.OrdinalIgnoreCase)) name = DeadBoxName;
            for (int slot = 0; slot < save.BoxSlotCount; slot++)
                if (save.GetBoxSlotAtIndex(box, slot) is { Species: > 0, ChecksumValid: true } stored) yield return (stored, name);
        }
    }

    private static void Stagings(State next, SaveFile save, DateTime saved, double seconds)
    {
        int reached = Reached(save);
        next.Etapas.RemoveAll(stage => stage.Numero > reached);
        if (reached == 0 || next.Etapas.Any(stage => stage.Numero == reached)) return;
        var team = save.PartyData.Where(member => member is { Species: > 0, IsEgg: false })
            .Select(member => new Member(member.Species, Nickname(member), member.CurrentLevel)).ToList();
        if (team.Count > 0) next.Etapas.Add(new(reached, saved, seconds, team));
    }

    // Badges, or islands of Alola completed.
    private static int Reached(SaveFile save) => save switch
    {
        SAV7 alola => System.Numerics.BitOperations.PopCount(alola.Misc.Stamps & 0b11110),
        SAV6AO hoenn => System.Numerics.BitOperations.PopCount((uint)hoenn.Misc.Badges & 0xFF),
        SAV6XY kalos => System.Numerics.BitOperations.PopCount((uint)kalos.Misc.Badges & 0xFF),
        _ => System.Numerics.BitOperations.PopCount((uint)PokemonProgress.BadgesOf(save).Flags),
    };

    private static string Nickname(PKM pokemon) => pokemon.IsNicknamed ? pokemon.Nickname : "";

    // Badges won before this diary existed, from the copies of the run.
    public void Remember(IReadOnlyList<AzaharSaveCopies.Copy> copies)
    {
        int last = state.Etapas.Count == 0 ? 0 : state.Etapas.Max(stage => stage.Numero);
        var missing = copies.Where(copy => copy.Medallas > 0 && copy.Medallas < last && copy.Equipo.Count > 0 && state.Etapas.All(stage => stage.Numero != copy.Medallas))
            .GroupBy(copy => copy.Medallas).Select(same => same.MinBy(copy => copy.Guardado)!)
            .Select(copy => new Stage(copy.Medallas, copy.Guardado, copy.Segundos, copy.Equipo.Select(member => new Member(member.Especie, member.Nombre, member.Nivel)).ToList())).ToList();
        if (missing.Count == 0) return;
        lock (Gate) Save(state with { Etapas = [.. state.Etapas.Concat(missing).OrderBy(stage => stage.Numero)] });
    }

    public void Bury(string key, int species, string nickname, int level, double? seconds) =>
        Change(next => next.Caidos[key] = new(species, nickname, level, seconds, false));

    public void Revive(string key) => Change(next => next.Caidos.Remove(key));

    // Spent without a capture.
    public void Spend(int place) => Change(next => next.Zonas.TryAdd(place, new("", 0, [])));

    // Pending again. Its Pokémon does not count for it any more, and the next one caught there takes its place.
    public void Free(int place) => Change(next =>
    {
        if (!next.Zonas.Remove(place, out var zone) || zone.Clave.Length == 0) return;
        next.Fuera.Add(zone.Clave);
    });

    private void Change(Action<State> change)
    {
        lock (Gate)
        {
            var next = Copy(state);
            change(next);
            Save(next);
        }
    }

    private void Save(State next)
    {
        var text = JsonSerializer.Serialize(next, Json);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, text);
            File.Move(temporary, path, overwrite: true);
        }
        state = next;
    }
}
