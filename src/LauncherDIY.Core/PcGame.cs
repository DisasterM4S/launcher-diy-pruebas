using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The games of PC made with RPG Maker, like the fan games of Pokémon: how they are called, what they look like and
// where they keep their saves. Any other .exe can also be in the library, but of those nothing else is known.
public static partial class PcGame
{
    public const string PlatformId = "pc";

    // Where a game can have its save folder; the newer ones (NamesSpecies), only in the last. For the checks, other ones.
    public static IReadOnlyList<string> Roots { get; set; } = DefaultRoots();

    private static IReadOnlyList<string> DefaultRoots()
    {
        var saved = SHGetKnownFolderPath(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"), 0, 0, out var text) == 0 ? Marshal.PtrToStringUni(text) : null;
        Marshal.FreeCoTaskMem(text);
        return new[] { saved, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) }
            .OfType<string>().Where(folder => folder.Length > 0).ToList();
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);

    // The program of a game, and not the others that come with it: it has its .ini beside it, and its scripts.
    public static bool Is(string file)
    {
        if (!Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.ChangeExtension(file, ".ini"))) return false;
        var folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        return (File.Exists(Path.Combine(folder, "Data", "Scripts.rxdata")) || File.Exists(Path.Combine(folder, "Game.rgssad"))) && RawTitle(file) is not null;
    }

    // As the game calls itself, which also names its save folder. Null when it is not one of these.
    public static string? RawTitle(string file)
    {
        try
        {
            var ini = Path.ChangeExtension(file, ".ini");
            if (!File.Exists(ini) || new FileInfo(ini).Length > 65536) return null;
            var data = File.ReadAllBytes(ini);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(data); }
            catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(data); }
            return TitleLine().Match(text) is { Success: true } line && line.Groups[1].Value.Trim() is { Length: > 0 } title ? title : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // To be read by people: these games leave the accents out.
    public static string? Title(string file) => RawTitle(file) is { } title
        ? Anil().Replace(Pokemon().Replace(title, match => match.Value[0] + "okémon"), "Añil") : null;

    [GeneratedRegex(@"^\s*Title\s*=(.*)$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex TitleLine();

    [GeneratedRegex(@"\b[Pp]okemon\b")]
    private static partial Regex Pokemon();

    [GeneratedRegex(@"\bAnil\b")]
    private static partial Regex Anil();

    // The folder with its saves, or the one where it would make them. Null when it is not one of these games.
    public static string? SaveFolder(string file)
    {
        if (!Is(file) || RawTitle(file) is not { } title) return null;
        // Depending on its Ruby, the accents count as letters or not.
        var names = new[] { NotAscii().Replace(title, "_"), NotLetter().Replace(title, "_") }.Distinct().ToList();
        // An old version of the same game may have left its own in another place, and this one cannot read them.
        var roots = NamesSpecies(file) ? [Roots[^1]] : Roots;
        var places = roots.SelectMany(root => names.Select(name => Path.Combine(root, name))).Append(Path.GetDirectoryName(Path.GetFullPath(file))!).ToList();
        return places.FirstOrDefault(place => SavesIn(place).Count > 0) ?? places[0];
    }

    // Made with Pokémon Essentials 19 or later: another kind of save, in another folder.
    public static bool NamesSpecies(string file) => File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "Data", "species.dat"));

    [GeneratedRegex(@"[^a-zA-Z0-9_ ]")]
    private static partial Regex NotAscii();

    [GeneratedRegex(@"[^\w ]")]
    private static partial Regex NotLetter();

    // Every save of the game: its slots, and the automatic one of each.
    public static IReadOnlyList<string> SaveFiles(string file) => SaveFolder(file) is { } folder ? SavesIn(folder) : [];

    private static List<string> SavesIn(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.rxdata").Where(IsSave).Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static bool IsSave(string file) => SaveName().IsMatch(Path.GetFileName(file));
    public static bool IsAutomatic(string file) => SaveName().Match(Path.GetFileName(file)) is { Success: true } name && (name.Groups["auto"].Success || name.Groups["own"].Success);
    public static int Slot(string file) => SaveName().Match(Path.GetFileName(file)) is { Success: true } name && int.TryParse(name.Groups["slot"].Value, out var slot) ? slot : 1;

    // As the player sees it in the game.
    public static string SlotName(string file) => SaveName().Match(Path.GetFileName(file)) is { Success: true } name && name.Groups["own"].Success
        ? $"Guardado automático {Slot(file)}" : $"Partida {Slot(file)}" + (IsAutomatic(file) ? " · guardado automático" : "");

    // Its «Continuar» offers the one written last, and the others with the arrows.
    public static bool HasManySlots(string file) => SaveName().Match(Path.GetFileName(file)) is { Success: true } name && (name.Groups["many"].Success || name.Groups["own"].Success);

    // «Game», or the ones of the plugin Multi Save: «Partida 1», «Auto 1».
    [GeneratedRegex(@"^(?:Game(?:_(?<slot>\d{1,4}))?(?<auto>_autosave)?|(?<many>Partida) (?<slot>\d{1,4})|(?<own>Auto) (?<slot>\d{1,4}))\.rxdata$", RegexOptions.IgnoreCase)]
    private static partial Regex SaveName();

    // The games that can randomize themselves, and how it is done in each: in a line, and with its details.
    public static (string Short, string Long)? RandomMode(string file) => !Is(file) ? null : (RawTitle(file), NamesSpecies(file)) switch
    {
        // It offers it once the game leaves this file, after its credits.
        ("Pokemon Z", false) when File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "Data", "amadeus.dat")) =>
            ("Modo Random desbloqueado: di que sí cuando te lo pregunte al empezar una partida nueva.",
             "Cambia los Pokémon salvajes, los entrenadores, los objetos y los movimientos. También te preguntará si lo quieres progresivo, que es lo recomendado."),
        ("Pokemon Z", false) =>
            ("Tiene Modo Random, pero antes hay que pasarse el juego una vez.",
             "Cuando salgan los créditos se desbloquea, y el juego te preguntará si lo quieres al empezar una partida nueva. Si cambias el juego de carpeta, llévate la carpeta entera: lo desbloqueado se guarda en ella."),
        ("Pokemon Anil", true) =>
            ("Tiene Modo Random: al empezar una partida nueva, usa tu PC dentro del juego y elígelo.",
             "En el mismo menú están el Nuzlocke y otros modos, y se pueden juntar varios. El Random puede ser completo o semi, y una vez puesto no se puede quitar de esa partida."),
        _ => null,
    };

    // The picture of a species in the game itself: it can have some that no other game has. Two drawings side by side.
    public static string? Icon(string file, int species, int form = 0) => Icon(file, Path.Combine("Graphics", "Icons"), $"icon{species:000}", form);

    // The newer games call each species by its name.
    public static string? Icon(string file, string species, int form = 0) =>
        species.Length > 0 && species.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '_') ? Icon(file, Path.Combine("Graphics", "Pokemon", "Icons"), species, form) : null;

    private static string? Icon(string file, string folder, string name, int form) =>
        new[] { form > 0 ? $"{name}_{form}.png" : null, $"{name}.png" }.OfType<string>()
            .Select(picture => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, folder, picture)).FirstOrDefault(File.Exists);

    // The pictures of its title screen: the name of the game, and what is behind it.
    public static (string? Logo, string? Back) Art(string file)
    {
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "Graphics", "Titles");
        string? First(params string[] names) => names.Select(name => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
        return (First("pokelogo.png", "logo.png", "logo1.png"), First("armaTitulo.png", "title.png", "title.jpg", "splash.png"));
    }

    // Open now. It would write over a save that is put back; another copy of the same game has the same saves.
    public static bool IsOpen(string file) => RawTitle(file) is var title && Running(Path.GetFileNameWithoutExtension(file),
        open => open.Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase) || title is not null && RawTitle(open) == title);

    public static bool AnyOpen() => Running("Game", Is);

    private static bool Running(string name, Func<string, bool> wanted)
    {
        var any = false;
        foreach (var process in Process.GetProcessesByName(name))
            using (process)
            {
                try { any |= process.MainModule?.FileName is { } open && wanted(open); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            }
        return any;
    }
}
