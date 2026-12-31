using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What the player wears of the capsules: the backdrop, the frame of the covers, the Pokémon of the sidebar and the start of the games.
internal static class Worn
{
    private static IReadOnlyDictionary<AspectKind, string> now = new Dictionary<AspectKind, string>();

    private static IReadOnlyDictionary<Guid, IReadOnlyDictionary<AspectKind, string>> own = new Dictionary<Guid, IReadOnlyDictionary<AspectKind, string>>();

    public static event Action? Changed;

    public static string? Of(AspectKind kind) => now.GetValueOrDefault(kind);

    // On one game, that may have its own or none at all.
    public static string? Of(AspectKind kind, Guid game) => own.GetValueOrDefault(game)?.GetValueOrDefault(kind) is { } id ? id == CardAlbum.None ? null : id : Of(kind);

    public static void Set(CardAlbum.State next)
    {
        static bool Same(IReadOnlyDictionary<AspectKind, string> one, IReadOnlyDictionary<AspectKind, string>? other) => other is not null && one.Count == other.Count && one.All(pair => other.GetValueOrDefault(pair.Key) == pair.Value);
        if (Same(next.Puestos, now) && next.PorJuego.Count == own.Count && next.PorJuego.All(game => Same(game.Value, own.GetValueOrDefault(game.Key)))) return;
        (now, own) = (next.Puestos, next.PorJuego);
        Changed?.Invoke();
    }

    // From the top of the sidebar to the bottom.
    public static IReadOnlyList<int> Trio(string id) => id switch
    {
        "trio-kanto" => [1, 4, 7], "trio-johto" => [152, 155, 158], "trio-hoenn" => [252, 255, 258], "trio-sinnoh" => [387, 390, 393], "trio-teselia" => [495, 498, 501],
        "trio-kalos" => [650, 653, 656], "trio-alola" => [722, 725, 728], "trio-galar" => [810, 813, 816], "trio-paldea" => [906, 909, 912], "trio-eevee" => [196, 197, 133],
        "trio-fantasmas" => [92, 778, 94], "trio-dragones" => [373, 445, 149], "trio-aves" => [144, 145, 146], "trio-perros" => [243, 244, 245],
        "trio-ratones" => [25, 702, 877], "trio-gatos" => [52, 677, 300], "trio-perritos" => [58, 744, 835], "trio-dulces" => [868, 684, 582], "trio-fosiles" => [138, 408, 140], "trio-lagos" => [480, 481, 482], "trio-clima" => [382, 383, 384],
        "trio-creacion" => [483, 484, 487], "trio-geneticos" => [150, 151, 649], _ => [251, 385, 151],
    };

    private static readonly Dictionary<int, BitmapImage> Shiny = [];

    public static BitmapImage ShinySprite(int species)
    {
        if (Shiny.TryGetValue(species, out var known)) return known;
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Sprites/Variocolor/{species}.png");
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return Shiny[species] = image;
    }
}
