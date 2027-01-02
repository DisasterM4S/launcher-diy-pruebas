using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// A game of the library, as its card or row.
internal sealed class GameRow(GameEntry entry, PlatformView view, bool exists, CoverImages images) : INotifyPropertyChanged, IHasLegend
{
    private BitmapSource? cover;
    private bool coverLoaded;

    public event PropertyChangedEventHandler? PropertyChanged;

    public GameEntry Entry { get; } = entry;
    public bool Exists { get; } = exists;
    // The game by its header, and what this app did with it: randomize it, or put a patch on it. Read once for each file.
    private readonly (GameLook? Look, bool Variant, PatchedGame? Patch, PokemonHack Hack) known = exists ? Known(entry) : default;
    public GameLook? Game => known.Look;
    public bool IsVariant => known.Variant;
    public PokemonHack Hack => known.Hack;
    public PatchedGame? Patch => known.Patch;
    public string? Badge => known.Patch is not null ? "Con parche" : known.Variant ? "Randomizado" : null;
    // The same inside a sentence.
    public string? Made => known.Patch is not null ? "juego con parche" : known.Variant ? "randomizado" : null;
    public string Name => Title(Entry, known);
    public PlatformView View => view;
    public bool Favorite => Entry.Favorite;

    private static readonly Dictionary<(string, DateTime, DateTime), (GameLook? Look, PatchedGame? Patch)> Looks = [];

    private static (GameLook?, bool, PatchedGame?, PokemonHack) Known(GameEntry entry)
    {
        var key = (entry.FilePath, File.GetLastWriteTimeUtc(entry.FilePath), File.GetLastWriteTimeUtc(PatchedGame.NotePath(entry.FilePath)));
        if (!Looks.TryGetValue(key, out var read)) Looks[key] = read = (GameLook.Of(entry.FilePath), PatchedGame.Of(entry.FilePath));
        bool variant = PokemonVariantFiles.IsVariant(entry);
        var hack = variant ? PokemonGames.HackOfVariant(entry.FilePath) : PokemonGames.HackOf(entry.FilePath);
        // Boundless has no look of its own, and its variants are variants all the same.
        return (read.Look, variant && (read.Look is not null || hack != PokemonHack.None), read.Patch, hack);
    }

    // Name shown for a game that is not in a list.
    public static string Title(GameEntry entry) => Title(entry, File.Exists(entry.FilePath) ? Known(entry) : default);

    // One with a patch is not called like the game it was made from, nor its variants.
    private static string Title(GameEntry entry, (GameLook? Look, bool Variant, PatchedGame? Patch, PokemonHack Hack) known) =>
        GameTitles.Of(entry, known.Patch is null && !(known.Variant && known.Hack != PokemonHack.None) ? known.Look?.Title : null, known.Variant);

    public string FilePath => Entry.FilePath;
    public string FileName => Path.GetFileName(FilePath);
    public string Status => Exists ? "" : "Archivo movido";
    public string AccessibleName => Exists ? Name : $"{Name}, archivo movido";
    public Brush Accent => view.Accent;
    public Brush TileBrush => view.TileBrush;
    public Geometry ConsoleIcon => view.Icon;
    public bool HasCover => cover is not null;

    public int FamilyCount { get; private set; }
    public int FamilyDepth { get; private set; }
    public bool FamilyOpen { get; private set; }
    public string? FamilySource { get; private set; }
    public string FamilyButton => (FamilyOpen ? "▾  " : "▸  ") + (FamilyCount == 1 ? "1 variante" : $"{FamilyCount} variantes");
    public string FamilyAction => $"{(FamilyOpen ? "Ocultar" : "Ver")} variantes de {Name}";
    public System.Windows.Thickness FamilyIndent => new(Math.Min(FamilyDepth, 3) * 18, 0, 0, 0);
    public string? FamilyProgress { get; private set; }

    public void SetFamily(int count, bool open, int depth, string? source = null)
    {
        if ((FamilyCount, FamilyOpen, FamilyDepth, FamilySource) == (count, open, depth, source)) return;
        (FamilyCount, FamilyOpen, FamilyDepth, FamilySource) = (count, open, depth, source);
        if (depth == 0) FamilyProgress = null;
        foreach (var property in new[] { nameof(FamilyCount), nameof(FamilyOpen), nameof(FamilyDepth), nameof(FamilyIndent),
            nameof(FamilyButton), nameof(FamilyAction), nameof(FamilySource), nameof(FamilyProgress) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    public void SetFamilyProgress(long? seed, string? badges)
    {
        FamilyProgress = (seed, badges) switch
        {
            ({ } number, null) => $"Semilla {number}",
            ({ } number, { } progress) => $"{progress}\nSemilla {number}",
            (null, _) => badges,
        };
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FamilyProgress)));
    }

    private BitmapSource? tile;
    private BitmapSource? legend;
    private bool legendPixels;
    private GameLook? look;
    public GameLook? ShownLegend => legend is null ? null : look;
    private bool tileRequested;

    // A fan game of PC, whose save can be read or at least copied.
    public bool HasPcRun => hasPcRun ??= Exists && view.Platform.RunsAlone && PcGame.Is(FilePath);
    private bool? hasPcRun;

    // Shape of the boxes of each console, so covers fill their card.
    public double TileRatio => Entry.PlatformId switch
    {
        "gb" or "gbc" or "gba" => 1, "ds" or "dsi" or "3ds" => 0.89, "switch" or "switch-2" => 1.62, _ => 1.41,
    };
    public bool HasTile => tile is not null;
    public bool HasTileLegend => legend is not null;
    public BitmapSource? TileLegend => legend;
    public BitmapScalingMode TileLegendScaling => legendPixels ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality;

    // Cover of the grid. It is read in the background, since the grid asks for all of them at once.
    public BitmapSource? Tile
    {
        get
        {
            if (!tileRequested)
            {
                tileRequested = true;
                LoadTile();
            }
            return tile;
        }
    }

    private async void LoadTile()
    {
        var (image, art, game) = await Task.Run(() =>
        {
            if (images.LoadTile(Entry) is { } found)
                return (found, null, null);
            try
            {
                return GameLook.Of(FilePath) is { } known ? (null, known.LegendFrame(), known)
                    : ((BitmapSource?)null, (BitmapSource?)null, (GameLook?)null);
            }
            catch (Exception error) when (CoverImages.IsImageError(error))
            {
                return (null, null, null);
            }
        });
        (tile, legend, look, legendPixels) = (image, art, game, game?.IsPixelArt == true);
        foreach (var name in new[] { nameof(Tile), nameof(HasTile), nameof(TileLegendScaling), nameof(TileLegend), nameof(HasTileLegend), nameof(ShownLegend) })
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public BitmapSource? Cover
    {
        get
        {
            if (!coverLoaded)
            {
                cover = images.Load(Entry);
                coverLoaded = true;
            }
            return cover;
        }
    }

    public void SetCover(BitmapSource value)
    {
        cover = value;
        coverLoaded = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Cover)));
        if (tileRequested)
            LoadTile();
    }
}
