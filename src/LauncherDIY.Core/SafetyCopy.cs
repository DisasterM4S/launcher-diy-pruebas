using System.IO.Compression;
using System.Text.Json;

namespace LauncherDIY.Core;

// Everything of the player in one zip: library, saves, copies, notes next to the games, hall and time played. Not the
// games themselves. It can be restored in another computer, where the games are found again by name and size.
public static class SafetyCopy
{
    // Clave: that of AzaharSaves.Key in the computer of the copy. Null when the game was not there.
    public sealed record SavedGame(Guid Id, string PlatformId, string FilePath, string Name, long Size, string? Clave, string? Titulo = null);

    public sealed record Manifest(int Version, DateTime Fecha, string App, IReadOnlyList<SavedGame> Juegos);

    // Missing: games not found, whose saves wait until they are located (PlaceParked).
    public sealed record Restored(int Games, IReadOnlyList<string> Missing);

    public const int CurrentVersion = 1;
    public const string Folder = "Copias de seguridad";
    internal const string SaveFolder = "Partidas 3DS";
    private const string ParkedFolder = "Por recolocar", InfoEntry = "copia.json", Library = "biblioteca.json", HallFile = "Salón de runs.json", TimeFile = "Tiempo de juego.json",
        SummaryNote = "Resumen de la partida.txt";
    // Folders named after the key of a game.
    private static readonly string[] Keyed = [SaveFolder, ArceusEden.SavesFolder, "Copias de la partida", "Copias antes de una derrota", AzaharSaves.StatesFolder];
    // The state of a run: one left from another moment would not match the save that is put back.
    private static readonly string[] RunNotes = ["Estadísticas.json", "Nuzlocke.json", "Prodigiosos.json", "Gimnasios.json", RunDiary.FileName, "Retos.json"];
    private static readonly string[] Skipped = [ProfileSync.Folder, ArceusEden.FolderName, "Actualizacion", "Registros", Folder, AutoCopy.FileName, SharedRuns.FileName, SharedRuns.GamesFolder, AzaharSaves.StatesFolder, GameArchive.Folder];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static void Create(string target, string dataRoot, LibraryState state, Func<string, string?> emulatorOf, string appVersion, IProgress<double>? progress = null,
        CancellationToken cancellation = default)
    {
        var store = Path.Combine(dataRoot, "Partidas 3DS");
        var files = new List<(string Source, string Entry)>();
        var games = new List<SavedGame>();
        var ownSaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in state.Games)
        {
            if (!File.Exists(game.FilePath))
            {
                games.Add(new(game.Id, game.PlatformId, game.FilePath, game.Name, 0, null));
                continue;
            }
            var key = AzaharSaves.Key(game.FilePath);
            games.Add(new(game.Id, game.PlatformId, game.FilePath, game.Name, new FileInfo(game.FilePath).Length, key, game.PlatformId == PcGame.PlatformId ? PcGame.RawTitle(game.FilePath) : null));
            var root = $"juegos/{game.Id}/";
            if (game.PlatformId == "3ds") ownSaves.Add(Path.Combine(store, key, "data"));
            if (game.PlatformId == "switch") ownSaves.Add(Path.Combine(dataRoot, ArceusEden.SavesFolder, key, "user"));
            files.AddRange(PartsOf(game.PlatformId, game.FilePath, emulatorOf(game.PlatformId), store).Select(part => (part.Source, root + part.Entry)));
        }
        if (Directory.Exists(dataRoot))
            foreach (var file in Directory.GetFiles(dataRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(dataRoot, file);
                if (Skipped.Contains(relative.Split(Path.DirectorySeparatorChar)[0]) || relative == Library || relative.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith(Library + ".", StringComparison.Ordinal) || ownSaves.Any(own => file.StartsWith(own + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) ||
                    Path.GetFullPath(file) == Path.GetFullPath(target)) continue;
                files.Add((file, "datos/" + relative.Replace('\\', '/')));
            }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target))!);
        var temporary = target + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                Write(zip, InfoEntry, JsonSerializer.SerializeToUtf8Bytes(new Manifest(CurrentVersion, DateTime.Now, appVersion, games), Json));
                Write(zip, "datos/" + Library, JsonSerializer.SerializeToUtf8Bytes(state, Json));
                for (int i = 0; i < files.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using (var source = new FileStream(files[i].Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var entry = zip.CreateEntry(files[i].Entry, Path.GetExtension(files[i].Source) is ".zip" or ".png" or ".jpg" ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open())
                        source.CopyTo(entry);
                    progress?.Report((i + 1.0) / files.Count);
                }
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // What a run is made of: the notes next to the game ("junto/…") and its save ("partida/…"). Place puts it back.
    internal static IEnumerable<(string Source, string Entry)> PartsOf(string platformId, string romPath, string? emulator, string store)
    {
        var stem = Stem(romPath);
        foreach (var note in PokemonVariantFiles.Of(romPath).Skip(1).Append(stem + SummaryNote))
        {
            if (File.Exists(note)) yield return (note, "junto/" + note[stem.Length..]);
            else if (Directory.Exists(note))
                foreach (var file in Directory.GetFiles(note, "*", SearchOption.AllDirectories)) yield return (file, "junto/" + file[stem.Length..].Replace('\\', '/'));
        }
        if (platformId == PcGame.PlatformId)
            foreach (var slot in PcGame.SaveFiles(romPath)) yield return (slot, "partida/" + Path.GetFileName(slot));
        if (PokemonSaves.AnySaveFile(PlatformCatalog.Get(platformId), romPath, emulator, store) is not { } save) yield break;
        if (platformId != "3ds")
        {
            if (File.Exists(save)) yield return (save, "partida/save");
            yield break;
        }
        var data = DataOf(save);
        if (!Directory.Exists(data)) yield break;
        foreach (var file in Directory.GetFiles(data, "*", SearchOption.AllDirectories)) yield return (file, "partida/" + Path.GetRelativePath(data, file).Replace('\\', '/'));
    }

    public static Manifest Read(string file)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            using var info = zip.GetEntry(InfoEntry)?.Open() ?? throw new InvalidDataException("Este archivo no es una copia de seguridad de Launcher DIY.");
            var manifest = JsonSerializer.Deserialize<Manifest>(info, Json);
            if (manifest is not { Juegos: not null, Version: > 0 } || zip.GetEntry("datos/" + Library) is null ||
                manifest.Juegos.Any(game => game is null || PlatformCatalog.All.All(platform => platform.Id != game.PlatformId))) throw new InvalidDataException("La copia de seguridad está dañada.");
            if (manifest.Version > CurrentVersion) throw new InvalidDataException("La copia es de una versión más reciente. Actualiza Launcher DIY para restaurarla.");
            return manifest;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("La copia de seguridad está dañada.", error);
        }
    }

    // Where each game of the copy is in this computer: in the same place or, by name and size, inside the folders given.
    public static IReadOnlyDictionary<Guid, string> Find(Manifest copy, IEnumerable<string> folders)
    {
        var found = new Dictionary<Guid, string>();
        var wanted = new List<SavedGame>();
        foreach (var game in copy.Juegos)
            if (File.Exists(game.FilePath) && (game.Clave is null || Same(game, game.FilePath))) found[game.Id] = game.FilePath;
            else if (game.Clave is not null) wanted.Add(game);
        if (wanted.Count == 0) return found;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 };
        var names = wanted.ToLookup(game => Path.GetFileName(game.FilePath), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders.Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
                foreach (var game in names[Path.GetFileName(file)])
                    if (!found.ContainsKey(game.Id) && Same(game, file)) found[game.Id] = Path.GetFullPath(file);
        return found;
    }

    // Many PC games have the same program: what tells them apart is their title, which a newer version keeps.
    private static bool Same(SavedGame game, string file) => game.Titulo is { } title ? PcGame.RawTitle(file) == title : new FileInfo(file).Length == game.Size;

    // What the copy has wins. Games, runs and hours that are only in this computer stay.
    public static Restored Restore(string file, string dataRoot, LibraryState current, IReadOnlyDictionary<Guid, string> places, Func<string, string?> emulatorOf, Action<LibraryState> save)
    {
        var manifest = Read(file);
        Directory.CreateDirectory(dataRoot);
        var staging = Path.Combine(dataRoot, $"Restaurando-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(staging);
            // Refuses entries that would leave the folder. All of it is unpacked, and so checked, before touching anything.
            ZipFile.ExtractToDirectory(file, staging);
            Verify(file, staging);
            var data = Path.Combine(staging, "datos");
            var library = JsonSerializer.Deserialize<LibraryState>(File.ReadAllText(Path.Combine(data, Library)), Json);
            if (library is not { Games: not null, Emulators: not null } || library.Games.Any(game => game is null || game.Id == Guid.Empty || string.IsNullOrWhiteSpace(game.FilePath) ||
                PlatformCatalog.All.All(platform => platform.Id != game.PlatformId))) throw new InvalidDataException("La biblioteca de la copia está dañada.");
            File.Delete(Path.Combine(data, Library));

            foreach (var game in manifest.Juegos)
                if (game.Clave is { } old && places.TryGetValue(game.Id, out var here)) Rekey(data, old, AzaharSaves.Key(here), here);
            Merge<RunHall.Entry>(Path.Combine(data, HallFile), Path.Combine(dataRoot, HallFile), run => run.Clave);
            Merge<PlayTime.Session>(Path.Combine(data, TimeFile), Path.Combine(dataRoot, TimeFile), session => (session.Juego, session.Inicio));
            Merge<RandomizerTemplates.Template>(Path.Combine(data, RandomizerTemplates.FileName), Path.Combine(dataRoot, RandomizerTemplates.FileName), template => template.Nombre.ToUpperInvariant());
            CopyInto(data, dataRoot);

            var missing = new List<string>();
            foreach (var game in manifest.Juegos)
            {
                var own = Path.Combine(staging, "juegos", game.Id.ToString());
                if (places.TryGetValue(game.Id, out var here))
                {
                    if (game.Clave is not null) Place(own, game.PlatformId, here, emulatorOf(game.PlatformId), Path.Combine(dataRoot, "Partidas 3DS"));
                    continue;
                }
                missing.Add(game.Name);
                if (!Directory.Exists(own)) continue;
                var parked = Path.Combine(dataRoot, ParkedFolder, game.Id.ToString());
                if (Directory.Exists(parked)) Directory.Delete(parked, true);
                Directory.CreateDirectory(Path.GetDirectoryName(parked)!);
                Directory.Move(own, parked);
                File.WriteAllText(Path.Combine(parked, "juego.json"), JsonSerializer.Serialize(game, Json));
            }

            var games = library.Games.Select(game => places.TryGetValue(game.Id, out var here) ? game with { FilePath = here } : game).ToList();
            games.AddRange(current.Games.Where(here => games.All(game => game.Id != here.Id &&
                (game.PlatformId != here.PlatformId || !game.FilePath.Equals(here.FilePath, StringComparison.OrdinalIgnoreCase)))));
            // The emulators of this computer, and those of the copy that are also here.
            var emulators = library.Emulators.Concat(current.Emulators).Where(emulator => File.Exists(emulator.Value))
                .GroupBy(emulator => emulator.Key).ToDictionary(same => same.Key, same => same.Last().Value);
            save(new LibraryState(LibraryState.CurrentVersion, games, emulators));
            return new(manifest.Juegos.Count, missing);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    // .NET unpacks a spoiled entry without a word.
    private static void Verify(string file, string unpacked)
    {
        using var zip = ZipFile.OpenRead(file);
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0) continue;
            using var stream = File.OpenRead(Path.Combine(unpacked, entry.FullName));
            if (Checksums.Crc32(stream, stream.Length) != entry.Crc32) throw new InvalidDataException("La copia de seguridad está dañada.");
        }
    }

    // A game of a restored copy that has been located now: its saves and notes go to their place.
    public static bool PlaceParked(string dataRoot, Guid id, string platformId, string romPath, string? emulator)
    {
        var parked = Path.Combine(dataRoot, ParkedFolder, id.ToString());
        var info = Path.Combine(parked, "juego.json");
        if (!File.Exists(info)) return false;
        var game = JsonSerializer.Deserialize<SavedGame>(File.ReadAllText(info), Json);
        // Another version of the game would not understand them.
        if (game?.Clave is null || !Same(game, romPath)) return false;
        var key = AzaharSaves.Key(romPath);
        Rekey(dataRoot, game.Clave, key, romPath);
        var hall = Path.Combine(dataRoot, HallFile);
        if (File.Exists(hall)) File.WriteAllText(hall, File.ReadAllText(hall).Replace($"\"{game.Clave}\"", $"\"{key}\""));
        Place(parked, platformId, romPath, emulator, Path.Combine(dataRoot, "Partidas 3DS"));
        Directory.Delete(parked, true);
        return true;
    }

    // Next to a run that is already here, only what it lacks.
    internal static void PlaceMissingNotes(string source, string romPath)
    {
        var notes = Path.Combine(source, "junto");
        if (!Directory.Exists(notes)) return;
        foreach (var file in Directory.GetFiles(notes, "*", SearchOption.AllDirectories))
            if (Stem(romPath) + Path.GetRelativePath(notes, file) is var target && !File.Exists(target)) CopyFile(file, target);
    }

    internal static void Place(string source, string platformId, string romPath, string? emulator, string store)
    {
        var stem = Stem(romPath);
        var saved = Path.Combine(source, "partida");
        // Without a save in the copy, the run that is here stays with its notes.
        if (Directory.Exists(saved))
            foreach (var note in RunNotes) File.Delete(stem + note);
        var notes = Path.Combine(source, "junto");
        if (Directory.Exists(Path.Combine(notes, "Showdown")) && Directory.Exists(stem + "Showdown")) Directory.Delete(stem + "Showdown", true);
        if (Directory.Exists(notes))
            foreach (var file in Directory.GetFiles(notes, "*", SearchOption.AllDirectories)) CopyFile(file, stem + Path.GetRelativePath(notes, file));
        if (platformId == PcGame.PlatformId && Directory.Exists(saved) && PcGame.SaveFolder(romPath) is { } folder)
            foreach (var slot in Directory.GetFiles(saved).Where(PcGame.IsSave)) CopyFile(slot, Path.Combine(folder, Path.GetFileName(slot)));
        if (!Directory.Exists(saved) || PokemonSaves.AnySaveFile(PlatformCatalog.Get(platformId), romPath, emulator, store) is not { } target) return;
        if (platformId != "3ds")
        {
            CopyFile(Path.Combine(saved, "save"), target);
            return;
        }
        var data = DataOf(target);
        if (Directory.Exists(data)) Directory.Delete(data, true);
        CopyInto(saved, data);
        if (data.StartsWith(store + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) File.WriteAllText(Path.Combine(Path.GetDirectoryName(data)!, "rom.txt"), romPath + Environment.NewLine);
    }

    // The key of a game depends on where it is and on its date: in another computer it is another one.
    internal static bool Rekey(string root, string old, string key, string romPath, bool saveToo = true)
    {
        if (old == key) return false;
        var any = false;
        foreach (var folder in Keyed)
        {
            var from = Path.Combine(root, folder, old);
            if (!Directory.Exists(from) || folder is SaveFolder or ArceusEden.SavesFolder && !saveToo) continue;
            CopyInto(from, Path.Combine(root, folder, key));
            if (folder is SaveFolder or ArceusEden.SavesFolder) File.WriteAllText(Path.Combine(root, folder, key, "rom.txt"), romPath + Environment.NewLine);
            Directory.Delete(from, true);
            any = true;
        }
        var seen = Path.Combine(root, "Medallas vistas", old + ".txt");
        if (File.Exists(seen)) File.Move(seen, Path.Combine(root, "Medallas vistas", key + ".txt"), overwrite: true);
        var hall = Path.Combine(root, HallFile);
        if (Path.GetFileName(root) == "datos" && File.Exists(hall)) File.WriteAllText(hall, File.ReadAllText(hall).Replace($"\"{old}\"", $"\"{key}\""));
        return any;
    }

    // Into the file of the copy, what only this computer has.
    private static void Merge<T>(string copied, string here, Func<T, object> identity)
    {
        if (!File.Exists(copied) || !File.Exists(here)) return;
        var options = new JsonSerializerOptions(Json) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
        try
        {
            var all = JsonSerializer.Deserialize<List<T>>(File.ReadAllText(copied), options)!;
            var known = all.Select(identity).ToHashSet();
            all.AddRange(JsonSerializer.Deserialize<List<T>>(File.ReadAllText(here), options)!.Where(item => !known.Contains(identity(item))));
            File.WriteAllText(copied, JsonSerializer.Serialize(all, options));
        }
        // One of them is damaged: the other one is what there is.
        catch (JsonException) { }
    }

    private static void CopyInto(string source, string target)
    {
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories)) CopyFile(file, Path.Combine(target, Path.GetRelativePath(source, file)));
    }

    private static void CopyFile(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, overwrite: true);
    }

    // ".../data/00000001/main" -> ".../data"
    private static string DataOf(string save) => Path.GetDirectoryName(Path.GetDirectoryName(save))!;

    private static string Stem(string romPath) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath))!, Path.GetFileNameWithoutExtension(romPath)) + " - ";

    private static void Write(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(data);
    }
}
