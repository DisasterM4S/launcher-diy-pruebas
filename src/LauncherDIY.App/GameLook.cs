using System.Windows;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What the randomizer window looks like for each game: its cover legend, colour and the names it uses in texts.
// The game is recognised from the ROM header (title ID, game code or title), not from the file name.
public sealed record GameLook(
    string Title,
    string Region,
    string Platform,
    string Legend,
    string Accent,
    string[] Starters,
    string Legendaries,
    string Leaders)
{
    // Pokémon of the game on the icons of Encuentros, Pokémon and Dificultad, by national dex number; 0 uses the first
    // frame of the cover legend. The other categories show items: a TM disc (in Disc's colour), Leftovers, a Master Ball
    // and an Egg.
    public int[] Icons { get; init; } = [];
    public string Disc { get; init; } = "gris";

    // Leyendas Pokémon: Arceus has no Gym Badges, no EVs and no routes, and its Poké Balls are thrown in another way.
    public bool IsArceus => Region == "Hisui";

    // What floats around its legend.
    public Scene Scene => Legend[..Legend.LastIndexOf('-')] switch
    {
        "charizard-rojo" or "charizard-rojofuego" or "ho-oh-oro" or "ho-oh-heartgold" or "groudon-rubi" or "groudon-primigenio"
            or "reshiram-negro" or "yveltal" => Scene.Embers,
        "blastoise-azul" or "kyogre-zafiro" or "kyogre-primigenio" or "lugia-plata" or "lugia-soulsilver" => Scene.Bubbles,
        "venusaur-verdehoja" or "xerneas" or "rayquaza-esmeralda" => Scene.Leaves,
        "pikachu-amarillo" or "zekrom-blanco" or "solgaleo" or "necrozma-melena-crepuscular" => Scene.Sparks,
        "suicune-cristal" or "kyurem-negro2" or "kyurem-blanco2" => Scene.Snow,
        _ => Scene.Stars,
    };

    private static int[] KantoIcons(int legend) => [1, 4, legend];
    private static int[] JohtoIcons(int legend) => [152, 155, legend];
    private static int[] HoennIcons(int legend) => [252, 255, legend];
    private static int[] SinnohIcons(int legend) => [387, 390, legend];
    private static int[] UnovaIcons(int legend) => [495, 498, legend];
    private static int[] KalosIcons(int legend) => [650, 653, legend];
    private static readonly int[] AlolaIcons = [722, 725, 0];

    private static readonly string[] Kanto = ["Bulbasaur", "Charmander", "Squirtle"];
    private static readonly string[] Johto = ["Chikorita", "Cyndaquil", "Totodile"];
    private static readonly string[] Hoenn = ["Treecko", "Torchic", "Mudkip"];
    private static readonly string[] Sinnoh = ["Turtwig", "Chimchar", "Piplup"];
    private static readonly string[] Unova = ["Snivy", "Tepig", "Oshawott"];
    private static readonly string[] Kalos = ["Chespin", "Fennekin", "Froakie"];
    private static readonly string[] Alola = ["Rowlet", "Litten", "Popplio"];

    private const string Gyms = "los líderes de gimnasio";
    private const string Trials = "los capitanes y kahunas";

    private static GameLook Gb(string title, string legend, string accent, string[] starters, string region, string legendaries) =>
        new(title, region, "Game Boy", legend, accent, starters, legendaries, Gyms);

    private static readonly GameLook Red = Gb("Pokémon Rojo", "charizard-rojo-1", "#FF8F7A", Kanto, "Kanto", "Mewtwo y las aves legendarias") with { Icons = KantoIcons(150), Disc = "naranja" };
    private static readonly GameLook Blue = Gb("Pokémon Azul", "blastoise-azul-1", "#8DB6FF", Kanto, "Kanto", "Mewtwo y las aves legendarias") with { Icons = KantoIcons(150), Disc = "azul" };
    private static readonly GameLook Yellow = Gb("Pokémon Amarillo", "pikachu-amarillo-1", "#FFE066", ["Pikachu"], "Kanto", "Mewtwo y las aves legendarias") with { Icons = [25, 133, 150], Disc = "amarillo" };
    private static readonly GameLook Gold = Gb("Pokémon Oro", "ho-oh-oro-1", "#F5C94C", Johto, "Johto", "Ho-Oh, Lugia y las bestias legendarias") with { Icons = JohtoIcons(250), Platform = "Game Boy Color", Disc = "dorado" };
    private static readonly GameLook Silver = Gb("Pokémon Plata", "lugia-plata-1", "#C9D4E6", Johto, "Johto", "Lugia, Ho-Oh y las bestias legendarias") with { Icons = JohtoIcons(249), Platform = "Game Boy Color", Disc = "gris" };
    private static readonly GameLook Crystal = Gb("Pokémon Cristal", "suicune-cristal-1", "#8FE3FF", Johto, "Johto", "Suicune, Lugia, Ho-Oh y las bestias legendarias") with { Icons = JohtoIcons(245), Platform = "Game Boy Color", Disc = "celeste" };

    private static GameLook Gba(string title, string legend, string accent, string[] starters, string region, string legendaries) =>
        new(title, region, "Game Boy Advance", legend, accent, starters, legendaries, Gyms);

    private static readonly GameLook Ruby = Gba("Pokémon Rubí", "groudon-rubi-1", "#FF7F7F", Hoenn, "Hoenn", "Groudon, Kyogre y Rayquaza") with { Icons = HoennIcons(383), Disc = "naranja" };
    private static readonly GameLook Sapphire = Gba("Pokémon Zafiro", "kyogre-zafiro-1", "#7FAEFF", Hoenn, "Hoenn", "Kyogre, Groudon y Rayquaza") with { Icons = HoennIcons(382), Disc = "azul" };
    private static readonly GameLook Emerald = Gba("Pokémon Esmeralda", "rayquaza-esmeralda-1", "#7EE0A2", Hoenn, "Hoenn", "Rayquaza, Groudon y Kyogre") with { Icons = HoennIcons(384), Disc = "verde" };
    private static readonly GameLook FireRed = Gba("Pokémon Rojo Fuego", "charizard-rojofuego-1", "#FFA066", Kanto, "Kanto", "Mewtwo y las aves legendarias") with { Icons = KantoIcons(150), Disc = "ambar" };
    private static readonly GameLook LeafGreen = Gba("Pokémon Verde Hoja", "venusaur-verdehoja-1", "#A2E07E", Kanto, "Kanto", "Mewtwo y las aves legendarias") with { Icons = KantoIcons(150), Disc = "verde" };

    private static GameLook Ds(string title, string legend, string accent, string[] starters, string region, string legendaries) =>
        new(title, region, "Nintendo DS", legend, accent, starters, legendaries, Gyms);

    private static readonly GameLook Diamond = Ds("Pokémon Diamante", "dialga-diamante-1", "#9DC4FF", Sinnoh, "Sinnoh", "Dialga y el trío del lago") with { Icons = SinnohIcons(483), Disc = "azul" };
    private static readonly GameLook Pearl = Ds("Pokémon Perla", "palkia-perla-1", "#F4B8DE", Sinnoh, "Sinnoh", "Palkia y el trío del lago") with { Icons = SinnohIcons(484), Disc = "rosa" };
    private static readonly GameLook Platinum = Ds("Pokémon Platino", "giratina-platino-1", "#E8D38A", Sinnoh, "Sinnoh", "Giratina, Dialga y Palkia") with { Icons = SinnohIcons(487), Disc = "morado" };
    private static readonly GameLook HeartGold = Ds("Pokémon HeartGold", "ho-oh-heartgold-1", "#F5C94C", Johto, "Johto y Kanto", "Ho-Oh, Lugia y las bestias legendarias") with { Icons = JohtoIcons(250), Disc = "dorado" };
    private static readonly GameLook SoulSilver = Ds("Pokémon SoulSilver", "lugia-soulsilver-1", "#C9D4E6", Johto, "Johto y Kanto", "Lugia, Ho-Oh y las bestias legendarias") with { Icons = JohtoIcons(249), Disc = "gris" };
    private static readonly GameLook Black = Ds("Pokémon Negro", "reshiram-negro-1", "#D9DDE8", Unova, "Teselia", "Reshiram y los legendarios de Teselia") with { Icons = UnovaIcons(643), Disc = "oscuro" };
    private static readonly GameLook White = Ds("Pokémon Blanco", "zekrom-blanco-1", "#7EC8FF", Unova, "Teselia", "Zekrom y los legendarios de Teselia") with { Icons = UnovaIcons(644), Disc = "gris" };
    private static readonly GameLook Black2 = Ds("Pokémon Negro 2", "kyurem-negro2-1", "#6FD3FF", Unova, "Teselia", "Kyurem y los legendarios de Teselia") with { Icons = UnovaIcons(646), Disc = "celeste" };
    private static readonly GameLook White2 = Ds("Pokémon Blanco 2", "kyurem-blanco2-1", "#FFB27A", Unova, "Teselia", "Kyurem y los legendarios de Teselia") with { Icons = UnovaIcons(646), Disc = "naranja" };

    private static GameLook Ctr(string title, string legend, string accent, string[] starters, string region, string legendaries, string leaders = Gyms) =>
        new(title, region, "Nintendo 3DS", legend, accent, starters, legendaries, leaders);

    private static readonly GameLook X = Ctr("Pokémon X", "xerneas-75", "#72BAFF", Kalos, "Kalos", "Xerneas, Zygarde y Mewtwo") with { Icons = KalosIcons(716), Disc = "azul" };
    private static readonly GameLook Y = Ctr("Pokémon Y", "yveltal-72", "#FF7A88", Kalos, "Kalos", "Yveltal, Zygarde y Mewtwo") with { Icons = KalosIcons(717), Disc = "rosa" };
    private static readonly GameLook OmegaRuby = Ctr("Pokémon Rubí Omega", "groudon-primigenio-74", "#FF7A5C", Hoenn, "Hoenn", "Groudon, Kyogre y Rayquaza") with { Icons = HoennIcons(383), Disc = "naranja" };
    private static readonly GameLook AlphaSapphire = Ctr("Pokémon Zafiro Alfa", "kyogre-primigenio-70", "#5CAEFF", Hoenn, "Hoenn", "Kyogre, Groudon y Rayquaza") with { Icons = HoennIcons(382), Disc = "azul" };
    private static readonly GameLook Sun = Ctr("Pokémon Sol", "solgaleo-70", "#FFB65C", Alola, "Alola", "Solgaleo, los Tapus y los Ultraentes", Trials) with { Icons = AlolaIcons, Disc = "ambar" };
    private static readonly GameLook Moon = Ctr("Pokémon Luna", "lunala-120", "#B8A2FF", Alola, "Alola", "Lunala, los Tapus y los Ultraentes", Trials) with { Icons = AlolaIcons, Disc = "morado" };
    private static readonly GameLook UltraSun = Ctr("Pokémon Ultrasol", "necrozma-melena-crepuscular-60", "#FFC870", Alola, "Alola", "Necrozma, Solgaleo, los Tapus y los Ultraentes", Trials) with { Icons = AlolaIcons, Disc = "dorado" };
    private static readonly GameLook UltraMoon = Ctr("Pokémon Ultraluna", "necrozma-alas-del-alba-120", "#8FD2FF", Alola, "Alola", "Necrozma, Lunala, los Tapus y los Ultraentes", Trials) with { Icons = AlolaIcons, Disc = "celeste" };

    // Its first ones come from three regions, and there are no Gyms: the ones who lead are those of the clans.
    private static readonly GameLook Arceus = new("Leyendas Pokémon: Arceus", "Hisui", "Nintendo Switch", "arceus-1", "#E9D58A", ["Rowlet", "Cyndaquil", "Oshawott"],
        "Arceus, Dialga, Palkia y Giratina", "los líderes de los clanes") { Icons = [722, 155, 493], Disc = "dorado" };

    // Shared codes store the game by its position here: add new ones at the end.
    private static readonly GameLook[] All =
    [
        Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen, Diamond, Pearl, Platinum,
        HeartGold, SoulSilver, Black, White, Black2, White2, X, Y, OmegaRuby, AlphaSapphire, Sun, Moon, UltraSun, UltraMoon, Arceus,
    ];

    // 0: not recognised.
    public static byte Number(GameLook? look) => (byte)(Array.IndexOf(All, look) + 1);

    public static GameLook? ByTitle(string title) => All.FirstOrDefault(look => look.Title == title);

    public static string? TitleOf(byte number) => number >= 1 && number <= All.Length ? All[number - 1].Title : null;

    // Every frame of the legend, over the whole strip (some 17 MB while in use).
    public IReadOnlyList<BitmapSource> LegendFrames()
    {
        const int perRow = 30;
        var (sheet, frames) = Sheet();
        int width = sheet.PixelWidth / Math.Min(frames, perRow), height = sheet.PixelHeight / ((frames + perRow - 1) / perRow);
        return Enumerable.Range(0, frames).Select(i =>
        {
            var frame = new CroppedBitmap(sheet, new Int32Rect(i % perRow * width, i / perRow * height, width, height));
            frame.Freeze();
            return (BitmapSource)frame;
        }).ToList();
    }

    // First frame of the cover legend (its file name ends in the frame count; frames go in rows of up to 30).
    public BitmapSource LegendFrame()
    {
        const int perRow = 30;
        var (sheet, frames) = Sheet();
        var cut = new CroppedBitmap(sheet, new Int32Rect(0, 0,
            sheet.PixelWidth / Math.Min(frames, perRow), sheet.PixelHeight / ((frames + perRow - 1) / perRow)));
        // A copy of the frame, so the whole strip does not stay in memory. Not a WriteableBitmap: made outside the window's thread,
        // it waits for the drawing while holding the picture, and the app freezes if the window is drawing that picture.
        var stride = (cut.PixelWidth * cut.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[stride * cut.PixelHeight];
        cut.CopyPixels(pixels, stride, 0);
        var frame = BitmapSource.Create(cut.PixelWidth, cut.PixelHeight, cut.DpiX, cut.DpiY, cut.Format, cut.Palette, pixels, stride);
        frame.Freeze();
        return frame;
    }

    private (BitmapImage Sheet, int Frames) Sheet()
    {
        var frames = int.Parse(Legend[(Legend.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        var sheet = new BitmapImage();
        sheet.BeginInit();
        sheet.UriSource = new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Leyendas/{Legend}.png");
        sheet.CacheOption = BitmapCacheOption.OnLoad;
        sheet.EndInit();
        sheet.Freeze();
        return (sheet, frames);
    }

    // GB, GBA and DS legends are pixel art; the 3DS ones are renders.
    public bool IsPixelArt => Legend.EndsWith("-1", StringComparison.Ordinal);

    // "Treecko, Torchic y Mudkip".
    public string StarterNames => Starters.Length == 1 ? Starters[0]
        : string.Join(", ", Starters[..^1]) + " y " + Starters[^1];

    public static GameLook? Of(string? romPath) => PokemonGames.Recognize(romPath) switch
    {
        "Red" => Red, "Blue" => Blue, "Yellow" => Yellow,
        "Gold" => Gold, "Silver" => Silver, "Crystal" => Crystal,
        "Ruby" => Ruby, "Sapphire" => Sapphire, "Emerald" => Emerald, "FireRed" => FireRed, "LeafGreen" => LeafGreen,
        "Diamond" => Diamond, "Pearl" => Pearl, "Platinum" => Platinum, "HeartGold" => HeartGold, "SoulSilver" => SoulSilver,
        "Black" => Black, "White" => White, "Black2" => Black2, "White2" => White2,
        "X" => X, "Y" => Y, "OmegaRuby" => OmegaRuby, "AlphaSapphire" => AlphaSapphire,
        "Sun" => Sun, "Moon" => Moon, "UltraSun" => UltraSun, "UltraMoon" => UltraMoon, "Arceus" => Arceus,
        _ => null,
    };
}
