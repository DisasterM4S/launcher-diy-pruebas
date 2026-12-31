using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

public static class LaunchBoxCovers
{
    private static readonly Uri Catalog = new("https://gamesdb.launchbox-app.com");
    private static readonly TimeSpan ParseTimeout = TimeSpan.FromSeconds(1);
    private const RegexOptions HtmlOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline;
    private static readonly Dictionary<string, string> Platforms = new(StringComparer.Ordinal)
    {
        ["gb"] = "Nintendo Game Boy",
        ["gbc"] = "Nintendo Game Boy Color",
        ["gba"] = "Nintendo Game Boy Advance",
        ["ds"] = "Nintendo DS",
        ["wii"] = "Nintendo Wii",
        ["dsi"] = "Nintendo DS",
        ["3ds"] = "Nintendo 3DS",
        ["wii-u"] = "Nintendo Wii U",
        ["switch"] = "Nintendo Switch",
        ["switch-2"] = "Nintendo Switch 2",
    };

    private static readonly Regex ReleaseTag = new(
        @"\s+\((?<tag>[^()]+)\)$", RegexOptions.CultureInvariant);
    private static readonly Regex TechnicalTag = new(
        @"\A(?:rev\.?\s+[\w.]+|v(?:er(?:sion)?\.?\s*)?[0-9][\w.]*|NDSi Enhanced|NDSiWare|(?:NTR|TWL)-[A-Z0-9]{4}|[A-Z]{2}(?:,[A-Z]{2})+|Virtual Console|Digital|Retail)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SwitchPackageTag = new(
        @"(?:\s*\[(?:[0-9a-f]{16}|v[0-9]+(?:\.[0-9]+)*)\]|[-_ ]v[0-9]+(?:\.[0-9]+)*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CartridgeTag = new(
        @"\A(?:NTR|TWL)-[A-Z0-9]{3}(?<region>[A-Z])\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ResultCard = new(
        """<a\b[^>]*\bhref="/games/details/(?<entry>[0-9]+-[a-z0-9-]+)"[^>]*>(?<card>.*?)</a\s*>""",
        HtmlOptions, ParseTimeout);
    private static readonly Regex CardTitle = new(
        """<div\b[^>]*\bclass="cardTitle"[^>]*>\s*<h3\b[^>]*>(?<title>[^<]+)</h3>\s*<p\b[^>]*>(?<platform>[^<]+)</p>""",
        HtmlOptions, ParseTimeout);
    private static readonly Regex ImageAnchor = new(
        """<a\b(?:[^"'<>]|"[^"]*"|'[^']*')*>""", HtmlOptions, ParseTimeout);
    private static readonly Regex FrontTitle = new(
        """\sdata-title="[^"]* - Box - Front Image(?: \((?<region>[^"]+)\))?["]""",
        HtmlOptions, ParseTimeout);
    private static readonly Regex CoverLink = new(
        """\shref="(?<url>https://images\.launchbox-app\.com/[a-z0-9_-]+\.(?:png|jpe?g))["]""",
        HtmlOptions, ParseTimeout);

    public static bool HasPlatform(string platformId) => Platforms.ContainsKey(platformId);

    public static Uri? SearchUri(GameEntry game)
    {
        var (title, _) = SearchIdentity(game);
        if (!HasPlatform(game.PlatformId) || title.Length is < 2 or > 180)
            return null;

        var escaped = Uri.EscapeDataString(title);
        var route = Uri.EscapeDataString(title.ToLowerInvariant());
        return new Uri(Catalog, $"/games/results/{route}?searchText={escaped}");
    }

    public static Uri? ImagesUri(GameEntry game, string resultsHtml)
    {
        if (!Platforms.TryGetValue(game.PlatformId, out var platform))
            return null;

        var (title, _) = SearchIdentity(game);
        var allowSwitchFallback = game.PlatformId == "switch-2" &&
            Path.GetExtension(game.FilePath).ToLowerInvariant() is ".nsp" or ".xci";
        var native = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var compatible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match result in ResultCard.Matches(resultsHtml))
        {
            var card = CardTitle.Match(result.Groups["card"].Value);
            if (!card.Success ||
                !NormalizeTitle(WebUtility.HtmlDecode(card.Groups["title"].Value)).Equals(title, StringComparison.OrdinalIgnoreCase))
                continue;

            var entryPlatform = WebUtility.HtmlDecode(card.Groups["platform"].Value).Trim();
            var entry = result.Groups["entry"].Value;
            if (entryPlatform.Equals(platform, StringComparison.OrdinalIgnoreCase))
                native.Add(entry);
            else if (allowSwitchFallback && entryPlatform.Equals(Platforms["switch"], StringComparison.OrdinalIgnoreCase))
                compatible.Add(entry);
        }

        var matches = native.Count > 0 ? native : compatible;
        return matches.Count == 1 ? new Uri(Catalog, "/games/images/" + matches.Single()) : null;
    }

    public static IReadOnlyList<Uri> FrontCoverUris(GameEntry game, string imagesHtml)
    {
        var (_, preferredRegions) = SearchIdentity(game);
        var covers = new List<(Uri Uri, int Rank)>();
        foreach (Match anchor in ImageAnchor.Matches(imagesHtml))
        {
            var imageType = FrontTitle.Match(anchor.Value);
            if (!imageType.Success)
                continue;

            var link = CoverLink.Match(anchor.Value);
            if (!link.Success)
                continue;

            var region = WebUtility.HtmlDecode(imageType.Groups["region"].Value);
            var rank = preferredRegions.FindIndex(preferred => preferred.Equals(region, StringComparison.OrdinalIgnoreCase));
            if (rank < 0)
                rank = region.Length == 0 || region.Equals("World", StringComparison.OrdinalIgnoreCase)
                    ? preferredRegions.Count
                    : preferredRegions.Count + 1;

            covers.Add((new Uri(link.Groups["url"].Value), rank));
        }

        return covers.OrderBy(cover => cover.Rank).Select(cover => cover.Uri).Distinct().ToArray();
    }

    private static (string Title, List<string> Regions) SearchIdentity(GameEntry game)
    {
        var title = Path.GetFileNameWithoutExtension(game.FilePath).Trim();
        List<string> regions = [];
        var isSwitch = game.PlatformId is "switch" or "switch-2";
        while (title.Length > 0)
        {
            if (isSwitch && SwitchPackageTag.Match(title) is { Success: true } packageTag)
            {
                title = title[..packageTag.Index].TrimEnd();
                continue;
            }

            var match = ReleaseTag.Match(title);
            if (!match.Success)
                break;

            var tag = match.Groups["tag"].Value;
            var cartridge = CartridgeTag.Match(tag);
            var tagRegions = cartridge.Success
                ? CartridgeRegions(cartridge.Groups["region"].Value.ToUpperInvariant())
                : tag.Split(',').SelectMany(part => NamedRegions(part.Trim())).ToArray();
            if (tagRegions.Length == 0 && !TechnicalTag.IsMatch(tag))
                break;

            regions.InsertRange(0, tagRegions.Where(region => !regions.Contains(region)));
            title = title[..match.Index].TrimEnd();
        }

        var normalized = NormalizeTitle(title);
        if (isSwitch && normalized.Equals("Ocarina of Time", StringComparison.OrdinalIgnoreCase))
            normalized = "The Legend of Zelda Ocarina of Time";

        return (normalized, regions);
    }

    private static string[] CartridgeRegions(string code) => code switch
    {
        "E" => ["North America"],
        "J" => ["Japan"],
        "K" => ["Korea"],
        "P" or "X" or "Y" or "Z" => ["Europe"],
        "F" => ["France", "Europe"],
        "D" => ["Germany", "Europe"],
        "I" => ["Italy", "Europe"],
        "S" => ["Spain", "Europe"],
        "U" => ["Australia"],
        _ => [],
    };

    private static string[] NamedRegions(string region) => region.ToLowerInvariant() switch
    {
        "u" or "usa" or "us" or "north america" => ["North America"],
        "e" or "europe" or "pal" => ["Europe"],
        "j" or "japan" => ["Japan"],
        "k" or "korea" => ["Korea"],
        "australia" => ["Australia"],
        "china" => ["China"],
        "world" => ["World"],
        "asia" => ["Asia"],
        "brazil" => ["Brazil"],
        "canada" => ["Canada", "North America"],
        "france" => ["France", "Europe"],
        "germany" => ["Germany", "Europe"],
        "italy" => ["Italy", "Europe"],
        "spain" => ["Spain", "Europe"],
        "uk" or "united kingdom" => ["United Kingdom", "Europe"],
        "netherlands" => ["Netherlands", "Europe"],
        _ => [],
    };

    private static string NormalizeTitle(string title)
    {
        var normalized = new StringBuilder(title.Length);
        foreach (var character in title.Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark ||
                character is '\'' or '’' or '™' or '®' or '©')
                continue;

            if (char.IsLetterOrDigit(character) || character == '&')
                normalized.Append(character);
            else if (normalized.Length > 0 && normalized[^1] != ' ')
                normalized.Append(' ');
        }

        return normalized.ToString().TrimEnd();
    }
}
