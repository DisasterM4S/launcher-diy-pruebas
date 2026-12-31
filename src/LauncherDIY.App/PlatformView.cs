using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

internal sealed class PlatformView
{
    public PlatformView(Platform platform)
    {
        Platform = platform;
        // Before anything is mixed with it.
        var night = Theme.Shade(Color.FromRgb(23, 25, 45));
        var color = (Color)ColorConverter.ConvertFromString(platform.Accent);
        Accent = new SolidColorBrush(color);
        Accent.Freeze();
        TileBrush = BrushWithTint(62);
        CaptionColor = TintedRow(0.05, 255);
        HeaderBrush = Gradient(TintedRow(0.31, 255), (0.48, TintedRow(0.42, 255)),
            (1, TintedRow(0.48, 255)));
        HeaderBorder = BrushWithTint(125);
        HeaderButton = new SolidColorBrush(TintedRow(0.24, 255));
        // Night blue with a hint of the console, whose colour stays for the header, the selection and the buttons.
        WorkspaceBrush = Gradient(TintedRow(0.03, 255), (0.40, TintedRow(0.06, 255)),
            (0.78, TintedRow(0.10, 255)), (1, TintedRow(0.08, 255)));
        SidebarBackground = Gradient(TintedRow(0.005, 255), (1, TintedRow(0.036, 255)));
        NavigationSelection = Gradient(Tint(78), (1, Tint(38)));

        Color Tint(byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
        Brush BrushWithTint(byte alpha) => new SolidColorBrush(Tint(alpha));
        Color TintedRow(double amount, byte alpha) => Color.FromArgb(alpha,
            Mix(night.R, color.R, amount), Mix(night.G, color.G, amount), Mix(night.B, color.B, amount));

        static byte Mix(byte surface, byte accent, double amount) => (byte)Math.Round(surface + (accent - surface) * amount);
        Icon = ConsoleShapes.Of(platform.Id);
    }

    private static LinearGradientBrush Gradient(Color start, params (double Offset, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        brush.GradientStops.Add(new GradientStop(start, 0));
        foreach (var (offset, color) in stops)
            brush.GradientStops.Add(new GradientStop(color, offset));
        brush.Freeze();
        return brush;
    }

    public Platform Platform { get; }
    public string Name => Platform.Name;
    public string AccessibleName => Platform.IsExperimental ? Name + ", experimental" : Name;
    public string Subtitle => Platform.IsExperimental ? "Experimental" : Platform.MakerYear;
    public Brush Accent { get; }
    public Brush TileBrush { get; }
    public Color CaptionColor { get; }
    public Brush HeaderBrush { get; }
    public Brush HeaderButton { get; }
    public Brush HeaderBorder { get; }
    public Brush WorkspaceBrush { get; }
    public Brush SidebarBackground { get; }

    // Pokémon that marked the generation of the console, drawn as its games draw them: the main one and three for the sidebar.
    private readonly BitmapImage?[] stickers = new BitmapImage?[4];
    public BitmapImage Sticker => Load(0);
    public BitmapImage FirstSticker => Load(1);
    public BitmapImage SecondSticker => Load(2);
    public BitmapImage ThirdSticker => Load(3);

    // Pixels look wrong when tilted.
    public bool PixelStickers => Platform.Id is "gb" or "gbc" or "gba" or "ds" or "dsi";

    private BitmapImage Load(int number)
    {
        if (stickers[number] is { } loaded) return loaded;
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Pegatinas/{Platform.Id}-{number}.png");
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return stickers[number] = image;
    }

    // For a game without cover or legend.
    public ImageSource Drawing()
    {
        var drawing = new DrawingImage(new GeometryDrawing(Accent, null, Icon));
        drawing.Freeze();
        return drawing;
    }

    public Brush NavigationSelection { get; }
    public Geometry Icon { get; }
}
