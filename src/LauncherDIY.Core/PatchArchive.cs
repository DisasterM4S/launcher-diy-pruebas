using System.ComponentModel;
using System.IO.Compression;

namespace LauncherDIY.Core;

// The patches inside what is downloaded: most come compressed, next to a text with instructions.
public static class PatchArchive
{
    // More than this is a game, not a patch.
    private const long Largest = 1L << 30;

    public static IReadOnlyList<string> Extensions { get; } = [".zip", ".7z", ".rar"];

    public static bool Is(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // Leaves them in that folder, each one apart: two can have the same name. None if there are no patches in it or it cannot be opened.
    public static async Task<IReadOnlyList<string>> UnpackAsync(string archive, string folder, CancellationToken cancellation = default)
    {
        try
        {
            if (new FileInfo(archive).Length > Largest) return [];
            if (Path.GetExtension(archive).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                return await Task.Run(() => FromZip(archive, folder, cancellation), cancellation).ConfigureAwait(false);
            // The tar.exe of Windows does not understand every path: it only gets a plain name in a folder of its own.
            var place = Directory.CreateDirectory(Path.Combine(folder, "archivo")).FullName;
            await Task.Run(() => File.Copy(archive, Path.Combine(place, "paquete")), cancellation).ConfigureAwait(false);
            Directory.CreateDirectory(Path.Combine(place, "dentro"));
            string[] wanted = [.. RomPatch.Extensions.SelectMany(extension => new[] { "--include", "*" + string.Concat(extension.Select(letter => char.IsLetter(letter) ? $"[{letter}{char.ToUpperInvariant(letter)}]" : letter.ToString())) })];
            await WindowsTar.RunAsync(place, ["-xf", "paquete", "-C", "dentro", .. wanted], cancellation).ConfigureAwait(false);
            return new DirectoryInfo(Path.Combine(place, "dentro")).EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(file => IsPatchName(file.Name) && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)).Select(file => file.FullName).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or InvalidOperationException)
        {
            return [];
        }
    }

    private static List<string> FromZip(string archive, string folder, CancellationToken cancellation)
    {
        var files = new List<string>();
        using var zip = ZipFile.OpenRead(archive);
        foreach (var entry in zip.Entries.Where(entry => IsPatchName(entry.Name) && entry.Length <= Largest).OrderBy(entry => entry.FullName, StringComparer.CurrentCultureIgnoreCase))
        {
            cancellation.ThrowIfCancellationRequested();
            var place = Directory.CreateDirectory(Path.Combine(folder, files.Count.ToString())).FullName;
            var file = Path.Combine(place, string.Concat(entry.Name.Split(Path.GetInvalidFileNameChars())));
            entry.ExtractToFile(file);
            files.Add(file);
        }
        return files;
    }

    private static bool IsPatchName(string name) => RomPatch.Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);
}
