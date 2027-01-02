using System.Diagnostics;
using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

// The randomized copies of Leyendas Pokémon: Arceus are played in another Eden, made from that of the player, with its settings, keys, update and profile.
// The mods and the saves of that one are only of the variants, so the normal game never changes.
public static class ArceusEden
{
    public const string FolderName = "Eden de Arceus", SavesFolder = "Partidas Switch";
    private const string Mod = "Launcher DIY", SettingsStamp = "ajustes.txt", LastVariant = "variante.txt";

    // The Eden of the player. The app tells it, as it knows which one they have chosen.
    public static Func<string?> Emulator { get; set; } = () => null;

    // Those of the library, to find the game of a variant that came from another computer.
    public static Func<IEnumerable<string>> Games { get; set; } = () => [];

    public static EdenFolder Player() => Emulator() is { } path && EdenFolder.Is(path) && File.Exists(path) ? new(path)
        : throw new GameUnreadableException("Leyendas Pokémon: Arceus se randomiza con las claves y la actualización que tienes en Eden. Elige Eden como emulador de Nintendo Switch y vuelve a intentarlo.");

    private static string Home => Path.Combine(AppFolders.Root, FolderName);
    private static string Executable => Path.Combine(Home, "eden.exe");
    private static string SaveRoot(string variant) => Path.Combine(AppFolders.Root, SavesFolder, AzaharSaves.Key(variant));

    // What goes wrong, in words for the player.
    public sealed class NotReadyException(string message) : InvalidOperationException(message);

    public static bool IsOpen() => EdenProcesses().Any(path => string.Equals(path, Executable, StringComparison.OrdinalIgnoreCase));

    // Its copy of Eden for a variant, that of the player for the original game.
    public static bool IsOpen(string romPath, string? emulator) => ArceusVariant.Is(romPath) ? IsOpen()
        : EdenProcesses().Any(path => emulator is not null && string.Equals(path, Path.GetFullPath(emulator), StringComparison.OrdinalIgnoreCase));

    private static List<string> EdenProcesses()
    {
        var paths = new List<string>();
        foreach (var process in Process.GetProcessesByName("eden"))
            using (process)
                try
                {
                    if (process.MainModule?.FileName is { } path) paths.Add(path);
                }
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return paths;
    }

    // The game of a variant: where it was, or beside the variant if it has been moved with it.
    public static string? OriginalOf(string variant) => ArceusVariant.Read(variant) is { } made
        ? new[] { made.Original, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(variant))!, Path.GetFileName(made.Original)) }.Concat(Beside(variant)).Concat(Games().Where(file => !ArceusVariant.Is(file)))
            .FirstOrDefault(file => File.Exists(file) && new FileInfo(file).Length == made.Size)
        : null;

    private static IEnumerable<string> Beside(string variant) =>
        new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(variant))!).EnumerateFiles().Where(file => file.Extension.ToLowerInvariant() is ".nsp" or ".xci").Select(file => file.FullName);

    // Leaves everything in its place and tells what to open. It can take a while the first time.
    public static (string Executable, string Game) Prepare(string variant, string? emulator)
    {
        if (!EdenFolder.Is(emulator) || !File.Exists(emulator)) throw new NotReadyException("Las versiones randomizadas de Leyendas Pokémon: Arceus se juegan con Eden. Elígelo como emulador de Nintendo Switch.");
        if (IsOpen()) throw new NotReadyException("Ya hay una versión randomizada abierta en Eden. Ciérrala antes de abrir otra.");
        var made = ArceusVariant.Read(variant) ?? throw new NotReadyException("Esta versión randomizada está dañada. Créala otra vez con su código.");
        var game = OriginalOf(variant) ?? throw new NotReadyException($"No se encuentra el juego original de esta versión. Estaba en {made.Original}. Ponlo otra vez ahí, o junto a la versión randomizada, o añádelo a la biblioteca.");
        var own = new EdenFolder(emulator);
        using (var installed = new InstalledGame(game, own))
            if (installed.Version != made.Version)
                throw new NotReadyException(made.Version > installed.Version ? "Esta versión se creó con una actualización del juego que ahora no está instalada en Eden. Instálala y vuelve a abrirla."
                    : "El juego se ha actualizado en Eden desde que se creó esta versión. Créala otra vez con el mismo código: empezará con una partida nueva.");

        var user = Path.Combine(Home, "user");
        Directory.CreateDirectory(user);
        CopyProgram(Path.GetDirectoryName(Path.GetFullPath(emulator))!);
        CopySettings(own, user);
        CopyFolder(own.Keys, Path.Combine(user, "keys"), "*");
        // What the graphics have learned of the game saves many jerks at the beginning. Later each one learns on its own.
        if (!Directory.Exists(Path.Combine(user, "shader"))) CopyFolder(Path.Combine(own.User, "shader", SwitchTitle.Folder.ToLowerInvariant()), Path.Combine(user, "shader", SwitchTitle.Folder.ToLowerInvariant()), "*");

        var (mod, last) = (Path.Combine(user, "load", SwitchTitle.Folder, Mod), Path.Combine(user, LastVariant));
        var key = AzaharSaves.Key(variant);
        if (!File.Exists(last) || File.ReadAllText(last) != key || !Directory.Exists(mod))
        {
            File.Delete(last);
            ArceusVariant.Unpack(variant, mod);
            File.WriteAllText(last, key);
        }
        var saves = SaveRoot(variant);
        Directory.CreateDirectory(saves);
        File.WriteAllText(Path.Combine(saves, "rom.txt"), variant + Environment.NewLine);
        EdenFolder.SetPlaces(Path.Combine(user, "config", "qt-config.ini"), new Dictionary<string, string>
        {
            ["nand_directory"] = own.Nand, ["sdmc_directory"] = Path.Combine(user, "sdmc"), ["load_directory"] = Path.Combine(user, "load"),
            ["dump_directory"] = Path.Combine(user, "dump"), ["tas_directory"] = Path.Combine(user, "tas"), ["save_directory"] = saves,
        });
        return (Executable, game);
    }

    // Everything beside the program, except what is of the player. Only what has changed since the last time.
    private static void CopyProgram(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder)) CopyNewer(file, Path.Combine(Home, Path.GetFileName(file)));
        foreach (var inner in Directory.EnumerateDirectories(folder).Where(inner => !Path.GetFileName(inner).Equals("user", StringComparison.OrdinalIgnoreCase)))
            CopyFolder(inner, Path.Combine(Home, Path.GetFileName(inner)), "*");
    }

    // Those of the player, until they change something in this one; and again when they change them in theirs.
    private static void CopySettings(EdenFolder own, string user)
    {
        var folder = Path.GetDirectoryName(own.Settings)!;
        if (!Directory.Exists(folder)) return;
        var stamp = Path.Combine(user, SettingsStamp);
        var now = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (File.Exists(stamp) && File.ReadAllText(stamp) == now) return;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(user, "config", Path.GetRelativePath(folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
        File.WriteAllText(stamp, now);
    }

    private static void CopyFolder(string from, string to, string names)
    {
        if (!Directory.Exists(from)) return;
        foreach (var file in Directory.EnumerateFiles(from, names, SearchOption.AllDirectories)) CopyNewer(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }

    private static void CopyNewer(string from, string to)
    {
        var (source, target) = (new FileInfo(from), new FileInfo(to));
        if (target.Exists && target.Length == source.Length && target.LastWriteTimeUtc == source.LastWriteTimeUtc) return;
        Directory.CreateDirectory(target.DirectoryName!);
        source.CopyTo(to, true);
    }

    // Where its save is, or would be. Null when that cannot be known.
    public static string? SaveFile(string romPath, string? emulator)
    {
        if (!EdenFolder.Is(emulator) || !File.Exists(emulator)) return null;
        var own = new EdenFolder(emulator);
        var root = Path.Combine(ArceusVariant.Is(romPath) ? Path.Combine(SaveRoot(romPath), "user", "save") : own.Saves, new string('0', 16));
        var made = Directory.Exists(root) ? Directory.EnumerateDirectories(root).Select(user => Path.Combine(user, SwitchTitle.Folder, "main")).Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc) : null;
        return made ?? (UserOf(own) is { } user ? Path.Combine(root, user, SwitchTitle.Folder, "main") : null);
    }

    // The first profile of Eden, as it names its folders.
    private static string? UserOf(EdenFolder eden)
    {
        var profiles = Path.Combine(eden.Nand, "system", "save", "8000000000000010", "su", "avators", "profiles.dat");
        if (!File.Exists(profiles)) return null;
        using var file = new FileStream(profiles, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var data = new byte[0x20];
        if (file.ReadAtLeast(data, data.Length, false) < data.Length) return null;
        var user = data[0x10..0x20];
        Array.Reverse(user);
        return Convert.ToHexString(user);
    }

    internal static bool HasSave(string key) => Path.Combine(AppFolders.Root, SavesFolder, key, "user") is var folder && Directory.Exists(folder)
        && Directory.EnumerateFiles(folder, "main", SearchOption.AllDirectories).Any();
}
