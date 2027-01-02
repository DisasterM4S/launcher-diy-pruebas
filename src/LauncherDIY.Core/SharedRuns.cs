using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LauncherDIY.Core;

// The same run in two computers, through a folder that something else keeps equal in both (Syncthing, OneDrive…).
// Each game has a folder there, and inside it each computer writes only in its own: two never write the same file.
// Which save is newer is told by counting the versions of each computer, never by their clocks.
public sealed partial class SharedRuns
{
    // Programa: that of the one that carries the folder, noted while it runs to be able to open it.
    // Of this computer. Clave: that of AzaharSaves.Key, to notice that the file is another one. Version and Huella: of the last save that was the same here and there.
    public sealed record Link(Guid Juego, string Clave, IReadOnlyDictionary<string, long> Version, string Huella, string Notas, Handed? Entregada = null);

    // The last save of here that another computer is known to have: Suma, that of its package.
    public sealed record Handed(string Suma, string Donde);

    public sealed record Settings(string Equipo, bool Activa, string Carpeta, IReadOnlyDictionary<string, Link> Juegos, IReadOnlyList<string> Apartados, bool NoPreguntar = false,
        string? Programa = null);

    // Relativa: where the game is from the shared folder, when it was already in a folder that travels.
    public sealed record SharedGame(int Formato, string Consola, string Archivo, long Tamaño, string? Relativa, GameEntry Entrada);

    public sealed record Member(int Especie, string Nombre, int Nivel);

    public sealed record Session(DateTime Inicio, double Segundos);

    // What a computer has sent of a game.
    public sealed record Sent(string Equipo, string Nombre, IReadOnlyDictionary<string, long> Version, string Huella, string Archivo, string Suma, DateTime Guardado, int Medallas, double Segundos,
        IReadOnlyList<Member> Equipado, IReadOnlyList<Session> Sesiones);

    public enum Situation { Same, ToSend, ToBring, Conflict, Arriving }

    // News: what the other computers have that this one does not, the latest first.
    public sealed record Check(Situation Situation, IReadOnlyList<Sent> News, Stamp? Mine = null, Syncthing.Answer? Reached = null);

    // When the save of here was made, and in which computer: null when it is not known.
    public sealed record Stamp(DateTime Saved, string? Where, bool Here);

    // A folder that travels: its root, and who carries it. Configuration: that of Syncthing, to ask it.
    public sealed record Carrier(string Root, string Name, string? Configuration = null);

    // The one that carries the shared folder: without it running, nothing leaves nor arrives. Program: to open it, when it is known.
    public sealed record Courier(string Name, bool Running, string? Program);

    public const string FileName = "Dos PC.json", FolderName = "Launcher DIY - Partidas", OldFolderName = "Emulador DIY - Partidas", GamesFolder = "Juegos compartidos", KeptFolder = "Partidas antes de traer otra";
    public const int Kept = 6;
    private const int CurrentFormat = 1;
    private const string GameFile = "juego.json", SentFile = "estado.json", PlayingFile = "jugando.txt";
    private static readonly TimeSpan Beat = TimeSpan.FromMinutes(2), Silence = TimeSpan.FromMinutes(6);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string dataRoot;
    private readonly string name;
    // One at a time: the watcher of an open game and the interface may both want to send.
    private readonly Lock gate = new();
    private Settings settings;

    public SharedRuns(string dataRoot, string? name = null)
    {
        (this.dataRoot, this.name) = (dataRoot, name ?? System.Net.Dns.GetHostName());
        settings = Load();
    }

    public Settings Now { get { lock (gate) return settings; } }

    public bool Active => Now is { Activa: true, Carpeta.Length: > 0 };

    // Its drive may be missing: then nothing is done, instead of making it up elsewhere.
    public bool Reachable => Active && Directory.Exists(Now.Carpeta);

    private string Store => Path.Combine(dataRoot, "Partidas 3DS");

    private Settings Load()
    {
        try
        {
            var path = Path.Combine(dataRoot, FileName);
            if (File.Exists(path) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) is { Equipo.Length: > 0, Carpeta: not null, Juegos: not null, Apartados: not null } read) return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { Trace.TraceWarning(error.Message); }
        return new(Guid.NewGuid().ToString("N")[..12], false, "", new Dictionary<string, Link>(), []);
    }

    private void Save(Settings next)
    {
        Directory.CreateDirectory(dataRoot);
        var path = Path.Combine(dataRoot, FileName);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(next, Json));
        File.Move(path + ".tmp", path, overwrite: true);
        settings = next;
    }

    // ---- The folder ----

    // The folders of this computer that already reach another one. Of OneDrive, only while it runs unless closedToo.
    public static IReadOnlyList<Carrier> Carriers(bool closedToo = false)
    {
        var found = new List<Carrier>();
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Syncthing", "config.xml");
        try
        {
            if (File.Exists(config)) found.AddRange(OfSyncthing(XDocument.Load(config)).Select(carrier => carrier with { Configuration = config }));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException) { Trace.TraceWarning(error.Message); }
        // Installed in every Windows, but often without an account.
        var cloudRuns = closedToo || Runs("OneDrive", out _);
        foreach (var variable in new[] { "OneDrive", "OneDriveConsumer" })
            if (cloudRuns && Environment.GetEnvironmentVariable(variable) is { Length: > 0 } cloud && found.All(carrier => !carrier.Root.Equals(cloud, StringComparison.OrdinalIgnoreCase))) found.Add(new(cloud, "OneDrive"));
        return found.Where(carrier => Directory.Exists(carrier.Root)).ToList();
    }

    // Only those that go both ways and that some other computer has.
    public static IEnumerable<Carrier> OfSyncthing(XDocument config) =>
        from folder in config.Root!.Elements("folder")
        where (string?)folder.Attribute("type") is "sendreceive" && (string?)folder.Element("paused") != "true" && folder.Elements("device").Count() > 1
        let path = (string?)folder.Attribute("path")
        where !string.IsNullOrEmpty(path) && Path.IsPathFullyQualified(path)
        select new Carrier(Path.TrimEndingDirectorySeparator(path), "Syncthing");

    // Null when nobody is known to carry the shared folder. It may be reached through a link: Syncthing has the place it goes to.
    public Courier? CourierOf(IEnumerable<Carrier> carriers)
    {
        if (CarrierOf(carriers) is not { } mine) return null;
        var running = Runs(mine.Name, out var program);
        if (program is not null && program != Now.Programa)
            lock (gate) Save(settings with { Programa = program });
        return new(mine.Name, running, new[] { Now.Programa, InstalledAt(mine.Name) }.FirstOrDefault(known => File.Exists(known) && Path.GetFileNameWithoutExtension(known).Equals(mine.Name, StringComparison.OrdinalIgnoreCase)));
    }

    private Carrier? CarrierOf(IEnumerable<Carrier> carriers)
    {
        if (!Reachable) return null;
        var folder = Real(Now.Carpeta);
        return carriers.FirstOrDefault(carrier => Real(carrier.Root) is var root && (folder.Equals(root, StringComparison.OrdinalIgnoreCase) || Inside(root, folder)));
    }

    // Without a window: both go on in the background.
    public static void Open(Courier courier)
    {
        if (courier.Program is not { } program) return;
        using var _ = Process.Start(new ProcessStartInfo(program, courier.Name == "OneDrive" ? "/background" : "--no-browser") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program)! });
    }

    private static bool Runs(string name, out string? program)
    {
        program = null;
        var running = Process.GetProcessesByName(name);
        foreach (var process in running)
            using (process)
                try { program ??= process.MainModule?.FileName; }
                // Of another user, or closing right now.
                catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return running.Length > 0;
    }

    private static string InstalledAt(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name == "OneDrive" ? "Microsoft" : "Programs", name, name + ".exe");

    // The path without links on the way.
    private static string Real(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        try
        {
            for (var at = new DirectoryInfo(path); at is not null; at = at.Parent)
                if (at.ResolveLinkTarget(returnFinalTarget: true) is { } target) return Real(Path.Combine(target.FullName, Path.GetRelativePath(at.FullName, path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.TraceWarning(error.Message); }
        return path;
    }

    // Another computer is already sharing there.
    public static bool HasGames(string folder) => Directory.Exists(folder) && Directory.EnumerateDirectories(folder).Any(game => File.Exists(Path.Combine(game, GameFile)));

    // The shared folder, inside the one chosen unless that is the one. One made when the app had another name goes on being it: the other computer looks for it there.
    public static string FolderIn(string chosen)
    {
        if (Path.GetFileName(Path.TrimEndingDirectorySeparator(chosen)) is var last && (last.Equals(FolderName, StringComparison.OrdinalIgnoreCase) || last.Equals(OldFolderName, StringComparison.OrdinalIgnoreCase))) return chosen;
        var (now, old) = (Path.Combine(chosen, FolderName), Path.Combine(chosen, OldFolderName));
        return !HasGames(now) && Directory.Exists(old) ? old : now;
    }

    public void Start(string chosen)
    {
        var folder = FolderIn(chosen);
        if (!AutoCopy.Allowed(dataRoot, folder)) throw new IOException("Esa carpeta es la de los datos de la app. Elige la que comparten tus dos PC.");
        Directory.CreateDirectory(folder);
        // To another folder, everything has to be sent again.
        lock (gate) Save(folder.Equals(settings.Carpeta, StringComparison.OrdinalIgnoreCase) ? settings with { Activa = true } : settings with { Activa = true, Carpeta = folder, Juegos = new Dictionary<string, Link>(), Apartados = [] });
    }

    public void Stop() { lock (gate) Save(settings with { Activa = false }); }

    public void DoNotAsk() { lock (gate) Save(settings with { NoPreguntar = true }); }

    // ---- The games ----

    // Of Nintendo Switch, only the game whose save is known.
    public static bool Supports(GameEntry game) => OfThese(game.PlatformId) && (game.PlatformId != "switch" || PokemonGames.IsArceus(game.FilePath));
    private static bool OfThese(string platformId) => platformId is "gb" or "gbc" or "gba" or "ds" or "dsi" or "3ds" or "switch";

    public string? IdOf(Guid game) => Now.Juegos.FirstOrDefault(link => link.Value.Juego == game).Key;

    private string Folder(string id) => Path.Combine(settings.Carpeta, id);

    // Puts the game in the shared folder. Without taking more room in the disk when it can.
    public string Share(GameEntry game, IReadOnlyList<Carrier> carriers, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        if (!Supports(game)) throw new IOException("Con esta consola aún no se puede: su emulador guarda las partidas a su manera.");
        if (!Reachable) throw new IOException("No encuentro la carpeta compartida.");
        var id = Identify(game.FilePath, cancellation);
        var folder = Folder(id);
        var file = Path.GetFullPath(game.FilePath);
        if (ReadGame(id) is null)
        {
            Directory.CreateDirectory(folder);
            var carried = carriers.FirstOrDefault(carrier => Inside(carrier.Root, file) && Inside(carrier.Root, folder));
            if (carried is null)
            {
                var target = Path.Combine(folder, "juego", Path.GetFileName(file));
                if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(file).Length)
                    Bring(file, target, link: carriers.Any(carrier => carrier.Name == "Syncthing" && Inside(carrier.Root, folder)), progress, cancellation);
            }
            Write(Path.Combine(folder, GameFile), JsonSerializer.SerializeToUtf8Bytes(new SharedGame(CurrentFormat, game.PlatformId, Path.GetFileName(file), new FileInfo(file).Length,
                carried is null ? null : Path.GetRelativePath(settings.Carpeta, file), game with { LastPlayed = null, Favorite = false, SetAside = false, SsLink = false }), Json));
        }
        Join(id, game);
        return id;
    }

    // From now on, this game of this computer is that one.
    private void Join(string id, GameEntry game)
    {
        lock (gate)
        {
            var links = settings.Juegos.Where(link => link.Key != id && link.Value.Juego != game.Id).ToDictionary();
            links[id] = settings.Juegos.TryGetValue(id, out var known) && known.Juego == game.Id ? known : new(game.Id, AzaharSaves.Key(game.FilePath), new Dictionary<string, long>(), "", "");
            Save(settings with { Juegos = links, Apartados = settings.Apartados.Where(other => other != id).ToList() });
        }
    }

    // Only in this computer: the other one goes on with it.
    public void Leave(string id)
    {
        lock (gate) Save(settings with { Juegos = settings.Juegos.Where(link => link.Key != id).ToDictionary(), Apartados = settings.Apartados.Append(id).Distinct().ToList() });
    }

    private SharedGame? ReadGame(string id) =>
        Read<SharedGame>(Path.Combine(Folder(id), GameFile)) is { Formato: > 0 and <= CurrentFormat, Archivo.Length: > 0, Entrada: not null } game && OfThese(game.Consola) ? game : null;

    // The games that another computer shares and that are not here yet. False when the game itself is still on its way.
    public sealed record Waiting(string Id, SharedGame Game);

    public IReadOnlyList<Waiting> NotHere()
    {
        if (!Reachable) return [];
        var now = Now;
        return Directory.EnumerateDirectories(now.Carpeta).Select(Path.GetFileName).OfType<string>()
            .Where(id => Identity().IsMatch(id) && !now.Juegos.ContainsKey(id) && !now.Apartados.Contains(id))
            .Select(id => (id, Game: ReadGame(id))).Where(game => game.Game is not null).Select(game => new Waiting(game.id, game.Game!)).ToList();
    }

    // Files that were not the game, so they are not read whole again and again.
    private readonly HashSet<string> refused = [];

    // Finds the game of the other computer: in the library, in the folder that travels, or in the shared one. The entry to put in the library when
    // it was not there. Null while it arrives.
    public GameEntry? Receive(Waiting game, IEnumerable<GameEntry> library, CancellationToken cancellation = default)
    {
        var platform = PlatformCatalog.Get(game.Game.Consola);
        if (library.FirstOrDefault(entry => entry.PlatformId == platform.Id && Is(game, entry.FilePath, cancellation)) is { } mine)
        {
            var theirs = game.Game.Entrada;
            // How it was randomized: a game added by hand did not know.
            mine = mine with { ExportShowdown = mine.ExportShowdown || theirs.ExportShowdown, NuzlockeAssist = mine.NuzlockeAssist || theirs.NuzlockeAssist, NuzlockeDuplicates = mine.NuzlockeDuplicates || theirs.NuzlockeDuplicates,
                SaveReminder = mine.SaveReminder || theirs.SaveReminder, BothBikes = mine.BothBikes || theirs.BothBikes };
            Join(game.Id, mine);
            return mine;
        }
        if (Take(game, platform, cancellation) is not { } here) return null;
        var entry = game.Game.Entrada with { Id = Guid.NewGuid(), PlatformId = platform.Id, FilePath = here, LastPlayed = null, Favorite = false, SetAside = false };
        Join(game.Id, entry);
        return entry;
    }

    private bool Is(Waiting game, string file, CancellationToken cancellation)
    {
        var info = new FileInfo(file);
        var mark = $"{game.Id}|{file}|{info.LastWriteTimeUtc.Ticks}";
        if (!info.Exists || info.Length != game.Game.Tamaño || refused.Contains(mark)) return false;
        if (Identify(file, cancellation) == game.Id) return true;
        refused.Add(mark);
        return false;
    }

    // The file of the game, out of the shared folder unless it travels by itself. Null while it arrives.
    private string? Take(Waiting game, Platform platform, CancellationToken cancellation)
    {
        var fileName = Path.GetFileName(game.Game.Archivo);
        if (!platform.Accepts(fileName)) return null;
        if (game.Game.Relativa is { } relative && Path.GetFullPath(Path.Combine(Now.Carpeta, relative)) is var beside && platform.Accepts(beside) && Is(game, beside, cancellation)) return beside;
        var shared = Path.Combine(Folder(game.Id), "juego", fileName);
        if (!Is(game, shared, cancellation)) return null;
        var here = Path.GetFullPath(Path.Combine(dataRoot, GamesFolder, game.Id[..8], fileName));
        if (!File.Exists(here) || new FileInfo(here).Length != game.Game.Tamaño) Bring(shared, here, link: true, null, cancellation);
        return here;
    }

    // A shared game whose file is no longer where it was: it is taken again, with the save it had. The entry with its new place, or null when it
    // is not missing, its drive is not connected or it cannot be found. The emulator has to be closed.
    public GameEntry? Recover(string id, GameEntry game, string? emulator, CancellationToken cancellation = default)
    {
        if (File.Exists(game.FilePath) || !Reachable || !Directory.Exists(Path.GetPathRoot(game.FilePath)) || !Now.Juegos.TryGetValue(id, out var link) || link.Juego != game.Id || ReadGame(id) is not { } there ||
            there.Consola != game.PlatformId || Take(new(id, there), PlatformCatalog.Get(game.PlatformId), cancellation) is not { } here) return null;
        lock (gate)
        {
            MovedGames.Carry(dataRoot, link.Clave, here, emulator);
            var found = game with { FilePath = here };
            // What was beside the file went with it: the save and the notes that both computers had the last time, if they are still there. A newer one comes as always.
            if (link.Huella.Length > 0 && Others(id).Append(Read<Sent>(Path.Combine(Folder(id), settings.Equipo, SentFile))).OfType<Sent>()
                .FirstOrDefault(sent => sent.Huella == link.Huella && sent.Archivo is { Length: > 0 }) is { } last && Arrived(id, last))
                Unpack(id, last, staging =>
                {
                    if (SaveMark(found, emulator).Length == 0) SafetyCopy.Place(staging, found.PlatformId, found.FilePath, emulator, Store);
                    else SafetyCopy.PlaceMissingNotes(staging, found.FilePath);
                });
            Keep(id, link with { Clave = AzaharSaves.Key(here) });
            return found;
        }
    }

    // ---- The saves ----

    // A link whose file is now another game does not count.
    private Link? LinkOf(string id, GameEntry game)
    {
        if (!File.Exists(game.FilePath)) return null;
        lock (gate)
        {
            if (!settings.Juegos.TryGetValue(id, out var link)) return null;
            var key = AzaharSaves.Key(game.FilePath);
            if (link.Clave == key) return link;
            if (Identify(game.FilePath) != id)
            {
                Save(settings with { Juegos = settings.Juegos.Where(other => other.Key != id).ToDictionary() });
                return null;
            }
            Keep(id, link = link with { Clave = key });
            return link;
        }
    }

    private void Keep(string id, Link link) => Save(settings with { Juegos = new Dictionary<string, Link>(settings.Juegos) { [id] = link } });

    private IReadOnlyList<Sent> Others(string id)
    {
        var folder = Folder(id);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateDirectories(folder).Where(own => Path.GetFileName(own) is var device && device != settings.Equipo && device != "juego")
            .Select(own => Read<Sent>(Path.Combine(own, SentFile)))
            .OfType<Sent>().Where(sent => sent is { Version: not null, Huella.Length: > 0, Archivo.Length: > 0, Equipado: not null, Sesiones: not null } && Device().IsMatch(sent.Equipo)).ToList();
    }

    // Null when the game is not shared.
    public Check? Look(string id, GameEntry game, string? emulator)
    {
        if (!Reachable || LinkOf(id, game) is not { } link) return null;
        var mine = SaveMark(game, emulator);
        var others = Others(id);
        // What this computer has not seen, without what another of them already carries inside.
        var news = others.Where(sent => !Covers(link.Version, sent.Version) && !others.Any(other => other != sent && Covers(other.Version, sent.Version) && !Covers(sent.Version, other.Version)))
            .OrderByDescending(sent => sent.Guardado).ToList();
        var changed = mine != link.Huella;
        var stamp = StampOf(id, game, emulator, mine, others, changed);
        if (news.Count == 0) return new(changed && mine.Length > 0 ? Situation.ToSend : Situation.Same, news, stamp);
        // It follows the save of here when it was made after having it. What was sent from here and nobody has seen goes apart.
        var follows = !changed && news.Any(sent => Covers(sent.Version, link.Version));
        var agreed = news.Select(sent => sent.Huella).Distinct().Count() == 1 && (follows || mine.Length == 0 || mine == news[0].Huella);
        if (!Arrived(id, agreed ? news[0] : news.FirstOrDefault(sent => !Arrived(id, sent)) ?? news[0])) return new(Situation.Arriving, news, stamp);
        return new(agreed ? Situation.ToBring : Situation.Conflict, news, stamp);
    }

    // Only that, for a game that is open: its own watcher sends it. Null without a save.
    public Stamp? StampOf(string id, GameEntry game, string? emulator) =>
        !Reachable || LinkOf(id, game) is not { } link ? null : SaveMark(game, emulator) is var mine ? StampOf(id, game, emulator, mine, Others(id), mine != link.Huella) : null;

    // Whoever sent this same save first is the one who made it: the file of here may only tell when it was brought.
    private Stamp? StampOf(string id, GameEntry game, string? emulator, string mine, IEnumerable<Sent> others, bool changed)
    {
        if (mine.Length == 0) return null;
        if (others.Append(Read<Sent>(Path.Combine(Folder(id), Now.Equipo, SentFile))).OfType<Sent>().Where(sent => sent.Huella == mine && sent.Guardado != default).MinBy(sent => sent.Guardado) is { } origin) return StampOf(origin);
        return PokemonSaves.AnySaveFile(PlatformCatalog.Get(game.PlatformId), game.FilePath, emulator, Store) is { } save && File.Exists(save) ? new(File.GetLastWriteTime(save), changed ? name : null, changed) : null;
    }

    public Stamp StampOf(Sent sent) => new(sent.Guardado, sent.Nombre, sent.Equipo == Now.Equipo);

    private string PackageOf(string id, Sent sent) => Path.Combine(Folder(id), sent.Equipo, Path.GetFileName(sent.Archivo));

    // Whether another computer already has the last save sent from here: then this one can be turned off. Null when there is nothing to
    // wait for (the last one came from there) or nobody to ask.
    public Syncthing.Answer? ReachedBy(string id, IEnumerable<Carrier> carriers)
    {
        if (!Reachable || !Now.Juegos.TryGetValue(id, out var link) || link.Huella.Length == 0) return null;
        var own = Path.Combine(Folder(id), Now.Equipo);
        if (Read<Sent>(Path.Combine(own, SentFile)) is not { Archivo.Length: > 0, Version: not null } sent || sent.Huella != link.Huella) return null;
        // It has played after it, or the save was its own.
        if (Others(id).FirstOrDefault(other => other.Huella == sent.Huella || Covers(other.Version, sent.Version)) is not null) return null;
        // Known once, for good: the other one may be off by now.
        if (link.Entregada is { } handed && handed.Suma == sent.Suma) return new(Syncthing.Reach.Received, handed.Donde);
        if (CarrierOf(carriers) is not { Configuration: { } configuration } carrier || Syncthing.Of(configuration, carrier.Root) is not { } syncthing) return null;
        var root = Real(carrier.Root);
        string There(string file) => Path.Combine(carrier.Root, Path.GetRelativePath(root, Real(Path.Combine(own, file))));
        var answer = syncthing.Look(There(Path.GetFileName(sent.Archivo)), There(SentFile));
        if (answer is { Reach: Syncthing.Reach.Received })
            lock (gate)
                if (settings.Juegos.TryGetValue(id, out var now) && now.Huella == sent.Huella) Keep(id, now with { Entregada = new(sent.Suma, answer.Where) });
        return answer;
    }

    private readonly HashSet<string> verified = [];

    // The note may come before the save it tells about, or the save be half made.
    private bool Arrived(string id, Sent sent)
    {
        var mark = id + sent.Suma;
        lock (verified) if (verified.Contains(mark)) return File.Exists(PackageOf(id, sent));
        try
        {
            using var stream = File.OpenRead(PackageOf(id, sent));
            if (Convert.ToHexString(SHA256.HashData(stream)) != sent.Suma) return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        lock (verified) verified.Add(mark);
        return true;
    }

    // Sends the save of this computer. Not when it is the one already sent, unless the notes beside the game are others and they are asked for.
    public bool Send(string id, GameEntry game, string? emulator, IEnumerable<PlayTime.Session> sessions, bool notesToo = false)
    {
        lock (gate)
        {
            if (!Reachable || LinkOf(id, game) is not { } link) return false;
            var parts = SafetyCopy.PartsOf(game.PlatformId, game.FilePath, emulator, Store).ToList();
            var (print, notes) = (SaveMark(game, emulator), Mark(parts.Where(part => part.Entry.StartsWith("junto/", StringComparison.Ordinal))));
            if (print.Length == 0 || print == link.Huella && (!notesToo || notes == link.Notas)) return false;
            var own = Path.Combine(Folder(id), settings.Equipo);
            Directory.CreateDirectory(own);
            var version = new Dictionary<string, long>(link.Version) { [settings.Equipo] = link.Version.GetValueOrDefault(settings.Equipo) + 1 };
            var package = Path.Combine(own, $"{version[settings.Equipo]:D6}.zip");
            var data = Pack(parts);
            // The game may have written while it was being read: the next look finds it whole.
            if (SaveMark(game, emulator) != print) return false;
            Write(package, data);
            Write(Path.Combine(own, SentFile), JsonSerializer.SerializeToUtf8Bytes(Mine(game, emulator) with { Version = version, Huella = print, Archivo = Path.GetFileName(package), Suma = Convert.ToHexString(SHA256.HashData(data)),
                Sesiones = sessions.Where(session => session.Juego == game.Id).Select(session => new Session(session.Inicio, session.Segundos)).ToList() }, Json));
            Keep(id, link with { Version = version, Huella = print, Notas = notes });
            foreach (var old in Directory.GetFiles(own, "*.zip").OrderDescending().Skip(3)) Discard(old);
            return true;
        }
    }

    // How the run of this computer goes, to compare it with the others.
    public Sent Mine(GameEntry game, string? emulator)
    {
        var save = PokemonSaves.AnySaveFile(PlatformCatalog.Get(game.PlatformId), game.FilePath, emulator, Store);
        AzaharRun? run = null;
        try
        {
            if (save is not null && PokemonGames.Recognize(game.FilePath) is not null) run = AzaharRun.Load(game.FilePath, save);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
        return new(Now.Equipo, name, new Dictionary<string, long>(), "", "", "", save is not null && File.Exists(save) ? File.GetLastWriteTime(save) : default, run?.Badges ?? 0, run?.Seconds ?? 0,
            run?.Team.Where(member => !member.Egg).Select(member => new Member(member.Species, member.Name, member.Level)).ToList() ?? [], []);
    }

    // Puts here the save of another computer. The one that was here is kept. The emulator has to be closed.
    public void Bring(string id, GameEntry game, string? emulator, Check found, Sent chosen)
    {
        lock (gate)
        {
            var link = LinkOf(id, game) ?? throw new IOException("Este juego ya no está compartido.");
            if (!Arrived(id, chosen)) throw new IOException("La partida todavía está llegando.");
            Unpack(id, chosen, staging =>
            {
                var before = KeepBefore(id, game, emulator);
                try
                {
                    SafetyCopy.Place(staging, game.PlatformId, game.FilePath, emulator, Store);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    if (before is not null)
                    {
                        var back = Path.Combine(staging, "antes");
                        ZipFile.ExtractToDirectory(before, back);
                        SafetyCopy.Place(back, game.PlatformId, game.FilePath, emulator, Store);
                    }
                    throw;
                }
            });
            var notes = Mark(SafetyCopy.PartsOf(game.PlatformId, game.FilePath, emulator, Store).Where(part => part.Entry.StartsWith("junto/", StringComparison.Ordinal)));
            // After choosing between two, the choice is one more version, and it has to be sent: the other computer still sees both.
            Keep(id, link with { Version = Join(link.Version, found.News), Huella = found.Situation == Situation.Conflict ? "" : SaveMark(game, emulator), Notas = notes });
        }
    }

    private void Unpack(string id, Sent sent, Action<string> use)
    {
        var staging = Path.Combine(dataRoot, $"Trayendo-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(staging);
            ZipFile.ExtractToDirectory(PackageOf(id, sent), staging);
            if (!Directory.Exists(Path.Combine(staging, "partida"))) throw new InvalidDataException("La partida que ha llegado está vacía.");
            use(staging);
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    // Of two different runs, this one goes on. The next Send tells the other computer.
    public void KeepMine(string id, GameEntry game, Check found)
    {
        lock (gate)
        {
            if (LinkOf(id, game) is not { } link) return;
            foreach (var other in found.News.Where(sent => Arrived(id, sent)))
            {
                var target = Path.Combine(dataRoot, KeptFolder, id[..8], $"{DateTime.Now:yyyyMMdd-HHmmss-fff} de {Safe(other.Nombre)}.zip");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(PackageOf(id, other), target, true);
            }
            Prune(id);
            Keep(id, link with { Version = Join(link.Version, found.News), Huella = "" });
        }
    }

    private string? KeepBefore(string id, GameEntry game, string? emulator)
    {
        var parts = SafetyCopy.PartsOf(game.PlatformId, game.FilePath, emulator, Store).ToList();
        if (parts.All(part => !part.Entry.StartsWith("partida/", StringComparison.Ordinal))) return null;
        var target = Path.Combine(dataRoot, KeptFolder, id[..8], $"{DateTime.Now:yyyyMMdd-HHmmss-fff} de este PC.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, Pack(parts));
        Prune(id);
        return target;
    }

    private void Prune(string id)
    {
        foreach (var old in Directory.GetFiles(Path.Combine(dataRoot, KeptFolder, id[..8]), "*.zip").OrderDescending().Skip(Kept)) Discard(old);
    }

    // ---- Who is playing ----

    // The computer that has the game open now, if it is another one.
    public string? PlayingElsewhere(string id, DateTime now)
    {
        if (!Reachable || !Directory.Exists(Folder(id))) return null;
        foreach (var own in Directory.EnumerateDirectories(Folder(id)).Where(own => Path.GetFileName(own) != Now.Equipo))
        {
            var note = Path.Combine(own, PlayingFile);
            try
            {
                if (File.Exists(note) && File.ReadAllLines(note) is [var who, var when, ..] && DateTime.TryParse(when, null, System.Globalization.DateTimeStyles.RoundtripKind, out var last) &&
                    (now.ToUniversalTime() - last.ToUniversalTime()).Duration() < Silence) return who;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    public void Playing(string id, bool on, DateTime now)
    {
        try
        {
            if (!Reachable) return;
            var note = Path.Combine(Folder(id), Now.Equipo, PlayingFile);
            if (on)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(note)!);
                File.WriteAllLines(note, [name, now.ToUniversalTime().ToString("O")]);
            }
            else File.Delete(note);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Trace.TraceWarning(error.Message); }
    }

    // While the game is open: each save made in it is sent, and at the end what was noted too.
    public async Task WatchAsync(int processId, string id, GameEntry game, string? emulator, Func<IEnumerable<PlayTime.Session>> sessions, IProgress<string> status, CancellationToken cancellation)
    {
        bool told = false, open = false, sentAny = false;
        void TrySend(bool notesToo)
        {
            try
            {
                sentAny |= Send(id, game, emulator, sessions(), notesToo);
                if (sentAny && notesToo && !open) status.Report("Partida enviada. Ya puedes seguir en el otro PC en cuanto le llegue.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                if (!told) status.Report($"No se ha podido enviar la partida al otro PC. {error.Message} Lo intentaré más tarde.");
                told = true;
            }
        }
        try
        {
            using var process = Process.GetProcessById(processId);
            open = true;
            Playing(id, true, DateTime.Now);
            var beat = Stopwatch.StartNew();
            string seen = SaveMark(game, emulator), sent = seen;
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellation).ConfigureAwait(false);
                var now = SaveMark(game, emulator);
                // Once it has stopped changing.
                if (now != sent && now == seen)
                {
                    TrySend(false);
                    sent = now;
                }
                seen = now;
                if (beat.Elapsed < Beat) continue;
                Playing(id, true, DateTime.Now);
                beat.Restart();
            }
            open = false;
            // The other watchers write their last notes.
            await Task.Delay(TimeSpan.FromSeconds(4), cancellation).ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException) { }
        TrySend(true);
        // The app closes before the game: the note expires alone.
        if (!open) Playing(id, false, DateTime.Now);
    }

    // ---- Small parts ----

    // Everything that b counts, a has already seen.
    public static bool Covers(IReadOnlyDictionary<string, long> a, IReadOnlyDictionary<string, long> b) => b.All(count => a.GetValueOrDefault(count.Key) >= count.Value);

    private static Dictionary<string, long> Join(IReadOnlyDictionary<string, long> mine, IEnumerable<Sent> others) =>
        others.SelectMany(sent => sent.Version).Concat(mine).GroupBy(count => count.Key).ToDictionary(count => count.Key, count => count.Max(value => value.Value));

    // Empty when there is no save.
    private string SaveMark(GameEntry game, string? emulator)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return Mark(SafetyCopy.PartsOf(game.PlatformId, game.FilePath, emulator, Store).Where(part => part.Entry.StartsWith("partida/", StringComparison.Ordinal)));
            }
            catch (IOException) when (attempt < 5)
            {
                // The emulator is writing it.
                Thread.Sleep(150);
            }
        }
    }

    private static string Mark(IEnumerable<(string Source, string Entry)> parts)
    {
        using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var any = false;
        foreach (var (source, entry) in parts.OrderBy(part => part.Entry, StringComparer.Ordinal))
        {
            var data = ReadShared(source);
            all.AppendData(Encoding.UTF8.GetBytes($"{entry}|{data.Length}|"));
            all.AppendData(data);
            any = true;
        }
        return any ? Convert.ToHexString(all.GetHashAndReset()) : "";
    }

    private static byte[] Pack(IEnumerable<(string Source, string Entry)> parts)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (source, entry) in parts)
            {
                var data = ReadShared(source);
                using var stream = zip.CreateEntry(entry, CompressionLevel.Optimal).Open();
                stream.Write(data);
            }
        return memory.ToArray();
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // The game by what it holds: its name and its place are others in each computer.
    public static string Identify(string file, CancellationToken cancellation = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        var buffer = new byte[1 << 20];
        for (int read; (read = stream.Read(buffer)) > 0;)
        {
            cancellation.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..32].ToLowerInvariant();
    }

    // Syncthing leaves the files with this name alone, so a half one never travels.
    private static string Temporary(string target) => Path.Combine(Path.GetDirectoryName(target)!, $"~syncthing~diy-{Guid.NewGuid():N}.tmp");

    private static void Write(string target, byte[] data)
    {
        var temporary = Temporary(target);
        try
        {
            File.WriteAllBytes(temporary, data);
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static T? Read<T>(string file) where T : class
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<T>(ReadShared(file), Json) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    // The same file with two names when the disk allows it; otherwise, a copy.
    private static void Bring(string source, string target, bool link, IProgress<double>? progress, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Delete(target);
        if (link && CreateHardLink(target, source, IntPtr.Zero)) return;
        var temporary = Temporary(target);
        try
        {
            using (var from = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan))
            using (var to = new FileStream(temporary, FileMode.CreateNew))
            {
                var buffer = new byte[1 << 20];
                for (int read; (read = from.Read(buffer)) > 0;)
                {
                    cancellation.ThrowIfCancellationRequested();
                    to.Write(buffer, 0, read);
                    progress?.Report((double)from.Position / from.Length);
                }
            }
            File.SetLastWriteTimeUtc(temporary, File.GetLastWriteTimeUtc(source));
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void Discard(string file)
    {
        // One that is being uploaded: the next time.
        try { File.Delete(file); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static bool Inside(string root, string file) => file.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static string Safe(string text) => string.Concat(text.Select(letter => Path.GetInvalidFileNameChars().Contains(letter) ? '-' : letter));

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string target, string source, IntPtr security);

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex Identity();

    [GeneratedRegex("^[0-9a-f]{12}$")]
    private static partial Regex Device();
}
