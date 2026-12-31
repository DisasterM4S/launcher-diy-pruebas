using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The colours and Pokémon of the game being randomized.
public partial class PokemonRandomizerPage
{
    private BitmapSource? legendFrame;

    // Encuentros, Pokémon and Dificultad show a Pokémon of the game (front sprites of the app, or the cover legend for 0);
    // the other categories, an item.
    private void ShowCategorySprites(GameLook? look)
    {
        for (var i = 0; i < Categories.Length; i++)
        {
            ImageSource? sprite = null;
            var item = i switch { 2 => $"mt-{look?.Disc}", 3 => "restos", 5 => "master-ball", 6 => "huevo", _ => null };
            var pokemon = i switch { 0 => 0, 1 => 1, 4 => 2, _ => -1 };
            if (look is not null && item is not null)
            {
                var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/Objetos/{item}.png"));
                image.Freeze();
                sprite = image;
            }
            else if (look is not null && pokemon >= 0 && pokemon < look.Icons.Length)
            {
                var species = look.Icons[pokemon];
                if (species == 0 && legendFrame is not null)
                {
                    sprite = FitIcon(legendFrame);
                }
                else
                {
                    var image = new BitmapImage(new Uri($"pack://application:,,,/Assets/Sprites/{species}.png"));
                    image.Freeze();
                    // Big Pokémon (the legends of Dificultad) would stick out of the badge.
                    var body = OpaqueBounds(image);
                    sprite = Math.Max(body.Width, body.Height) * 96.0 / image.PixelWidth > IconSize
                        ? FitIcon(new CroppedBitmap(image, body)) : image;
                }
            }
            Categories[i].Sprite = sprite;
        }
    }

    // Category icons are 96 x 96 canvases that overflow the badge; what is drawn has to stay within this size to fit it.
    private const double IconSize = 56;

    // Centres an image cropped tight in a 96 x 96 canvas like the app's sprites, at the size of the badge.
    private static DrawingImage FitIcon(BitmapSource image)
    {
        var scale = IconSize / Math.Max(image.PixelWidth, image.PixelHeight);
        var w = image.PixelWidth * scale; var h = image.PixelHeight * scale;
        var canvas = new DrawingGroup();
        canvas.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 96, 96))));
        canvas.Children.Add(new ImageDrawing(image, new Rect((96 - w) / 2, (96 - h) / 2, w, h)));
        var drawing = new DrawingImage(canvas);
        drawing.Freeze();
        return drawing;
    }

    private static Int32Rect OpaqueBounds(BitmapSource image)
    {
        var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight;
        var pixels = new byte[width * height * 4];
        source.CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] != 0)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                }
        return right < 0 ? new Int32Rect(0, 0, width, height) : new Int32Rect(left, top, right - left + 1, bottom - top + 1);
    }

    // Colours of the game: accent for switches, buttons and marks, and a header and backdrop tinted with it.
    private void ApplyLook(GameLook look)
    {
        Accent = look.Accent;
        var accent = (Color)ColorConverter.ConvertFromString(look.Accent);
        Color Mix(Color a, Color b, double t, byte alpha = 0xFF) => Color.FromArgb(alpha,
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        var black = Color.FromRgb(0x17, 0x1B, 0x23);
        var hover = Mix(accent, Colors.White, 0.25);
        var pressed = Mix(accent, black, 0.15);
        void Set(string key, Color color) => Resources[key] = new SolidColorBrush(color);
        foreach (var key in new[] { "SystemAccentColor", "SystemAccentColorPrimary", "SystemAccentColorSecondary" })
            Resources[key] = accent;
        Resources["SystemAccentColorTertiary"] = pressed;
        foreach (var key in new[] { "SystemAccentColorBrush", "SystemAccentColorPrimaryBrush", "SystemAccentColorSecondaryBrush",
                     "AccentFillColorDefaultBrush", "AccentTextFillColorTertiaryBrush", "AccentButtonBackground", "ToggleSwitchFillOn",
                     "GameAccentBrush" })
            Set(key, accent);
        foreach (var key in new[] { "SystemAccentColorTertiaryBrush", "AccentButtonBackgroundPressed", "ToggleSwitchFillOnPressed" })
            Set(key, pressed);
        foreach (var key in new[] { "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentButtonBackgroundPointerOver",
                     "ToggleSwitchFillOnPointerOver" })
            Set(key, hover);
        Set("AccentFillColorSecondaryBrush", Color.FromArgb(0xE6, accent.R, accent.G, accent.B));
        Set("AccentFillColorTertiaryBrush", Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
        var night = Color.FromRgb(0x17, 0x18, 0x2A);
        HeaderStop0.Color = Mix(accent, Colors.Black, 0.45, 0xE0);
        HeaderStop1.Color = Mix(accent, night, 0.70, 0xE0);
        HeaderStop2.Color = Mix(accent, night, 0.88, 0xE0);
        CaptionColor = Mix(accent, night, 0.92);
        Backdrop.Background = new SolidColorBrush(CaptionColor);
        Set("PanelBrush", Mix(accent, Color.FromRgb(0x20, 0x20, 0x38), 0.90, 0xD8));
        Set("PanelLineBrush", Mix(accent, Color.FromRgb(0x6A, 0x6B, 0x8C), 0.65, 0x4D));
        CountPill.Background = new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B));
        Heading.Text = $"Randomizar {look.Title}";
    }

    // Leyenda de portada animada: fotogramas renderizados del modelo 3D del propio juego.
    private void ShowLegend(string? strip)
    {
        if (strip is null)
            return;
        var sheet = new BitmapImage(new Uri($"pack://application:,,,/Assets/Leyendas/{strip}.png"));
        // The file name ends in the frame count: frames are cropped tight, so they are not square. They are laid out
        // in rows of up to 30, so no image is wider than WPF can decode.
        var frames = int.Parse(strip[(strip.LastIndexOf('-') + 1)..], CultureInfo.InvariantCulture);
        const int PerRow = 30;
        var width = sheet.PixelWidth / Math.Min(frames, PerRow);
        var height = sheet.PixelHeight / ((frames + PerRow - 1) / PerRow);
        var cut = new CroppedBitmap[frames];
        for (var i = 0; i < frames; i++)
        {
            cut[i] = new CroppedBitmap(sheet, new Int32Rect(i % PerRow * width, i / PerRow * height, width, height));
            cut[i].Freeze();
        }
        LegendImage.Source = cut[0];
        LegendImage.Visibility = Visibility.Visible;
        legendFrame = cut[0];
        HeaderArt.Source = cut[0];
        HeaderArt.Visibility = Visibility.Visible;
        if (frames == 1)
            RenderOptions.SetBitmapScalingMode(HeaderArt, BitmapScalingMode.NearestNeighbor);
        PokeBallIcon.Visibility = Visibility.Collapsed;
        if (frames == 1)
        {
            // A front sprite (GB, GBA, DS): pixel art, zoomed in half steps with sharp pixels.
            var zoom = Math.Max(1, Math.Floor(Math.Min(128.0 / height, 140.0 / width) * 2) / 2);
            LegendImage.Width = width * zoom;
            LegendImage.Height = height * zoom;
            LegendImage.MaxHeight = double.PositiveInfinity;
            RenderOptions.SetBitmapScalingMode(LegendImage, BitmapScalingMode.NearestNeighbor);
            return;
        }
        var frame = 0;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / 30) };
        timer.Tick += (_, _) => LegendImage.Source = cut[frame = (frame + 1) % frames];
        Loaded += (_, _) => timer.Start();
        Unloaded += (_, _) => timer.Stop();
    }
}
