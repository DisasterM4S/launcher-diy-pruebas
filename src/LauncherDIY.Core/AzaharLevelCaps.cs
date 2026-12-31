using System.Globalization;
using System.Numerics;

namespace LauncherDIY.Core;

// Obedience caps of Omega Ruby by badges (0 to 8): the strongest Pokémon of the next Gym Leader. A variant made
// with "Progresión más rápida" raises every level and writes its own caps next to the ROM (" - Niveles.txt").
public static class AzaharLevelCaps
{
    public static readonly int[] Original = [14, 16, 21, 28, 30, 35, 45, 46, 100];

    // Those of Platinum, whose variants always write theirs.
    private static readonly int[] Platinum = [14, 22, 26, 32, 37, 41, 44, 50, 100];

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Niveles.txt");

    public static int[] Load(string? romPath)
    {
        try
        {
            if (romPath is not null && File.Exists(SidecarPath(romPath)))
            {
                var caps = File.ReadAllText(SidecarPath(romPath))
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => int.Parse(part, CultureInfo.InvariantCulture)).ToArray();
                if (caps.Length == Original.Length && caps.All(cap => cap is >= 1 and <= 100)) return caps;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        {
        }
        return romPath is not null && PokemonGames.IsPlatinum(romPath) ? Platinum : Original;
    }

    // Highest level allowed with these badges, with what a card of "Cartas de medalla" may have changed.
    public static int Cap(string? romPath, byte badges) => Cap(romPath, BitOperations.PopCount(badges));

    public static int Cap(string? romPath, int badges) => Load(romPath)[Math.Clamp(badges, 0, 8)] + AzaharGymRun.CapChange(romPath, badges);

    // Strongest Pokémon of the last beaten leader (the first leader's before any badge).
    public static int LastLeader(string? romPath, byte badges) =>
        Load(romPath)[Math.Clamp(BitOperations.PopCount(badges) - 1, 0, 7)];
}
