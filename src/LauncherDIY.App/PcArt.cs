using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The pictures that a PC game brings in its own folder.
internal static class PcArt
{
    private static readonly Dictionary<(string, DateTime), ImageSource?> Icons = [];

    // A fan game can have Pokémon that are not in any other: it draws them itself.
    public static ImageSource? Sprite(PokemonProgress.Member member) => Sprite(member.Icon, member.Species);

    public static ImageSource? Sprite(string? icon, int species)
    {
        if (icon is null || !File.Exists(icon)) return EvolutionPage.Sprite(species);
        var key = (icon, File.GetLastWriteTimeUtc(icon));
        lock (Icons)
        {
            if (Icons.TryGetValue(key, out var known)) return known ?? EvolutionPage.Sprite(species);
            BitmapSource? image = null;
            try
            {
                image = Read(icon);
                // Two drawings side by side, to make it move.
                if (image.PixelWidth >= image.PixelHeight * 2)
                {
                    image = new CroppedBitmap(image, new Int32Rect(0, 0, image.PixelHeight, image.PixelHeight));
                    image.Freeze();
                }
            }
            catch (Exception error) when (CoverImages.IsImageError(error)) { image = null; }
            Icons[key] = image;
            return image ?? EvolutionPage.Sprite(species);
        }
    }

    // A cover made with its title screen: these games have no box. Null when there is nothing to make it with.
    public static BitmapSource? Cover(string game, int size)
    {
        if (!PcGame.Is(game)) return null;
        var (logoFile, backFile) = PcGame.Art(game);
        BitmapSource? logo = Try(logoFile), back = Try(backFile);
        if (logo is null && back is null) return null;
        double height = size, width = Math.Round(size / 1.41);
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var on = visual.RenderOpen())
        {
            var all = new Rect(0, 0, width, height);
            on.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x3C, 0x46, 0x6E), Color.FromRgb(0x12, 0x14, 0x24), 90), null, all);
            if (back is not null)
            {
                var scale = Math.Max(width / back.PixelWidth, height / back.PixelHeight);
                on.PushClip(new RectangleGeometry(all));
                on.DrawImage(back, new Rect((width - back.PixelWidth * scale) / 2, (height - back.PixelHeight * scale) / 2, back.PixelWidth * scale, back.PixelHeight * scale));
                on.Pop();
            }
            if (logo is not null)
            {
                // Dark behind the name, so that it can be read over any picture.
                if (back is not null) on.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0xB0, 8, 9, 18), Color.FromArgb(0, 8, 9, 18), 90), null, new Rect(0, 0, width, height * 0.55));
                var scale = Math.Min(width * 0.88 / logo.PixelWidth, height * (back is null ? 0.8 : 0.42) / logo.PixelHeight);
                double wide = logo.PixelWidth * scale, tall = logo.PixelHeight * scale;
                on.DrawImage(logo, new Rect((width - wide) / 2, back is null ? (height - tall) / 2 : height * 0.04, wide, tall));
            }
        }
        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;

        static BitmapSource? Try(string? file)
        {
            try { return file is null ? null : Read(file); }
            catch (Exception error) when (CoverImages.IsImageError(error)) { return null; }
        }
    }

    private static BitmapSource Read(string file) => CoverImages.ReadFile(file);
}
