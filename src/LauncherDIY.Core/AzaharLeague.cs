using System.Globalization;

namespace LauncherDIY.Core;

// "Reglas de la Liga", written by the randomizer next to the variant (" - Liga.txt"):
//   niveles <Sidney> <Phoebe> <Glacia> <Drake> <Steven>   strongest Pokémon of each, in this variant
//           (Pokémon Y: Malva, Siebold, Wikstrom, Drasna, Diantha)
//   tienda <pointers> <sizes> <League list> <length> <8-badge list> <length>   RAM addresses of the main Mart
// With 8 badges and before the first Hall of Fame entry, the level cap is the next League opponent's level + 3
// (Sidonio's until the player walks into Fátima's room, and so on up to Máximo). Launcher DIY writes it into the
// variant's level cap table. In Pokémon Y the Elite Four can be fought in any order: the cap is the one of the
// room the player walks into (Diantha's in hers) and, anywhere else, the weakest Elite Four member's.
// In any Pokémon League zone the Mart shows the League list (with Full Restore).
public sealed class AzaharLeague
{
    // Level cap table of variants with "Límite de nivel" (one byte per badge count, 0 to 8), after its routines.
    public const uint CapRoutines = 0x00579604;
    public const uint CapTable = 0x005796A4;
    // Pokémon Y: the same routines at the end of its code (0x43BEDC in code.bin).
    public const uint KalosCapRoutines = 0x0053BEDC;
    public const uint KalosCapTable = KalosCapRoutines + (CapTable - CapRoutines);
    public static uint CapRoutinesOf(bool kalos) => kalos ? KalosCapRoutines : CapRoutines;
    public static uint CapTableOf(bool kalos) => kalos ? KalosCapTable : CapTable;
    public static readonly byte[] CapSignature = Convert.FromHexString("0F502DE9100000EB00C0A0E10F00BDE8");
    // Rooms of Sidney, Phoebe, Glacia, Drake and Steven.
    public const int FirstRoom = 354;

    public IReadOnlyList<int> Levels { get; }
    public uint Pointers { get; }
    public uint Sizes { get; }
    public uint LeagueList { get; }
    public byte LeagueLength { get; }
    public uint EightList { get; }
    public byte EightLength { get; }

    private AzaharLeague(int[] levels, uint[] shop)
    {
        Levels = levels;
        (Pointers, Sizes, LeagueList, LeagueLength, EightList, EightLength) =
            (shop[0], shop[1], shop[2], (byte)shop[3], shop[4], (byte)shop[5]);
    }

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Liga.txt");

    public static AzaharLeague? Load(string romPath)
    {
        try
        {
            var path = SidecarPath(romPath);
            return File.Exists(path) ? Parse(File.ReadAllLines(path)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
            return null;
        }
    }

    public static AzaharLeague? Parse(IEnumerable<string> lines)
    {
        int[]? levels = null;
        uint[]? shop = null;
        foreach (var line in lines)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 6 && parts[0] == "niveles")
                levels = parts[1..].Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
            else if (parts.Length == 7 && parts[0] == "tienda")
                shop = parts[1..].Select(part => uint.Parse(part, CultureInfo.InvariantCulture)).ToArray();
        }
        return levels is not null && shop is not null && levels.All(level => level is >= 1 and <= 100) &&
               shop[3] is > 0 and < 64 && shop[5] is > 0 and < 64
            ? new AzaharLeague(levels, shop) : null;
    }

    public static readonly string[] Names = ["Sidonio", "Fátima", "Nívea", "Dracón", "Máximo"];
    public static readonly string[] KalosNames = ["Malva", "Narciso", "Tileo", "Drácena", "Dianta"];

    // Pokémon Y rooms: Malva, Siebold, Wikstrom and Drasna have two zones each (247-250 and 251-254), Diantha 255-256.
    public const int KalosFirstRoom = 247;

    // Index of the next League opponent in this zone: the one of the room; elsewhere Sidney in Omega Ruby and,
    // in Pokémon Y, -1 (no room: the weakest Elite Four member).
    public static int Next(int zone) => zone is >= FirstRoom and < FirstRoom + 5 ? zone - FirstRoom : 0;

    public static int Next(int zone, bool kalos) => !kalos ? Next(zone) : zone switch
    {
        >= KalosFirstRoom and < KalosFirstRoom + 8 => (zone - KalosFirstRoom) % 4,
        KalosFirstRoom + 8 or KalosFirstRoom + 9 => 4,
        _ => -1,
    };

    public int Cap(int zone) => Cap(zone, false);

    public int Cap(int zone, bool kalos) => Math.Min(100, Opponent(zone, kalos) + 3);

    // Level of the League opponent the cap follows in this zone.
    public int Opponent(int zone, bool kalos) => Next(zone, kalos) is var next and >= 0 ? Levels[next] : Levels.Take(4).Min();

    public static string Name(int zone, bool kalos) => Next(zone, kalos) is var next and >= 0
        ? (kalos ? KalosNames : Names)[next] : "el Alto Mando";

    public static bool InLeague(int zone) => AzaharZoneNames.Of(zone) == "Liga Pokémon";

    public static bool InLeague(int zone, bool kalos) => !kalos ? InLeague(zone)
        : AzaharKalosZoneNames.Of(zone) == "Liga Pokémon" || zone is >= KalosFirstRoom and < KalosFirstRoom + 10;
}
