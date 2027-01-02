using System.Security.Cryptography;
using System.Text;
using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

// Tells which Pokémon game a file is by its header (title ID, game code or title), never by its name.
public static class PokemonGames
{
    // The only Platinum that the app changes and follows while it is played: the American one, first revision. With a patch, its code can be in other places.
    public static bool IsPlatinum(string romPath) => IsFirst(romPath, "CPUE");

    public static bool IsArceus(string romPath) => Recognize(romPath) == "Arceus";

    // The Black 2 and the White 2 whose team is followed while they are played: those of America and Europe in English.
    public static bool IsUnova2(string romPath) => (IsFirst(romPath, "IREO") || IsFirst(romPath, "IRDO")) && !IsBoundless(romPath);

    private static bool IsFirst(string romPath, string code)
    {
        try
        {
            if (!Path.GetExtension(romPath).Equals(".nds", StringComparison.OrdinalIgnoreCase) || PatchedGame.Of(romPath) is not null) return false;
            using var stream = File.OpenRead(romPath);
            var header = new byte[0x20];
            return stream.ReadAtLeast(header, header.Length, false) == header.Length && Encoding.ASCII.GetString(header, 0x0C, 4) == code && header[0x1E] == 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The games with a patch that the randomizer knows: only these exact editions. The header is the SHA-256 of its first 512 bytes, and Rom the fingerprint of PokemonRandomizationCode.
    private static readonly (PokemonHack Hack, string Title, string Header, uint Rom)[] Hacks =
    [
        (PokemonHack.Renegade, "Pokémon Following Renegade Platinum", "38FD5A934A71C4E567DAC392E6C50A29B452B20FFE07D07585B24D58D34B2EE8", 0x036E5B),
        (PokemonHack.Boundless, "Pokémon Boundless Black 2", "6F315A514AA82B110E248C87A655D57785153A805152E2EE019814CB71BF6E7D", 0x260484),
    ];

    // As it comes out of its patch, whatever the note says.
    public static PokemonHack HackOf(string? romPath)
    {
        try
        {
            if (!File.Exists(romPath) || !Path.GetExtension(romPath).Equals(".nds", StringComparison.OrdinalIgnoreCase)) return PokemonHack.None;
            using var file = File.OpenRead(romPath);
            var header = new byte[0x200];
            if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length) return PokemonHack.None;
            var hash = Convert.ToHexString(SHA256.HashData(header));
            return Hacks.FirstOrDefault(known => known.Header == hash).Hack;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PokemonHack.None;
        }
    }

    // A variant made from one: its header is another one, and its code tells.
    public static PokemonHack HackOfVariant(string variantPath) =>
        PokemonRandomizationCode.OfVariant(variantPath) is { } code ? Hacks.FirstOrDefault(known => known.Rom == code.Rom).Hack : PokemonHack.None;

    // Null: the code is not of one of them.
    public static string? HackTitle(uint rom) => Hacks.FirstOrDefault(known => known.Rom == rom).Title;

    public static bool IsBoundless(string romPath) => HackOf(romPath) == PokemonHack.Boundless || HackOfVariant(romPath) == PokemonHack.Boundless;

    public static bool IsRenegade(string? romPath) => HackOf(romPath) == PokemonHack.Renegade;

    public static bool IsRenegadeVariant(string variantPath) => HackOfVariant(variantPath) == PokemonHack.Renegade;

    // Whether a variant can have been made from this game, being both the same by their header.
    public static bool CanComeFrom(string variantPath, string romPath) => HackOfVariant(variantPath) == HackOf(romPath);

    // Null: not one of the main Pokémon games up to the seventh generation or Leyendas Pokémon: Arceus, or not readable. Nor one with a patch that makes it another game.
    public static string? Recognize(string? romPath) => romPath is null || PatchedGame.Of(romPath) is { Same: false } && !IsRenegade(romPath) ? null : ByHeader(romPath);

    // What the file says that it is. That of a hack goes on being that of the game it is built over.
    public static string? ByHeader(string romPath)
    {
        try
        {
            if (!File.Exists(romPath)) return null;
            using var file = File.OpenRead(romPath);
            var header = new byte[0x200];
            if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < 0x150) return null;
            string Ascii(int at, int length) => Encoding.ASCII.GetString(header, at, length);
            if (header[0x100] == (byte)'N' && header[0x101] == (byte)'C')
            {
                return BitConverter.ToUInt64(header, 0x108) switch
                {
                    0x0004000000055D00 => "X",
                    0x0004000000055E00 => "Y",
                    0x000400000011C400 => "OmegaRuby",
                    0x000400000011C500 => "AlphaSapphire",
                    0x0004000000164800 => "Sun",
                    0x0004000000175E00 => "Moon",
                    0x00040000001B5000 => "UltraSun",
                    0x00040000001B5100 => "UltraMoon",
                    _ => null,
                };
            }
            switch (Path.GetExtension(romPath).ToLowerInvariant())
            {
                case ".nds":
                    return Ascii(0x0C, 3) switch
                    {
                        "ADA" => "Diamond", "APA" => "Pearl", "CPU" => "Platinum", "IPK" => "HeartGold", "IPG" => "SoulSilver",
                        "IRB" => "Black", "IRA" => "White", "IRE" => "Black2", "IRD" => "White2", _ => null,
                    };
                case ".gba":
                    return Ascii(0xAC, 3) switch
                    {
                        "AXV" => "Ruby", "AXP" => "Sapphire", "BPE" => "Emerald", "BPR" => "FireRed", "BPG" => "LeafGreen", _ => null,
                    };
                case ".gb" or ".gbc":
                    var title = Ascii(0x134, 15);
                    return title.StartsWith("POKEMON RED", StringComparison.Ordinal) ? "Red"
                        : title.StartsWith("POKEMON GREEN", StringComparison.Ordinal) ? "Green"
                        : title.StartsWith("POKEMON BLUE", StringComparison.Ordinal) ? "Blue"
                        : title.StartsWith("POKEMON YELLOW", StringComparison.Ordinal) ? "Yellow"
                        : title.StartsWith("POKEMON_GLD", StringComparison.Ordinal) ? "Gold"
                        : title.StartsWith("POKEMON_SLV", StringComparison.Ordinal) ? "Silver"
                        : title.StartsWith("PM_CRYSTAL", StringComparison.Ordinal) ? "Crystal"
                        : null;
                case ".nsp" or ".xci":
                    return SwitchTitle.IsArceus(romPath) ? "Arceus" : null;
                case ArceusVariant.Extension:
                    return ArceusVariant.Read(romPath) is not null ? "Arceus" : null;
                default:
                    return null;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Only an original Pokémon game: a randomized copy is not randomized again, one with a patch is not what the randomizer knows, except for those of the list, and other games have nothing to randomize.
    // Recognize does not name Boundless: the pages that read a run would take its save for that of Black 2. The rules of the badges know it (MelonUnovaGame).
    public static bool CanRandomize(Platform platform, GameEntry game) =>
        PokemonRandomizer.OutputExtension(platform, game.FilePath) is not null && !PokemonVariantFiles.IsVariant(game) &&
        (HackOf(game.FilePath) != PokemonHack.None || Recognize(game.FilePath) is not null && PatchedGame.Of(game.FilePath) is null);
}

public enum PokemonHack { None, Renegade, Boundless }
