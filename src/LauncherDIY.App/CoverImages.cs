using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

internal sealed class CoverImages(string directory)
{
    private const int ImageByteLimit = 8 * 1024 * 1024;
    private const int ThumbnailSize = 192;
    private const int TileSize = 420;
    private const int ArtworkSize = 960;
    private const double BackdropOpacity = 0.38;
    private static readonly HttpClient Catalog = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = ImageByteLimit,
    };

    public BitmapSource? Load(GameEntry game) => Load(game, ThumbnailSize);

    // Larger cover for the grid.
    public BitmapSource? LoadTile(GameEntry game) => Load(game, TileSize);

    public (BitmapSource Image, Color? Background, double Opacity)? LoadBackdrop(GameEntry game)
    {
        var image = Load(game, ArtworkSize, forBackdrop: true);
        if (image is null)
            return null;

        var (color, opacity) = SampleBackground(image);
        return (image, color, opacity);
    }

    private static (Color? Background, double Opacity) SampleBackground(BitmapSource image)
    {
        const int size = 36;
        var sampled = new TransformedBitmap(image,
            new ScaleTransform((double)size / image.PixelWidth, (double)size / image.PixelHeight));
        var bitmap = new FormatConvertedBitmap(sampled, PixelFormats.Bgra32, null, 0);
        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        // The outer edges are more likely to contain the background than the title or character.
        var bins = new Dictionary<int, (int Weight, int Red, int Green, int Blue)>();
        for (var y = 1; y < height * 5 / 6; y++)
        for (var x = 1; x < width - 1; x++)
        {
            var right = width - 1 - x;
            var distance = Math.Min(y, Math.Min(x, right));
            if (distance > 5)
                continue;

            var index = y * stride + x * 4;
            if (pixels[index + 3] < 224)
                continue;

            var blue = pixels[index];
            var green = pixels[index + 1];
            var red = pixels[index + 2];
            var key = (red >> 5) * 64 + (green >> 5) * 8 + (blue >> 5);
            var weight = (6 - distance) * (right <= 5 ? 2 : 1);
            var bin = bins.GetValueOrDefault(key);
            bins[key] = (bin.Weight + weight, bin.Red + red * weight,
                bin.Green + green * weight, bin.Blue + blue * weight);
        }

        if (bins.Count == 0)
            return (null, BackdropOpacity);

        var dominant = bins.Values.MaxBy(bin => bin.Weight);
        var averageRed = (double)dominant.Red / dominant.Weight;
        var averageGreen = (double)dominant.Green / dominant.Weight;
        var averageBlue = (double)dominant.Blue / dominant.Weight;
        var brightness = 0.2126 * averageRed + 0.7152 * averageGreen + 0.0722 * averageBlue;
        // Very light covers need a darker surface and a softer image to avoid a washed-out panel.
        var adjustment = Math.Clamp((brightness - 175) / 65, 0, 1);
        var colorScale = 0.29 - 0.18 * adjustment;
        var color = Color.FromRgb(Darken(averageRed), Darken(averageGreen), Darken(averageBlue));
        return (color, BackdropOpacity - 0.14 * adjustment);

        byte Darken(double channel) => (byte)Math.Round(13 + colorScale * channel);
    }

    private BitmapSource? Load(GameEntry game, int size, bool forBackdrop = false)
    {
        foreach (var path in GameCovers.LocalPaths(directory, game))
        {
            try
            {
                var image = ReadFile(path, size);
                return forBackdrop && game.PlatformId is "ds" or "dsi" ? CropDsSpine(image) : image;
            }
            catch (Exception error) when (IsImageError(error))
            {
                // An unreadable cover can fall back to another local image.
            }
        }
        return game.PlatformId == PcGame.PlatformId ? PcArt.Cover(game.FilePath, size) : null;
    }

    public static BitmapSource ReadFile(string path) => ReadFile(path, ArtworkSize);

    private static BitmapSource ReadFile(string path, int size)
    {
        using var image = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return Decode(image, size);
    }

    public async Task<BitmapSource?> DownloadAsync(GameEntry game, CancellationToken cancellation)
    {
        var libretro = await DownloadImagesAsync(GameCovers.CatalogUris(game), cancellation).ConfigureAwait(false);
        if (libretro is not null || LaunchBoxCovers.SearchUri(game) is not { } searchUri)
            return libretro;

        var results = await DownloadPageAsync(searchUri, cancellation).ConfigureAwait(false);
        if (results is null || LaunchBoxCovers.ImagesUri(game, results) is not { } imagesUri)
            return null;

        var images = await DownloadPageAsync(imagesUri, cancellation).ConfigureAwait(false);
        return images is null ? null : await DownloadImagesAsync(
            LaunchBoxCovers.FrontCoverUris(game, images), cancellation).ConfigureAwait(false);
    }

    private static async Task<string?> DownloadPageAsync(Uri uri, CancellationToken cancellation)
    {
        using var response = await Catalog.GetAsync(uri, cancellation).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
    }

    private static async Task<BitmapSource?> DownloadImagesAsync(IEnumerable<Uri> candidates, CancellationToken cancellation)
    {
        foreach (var uri in candidates)
        {
            using var response = await Catalog.GetAsync(uri, cancellation).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                continue;

            response.EnsureSuccessStatusCode();
            using var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            try
            {
                return Decode(stream, ArtworkSize);
            }
            catch (Exception error) when (IsImageError(error))
            {
                // A broken catalog image can fall back to the next matching release.
            }
        }
        return null;
    }

    public BitmapSource Save(GameEntry game, BitmapSource image)
    {
        Directory.CreateDirectory(directory);
        var destination = GameCovers.SavedPath(directory, game);
        var pending = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write))
                encoder.Save(output);
            File.Move(pending, destination, overwrite: true);
            return ReadFile(destination, ThumbnailSize);
        }
        finally
        {
            try { File.Delete(pending); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Null: the other one has no cover of its own.
    public BitmapSource? Copy(GameEntry from, GameEntry to) => Load(from, ArtworkSize) is { } image ? Save(to, image) : null;

    public static bool IsImageError(Exception error) => error is
        IOException or UnauthorizedAccessException or InvalidDataException or FormatException or
        NotSupportedException or ArgumentException or COMException;

    private static BitmapSource Decode(Stream image, int size)
    {
        if (image.Length is < 8 or > ImageByteLimit)
            throw new InvalidDataException();

        Span<byte> header = stackalloc byte[8];
        image.ReadExactly(header);
        if (!header.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            !header[..3].SequenceEqual(new byte[] { 255, 216, 255 }))
        {
            throw new InvalidDataException();
        }

        image.Position = 0;
        var frame = BitmapFrame.Create(image, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var width = frame.PixelWidth;
        var height = frame.PixelHeight;
        if (width < 1 || height < 1 || (long)width * height > 24_000_000)
            throw new InvalidDataException();

        image.Position = 0;
        var thumbnail = new BitmapImage();
        thumbnail.BeginInit();
        thumbnail.StreamSource = image;
        thumbnail.CacheOption = BitmapCacheOption.OnLoad;
        thumbnail.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width >= height && width > size)
            thumbnail.DecodePixelWidth = size;
        else if (height > size)
            thumbnail.DecodePixelHeight = size;
        thumbnail.EndInit();
        thumbnail.Freeze();
        return thumbnail;
    }

    private static BitmapSource CropDsSpine(BitmapSource image)
    {
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        if (width < 100 || height < 100)
            return image;

        var sampleWidth = (int)Math.Ceiling(width * 0.16);
        var stride = sampleWidth * 4;
        var inset = height / 20;
        var sampleHeight = height - 2 * inset;
        var pixels = new byte[stride * sampleHeight];
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        bgra.CopyPixels(new Int32Rect(0, inset, sampleWidth, sampleHeight), pixels, stride, 0);

        // The DS box spine is a pale vertical rail followed by the start of the artwork.
        if (PaleFraction(0.02) < 0.82 || PaleFraction(0.08) < 0.50 ||
            PaleFraction(0.13) < 0.82 || PaleFraction(0.15) > 0.52)
            return image;

        var left = (int)Math.Ceiling(width * 0.15);
        var cropped = new CroppedBitmap(image, new Int32Rect(left, 0, width - left, height));
        cropped.Freeze();
        return cropped;

        double PaleFraction(double position)
        {
            var column = (int)(width * position) * 4;
            var step = Math.Max(1, sampleHeight / 100);
            var pale = 0;
            var sampled = 0;
            for (var row = 0; row < sampleHeight; row += step)
            {
                var index = row * stride + column;
                var b = pixels[index];
                var g = pixels[index + 1];
                var r = pixels[index + 2];
                var minimum = Math.Min(r, Math.Min(g, b));
                var maximum = Math.Max(r, Math.Max(g, b));
                if (pixels[index + 3] >= 220 && minimum >= 160 && maximum - minimum <= 28)
                    pale++;
                sampled++;
            }
            return (double)pale / sampled;
        }
    }
}
