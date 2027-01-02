using System.Text.Json.Serialization;

namespace LauncherDIY.Core;

public sealed record GameEntry(
    Guid Id,
    string PlatformId,
    string FilePath,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CustomName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ExportShowdown = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NuzlockeAssist = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NuzlockeDuplicates = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SaveReminder = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BothBikes = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? LastPlayed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Favorite = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Collections = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SetAside = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? SourceGameId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SsLink = false)
{
    // Played, and not taken out of "Seguir jugando" by the player.
    [JsonIgnore]
    public bool InProgress => LastPlayed is not null && !SetAside;

    [JsonIgnore]
    public string Name => CustomName ?? Path.GetFileNameWithoutExtension(FilePath);
}

public sealed record EmulatorChoice(string Executable, string Consoles)
{
    public string Label => $"{Consoles} · {Path.GetFileName(Executable)}";
}

public sealed record LibraryState(
    int Version,
    IReadOnlyList<GameEntry> Games,
    IReadOnlyDictionary<string, string> Emulators)
{
    public const int CurrentVersion = 1;

    public static LibraryState Empty => new(CurrentVersion, [], new Dictionary<string, string>());

    public string? GetEmulator(string platformId) => Emulators.GetValueOrDefault(platformId);

    public IReadOnlyList<EmulatorChoice> OtherEmulators(string platformId) =>
        PlatformCatalog.All.Where(platform => platform.Id != platformId)
            .Select(platform => (platform.Name, Executable: GetEmulator(platform.Id)))
            .Where(choice => IsExecutable(choice.Executable) && File.Exists(choice.Executable))
            .GroupBy(choice => choice.Executable!, StringComparer.OrdinalIgnoreCase)
            .Select(group => new EmulatorChoice(group.Key, string.Join(", ", group.Select(choice => choice.Name))))
            .ToArray();

    public LibraryState AddGames(Platform platform, IEnumerable<string> files, out int added, bool exportShowdown = false,
                                 bool nuzlockeAssist = false, bool nuzlockeDuplicates = false, bool saveReminder = false,
                                 bool bothBikes = false)
    {
        var existing = Games.Where(game => game.PlatformId == platform.Id)
            .Select(game => game.FilePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var games = Games.ToList();

        foreach (var file in files)
        {
            if (!platform.Accepts(file) || !File.Exists(file))
                continue;

            var path = Path.GetFullPath(file);
            if (existing.Add(path))
                games.Add(new GameEntry(Guid.NewGuid(), platform.Id, path, OwnTitle(platform.Id, path), ExportShowdown: exportShowdown,
                    NuzlockeAssist: nuzlockeAssist, NuzlockeDuplicates: nuzlockeDuplicates, SaveReminder: saveReminder,
                    BothBikes: bothBikes));
        }

        added = games.Count - Games.Count;
        return added > 0 ? this with { Games = games } : this;
    }

    // The program of a PC game is almost always «Game.exe».
    private static string? OwnTitle(string platformId, string path) => platformId == PcGame.PlatformId && PcGame.Is(path) ? PcGame.Title(path) : null;

    public LibraryState RelocateGame(Platform platform, Guid id, string file)
    {
        if (!platform.Accepts(file) || !File.Exists(file))
            throw new ArgumentException("Elige un archivo existente con un formato compatible.");

        var path = Path.GetFullPath(file);
        if (Games.Any(game => game.Id != id && game.PlatformId == platform.Id &&
            StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, path)))
        {
            throw new ArgumentException("Ese archivo ya está en la biblioteca de esta consola.");
        }

        return this with
        {
            Games = Games.Select(game => game.Id == id && game.PlatformId == platform.Id
                ? game with { FilePath = path }
                : game).ToArray(),
        };
    }

    public LibraryState RenameGame(Guid id, string? name)
    {
        var game = Games.FirstOrDefault(entry => entry.Id == id);
        if (game is null)
            return this;

        var title = name?.ReplaceLineEndings(" ").Trim();
        var customName = string.IsNullOrEmpty(title) || title == Path.GetFileNameWithoutExtension(game.FilePath)
            ? OwnTitle(game.PlatformId, game.FilePath)
            : title;
        if (game.CustomName == customName)
            return this;

        return this with
        {
            Games = Games.Select(entry => entry.Id == id ? entry with { CustomName = customName } : entry).ToArray(),
        };
    }

    // Playing it again puts it back in "Seguir jugando".
    public LibraryState PlayGame(Guid id, DateTime when) =>
        this with { Games = Games.Select(game => game.Id == id ? game with { LastPlayed = when, SetAside = false } : game).ToArray() };

    public LibraryState SetAside(Guid id, bool aside) =>
        this with { Games = Games.Select(game => game.Id == id ? game with { SetAside = aside } : game).ToArray() };

    // Opened with SS Link instead of with the emulator of its console.
    public LibraryState SetSsLink(Guid id, bool on) =>
        this with { Games = Games.Select(game => game.Id == id ? game with { SsLink = on } : game).ToArray() };

    public LibraryState SetFavorite(Guid id, bool favorite) =>
        this with { Games = Games.Select(game => game.Id == id ? game with { Favorite = favorite } : game).ToArray() };

    // A collection is only a name in its games: it exists while it has one.
    public IReadOnlyList<string> CollectionNames() => Games.SelectMany(game => game.Collections ?? []).Where(name => !string.IsNullOrWhiteSpace(name))
        .Distinct(StringComparer.CurrentCultureIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    public static bool IsIn(GameEntry game, string collection) => game.Collections?.Contains(collection, StringComparer.CurrentCultureIgnoreCase) == true;

    public static string CollectionName(string? text)
    {
        var name = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return name.Length > 40 ? name[..40].TrimEnd() : name;
    }

    public LibraryState PutInCollection(Guid id, string name, bool inside) => SetCollection(name, name, Games.Where(game => game.Id == id ? inside : IsIn(game, name)).Select(game => game.Id).ToHashSet());

    // These games and no others. Before: how it was called until now.
    public LibraryState SetCollection(string? before, string name, IReadOnlySet<Guid> games)
    {
        name = CollectionName(name);
        // Written as it already is in the others.
        if (!string.Equals(before, name, StringComparison.CurrentCultureIgnoreCase) || before == name)
            name = CollectionNames().FirstOrDefault(known => known.Equals(name, StringComparison.CurrentCultureIgnoreCase)) ?? name;
        return this with
        {
            Games = Games.Select(game =>
            {
                var others = (game.Collections ?? []).Where(one => !string.IsNullOrWhiteSpace(one) && !one.Equals(before, StringComparison.CurrentCultureIgnoreCase) && !one.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (name.Length > 0 && games.Contains(game.Id)) others.Add(name);
                return game with { Collections = others.Count > 0 ? others : null };
            }).ToArray(),
        };
    }

    public LibraryState LinkSource(Guid id, Guid? source) =>
        this with { Games = Games.Select(game => game.Id == id && source != id ? game with { SourceGameId = source } : game).ToArray() };

    public LibraryState RemoveGame(Guid id) =>
        this with { Games = Games.Where(game => game.Id != id).ToArray() };

    public LibraryState WithEmulator(string platformId, string executable)
    {
        if (!File.Exists(executable) || !IsExecutable(executable))
            throw new ArgumentException("Selecciona un ejecutable .exe existente.");

        var fullPath = Path.GetFullPath(executable);
        var emulators = new Dictionary<string, string>(Emulators) { [platformId] = fullPath };
        return this with { Emulators = emulators };
    }

    internal static bool IsExecutable(string? path) =>
        string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase);
}
