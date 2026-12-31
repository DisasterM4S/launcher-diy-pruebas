using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

public static class GameCovers
{
    private static readonly Dictionary<string, string> Repositories = new(StringComparer.Ordinal)
    {
        ["gb"] = "Nintendo_-_Game_Boy",
        ["gbc"] = "Nintendo_-_Game_Boy_Color",
        ["gba"] = "Nintendo_-_Game_Boy_Advance",
        ["ds"] = "Nintendo_-_Nintendo_DS",
        ["wii"] = "Nintendo_-_Wii",
        ["dsi"] = "Nintendo_-_Nintendo_DSi",
        ["3ds"] = "Nintendo_-_Nintendo_3DS",
        ["wii-u"] = "Nintendo_-_Wii_U",
    };

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg"];
    private static readonly Regex RevisionTag = new(@" +\(Rev [0-9A-Za-z.]+\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const string ArtRoot = "https://raw.githubusercontent.com/libretro-thumbnails/";
    private const string ReplacedCharacters = "&*/:\\\u0060<>?|";

    public static string SavedPath(string directory, GameEntry game) => Path.Combine(directory, $"{game.Id:N}.png");

    public static IEnumerable<string> LocalPaths(string directory, GameEntry game)
    {
        var saved = SavedPath(directory, game);
        if (File.Exists(saved))
            yield return saved;

        foreach (var extension in ImageExtensions)
        {
            var sibling = Path.ChangeExtension(game.FilePath, extension);
            if (File.Exists(sibling))
                yield return sibling;
        }
    }

    public static bool HasCatalog(string platformId) =>
        Repositories.ContainsKey(platformId) || LaunchBoxCovers.HasPlatform(platformId);

    public static IReadOnlyList<Uri> CatalogUris(GameEntry game)
    {
        if (!Repositories.TryGetValue(game.PlatformId, out var repository))
            return [];

        var stem = Path.GetFileNameWithoutExtension(game.FilePath);
        if (string.IsNullOrWhiteSpace(stem))
            return [];

        var extension = Path.GetExtension(game.FilePath);
        string[] repositories = game.PlatformId switch
        {
            "dsi" when extension.Equals(".nds", StringComparison.OrdinalIgnoreCase) => [Repositories["ds"], repository],
            "gbc" when extension.Equals(".gb", StringComparison.OrdinalIgnoreCase) => [repository, Repositories["gb"]],
            _ => [repository],
        };
        var title = new string(stem.Select(character => ReplacedCharacters.Contains(character) ? '_' : character).ToArray());
        var withoutRevision = RevisionTag.Replace(title, "");
        var names = new[] { title, WithoutAccents(title), withoutRevision, WithoutAccents(withoutRevision) }
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal);
        return repositories.SelectMany(repo => names.Select(name =>
            new Uri(ArtRoot + repo + "/master/Named_Boxarts/" + Uri.EscapeDataString(name + ".png")))).ToArray();
    }

    internal static string WithoutAccents(string name) => new string(name.Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
        .ToArray()).Normalize();
}
