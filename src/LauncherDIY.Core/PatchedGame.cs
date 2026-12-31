using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The note next to a game made here with a patch: its header still says that it is the original, and it is not.
// Same: inside it is still that game (a translation, other Pokémon or teams), so its save and its data can be read like those of the original.
public sealed partial record PatchedGame(string Patch, string Original, bool Same)
{
    internal const string NoteName = "Parche.txt";
    private const string PatchLine = "Parche: ", OriginalLine = "Juego original: ", InsideLine = "Por dentro: ", SameInside = "el mismo juego", OtherInside = "otro juego";

    public static string NotePath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(romPath))!, $"{Path.GetFileNameWithoutExtension(romPath)} - {NoteName}");

    // Null: not a game with a patch, or not made here.
    public static PatchedGame? Of(string romPath)
    {
        if (!File.Exists(romPath) || NotePath(romPath) is var note && !File.Exists(note)) return null;
        try
        {
            var lines = File.ReadAllLines(note);
            string Value(string label) => lines.FirstOrDefault(line => line.StartsWith(label, StringComparison.OrdinalIgnoreCase))?[label.Length..].Trim() ?? "";
            return new(Value(PatchLine), Value(OriginalLine), Value(InsideLine).Equals(SameInside, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new("", "", false);
        }
    }

    public void Write(string romPath) => File.WriteAllText(NotePath(romPath),
        $"""
        {PatchLine}{Patch}
        {OriginalLine}{Original}
        {InsideLine}{(Same ? SameInside : OtherInside)}

        Launcher DIY hizo este juego con un parche de fans. Este archivo le dice que no es el original: si mueves el juego o le cambias el nombre, haz lo mismo con él.
        """, Encoding.UTF8);

    // The patched game and its note. If something fails, neither of them stays.
    public static void Make(RomPatch patch, string romPath, string destination, bool same, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        if (File.Exists(destination)) throw new IOException("Ya hay un archivo con ese nombre.");
        // The note first: without it, the new game would pass for the original.
        new PatchedGame(Path.GetFileName(patch.FilePath), Path.GetFileName(romPath), same).Write(destination);
        try
        {
            patch.Apply(romPath, destination, progress, cancellation);
        }
        catch
        {
            File.Delete(NotePath(destination));
            throw;
        }
    }

    // With a game that is not a known Pokémon there is nothing to read.
    public static bool CanBeSame(string romPath) => PokemonGames.ByHeader(romPath) is not null;

    // Whether it seems that inside it is still the same game. The hacks for DS and 3DS change its data and not how it works;
    // the ones that make the game bigger, or change much of it, are other games built over it.
    public static bool SeemsSame(RomPatch patch, string romPath)
    {
        if (!CanBeSame(romPath) || Of(romPath) is { Same: false }) return false;
        var size = new FileInfo(romPath).Length;
        return Path.GetExtension(romPath).ToLowerInvariant() is not (".gb" or ".gbc" or ".gba") ||
            (patch.TargetSize ?? size) <= size && new FileInfo(patch.FilePath).Length < size / 5;
    }

    // The name for the game, from that of the file of the patch or, when it says nothing, from that of the archive it came in.
    public static string? NameFrom(params IEnumerable<string?> files) => files.OfType<string>().Select(Clean).FirstOrDefault(name => name.Length > 0);

    private static string Clean(string file)
    {
        var text = Path.GetFileNameWithoutExtension(file);
        // "Emerald Kaizo.gba.ips": the ending of the game too.
        if (PlatformCatalog.All.Any(platform => platform.Accepts(text))) text = Path.GetFileNameWithoutExtension(text);
        text = Brackets().Replace(text, " ");
        text = Version().Replace(text.Replace('_', ' ').Replace('+', ' '), " ");
        if (!text.Trim().Contains(' ')) text = Version().Replace(Joined().Replace(text.Replace('-', ' ').Replace('.', ' '), " "), " ");
        var words = Noise().Replace(text, " ").Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0 && !words[^1].Any(char.IsLetterOrDigit)) words.RemoveAt(words.Count - 1);
        while (words.Count > 0 && !words[0].Any(char.IsLetterOrDigit)) words.RemoveAt(0);
        // Without a name of its own: "Pokemon", "1.3"…
        if (!words.Any(word => word.Any(char.IsLetter) && !IsPokemon(word))) return "";
        var culture = CultureInfo.GetCultureInfo("es-ES");
        var small = words.All(word => word == word.ToLower(culture));
        return string.Join(' ', words.Select(word => IsPokemon(word) ? "Pokémon" : small ? char.ToUpper(word[0], culture) + word[1..] : word));
    }

    private static bool IsPokemon(string word) => word.Equals("pokemon", StringComparison.OrdinalIgnoreCase) || word.Equals("pokémon", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"[\(\[\{][^\)\]\}]*[\)\]\}]")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"(?<![\p{L}\d])(v(er(sion)?)?\.?\s?\d+([.\-]\d+)*[a-z]?|\d+(\.\d+)+[a-z]?)(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    // "QoL" is one word: that is how the more comfortable versions are called.
    [GeneratedRegex(@"(?<=\p{Ll})(?<!Qo)(?=\p{Lu})|(?<=\p{L}{4})(?=\d)")]
    private static partial Regex Joined();

    [GeneratedRegex(@"(?<![\p{L}\d])(patch|patched|parche|parcheado|rom|romhack|hack|usa|eur|us|eu|update|actualizacion|actualización|download|descarga|xdelta|xdelta3|vcdiff|ups|ips|bps|nds|gba|gbc|3ds)(?![\p{L}\d])", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();
}
