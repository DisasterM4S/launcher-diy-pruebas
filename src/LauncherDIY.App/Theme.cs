using System.IO;
using System.Windows;
using System.Windows.Media;

namespace LauncherDIY.App;

// The colours of the app. A theme gives another hue to its night blues, keeping how light each one is, and another
// accent. The games keep their own colours in their pages.
internal static class Theme
{
    // Saturation and Depth multiply those of the night blues; Depth, only in the dark ones.
    public sealed record Choice(string Id, string Name, string Hint, double Hue, double Saturation, double Depth, string Accent);

    public const string OfGame = "juego";

    public static readonly IReadOnlyList<Choice> All =
    [
        new("noche", "Noche", "El de siempre", 237, 1, 1, "#BFEAA9"),
        new(OfGame, "Último juego", "Según lo que juegas", 237, 1, 1, "#BFEAA9"),
        new("negro", "Negro", "Para pantallas OLED", 235, 0.45, 0.40, "#BFEAA9"),
        new("carbon", "Carbón", "Gris neutro", 235, 0.12, 0.95, "#DDE1EA"),
        new("oceano", "Océano", "Azul profundo", 203, 1.45, 1, "#8FD8FF"),
        new("bosque", "Bosque", "Verde oscuro", 152, 1, 0.92, "#A9E8B4"),
        new("granate", "Granate", "Rojo vino", 346, 1.15, 1, "#FFA9B4"),
        new("amatista", "Amatista", "Morado", 282, 1.25, 1.05, "#DDB4FF"),
        new("cafe", "Café", "Marrón cálido", 26, 0.95, 0.95, "#FFCF99"),
    ];

    // Those of the capsules, with the names of their prizes.
    public static readonly IReadOnlyList<Choice> Won =
    [
        new("color-chicle", "Chicle", "Rosa dulce", 318, 1.3, 1.08, "#FFB3E6"),
        new("color-lima", "Lima", "Verde ácido", 90, 1.05, 0.95, "#D3F26B"),
        new("color-arena", "Desierto", "Arena y sol", 42, 1.05, 1, "#FFE08A"),
        new("color-laguna", "Laguna", "Turquesa", 178, 1.35, 0.95, "#7DF5E1"),
        new("color-atardecer", "Atardecer", "Naranja y brasa", 12, 1.4, 1, "#FFB27A"),
        new("color-ciber", "Ciberpunk", "Neón en la noche", 268, 1.9, 0.7, "#5CF5FF"),
        new("color-gameboy", "Consola clásica", "Verde de 1989", 75, 1.2, 0.95, "#C4E04F"),
        new("color-oro", "Oro negro", "Negro y dorado", 40, 0.5, 0.4, "#FFD76A"),
        new("color-cereza", "Cereza", "Rojo de fruta", 352, 1.35, 0.95, "#FFC2CC"),
        new("color-uva", "Uva", "Violeta suave", 262, 1.2, 1.05, "#CDB8FF"),
        new("color-cielo", "Cielo", "Azul de invierno", 212, 1.3, 1.12, "#BFE5FF"),
        new("color-esmeralda", "Esmeralda", "Verde de joya", 162, 1.5, 0.85, "#7DF5B4"),
        new("color-lava", "Lava", "Roca y fuego", 8, 1.5, 0.5, "#FF9A5C"),
        new("color-abismo", "Abismo", "El fondo del mar", 196, 1.8, 0.5, "#5CE9FF"),
        new("color-psiquico", "Psíquico", "Rosa y noche", 304, 1.5, 0.6, "#FF9DEB"),
    ];

    public static Choice Of(string id) => All.Concat(Won).FirstOrDefault(theme => theme.Id == id) ?? All[0];

    private static readonly string[] Tinted = ["CanvasBrush", "SidebarBrush", "SurfaceBrush", "LibrarySurfaceBrush", "CardVeilBrush", "SelectedGameBrush", "HoverBrush", "HoverGameBrush", "SelectedBrush", "LineBrush", "MutedBrush"];
    private static readonly Dictionary<string, Brush> Originals = [];
    private static Choice shown = All[0];

    public static string Chosen { get; private set; } = All[0].Id;

    // The colour of the last game that is on screen, only with that theme.
    public static Color? GameColor { get; private set; }

    // One of the night blues of the app, as the theme wants it.
    public static Color Shade(Color color) => Shade(color, shown);

    public static Color Shade(Color color, Choice theme)
    {
        if (theme.Id == All[0].Id) return color;
        double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
        double most = Math.Max(red, Math.Max(green, blue)), least = Math.Min(red, Math.Min(green, blue));
        double light = (most + least) / 2, range = most - least;
        double strength = range == 0 ? 0 : range / (1 - Math.Abs(2 * light - 1));
        strength = Math.Min(0.6, strength * theme.Saturation);
        if (light < 0.5) light *= theme.Depth;
        return FromHsl(theme.Hue, strength, light, color.A);
    }

    // The theme with the colour of a game: soft for a grey one.
    public static Choice With(Choice theme, Color? game)
    {
        if (theme.Id != OfGame || game is not { } color) return theme;
        double red = color.R / 255.0, green = color.G / 255.0, blue = color.B / 255.0;
        double most = Math.Max(red, Math.Max(green, blue)), range = most - Math.Min(red, Math.Min(green, blue));
        double hue = range == 0 ? 237 : most == red ? 60 * ((green - blue) / range + 6) % 360 : most == green ? 60 * ((blue - red) / range + 2) : 60 * ((red - green) / range + 4);
        return theme with { Hue = hue, Saturation = Math.Clamp(range / Math.Max(most, 0.01) * 2, 0.15, 1.25), Accent = color.ToString() };
    }

    public static string Load(string dataRoot)
    {
        try
        {
            var mark = MarkOf(dataRoot);
            if (File.Exists(mark) && File.ReadAllText(mark).Trim() is var id && Of(id).Id == id) return id;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return All[0].Id;
    }

    public static void Save(string dataRoot, string id)
    {
        Directory.CreateDirectory(dataRoot);
        File.WriteAllText(MarkOf(dataRoot), id);
    }

    // Everything drawn with the brushes of the app changes at once. What was drawn with a mixed colour has to be drawn again.
    public static void Apply(string id, Color? game)
    {
        var resources = Application.Current.Resources;
        foreach (var key in Tinted) Originals.TryAdd(key, (Brush)resources[key]);
        var theme = Of(id);
        (Chosen, GameColor, shown) = (theme.Id, theme.Id == OfGame ? game : null, With(theme, game));
        foreach (var key in Tinted)
        {
            var brush = Originals[key].Clone();
            if (brush is SolidColorBrush solid) solid.Color = Shade(solid.Color);
            else foreach (var stop in ((GradientBrush)brush).GradientStops) stop.Color = Shade(stop.Color);
            brush.Freeze();
            resources[key] = brush;
        }
        var accent = new SolidColorBrush((Color)ColorConverter.ConvertFromString(shown.Accent));
        accent.Freeze();
        resources["MintBrush"] = accent;
    }

    // For the pages of a game, whose own colours were chosen over the night blues.
    public static void KeepNight(ResourceDictionary page)
    {
        foreach (var (key, brush) in Originals) page[key] = brush;
    }

    private static string MarkOf(string dataRoot) => Path.Combine(dataRoot, "Tema.txt");

    private static Color FromHsl(double hue, double strength, double light, byte alpha)
    {
        double range = (1 - Math.Abs(2 * light - 1)) * strength, low = light - range / 2;
        byte Channel(double offset)
        {
            double place = (hue / 60 + offset) % 6;
            return (byte)Math.Round(255 * (low + range * Math.Clamp(Math.Abs(place - 3) - 1, 0, 1)));
        }
        return Color.FromArgb(alpha, Channel(0), Channel(4), Channel(2));
    }
}
