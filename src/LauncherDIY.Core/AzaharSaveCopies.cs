using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherDIY.Core;

// Copies of a run of any Pokémon game: one for each save made in the game, each a zip with
// the save and what Launcher DIY had noted next to the ROM at that moment (statistics, Nuzlocke journal, Wonder
// Trades and badge teams). Going back to one first keeps the present as another copy, and leaves a note of it.
public sealed class AzaharSaveCopies
{
    public sealed record Member(ushort Especie, string Nombre, int Nivel);

    // Guardado: when the game wrote that save. Hecha: when the copy was made. Huella: SHA-256 of the save.
    public sealed record Copy(DateTime Guardado, DateTime Hecha, bool AntesDeVolver, int Medallas, double Segundos,
        IReadOnlyList<Member> Equipo, IReadOnlyList<string> Caidos, string Huella)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public string File { get; init; } = "";
    }

    // One time the player went back: the copy chosen, the one made of the present, and who was dead only until then.
    public sealed record Return(DateTime Fecha, string Huella, string Previa, IReadOnlyList<string> Deshechas);

    public const int Recent = 30;
    private const string SaveEntry = "main", MetadataEntry = "main.metadata", InfoEntry = "copia.json", TeamsEntry = "Showdown";
    private static readonly string[] Notes = ["Estadísticas.json", "Nuzlocke.json", "Prodigiosos.json", "Gimnasios.json", RunDiary.FileName];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    // The page and the watcher of an open game may copy at the same time.
    private static readonly Lock Gate = new();

    private readonly string romPath;
    private readonly string saveFile;
    private readonly string directory;
    private readonly string stem;

    // saveFile: where the save of this ROM is, or would be (AzaharSaves.SaveFile).
    public AzaharSaveCopies(string romPath, string saveFile, string root)
    {
        this.romPath = Path.GetFullPath(romPath);
        this.saveFile = saveFile;
        directory = Path.Combine(root, AzaharSaves.Key(romPath));
        stem = Path.Combine(Path.GetDirectoryName(this.romPath)!, Path.GetFileNameWithoutExtension(romPath)) + " - ";
    }

    private string ReturnsPath => Path.Combine(directory, "Vueltas atrás.json");

    // Newest first. A damaged copy is left out.
    public IReadOnlyList<Copy> List()
    {
        var copies = new List<Copy>();
        if (!Directory.Exists(directory)) return copies;
        foreach (var file in Directory.GetFiles(directory, "*.zip"))
        {
            try
            {
                using var zip = ZipFile.OpenRead(file);
                using var info = zip.GetEntry(InfoEntry)?.Open();
                if (info is not null && zip.GetEntry(SaveEntry) is not null && JsonSerializer.Deserialize<Copy>(info, Json) is { } copy)
                    copies.Add(copy with { File = file });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                Trace.TraceWarning($"{file}: {error.Message}");
            }
        }
        return copies.OrderByDescending(copy => copy.Hecha).ToList();
    }

    public IReadOnlyList<Return> Returns()
    {
        try
        {
            return File.Exists(ReturnsPath) ? JsonSerializer.Deserialize<List<Return>>(File.ReadAllText(ReturnsPath), Json) ?? [] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public string? CurrentFingerprint() => File.Exists(saveFile) ? Fingerprint(ReadShared(saveFile)) : null;

    // Copies the present save, unless its copy already exists. Null when there is nothing (whole) to copy.
    public Copy? Take()
    {
        lock (Gate)
        {
            if (!File.Exists(saveFile)) return null;
            var print = Fingerprint(ReadShared(saveFile));
            if (List().FirstOrDefault(copy => copy.Huella == print) is { } known) return known;
            // The copy takes the diary with this save already in it.
            try
            {
                RunDiary.Refresh(romPath, saveFile);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                Trace.TraceWarning(error.Message);
            }
            var made = Write(beforeReturn: false);
            Prune();
            return made;
        }
    }

    private Copy? Write(bool beforeReturn)
    {
        if (!File.Exists(saveFile)) return null;
        var data = ReadShared(saveFile);
        var run = AzaharRun.Load(romPath, saveFile);
        // Half written, or changed while it was being read: the next look will find it whole.
        if (run.SavedAt is not { } saved || !data.AsSpan().SequenceEqual(ReadShared(saveFile))) return null;
        var now = DateTime.Now;
        var copy = new Copy(saved, now, beforeReturn, run.Badges, run.Seconds,
            run.Team.Where(member => !member.Egg).Select(member => new Member(member.Species, member.Name, member.Level)).ToList(),
            run.Deaths.Select(death => death.Pokemon.Name).ToList(), Fingerprint(data));

        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, $"{now:yyyyMMdd-HHmmss-fff}.zip");
        var temporary = file + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                Add(zip, InfoEntry, JsonSerializer.SerializeToUtf8Bytes(copy, Json));
                Add(zip, SaveEntry, data);
                if (HasMetadata && File.Exists(MetadataFile)) Add(zip, MetadataEntry, ReadShared(MetadataFile));
                foreach (var note in Notes)
                    if (File.Exists(stem + note)) Add(zip, note, ReadShared(stem + note));
                if (Directory.Exists(stem + TeamsEntry))
                    foreach (var team in Directory.GetFiles(stem + TeamsEntry, "*", SearchOption.AllDirectories))
                        Add(zip, TeamsEntry + "/" + Path.GetRelativePath(stem + TeamsEntry, team).Replace('\\', '/'), ReadShared(team));
            }
            File.Move(temporary, file);
        }
        finally
        {
            File.Delete(temporary);
        }
        return copy with { File = file };
    }

    private void Prune()
    {
        foreach (var old in Spare(List())) File.Delete(old.File);
    }

    // The latest ones stay, and the last of each number of badges for as long as the run lasts.
    public static IReadOnlyList<Copy> Spare(IReadOnlyList<Copy> newestFirst)
    {
        var landmarks = newestFirst.GroupBy(copy => copy.Medallas).Select(group => group.First()).ToHashSet();
        return newestFirst.Skip(Recent).Where(copy => !landmarks.Contains(copy)).ToList();
    }

    // Goes back to a copy. The game has to be closed: the emulator would write over it (PokemonSaves.EmulatorOpen).
    public void Restore(Copy chosen)
    {
        lock (Gate)
        {
            var before = File.Exists(saveFile) ? Write(beforeReturn: true)
                ?? throw new InvalidDataException("No se ha podido copiar antes la partida de ahora.") : null;
            try
            {
                Unpack(chosen);
            }
            catch (Exception error) when (before is not null && error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Unpack(before!);
                throw;
            }

            var returns = Returns().ToList();
            // Undoing the last return without having saved since then: as if it had never happened.
            if (before is not null && returns.Count > 0 && returns[^1].Huella == before.Huella &&
                returns[^1].Previa == Path.GetFileName(chosen.File))
                returns.RemoveAt(returns.Count - 1);
            else
                returns.Add(new Return(DateTime.Now, chosen.Huella, before is null ? "" : Path.GetFileName(before.File),
                    before is null ? [] : Undone(before.Caidos, chosen.Caidos)));
            File.WriteAllText(ReturnsPath, JsonSerializer.Serialize(returns, Json));
            Prune();
        }
    }

    // Puts in the save what work makes of it, with a copy of how it was. Nothing is touched when either fails. The game has to be closed, as in Restore.
    public void Change(Func<byte[], byte[]> work)
    {
        lock (Gate)
        {
            if (Take() is null) throw new InvalidDataException("No se ha podido copiar antes la partida de ahora.");
            Swap(saveFile, work(ReadShared(saveFile)));
        }
    }

    // The dead of now that are alive in the copy.
    public static IReadOnlyList<string> Undone(IReadOnlyList<string> now, IReadOnlyList<string> then)
    {
        var known = then.ToList();
        return now.Where(name => !known.Remove(name)).ToList();
    }

    // Only Azahar has it. A copy made there can also go to the save of SS Link, and the other way round: both are the same file of the game.
    private string MetadataFile => Path.GetDirectoryName(saveFile) + ".metadata";
    private bool HasMetadata => Path.GetFileName(saveFile) == SaveEntry;

    private void Unpack(Copy copy)
    {
        using var zip = ZipFile.OpenRead(copy.File);
        byte[]? Read(string name)
        {
            if (zip.GetEntry(name) is not { } entry) return null;
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        // All of it is read (and the save checked) before touching anything.
        var save = Read(SaveEntry);
        if (save is null || Fingerprint(save) != copy.Huella) throw new InvalidDataException("La copia está dañada.");
        var metadata = Read(MetadataEntry);
        var notes = Notes.Select(note => (Path: stem + note, Data: Read(note))).ToList();
        var teams = zip.Entries.Where(entry => entry.FullName.StartsWith(TeamsEntry + "/", StringComparison.Ordinal))
            .Select(entry => (Path: Path.GetFullPath(Path.Combine(stem + TeamsEntry, entry.FullName[(TeamsEntry.Length + 1)..])),
                Data: Read(entry.FullName)!)).ToList();
        if (teams.Any(team => !team.Path.StartsWith(stem + TeamsEntry + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("La copia está dañada.");

        foreach (var (path, data) in notes)
            if (data is null) File.Delete(path);
            else Swap(path, data);
        if (Directory.Exists(stem + TeamsEntry))
        {
            // Badges won after the copy: their teams would not be written again.
            var kept = teams.Select(team => team.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.GetFiles(stem + TeamsEntry, "*", SearchOption.AllDirectories))
                if (!kept.Contains(Path.GetFullPath(file))) File.Delete(file);
            foreach (var folder in Directory.GetDirectories(stem + TeamsEntry))
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        foreach (var (path, data) in teams) Swap(path, data);
        if (HasMetadata && metadata is not null && !File.Exists(MetadataFile)) Swap(MetadataFile, metadata);
        Swap(saveFile, save);
        File.SetLastWriteTime(saveFile, copy.Guardado);
    }

    private static void Swap(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".diy-nuevo";
        try
        {
            File.WriteAllBytes(temporary, data);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // While the game is open: a copy after each save, and a last look when it closes.
    public async Task WatchAsync(int processId, IProgress<string> status, CancellationToken cancellation)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            bool told = false;
            void Look()
            {
                try
                {
                    Take();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    if (!told) status.Report($"No se pudo guardar una copia de la partida. {error.Message}");
                    told = true;
                }
            }
            Look();
            var copied = LastWrite();
            var seen = copied;
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellation).ConfigureAwait(false);
                var now = LastWrite();
                // Once it has stopped changing.
                if (now != copied && now == seen)
                {
                    Look();
                    copied = now;
                }
                seen = now;
            }
            Look();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (ArgumentException) { } // The emulator exited before the watcher attached.
    }

    private DateTime LastWrite() => File.Exists(saveFile) ? File.GetLastWriteTimeUtc(saveFile) : DateTime.MinValue;

    private static string Fingerprint(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }

    private static void Add(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(data);
    }
}
