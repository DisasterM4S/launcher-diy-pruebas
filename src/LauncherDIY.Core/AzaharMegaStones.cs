using PKHeX.Core;

namespace LauncherDIY.Core;

// The game stores one held item per species, so a wild Ralts always comes with the same Mega Stone. The
// randomizer lists every species whose line can Mega Evolve with its stone per gender; a party Pokémon holding the stone of the
// other gender gets its own (a female Ralts swaps the Galladite for the Gardevoirite).
public sealed class AzaharMegaStones
{
    private readonly Dictionary<ushort, (ushort Male, ushort Female)> stones;

    private AzaharMegaStones(Dictionary<ushort, (ushort Male, ushort Female)> stones) => this.stones = stones;

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Megapiedras.txt");

    public static AzaharMegaStones? Load(string romPath)
    {
        var path = SidecarPath(romPath);
        if (!File.Exists(path)) return null;
        var stones = new Dictionary<ushort, (ushort, ushort)>();
        foreach (var line in File.ReadAllLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && ushort.TryParse(parts[0], out var species) &&
                ushort.TryParse(parts[1], out var male) && ushort.TryParse(parts[2], out var female))
                stones[species] = (male, female);
        }
        return stones.Count == 0 ? null : new AzaharMegaStones(stones);
    }

    // The stone a Pokémon of this species and gender should hold, or null when its line cannot Mega Evolve.
    public ushort? Stone(ushort species, int gender) =>
        stones.TryGetValue(species, out var pair) ? gender == 1 ? pair.Female : pair.Male : null;

    // Fixes a stored (232-byte, encrypted) record in place. Returns the new item, or null when nothing changed.
    // Only a stone of the pair is swapped: any other item the player gave it stays.
    public ushort? Fix(Span<byte> stored)
    {
        var pokemon = new PK6(stored.ToArray());
        if (!pokemon.ChecksumValid || pokemon.IsEgg || !stones.TryGetValue(pokemon.Species, out var pair)) return null;
        ushort held = (ushort)pokemon.HeldItem;
        if (held != pair.Male && held != pair.Female) return null;
        ushort wanted = pokemon.Gender == 1 ? pair.Female : pair.Male;
        if (held == wanted) return null;
        pokemon.HeldItem = wanted;
        pokemon.RefreshChecksum();
        pokemon.WriteEncryptedDataStored(stored);
        return wanted;
    }
}
