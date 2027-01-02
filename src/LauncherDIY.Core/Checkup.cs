using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// «Algo no funciona»: what usually goes wrong, looked at all at once, and a report that can be sent to somebody else.
public static partial class Checkup
{
    public enum Fix { None, Runtime, Emulator, Rpc }

    // Private: only for the screen of this computer, like the names of the games. Console: the one of the emulator to fix.
    public sealed record Item(string Title, string Words, bool Good, Fix Fix = Fix.None, string? Private = null, string? Console = null);

    private const long Little = 5L << 30;

    public static IReadOnlyList<Item> Run(LibraryState state, string appFolder, string dataRoot, Func<GameEntry, string> title)
    {
        var items = new List<Item>
        {
            AppPlace.Of(appFolder) switch
            {
                AppPlace.Kind.Good => new("Carpeta de Launcher DIY", "Está en un buen sitio.", true),
                AppPlace.Kind.Compressed => new("Carpeta de Launcher DIY", "Está abierto desde dentro del zip. Extrae el zip en una carpeta normal y ábrelo desde allí.", false),
                _ => new("Carpeta de Launcher DIY", "Windows no deja escribir en ella: no podrá actualizarse ni instalar emuladores. Cierra Launcher DIY y mueve su carpeta a otro sitio, por ejemplo a Documentos.", false),
            },
            AppPlace.CanWrite(dataRoot) ? new("Tus datos", "Se guardan bien.", true)
                : new("Tus datos", "Windows no deja guardar en la carpeta de datos. Mira si tu antivirus o la «Protección contra ransomware» de Windows está bloqueando Launcher DIY.", false),
        };
        if (Free(dataRoot) is { } free)
            items.Add(new("Espacio en el disco", free >= Little ? $"Quedan {free >> 30} GB." : $"Quedan {free / (double)(1L << 30):0.0} GB. Un randomizado de 3DS puede ocupar más de 3 GB.", free >= Little));

        var engines = PlatformCatalog.All.Where(platform => !platform.RunsAlone && state.Games.Any(game => game.PlatformId == platform.Id))
            .Select(platform => EmulatorStatus.Of(platform, state.GetEmulator(platform.Id), appFolder)).ToList();
        foreach (var engine in engines)
            items.Add(new("Emulador de " + engine.Platform.Name, engine.Ready ? engine.FullName + "." : engine.Words + ".", engine.Ready, engine.Ready ? Fix.None : Fix.Emulator, Console: engine.Platform.Id));

        var ready = engines.Where(engine => engine.Ready).DistinctBy(engine => engine.Executable, StringComparer.OrdinalIgnoreCase).ToList();
        if (ready.Count > 0)
            items.Add(ready.Where(engine => VisualRuntime.Missing(engine.Executable!).Count > 0).Select(engine => engine.Name).ToList() is { Count: > 0 } without
                ? new(VisualRuntime.Name, $"Falta en este PC y lo necesita {string.Join(" y ", without)}.", false, Fix.Runtime) : new(VisualRuntime.Name, "Tus emuladores tienen lo que necesitan.", true));

        if (ready.FirstOrDefault(engine => engine.Platform.Id == "3ds" && Path.GetFileName(engine.Executable!).Equals("azahar.exe", StringComparison.OrdinalIgnoreCase)) is { } azahar)
        {
            items.Add(AzaharRpc.Of(azahar.Executable!) switch
            {
                AzaharRpc.Situation.Off => new("Azahar y los randomizados", "Tiene apagado «Enable RPC server»: el Nuzlocke asistido, los Viales y la ruleta no funcionan.", false, Fix.Rpc),
                AzaharRpc.Situation.NeverOpened => new("Azahar y los randomizados", "Se prepara solo la primera vez que juegues.", true),
                _ => new("Azahar y los randomizados", "Preparado para el Nuzlocke, los Viales y la ruleta.", true),
            });
            if (AzaharRpc.IsOpen()) items.Add(new("Azahar está abierto", "Con él abierto no se puede abrir otro juego de 3DS. Si no estás jugando, ciérralo; si no ves su ventana, ciérralo desde el Administrador de tareas.", true));
        }

        var lost = state.Games.Where(game => !File.Exists(game.FilePath)).ToList();
        var closed = state.Games.Where(game => game.PlatformId == "3ds" && File.Exists(game.FilePath) && AzaharRom.Encrypted(game.FilePath)).ToList();
        if (lost.Count > 0) items.Add(new("Juegos que no encuentro", $"{Count(lost.Count)} de la biblioteca ya no {(lost.Count == 1 ? "está donde estaba" : "están donde estaban")}. Elígelo y pulsa «Localizar archivo».", false, Private: Names(lost)));
        if (closed.Count > 0) items.Add(new("Juegos de 3DS cifrados", $"Azahar no puede abrir {Count(closed.Count)}. Hace falta una copia descifrada de tu cartucho.", false, Private: Names(closed)));
        if (state.Games.Count == 0) items.Add(new("Juegos", "Aún no hay ninguno en la biblioteca.", true));
        else if (lost.Count + closed.Count == 0) items.Add(new("Juegos", state.Games.Count == 1 ? "Tu juego está en su sitio." : $"Los {state.Games.Count} están en su sitio.", true));

        if (LastError(dataRoot) is { } error)
            items.Add(new("Fallos de Launcher DIY", $"El último fue el {error.When:dd/MM/yyyy}. El detalle va en el informe.", false));
        return items;

        string Names(List<GameEntry> games) => string.Join(", ", games.Take(4).Select(game => $"«{title(game)}»")) + (games.Count > 4 ? "…" : "");
        static string Count(int games) => games == 1 ? "1 juego" : $"{games} juegos";
    }

    // Without names of games, folders nor people: it is going to be sent to somebody.
    public static string Report(IReadOnlyList<Item> items, LibraryState state, string version, string dataRoot)
    {
        var text = new StringBuilder($"Launcher DIY {version}\nWindows {Environment.OSVersion.Version}, {(Environment.Is64BitOperatingSystem ? "64" : "32")} bits\n\n");
        foreach (var item in items) text.Append($"{(item.Good ? "[bien]" : "[REVISAR]")} {item.Title}: {item.Words}\n");
        var consoles = state.Games.GroupBy(game => game.PlatformId).Select(games => $"{PlatformCatalog.All.FirstOrDefault(platform => platform.Id == games.Key)?.Name ?? games.Key} {games.Count()}").ToList();
        if (consoles.Count > 0) text.Append($"\nJuegos por consola: {string.Join(", ", consoles)}\n");
        if (LastError(dataRoot) is { } error) text.Append($"\nÚltimo fallo:\n{error.Text.Trim()}\n");
        return Clean(text.ToString(), [Environment.UserName, Environment.MachineName]);
    }

    public static string Clean(string text, IEnumerable<string> names)
    {
        text = Folder().Replace(Mail().Replace(text, "(correo)"), "(ruta)");
        foreach (var name in names.Where(name => name.Length > 2)) text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", "(nombre)", RegexOptions.IgnoreCase);
        return text;
    }

    // A path can have spaces, so it goes on until something that cannot be in it. The line of a program error is kept.
    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/]|\\\\[^\\\s]+\\|file:///)[^\r\n'""<>|«»*?]*?(?=:line \d|:línea \d|['""<>|«»*?\r\n]|$)", RegexOptions.Multiline)]
    private static partial Regex Folder();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.-]+")]
    private static partial Regex Mail();

    // The one of the last month, if there was any.
    private static (DateTime When, string Text)? LastError(string dataRoot)
    {
        try
        {
            var folder = Path.Combine(dataRoot, "Registros");
            if (!Directory.Exists(folder) || Directory.GetFiles(folder, "app-*.log").OrderDescending(StringComparer.Ordinal).FirstOrDefault() is not { } last) return null;
            var when = File.GetLastWriteTime(last);
            return when < DateTime.Now.AddDays(-30) ? null : (when, string.Join('\n', File.ReadLines(last).Take(40)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static long? Free(string folder)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
