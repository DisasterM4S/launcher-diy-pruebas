using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// Files and folders to add to the library, each one in its console.
public static partial class LibraryImport
{
    public sealed record Group(Platform Platform, IReadOnlyList<string> Files);

    // Groups: in the order of the consoles. Compressed: there was some zip inside the folders, and those are only opened when they are chosen.
    public sealed record Found(IReadOnlyList<Group> Groups, bool Compressed)
    {
        public int Count => Groups.Sum(group => group.Files.Count);
    }

    private const int Depth = 6;

    // Loose pieces of programs and homebrew: in a whole folder they would be noise. Chosen one by one they are fine.
    private static readonly string[] NotFromFolders = [".elf", ".dol", ".nro", ".exe"];

    internal static bool IsLoosePiece(string path) => NotFromFolders.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // Current: the console on the screen. It keeps everything when it accepts everything, because some formats are of two.
    public static Found Look(IEnumerable<string> paths, Platform? current, CancellationToken cancellation = default)
    {
        var files = new List<string>();
        var compressed = false;
        foreach (var path in paths)
        {
            if (!Directory.Exists(path))
            {
                if (PlatformCatalog.All.Any(platform => platform.Accepts(path))) files.Add(Path.GetFullPath(path));
                compressed |= PatchArchive.Is(path);
                continue;
            }
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = Depth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            foreach (var file in Directory.EnumerateFiles(path, "*", options))
            {
                cancellation.ThrowIfCancellationRequested();
                if (PlatformCatalog.All.Any(platform => platform.Accepts(file)) && (!IsLoosePiece(file) || PcGame.Is(file)) && !IsUpdate(file))
                    files.Add(Path.GetFullPath(file));
                compressed |= PatchArchive.Is(file);
            }
        }
        files = files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var all = current is not null && files.All(current.Accepts);
        return new(PlatformCatalog.All.Select(platform => new Group(platform,
                files.Where(file => platform == (all ? current : PlatformCatalog.All.First(one => one.Accepts(file)))).ToList()))
            .Where(group => group.Files.Count > 0).ToList(), compressed);
    }

    // The updates and extra content of a Switch game carry its identifier with another ending: they do not open on their own.
    public static bool IsUpdate(string path) =>
        SwitchTitle().Match(Path.GetFileName(path)) is { Success: true } title && !title.Groups[1].Value.EndsWith("000", StringComparison.Ordinal);

    [GeneratedRegex(@"\[([0-9A-F]{16})\]", RegexOptions.IgnoreCase)]
    private static partial Regex SwitchTitle();
}
