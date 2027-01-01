using System.Diagnostics;
using System.Reflection;

namespace LauncherDIY.Core;

// Looks for the emulators already in the computer: in the shortcuts and in the usual folders.
public static class EmulatorFinder
{
    // Linked: a shortcut of the desktop or the Start menu opens it, so it is the one the player uses.
    public sealed record Found(string Executable, string Name, Version? Version, bool Linked)
    {
        public string VersionText => Version is null ? "" : EmulatorUpdateCatalog.DisplayVersion(Version);
    }

    // The consoles that share an emulator, and what was found for them, the best first.
    public sealed record Group(string Engine, IReadOnlyList<Platform> Platforms, IReadOnlyList<Found> Choices);

    private static readonly (string File, string Name, string[] Platforms)[] Known =
    [
        ("mGBA.exe", "mGBA", ["gb", "gbc", "gba"]), ("melonDS.exe", "melonDS", ["ds", "dsi"]), ("Dolphin.exe", "Dolphin", ["wii"]), ("azahar.exe", "Azahar", ["3ds"]),
        ("Cemu.exe", "Cemu", ["wii-u"]), ("eden.exe", "Eden", ["switch"]), ("eglantine.exe", "Eglantine", ["switch-2", "switch"]),
        ("lichii.exe", "Lichii", ["switch-2", "switch"]), ("fritchii.exe", "Fritchii", ["switch-2", "switch"]),
    ];

    // The name of a known emulator, or null: the player can also use one that this app does not know.
    public static string? NameOf(string? executable) => executable is null ? null
        : EmulatorUpdateCatalog.IsFritchii(executable) ? "Fritchii" : EntryOf(executable)?.Name;

    // The consoles of a known emulator, empty for the others.
    public static IReadOnlyList<string> PlatformsOf(string? executable) =>
        executable is null ? [] : EntryOf(executable)?.Platforms ?? [];

    // False only when the program is known and it is for other consoles.
    public static bool Suits(string executable, string platformId) =>
        PlatformsOf(executable) is not { Count: > 0 } known || known.Contains(platformId);

    // The emulator for this console among those that came with the app, or null. The one made for the console goes before
    // those that also run it, the copy with the saves of the player inside before an empty one, and then the newest.
    public static string? Bundled(string platformId, string applicationDirectory)
    {
        var folder = Path.Combine(applicationDirectory, "Emuladores");
        if (!Directory.Exists(folder)) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };
        return Known.Where(known => known.Platforms.Contains(platformId)).OrderBy(known => known.Platforms[0] != platformId)
            .Select(known => Directory.EnumerateFiles(folder, known.File, options)
                .Where(file => !Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar).Any(part => part.StartsWith('.')))
                .OrderByDescending(file => Directory.Exists(Path.Combine(Path.GetDirectoryName(file)!, "user")))
                .ThenByDescending(EmulatorUpdateCatalog.InstalledVersion).FirstOrDefault())
            .FirstOrDefault(file => file is not null);
    }

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
        { "Windows", "$Recycle.Bin", "System Volume Information", "node_modules", ".git", "ProgramData", "Users", "AppData", "WindowsApps", "Recovery", "Temp" };

    // Depth: how many folders below each one.
    public sealed record Root(string Folder, int Depth);

    public static IReadOnlyList<Root> UsualRoots(string applicationDirectory)
    {
        string Special(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);
        var home = Special(Environment.SpecialFolder.UserProfile);
        var roots = new List<Root>
        {
            new(Special(Environment.SpecialFolder.StartMenu), 5), new(Special(Environment.SpecialFolder.CommonStartMenu), 5), new(Special(Environment.SpecialFolder.DesktopDirectory), 6),
            new(Special(Environment.SpecialFolder.CommonDesktopDirectory), 2), new(Path.Combine(applicationDirectory, "Emuladores"), 3), new(Path.Combine(home, "Downloads"), 5),
            new(Special(Environment.SpecialFolder.MyDocuments), 4), new(Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "Programs"), 3),
            new(Special(Environment.SpecialFolder.ProgramFiles), 3), new(Special(Environment.SpecialFolder.ProgramFilesX86), 3), new(home, 2),
        };
        roots.AddRange(DriveInfo.GetDrives().Where(drive => drive is { DriveType: DriveType.Fixed or DriveType.Removable, IsReady: true }).Select(drive => new Root(drive.RootDirectory.FullName, 4)));
        return roots.Where(root => root.Folder.Length > 0).ToList();
    }

    // Stops at the time given with what it has found until then.
    public static IReadOnlyList<Group> Search(IEnumerable<Root> roots, TimeSpan limit, CancellationToken cancellation = default)
    {
        var clock = Stopwatch.StartNew();
        var found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var visited = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var links = new List<string>();
        foreach (var root in roots)
        {
            var pending = new Queue<Root>([root]);
            while (pending.TryDequeue(out var folder))
            {
                cancellation.ThrowIfCancellationRequested();
                if (clock.Elapsed > limit) break;
                if (visited.TryGetValue(folder.Folder, out var depth) && depth >= folder.Depth) continue;
                visited[folder.Folder] = folder.Depth;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(folder.Folder))
                    {
                        if (EntryOf(file) is not null) found.TryAdd(Path.GetFullPath(file), false);
                        else if (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase)) links.Add(file);
                    }
                    if (folder.Depth == 0) continue;
                    foreach (var child in new DirectoryInfo(folder.Folder).EnumerateDirectories())
                        if (!Ignored.Contains(child.Name) && (child.Attributes & FileAttributes.ReparsePoint) == 0) pending.Enqueue(new(child.FullName, folder.Depth - 1));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
        }
        foreach (var target in Targets(links.Distinct(StringComparer.OrdinalIgnoreCase)))
            if (EntryOf(target) is not null && File.Exists(target)) found[Path.GetFullPath(target)] = true;

        // A console with an emulator of its own has its own group, where those that also run it are offered after it.
        return Known.GroupBy(known => known.Platforms[0]).Select(same => new Group(PlatformCatalog.Get(same.Key).Engine,
            same.First().Platforms.Where(id => id == same.Key || Known.All(known => known.Platforms[0] != id)).Select(PlatformCatalog.Get).ToList(),
            found.Where(file => Suits(file.Key, same.Key))
                .Select(file => new Found(file.Key, NameOf(file.Key)!, EmulatorUpdateCatalog.InstalledVersion(file.Key), file.Value))
                .OrderBy(choice => PlatformsOf(choice.Executable)[0] != same.Key).ThenByDescending(choice => choice.Linked).ThenByDescending(choice => choice.Version).ThenBy(choice => choice.Executable.Length).ToList())).ToList();
    }

    private static (string File, string Name, string[] Platforms)? EntryOf(string file)
    {
        foreach (var known in Known)
            if (known.File.Equals(Path.GetFileName(file), StringComparison.OrdinalIgnoreCase)) return known;
        return null;
    }

    // Where the shortcuts lead, as Windows tells it.
    private static IEnumerable<string> Targets(IEnumerable<string> links)
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("WScript.Shell") is not { } type) yield break;
        var shell = Activator.CreateInstance(type)!;
        foreach (var link in links)
        {
            string? target = null;
            try
            {
                var shortcut = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link])!;
                target = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
            }
            catch (Exception error) when (error is TargetInvocationException or System.Runtime.InteropServices.COMException) { }
            if (!string.IsNullOrWhiteSpace(target)) yield return target;
        }
    }
}
