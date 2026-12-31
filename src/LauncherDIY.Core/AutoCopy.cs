using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The safety copy that is made alone every week, in the folder that the player chose.
public static partial class AutoCopy
{
    public sealed record Settings(bool Activa, string Carpeta, DateTime? Ultima = null);

    // Of this computer: it does not travel inside the copies.
    public const string FileName = "Copia automática.json";
    public const int Kept = 4;
    public static readonly TimeSpan Every = TimeSpan.FromDays(7);
    private const string Prefix = "Launcher DIY - copia automática ";

    public static Settings Load(string dataRoot)
    {
        try
        {
            var path = Path.Combine(dataRoot, FileName);
            if (File.Exists(path) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) is { Carpeta: not null } settings) return settings;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new(false, "");
    }

    public static void Save(string dataRoot, Settings settings)
    {
        Directory.CreateDirectory(dataRoot);
        File.WriteAllText(Path.Combine(dataRoot, FileName), JsonSerializer.Serialize(settings));
    }

    // A date in the future comes from a clock that was wrong.
    public static bool Due(Settings settings, DateTime now) =>
        settings is { Activa: true, Carpeta.Length: > 0 } && (settings.Ultima is not { } last || last > now || now - last >= Every);

    // Inside the data of the app, each copy would carry the ones before.
    public static bool Allowed(string dataRoot, string folder)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot)) + Path.DirectorySeparatorChar;
        return !(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    // The file made. The folder is never created: if it is missing, its drive is not here.
    public static string Make(string dataRoot, Settings settings, LibraryState state, Func<string, string?> emulatorOf, string appVersion, DateTime now, CancellationToken cancellation = default)
    {
        if (!Directory.Exists(settings.Carpeta)) throw new DirectoryNotFoundException($"No encuentro la carpeta {settings.Carpeta}.");
        // Left by a copy that was cut short.
        foreach (var half in Own(settings.Carpeta, ".zip.tmp")) File.Delete(half);
        var target = Path.Combine(settings.Carpeta, $"{Prefix}{now:yyyy-MM-dd}.zip");
        SafetyCopy.Create(target, dataRoot, state, emulatorOf, appVersion, null, cancellation);
        Save(dataRoot, Load(dataRoot) with { Ultima = now });
        foreach (var old in Own(settings.Carpeta, ".zip").Skip(Kept))
        {
            // One that is being uploaded, for example: next time.
            try { File.Delete(old); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return target;
    }

    // Only the files that this class makes, also with the name the app had before. The latest first.
    private static List<string> Own(string folder, string ending) =>
        Directory.GetFiles(folder, "* - copia automática *").Where(file => OwnName().IsMatch(Path.GetFileName(file)) && file.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(file => OwnName().Match(Path.GetFileName(file)).Groups[1].Value, StringComparer.Ordinal).ToList();

    [GeneratedRegex(@"^(?:Launcher|Emulador) DIY - copia automática (\d{4}-\d{2}-\d{2})\.zip(\.tmp)?$")]
    private static partial Regex OwnName();
}
