using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// Copies of the saves of a PC game: one for each time the player saves, each a zip with the file of its slot. They go
// by the name of the game, so that they are still there after changing to a newer version of it.
public sealed partial class PcSaveCopies
{
    // Clave: the species, in the games that do not number them.
    public sealed record Member(int Especie, string Nombre, int Nivel, string? Clave = null);

    // Archivo: the slot. Guardado: when the game wrote it. Huella: SHA-256 of the save. Equipo and Medallas: only when it can be read.
    public sealed record Copy(string Archivo, DateTime Guardado, DateTime Hecha, bool AntesDeVolver, int? Medallas, double Segundos, IReadOnlyList<Member> Equipo, string Huella)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public string File { get; init; } = "";
    }

    public const int Recent = 30;
    public const string Folder = "Copias de la partida";
    private const string SaveEntry = "partida", InfoEntry = "copia.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    // The page and the watcher of an open game may copy at the same time.
    private static readonly Lock Gate = new();

    private readonly string game, directory;

    public PcSaveCopies(string game, string dataRoot)
    {
        this.game = game;
        directory = Path.Combine(dataRoot, Folder, "PC - " + NotForNames().Replace(PcGame.RawTitle(game) ?? Path.GetFileNameWithoutExtension(game), "_").TrimEnd('.', ' '));
    }

    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1F]")]
    private static partial Regex NotForNames();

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
                if (info is not null && zip.GetEntry(SaveEntry) is not null && JsonSerializer.Deserialize<Copy>(info, Json) is { Archivo: not null, Huella: not null, Equipo: not null } copy && PcGame.IsSave(copy.Archivo))
                    copies.Add(copy with { Archivo = Path.GetFileName(copy.Archivo), File = file });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                Trace.TraceWarning($"{file}: {error.Message}");
            }
        }
        return copies.OrderByDescending(copy => copy.Hecha).ToList();
    }

    public static string Fingerprint(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Copies what has changed. The automatic ones are written every little while: they are only worth it before and after playing.
    public int Take(bool automaticToo)
    {
        lock (Gate)
        {
            var files = PcGame.SaveFiles(game).Where(file => automaticToo || !PcGame.IsAutomatic(file)).ToList();
            if (files.Count == 0) return 0;
            var known = List().Select(copy => (copy.Archivo.ToUpperInvariant(), copy.Huella)).ToHashSet();
            var made = 0;
            foreach (var file in files.OrderBy(File.GetLastWriteTimeUtc))
            {
                var data = PcSave.ReadShared(file);
                if (data.Length == 0 || known.Contains((Path.GetFileName(file).ToUpperInvariant(), Fingerprint(data)))) continue;
                if (Write(file, data, beforeReturn: false) is not null) made++;
            }
            if (made > 0) Prune();
            return made;
        }
    }

    private Copy? Write(string save, byte[] data, bool beforeReturn)
    {
        var when = File.GetLastWriteTime(save);
        // Half written, or changed while it was being read: the next look will find it whole.
        try { RubyMarshal.ReadAll(data); }
        catch (InvalidDataException) { if (!beforeReturn) return null; }
        if (!data.AsSpan().SequenceEqual(PcSave.ReadShared(save))) return null;
        var read = PcSave.Of(game, save, data, when);
        var now = DateTime.Now;
        var copy = new Copy(Path.GetFileName(save), when, now, beforeReturn, read?.Progress.Badges, read?.Progress.Seconds ?? 0,
            read?.Progress.Team.Select(member => new Member(member.Species, member.Name, member.Level, member.Key)).ToList() ?? [], Fingerprint(data));

        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, $"{now:yyyyMMdd-HHmmss-fff}-{PcGame.Slot(save)}{(PcGame.IsAutomatic(save) ? "a" : "")}.zip");
        var temporary = file + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                Add(zip, InfoEntry, JsonSerializer.SerializeToUtf8Bytes(copy, Json));
                Add(zip, SaveEntry, data);
            }
            File.Move(temporary, file);
        }
        finally
        {
            File.Delete(temporary);
        }
        return copy with { File = file };
    }

    private static void Add(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(data);
    }

    private void Prune()
    {
        foreach (var old in Spare(List())) File.Delete(old.File);
    }

    // Of each slot, the latest ones stay, and the last of each number of badges.
    public static IReadOnlyList<Copy> Spare(IReadOnlyList<Copy> newestFirst) =>
        newestFirst.GroupBy(copy => copy.Archivo, StringComparer.OrdinalIgnoreCase).SelectMany(slot =>
        {
            var landmarks = slot.GroupBy(copy => copy.Medallas).Select(group => group.First()).ToHashSet();
            return slot.Skip(Recent).Where(copy => !landmarks.Contains(copy));
        }).ToList();

    // Puts a copy back in its slot, with a copy before of what is there now. The game has to be closed.
    public void Restore(Copy chosen)
    {
        lock (Gate)
        {
            var folder = PcGame.SaveFolder(game) ?? throw new InvalidDataException("No se sabe dónde guarda este juego.");
            // It is read and checked before touching anything.
            byte[] data;
            using (var zip = ZipFile.OpenRead(chosen.File))
            using (var stream = zip.GetEntry(SaveEntry)?.Open() ?? throw new InvalidDataException("La copia está dañada."))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                data = memory.ToArray();
            }
            if (Fingerprint(data) != chosen.Huella) throw new InvalidDataException("La copia está dañada.");
            var target = Path.Combine(folder, chosen.Archivo);
            if (File.Exists(target))
            {
                var now = PcSave.ReadShared(target);
                if (Fingerprint(now) == chosen.Huella) return;
                if (now.Length > 0 && Write(target, now, beforeReturn: true) is null) throw new InvalidDataException("No se ha podido copiar antes la partida de ahora.");
            }
            Directory.CreateDirectory(folder);
            var temporary = target + ".diy";
            try
            {
                File.WriteAllBytes(temporary, data);
                File.Move(temporary, target, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
            Prune();
        }
    }

    // While the game is open. The saves are copied when they have stopped changing.
    public async Task WatchAsync(Func<bool> playing, CancellationToken cancellation = default)
    {
        Try(automaticToo: true);
        var (seen, copied) = (Look(), Look());
        while (playing() && !cancellation.IsCancellationRequested)
        {
            try { await Task.Delay(2000, cancellation).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            var now = Look();
            if (now == seen && now != copied)
            {
                Try(automaticToo: false);
                copied = now;
            }
            seen = now;
        }
        Try(automaticToo: true);

        string Look() => string.Join('|', PcGame.SaveFiles(game).Where(file => !PcGame.IsAutomatic(file)).Select(file => new FileInfo(file)).Where(file => file.Exists).Select(file => $"{file.Name}-{file.Length}-{file.LastWriteTimeUtc.Ticks}"));
    }

    private void Try(bool automaticToo)
    {
        try { Take(automaticToo); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { Trace.TraceWarning(error.Message); }
    }
}
