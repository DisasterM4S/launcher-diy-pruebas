using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

public sealed record Platform(
    string Id,
    string Name,
    string MakerYear,
    string Accent,
    string Engine,
    IReadOnlyList<string> Extensions,
    string? LaunchOption,
    string SetupGuide,
    Uri ProjectSite,
    bool IsExperimental = false)
{
    // Its games are programs themselves.
    public bool RunsAlone => Id == PcGame.PlatformId;

    public bool Accepts(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public string FormatList => string.Join(" · ", Extensions.Select(extension => extension.ToUpperInvariant()));

    public string FileFilter =>
        $"Juegos de {Name}|{string.Join(";", Extensions.Select(extension => "*" + extension))}";
}

public static class PlatformCatalog
{
    private static readonly Uri GameBoyProject = new("https://mgba.io/downloads.html");
    private const string GameBoySetup = "El mismo mGBA sirve para Game Boy, Game Boy Color y Game Boy Advance.";

    public static IReadOnlyList<Platform> All { get; } = Array.AsReadOnly<Platform>(
    [
        new("gb", "Game Boy", "1989", "#C6EF7C", "mGBA", [".gb"], null,
            GameBoySetup, GameBoyProject),
        new("gbc", "Game Boy Color", "1998", "#E9A0FF", "mGBA", [".gbc", ".gb"], null,
            GameBoySetup, GameBoyProject),
        new("gba", "Game Boy Advance", "2001", "#8DA9FF", "mGBA", [".gba"], null,
            GameBoySetup, GameBoyProject),
        new("ds", "Nintendo DS", "2004", "#B29AFF", "melonDS", [".nds"], null,
            "En melonDS, usa el modo Nintendo DS. Si también lo usas para DSi, comprueba el modo al cambiar de consola.",
            new("https://github.com/melonDS-emu/melonDS/releases")),
        new("wii", "Wii", "2006", "#50E8F0", "Dolphin", [".rvz", ".iso", ".wbfs", ".gcz", ".wia", ".dol", ".elf"], "--exec",
            "El mando y los controles de movimiento se configuran dentro de Dolphin.",
            new("https://dolphin-emu.org/download/")),
        new("dsi", "Nintendo DSi", "2008", "#FF91CD", "melonDS", [".nds", ".dsi"], null,
            "Sirve el mismo melonDS que en Nintendo DS, con el modo DSi y sus archivos de sistema puestos en su configuración.",
            new("https://github.com/melonDS-emu/melonDS/releases")),
        new("3ds", "Nintendo 3DS", "2011", "#FFD074", "Azahar", [".3ds", ".cci", ".cxi", ".3dsx"], null,
            "Los juegos tienen que estar descifrados. Para abrir archivos .3ds hace falta Azahar 2124.3 o posterior.",
            new("https://github.com/azahar-emu/azahar/releases")),
        new("wii-u", "Wii U", "2012", "#80F0BB", "Cemu", [".wua", ".wux", ".wud", ".rpx"], "-g",
            "Si añades un archivo .rpx, conserva la carpeta completa del juego.",
            new("https://cemu.info/")),
        new("switch", "Nintendo Switch", "2017", "#FF9C79", "Eden", [".xci", ".nsp", ".nro", ArceusVariant.Extension], "-g",
            "Algunos juegos piden completar antes la configuración de sistema dentro del emulador.",
            new("https://eden-emu.dev/")),
        new("switch-2", "Nintendo Switch 2", "2025", "#FF8394", "Eglantine", [".xci", ".nsp", ".nup"], "-g",
            "También sirven Lichii y Fritchii. Completa antes la configuración de sistema dentro del emulador. Para abrir un .nup hace falta una versión compatible.",
            new("https://github.com/Eglantine-Community/Eglantine/releases"), true),
        new(PcGame.PlatformId, "PC", "Juegos de fans", "#B9C7DD", "el juego de PC", [".exe"], null,
            "Los juegos de PC se abren solos: no hace falta ningún emulador.",
            new("https://github.com/DisasterM4S/launcher-diy")),
    ]);

    public static Platform Get(string id) => All.First(platform => platform.Id == id);
}
