using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace LauncherDIY.Core;

// Surprise trades with the Rustboro kid in Omega Ruby. The randomizer makes the trade accept any Pokémon
// and writes the species pool next to the ROM: national number, lowest level reachable by evolving and the level
// at which it would already have evolved. Every Gym Badge grants two trades; the received Pokémon arrives at the
// level of the last beaten leader's strongest Pokémon and is a species that can naturally have that level.
// After the first badge every species is equally likely; each further badge makes rarer lines (ranked by the
// stat total of their strongest form) a little likelier.
public sealed class AzaharWonderTrades
{
    // Legendary and mythical species never come from a surprise trade.
    internal static readonly HashSet<int> Legendary =
    [
        144, 145, 146, 150, 151, 243, 244, 245, 249, 250, 251, 377, 378, 379, 380, 381, 382, 383, 384, 385, 386,
        480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 494,
        638, 639, 640, 641, 642, 643, 644, 645, 646, 647, 648, 649, 716, 717, 718, 719, 720, 721,
        // Only in Boundless Black 2, with the Ultra Beasts and those of the past and the future.
        772, 773, 785, 786, 787, 788, 789, 790, 791, 792, 793, 794, 795, 796, 797, 798, 799, 800, 801, 802, 803, 804, 805, 806, 807, 808, 809,
        888, 889, 890, 891, 892, 893, 894, 895, 896, 897, 898, 905, 984, 985, 986, 987, 988, 989, 990, 991, 992, 993, 994, 995,
        1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1014, 1015, 1016, 1017, 1020, 1021, 1022, 1023, 1024, 1025,
    ];
    // Rarity tiers by the stat total of the strongest form of the line. A species weighs 1 + 5 % per tier
    // above common for every badge after the first: with 8 badges a pseudo-legendary line weighs 2.05.
    private static readonly int[] TierFloor = [0, 450, 535, 600];
    private static readonly string[] TierNames = ["común", "poco común", "raro", "muy raro"];
    private readonly (int Species, int Level, int Evolves, int Potential)[] pool;
    private readonly string statePath;
    private readonly string romPath;
    private State state;

    private AzaharWonderTrades(string romPath, (int, int, int, int)[] pool)
    {
        this.pool = pool;
        this.romPath = romPath;
        statePath = Path.Combine(Path.GetDirectoryName(romPath)!,
            Path.GetFileNameWithoutExtension(romPath) + " - Prodigiosos.json");
        state = File.Exists(statePath)
            ? JsonSerializer.Deserialize<State>(File.ReadAllText(statePath)) ?? new State()
            : new State();
    }

    public static string PoolPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Prodigiosos.txt");

    public static bool HasPool(string romPath) => File.Exists(PoolPath(romPath));

    public static AzaharWonderTrades? Load(string romPath)
    {
        if (!HasPool(romPath)) return null;
        var pool = File.ReadAllLines(PoolPath(romPath))
            .Select(line => line.Split(' '))
            .Where(parts => parts.Length is >= 2 and <= 4)
            .Select(parts => (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture),
                parts.Length >= 3 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 101,
                parts.Length == 4 ? int.Parse(parts[3], CultureInfo.InvariantCulture) : 0))
            .Where(entry => !Legendary.Contains(entry.Item1))
            .ToArray();
        return pool.Length == 0 ? null : new AzaharWonderTrades(romPath, pool);
    }

    internal int Used => state.Used;
    internal int Pending => state.Pending;

    // Strongest Pokémon of the last beaten Gym Leader (Roxanne 14 … Wallace 46, higher with faster progression).
    public static int Level(byte badges, string? romPath = null) => AzaharLevelCaps.LastLeader(romPath, badges);

    internal int TradeLevel(byte badges) => Level(badges, romPath);

    internal int Credits(byte badges) => Math.Max(0, 2 * BitOperations.PopCount(badges) - state.Used);

    // The game's Rustboro trade entry: species (0), level (4), IVs (5-10, 0x20 = random), nature (0xC), trainer ID (0xE).
    // It is the original trade's, with a fixed Brave nature and a perfect Attack: every Wonder Trade would share them.
    // Offer the species and level with a random nature and random IVs instead.
    public static byte[] TradeEntry(ReadOnlySpan<byte> entry, int species, int level, Random? random = null)
    {
        random ??= Random.Shared;
        var given = entry[..0xD].ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(given, (ushort)species);
        given[4] = (byte)level;
        for (int iv = 5; iv <= 10; iv++) given[iv] = 0x20;
        given[0xC] = (byte)random.Next(25);
        return given;
    }

    // Held items a received Pokémon may bring when its line cannot Mega Evolve: battle items, type boosters and
    // berries (no Mega Stones, which go only to their own line).
    public static readonly ushort[] HeldItems =
    [
        234, 270, 220, 297, 287, 275, 268, 266, 267, 232, 217, 221, 213, 253, 281, 540, 538, 640, 639, 541,
        269, 296, 230, 277, 265, 276, 326, 295, 249, 243, 239, 242, 246, 241, 245, 237, 244, 248, 222, 238,
        247, 250, 240, 233, 251, 272, 273, 542, 547, 214, 219, 271, 544, 545, 546, 648, 649, 650, 215, 231,
        149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 184, 185, 186, 187, 188, 189, 190, 191, 192, 193,
        194, 195, 196, 197, 198, 199, 200, 201, 202, 203, 204, 205, 206, 207, 209, 210, 211, 212, 686, 687, 688,
    ];

    public static ushort RandomHeldItem(Random? random = null) => HeldItems[(random ?? Random.Shared).Next(HeldItems.Length)];

    private static int Family(int species) =>
        species is > 0 and <= 721 ? PKHeX.Core.EvolutionTree.Evolves6.GetBaseSpeciesForm((ushort)species, 0).Species : RunStatistics.Base(species);

    // True when the species repeats one the player has or had: the family of a Pokémon in the party or the
    // boxes (Muertos included) or of one already received in a surprise trade.
    public bool Repeated(int species, IReadOnlySet<int>? owned) =>
        state.ReceivedFamilies().Contains(Family(species)) || owned?.Any(other => Family(other) == Family(species)) == true;

    // The offered species stays fixed until it is traded, so restarting the emulator does not reroll it.
    // A repeated species (see Repeated) is never offered, and a pending offer that became repeated is replaced.
    public int Offer(int level, int badgeCount = 1, Random? random = null, IReadOnlySet<int>? owned = null)
    {
        random ??= Random.Shared;
        bool Natural((int Species, int Level, int Evolves, int Potential) entry) => entry.Level <= level && level < entry.Evolves;
        var families = state.ReceivedFamilies();
        if (owned is not null) families.UnionWith(owned.Select(Family));
        if (state.Pending != 0 && !families.Contains(Family(state.Pending)) &&
            pool.Any(entry => entry.Species == state.Pending && Natural(entry)))
            return state.Pending;
        var natural = pool.Where(Natural).ToArray();
        var fresh = natural.Where(entry => !families.Contains(Family(entry.Species))).ToArray();
        // Every natural family repeated: at least a species not received yet nor owned.
        if (fresh.Length == 0)
            fresh = natural.Where(entry => !state.ReceivedSpecies().Contains(entry.Species) &&
                                           owned?.Contains(entry.Species) != true).ToArray();
        var choices = fresh.Length > 0 ? fresh : natural;
        int extra = Math.Clamp(badgeCount, 1, 8) - 1;
        double Weight((int Species, int Level, int Evolves, int Potential) entry) => 1 + 0.05 * extra * Tier(entry.Potential);
        double roll = random.NextDouble() * choices.Sum(Weight);
        var chosen = choices[^1];
        foreach (var entry in choices)
        {
            roll -= Weight(entry);
            if (roll < 0) { chosen = entry; break; }
        }
        state = state with { Pending = chosen.Species };
        Save();
        return state.Pending;
    }

    private static int Tier(int potential)
    {
        int tier = 0;
        while (tier + 1 < TierFloor.Length && potential >= TierFloor[tier + 1]) tier++;
        return tier;
    }

    // Rarity of a species of the pool ("común" … "muy raro").
    public string Rarity(int species) =>
        TierNames[Tier(pool.FirstOrDefault(entry => entry.Species == species).Potential)];

    // Nickname of the Pokémon just received (call after Completed).
    public string Nickname() => AzaharTradeNames.For(romPath, state.Used - 1);

    public void Completed(int species = 0)
    {
        state = state with { Used = state.Used + 1, Pending = 0,
            Received = species > 0 ? [.. state.Received ?? [], species] : state.Received };
        Save();
    }

    // Until 0.3.90 Launcher DIY followed a scene of the story in Pokémon Y instead of the trade: every trade it wrote down is
    // false, and the real ones (none after the first) left no trace. Those runs start counting again, once.
    internal void ForgetFalse()
    {
        if (state.Checked) return;
        state = new State(Pending: state.Pending, Checked: true);
        Save();
    }

    // The game's own count of trades, where it keeps one.
    internal void Follow(int used)
    {
        if (state.Used == used) return;
        state = state with { Used = used };
        Save();
    }

    private void Save() => File.WriteAllText(statePath, JsonSerializer.Serialize(state));

    private sealed record State(int Used = 0, int Pending = 0, List<int>? Received = null, bool Checked = false)
    {
        public HashSet<int> ReceivedSpecies() => [.. Received ?? []];
        public HashSet<int> ReceivedFamilies() => [.. (Received ?? []).Select(Family)];
    }
}
