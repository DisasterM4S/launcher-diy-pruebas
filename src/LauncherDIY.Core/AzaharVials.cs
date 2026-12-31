using System.Globalization;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// "Viales curativos" of Omega Ruby and Pokémon Y, written by the randomizer next to the variant (" - Viales.txt": viales <item>
// <charges>). The Vial is used from the bag on one Pokémon, which the game heals and spends it; Launcher DIY sees the
// count drop and restores HP, status and PP of the whole party in RAM. When the "Pokémon healed at Pokémon Centers"
// record grows, the Vials go back to their charges.
public sealed class AzaharVials
{
    // Live save: Medicine pocket (bag + 0x970, as in PKHeX's MyItem6AO) and record 11 of the records block.
    internal const uint MedicineOffset = AzaharDeadItems.BagOffset + 0x970;
    internal const uint HealRecordOffset = 0x1C8D8 + 11 * 4;
    public static readonly int MedicineSlots = ItemStorage6AO.Instance.GetItems(InventoryType.Medicine).Length;
    public static int MedicineLength => MedicineSlots * 4;
    // Pokémon Y: Medicine pocket at bag + 0x968 (MyItem6XY) and the records block at save + 0x1B818 (file 0x1E400),
    // found in RAM by the save file's first records.
    internal const uint KalosMedicineOffset = AzaharDeadItems.BagOffset + 0x968;
    internal const uint KalosHealRecordOffset = 0x1B818 + 11 * 4;
    public static readonly int KalosMedicineSlots = ItemStorage6XY.Instance.GetItems(InventoryType.Medicine).Length;
    internal static uint MedicineOffsetOf(bool kalos) => kalos ? KalosMedicineOffset : MedicineOffset;
    internal static uint HealRecordOffsetOf(bool kalos) => kalos ? KalosHealRecordOffset : HealRecordOffset;
    public static int MedicineLengthOf(bool kalos) => (kalos ? KalosMedicineSlots : MedicineSlots) * 4;

    public ushort Item { get; }
    public int Charges { get; }

    private AzaharVials(ushort item, int charges) => (Item, Charges) = (item, charges);

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Viales.txt");

    public static AzaharVials? Load(string romPath)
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

    public static AzaharVials? Parse(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[0] == "viales" &&
                ushort.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var item) &&
                int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var charges) &&
                item is > 0 and < 1000 && charges is > 0 and < 100)
                return new AzaharVials(item, charges);
        }
        return null;
    }

    // Vials in the Medicine pocket.
    public int Count(ReadOnlySpan<byte> pocket)
    {
        int count = 0;
        for (int offset = 0; offset + 4 <= pocket.Length; offset += 4)
            if (ReadUInt16LittleEndian(pocket[offset..]) == Item)
                count += ReadUInt16LittleEndian(pocket[(offset + 2)..]);
        return count;
    }

    // Sets the Vials back to their charges: their own entry, else the first free one. Returns the changed entry
    // offset, or -1 when nothing changed (already full, or no room).
    public int Refill(Span<byte> pocket)
    {
        int free = -1;
        for (int offset = 0; offset + 4 <= pocket.Length; offset += 4)
        {
            ushort id = ReadUInt16LittleEndian(pocket[offset..]);
            ushort count = ReadUInt16LittleEndian(pocket[(offset + 2)..]);
            if (id == Item && count > 0)
            {
                if (count >= Charges) return -1;
                WriteUInt16LittleEndian(pocket[(offset + 2)..], (ushort)Charges);
                return offset;
            }
            if (free < 0 && (id == 0 || count == 0)) free = offset;
        }
        if (free < 0) return -1;
        WriteUInt16LittleEndian(pocket[free..], Item);
        WriteUInt16LittleEndian(pocket[(free + 2)..], (ushort)Charges);
        return free;
    }

    // Restores HP, status and PP of a party record (stored data and party stats, encrypted as in RAM). The base PP
    // come from the variant (its moves may have other PP); PP Ups are kept. Returns false when nothing changed.
    public static bool Heal(byte[] record, Func<int, int?>? basePp = null)
    {
        var pokemon = new PK6(record.ToArray());
        if (!pokemon.ChecksumValid || pokemon.Species is 0 or > BoundlessNumbers.LastSpecies || pokemon.IsEgg || pokemon.Stat_HPMax == 0)
            return false;
        bool changed = false;
        if (pokemon.Stat_HPCurrent != pokemon.Stat_HPMax)
        {
            pokemon.Stat_HPCurrent = pokemon.Stat_HPMax;
            changed = true;
        }
        if (pokemon.Status_Condition != 0)
        {
            pokemon.Status_Condition = 0;
            changed = true;
        }
        int[] movesKnown = [pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4];
        int[] ups = [pokemon.Move1_PPUps, pokemon.Move2_PPUps, pokemon.Move3_PPUps, pokemon.Move4_PPUps];
        int[] current = [pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP];
        for (int slot = 0; slot < 4; slot++)
        {
            int move = movesKnown[slot];
            if (move == 0) continue;
            int maximum = basePp?.Invoke(move) is int pp and > 0
                ? pp + ups[slot] * pp / 5
                : pokemon.GetMovePP((ushort)move, ups[slot]);
            if (maximum <= 0 || current[slot] == maximum) continue;
            current[slot] = maximum;
            changed = true;
        }
        (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = (current[0], current[1], current[2], current[3]);
        if (!changed) return false;
        pokemon.RefreshChecksum();
        pokemon.WriteEncryptedDataParty(record);
        return true;
    }
}
