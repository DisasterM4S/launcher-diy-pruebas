using System.ComponentModel;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// Games that come compressed: the emulators need them outside, so they are left in a folder beside what was downloaded.
public static partial class GameArchive
{
    public enum Kind { Ready, NoGames, Failed }

    // Folder: where the games are, when they are ready. Problem: what to tell when they could not be taken out.
    public sealed record Result(Kind State, string? Folder = null, string? Problem = null);

    // That of the data where they go when they cannot be beside the archive.
    public const string Folder = "Juegos extraídos";

    private sealed record Content(string Name, long Size);

    // Something is left for the rest of the computer.
    private const long Spare = 200L << 20;

    // Instead: where they go when nothing can be written beside the archive, or it is in a folder that is emptied alone.
    public static async Task<Result> ExtractAsync(string archive, string instead, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        archive = Path.GetFullPath(archive);
        var broken = new Result(Kind.Failed, Problem: $"No se pudo abrir «{Path.GetFileName(archive)}». Puede estar dañado, partido en varias partes o tener contraseña. Extráelo con el programa que uses y añade el juego de dentro.");
        string? part = null;
        try
        {
            var zip = Path.GetExtension(archive).Equals(".zip", StringComparison.OrdinalIgnoreCase);
            (part, var place) = Room(archive, instead);
            // The tar.exe of Windows does not understand every path: it only gets plain names in a folder of its own.
            var package = Path.Combine(part, "paquete");
            var (content, locked) = zip ? await Task.Run(() => ReadZip(archive), cancellation).ConfigureAwait(false) : (null, false);
            if (locked) return broken;
            if (content is null)
            {
                await Task.Run(() => Lend(archive, package), cancellation).ConfigureAwait(false);
                content = await ListAsync(part, cancellation).ConfigureAwait(false);
                zip = false;
            }
            if (content is null) return broken;
            var games = Sizes(content.Where(file => IsGame(file.Name)).Select(file => file.Size));
            if (games.Count == 0) return new(Kind.NoGames);

            var target = Path.Combine(place, FolderName(archive));
            for (var turn = 2; Path.Exists(target); turn++)
            {
                // Added before: it is not taken out again.
                if (Directory.Exists(target) && Sizes(GamesIn(target)).SequenceEqual(games)) return new(Kind.Ready, target);
                target = Path.Combine(place, $"{FolderName(archive)} ({turn})");
            }

            var total = content.Sum(file => file.Size);
            if (new DriveInfo(Path.GetPathRoot(part)!).AvailableFreeSpace is var free && free < total + Spare)
                return new(Kind.Failed, Problem: $"No cabe el juego de «{Path.GetFileName(archive)}»: ocupa {Size(total)} y en {Path.GetPathRoot(part)} quedan {Size(free)}.");

            var inside = Directory.CreateDirectory(Path.Combine(part, "dentro")).FullName;
            var whole = false;
            if (zip)
            {
                try
                {
                    await Task.Run(() => TakeOut(archive, inside, total, progress, cancellation), cancellation).ConfigureAwait(false);
                    whole = true;
                }
                // Made in a way that only tar.exe knows.
                catch (InvalidDataException)
                {
                    Directory.Delete(inside, true);
                    Directory.CreateDirectory(inside);
                    await Task.Run(() => Lend(archive, package), cancellation).ConfigureAwait(false);
                }
            }
            if (!whole)
            {
                var work = WindowsTar.RunAsync(part, ["-xf", "paquete", "-C", "dentro"], cancellation);
                while (await Task.WhenAny(work, Task.Delay(500, CancellationToken.None)).ConfigureAwait(false) != work)
                    if (total > 0) progress?.Report(Math.Min(1, (double)Written(inside) / total));
                whole = await work.ConfigureAwait(false);
            }
            // A file with a strange name may be left out. What matters is that the games are whole.
            if (!Sizes(GamesIn(inside)).SequenceEqual(games)) return broken;
            await MoveAsync(inside, target, cancellation).ConfigureAwait(false);
            return new(Kind.Ready, target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new(Kind.Failed, Problem: $"No se pudo extraer «{Path.GetFileName(archive)}». {error.Message}");
        }
        catch (Exception error) when (error is InvalidDataException or Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return broken;
        }
        finally
        {
            try
            {
                if (part is not null && Directory.Exists(part)) Directory.Delete(part, true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning(error.Message);
            }
        }
    }

    // The antivirus may still be looking at what has just been written.
    private static async Task MoveAsync(string from, string to, CancellationToken cancellation)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < 40)
            {
                await Task.Delay(250, cancellation).ConfigureAwait(false);
            }
        }
    }

    // The same that a whole folder would bring. Of a PC game, the file of its scripts is the sign that it is one.
    public static bool IsGame(string name) => name[(name.LastIndexOfAny(['/', '\\']) + 1)..].ToLowerInvariant() is "scripts.rxdata" or "game.rgssad" || PlatformCatalog.All.Any(platform => platform.Accepts(name)) && !LibraryImport.IsLoosePiece(name) && !LibraryImport.IsUpdate(name);

    private static (string Part, string Place) Room(string archive, string instead)
    {
        var beside = Path.GetDirectoryName(archive)!;
        if (!AppPlace.IsTemporary(beside))
        {
            try { return (Make(beside), beside); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        Directory.CreateDirectory(instead);
        return (Make(instead), instead);

        static string Make(string place) => Directory.CreateDirectory(Path.Combine(place, $".diy-extrayendo-{Guid.NewGuid():N}")).FullName;
    }

    internal static string FolderName(string archive)
    {
        // Windows does not accept a dot nor a space at the end.
        var name = Path.GetFileNameWithoutExtension(archive).TrimEnd('.', ' ');
        return name.Length == 0 ? "Juego" : name;
    }

    // Null: it is another kind of zip, for tar.exe. Locked: with a password.
    private static (List<Content>? Content, bool Locked) ReadZip(string archive)
    {
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            return (zip.Entries.Where(entry => entry.Name.Length > 0).Select(entry => new Content(entry.FullName, entry.Length)).ToList(), zip.Entries.Any(entry => entry.IsEncrypted));
        }
        catch (InvalidDataException)
        {
            return (null, false);
        }
    }

    private static async Task<List<Content>?> ListAsync(string place, CancellationToken cancellation)
    {
        var lines = await WindowsTar.ListAsync(place, "paquete", cancellation).ConfigureAwait(false);
        return lines?.Where(line => line.StartsWith('-')).Select(line => new Content(line.TrimEnd(), SizeIn().Match(line) is { Success: true } size ? long.Parse(size.Groups[1].Value) : 0)).ToList();
    }

    // What goes before the month, the day and the hour or the year.
    [GeneratedRegex(@"\s(\d+)\s+\S*[^\d\s]\S*\s+\d+\s+[\d:]+\s")]
    private static partial Regex SizeIn();

    private static void TakeOut(string archive, string folder, long total, IProgress<double>? progress, CancellationToken cancellation)
    {
        using var zip = ZipFile.OpenRead(archive);
        var root = folder + Path.DirectorySeparatorChar;
        var buffer = new byte[1 << 20];
        long written = 0;
        foreach (var entry in zip.Entries.Where(entry => entry.Name.Length > 0))
        {
            var file = Path.GetFullPath(Path.Combine(folder, string.Join(Path.DirectorySeparatorChar, entry.FullName.Split('/', '\\').Select(Clean))));
            if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("El zip tiene rutas que salen de su carpeta.");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var from = entry.Open();
            using var to = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
            int read;
            while ((read = from.Read(buffer)) > 0)
            {
                cancellation.ThrowIfCancellationRequested();
                to.Write(buffer, 0, read);
                written += read;
                if (total > 0) progress?.Report(Math.Min(1, (double)written / total));
            }
        }

        static string Clean(string part) => string.Concat(part.Split(Path.GetInvalidFileNameChars())) is var clean && part is "." or ".." ? part : clean;
    }

    private static IEnumerable<long> GamesIn(string folder) => Files(folder).Where(file => IsGame(file.Name)).Select(file => file.Length);

    private static long Written(string folder)
    {
        try { return Files(folder).Sum(file => file.Length); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static IEnumerable<FileInfo> Files(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint });

    private static List<long> Sizes(IEnumerable<long> sizes) => sizes.Order().ToList();

    private static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, bytes >> 20)} MB";

    // With the name that tar.exe wants, and without copying it when the disk allows it.
    private static void Lend(string archive, string name)
    {
        if (!CreateHardLink(name, archive, 0)) File.Copy(archive, name);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string name, string existing, nint security);
}
