using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The name shown for a game: the one the player gave it or, failing that, a clean one instead of that of the file.
public static partial class GameTitles
{
    // known: the title of a recognised Pokémon game.
    public static string Of(GameEntry game, string? known, bool variant)
    {
        var stem = Path.GetFileNameWithoutExtension(game.FilePath);
        if (game.CustomName is { } custom && !IsAutomatic(custom, stem)) return custom;
        var made = VariantEnd().IsMatch(stem);
        if (known is not null && variant) return made ? $"{known} · Randomizado" : Clean(stem);
        if (variant && made) return $"{Clean(VariantEnd().Replace(stem, ""))} · Randomizado";
        return known ?? Clean(stem);
    }

    // Taken from the file name, at most without its notes in brackets.
    private static bool IsAutomatic(string name, string stem) => Letters(name) == Letters(stem) || Letters(name) == Letters(Notes().Replace(stem, ""));

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static string Clean(string stem)
    {
        var text = Version().Replace(Notes().Replace(stem, ""), "");
        text = text.Replace("_ ", ": ").Replace('_', ' ');
        // "Ocarina-of-Time": hyphens in place of spaces.
        if (!text.Trim().Contains(' ')) text = text.Replace('-', ' ');
        text = Spaces().Replace(text, " ").Trim();
        return text.Length > 0 ? text : stem;
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Notes();

    [GeneratedRegex(@"[-_ ]v\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@" - Randomizado -?\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex VariantEnd();
}
