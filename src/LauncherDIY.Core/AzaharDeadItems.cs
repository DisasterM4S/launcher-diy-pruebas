using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Permadeath sends fainted Pokémon to the Muertos box, where they can no longer be picked. Their held items
// go back to the bag instead of being lost: the item leaves the box record and joins its bag pocket.
public static class AzaharDeadItems
{
    internal const uint BoxOffset = 0x3B5EC; // Live save + record 0 of box 8 (Muertos).
    internal const uint BoxNameOffset = 0x3554 + 0xEE;
    internal const uint BagOffset = 0x2D8;
    internal const int Slots = 30;
    internal const int RecordSize = 232;
    internal const int BoxLength = Slots * RecordSize;
    internal const int BagLength = 0xB80;
    // First instruction of the permadeath transfer routine in the patched code.bin.
    internal const uint SignatureAddress = 0x00579A00;
    internal const uint Signature = 0xE92D5FF0;
    internal static readonly byte[] BoxName = "Muertos"u8.ToArray().SelectMany(c => new[] { c, (byte)0 }).ToArray();

    // Bag pockets that can hold a held item or a TM: offset from the bag start, as in PKHeX (MyItem6AO and MyItem6XY; the
    // live bag starts at BagOffset in both games). A pocket has one slot per item that may go in it.
    private static readonly (InventoryType Type, int Offset)[] Pockets =
        [(InventoryType.TMHMs, 0x7C0), (InventoryType.Medicine, 0x970), (InventoryType.Berries, 0xA70), (InventoryType.Items, 0)];
    private static readonly (InventoryType Type, int Offset)[] KalosPockets =
        [(InventoryType.TMHMs, 0x7C0), (InventoryType.Medicine, 0x968), (InventoryType.Berries, 0xA68), (InventoryType.Items, 0)];
    private static readonly (InventoryType Type, int Offset)[] PlatinumPockets =
        [(InventoryType.TMHMs, 0x35C), (InventoryType.Medicine, 0x51C), (InventoryType.Berries, 0x5BC), (InventoryType.Balls, 0x6BC), (InventoryType.BattleItems, 0x6F8), (InventoryType.Items, 0)];
    internal const int PlatinumBagLength = 0x770;
    // Boundless Black 2 keeps the TMs, which are more than those that fit in the pocket of the original, in a list of its own: it goes here behind the bag.
    internal const int UnovaBagLength = 0x9EC, UnovaMachines = 202;
    private static readonly (InventoryType Type, int Offset)[] UnovaPockets =
        [(InventoryType.TMHMs, UnovaBagLength), (InventoryType.Medicine, 0x7D8), (InventoryType.Berries, 0x898), (InventoryType.Items, 0)];

    // Whose bag it is.
    internal enum Bag { Hoenn, Kalos, Platinum, Unova, Hisui }

    // Leyendas Pokémon: Arceus: what the player carries, whose places are bought one by one, and behind it what waits in the trunk of the camps, where what is won goes.
    internal const int HisuiCarried = 675, HisuiStored = 180, HisuiBagLength = (HisuiCarried + HisuiStored) * 4;
    private static readonly (int Start, int Places)[] HisuiPockets = [(HisuiCarried * 4, HisuiStored), (0, HisuiCarried)];

    // Where to look: the start of each part and how many places it has.
    private static IEnumerable<(int Start, int Places)> Parts(Bag kind)
    {
        if (kind == Bag.Hisui) return HisuiPockets;
        var (storage, pockets) = Of(kind);
        return pockets.Select(pocket => (pocket.Offset, Places(kind, storage, pocket.Type)));
    }

    private static (IItemStorage Storage, (InventoryType Type, int Offset)[] Pockets) Of(Bag kind) => kind switch
    {
        Bag.Platinum => (ItemStorage4Pt.Instance, PlatinumPockets), Bag.Unova => (ItemStorage5B2W2.Instance, UnovaPockets), Bag.Kalos => (ItemStorage6XY.Instance, KalosPockets), _ => (ItemStorage6AO.Instance, Pockets),
    };

    // One place for each item that may go in it.
    private static int Places(Bag kind, IItemStorage storage, InventoryType type) => kind == Bag.Unova ? type switch
    {
        InventoryType.TMHMs => UnovaMachines, InventoryType.Medicine => 48, InventoryType.Berries => 64, _ => 310,
    } : kind != Bag.Platinum ? storage.GetItems(type).Length : type switch
    {
        InventoryType.TMHMs => 100, InventoryType.Medicine => 40, InventoryType.Berries => 64, InventoryType.Balls => 15, InventoryType.BattleItems => 30, _ => 165,
    };

    private static bool Goes(Bag kind, IItemStorage storage, InventoryType type, ushort item) =>
        storage.GetItems(type).Contains(item) || kind == Bag.Unova && type == InventoryType.TMHMs && BoundlessNumbers.IsMachine(item);

    // Returns the items taken from dead Pokémon. Records and bag entries are changed in place; written lists the
    // box slots and bag offsets that must be copied back to the game.
    public static List<ushort> Recover(Span<byte> box, Span<byte> bag, List<int> slots, List<int> bagEntries,
        bool kalos = false)
    {
        var recovered = new List<ushort>();
        for (int slot = 0; slot < Slots; slot++)
        {
            var record = box.Slice(slot * RecordSize, RecordSize);
            if (ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0) continue;
            var pokemon = new PK6(record.ToArray());
            if (!pokemon.ChecksumValid || pokemon.Species is 0 or > 721 || pokemon.HeldItem == 0) continue;
            ushort item = (ushort)pokemon.HeldItem;
            int entry = AddToBag(bag, item, kalos ? Bag.Kalos : Bag.Hoenn);
            if (entry < 0) continue; // Pocket full: try again later.
            pokemon.HeldItem = 0;
            pokemon.RefreshChecksum();
            pokemon.WriteEncryptedDataStored(record);
            slots.Add(slot);
            if (!bagEntries.Contains(entry)) bagEntries.Add(entry);
            recovered.Add(item);
        }
        return recovered;
    }

    // Adds one unit to the item's pocket and returns the changed entry offset, or -1 when it does not fit.
    internal static int AddToBag(Span<byte> bag, ushort item, Bag kind = Bag.Hoenn)
    {
        int start = HisuiPockets[0].Start, slots = HisuiPockets[0].Places, most = 999;
        if (kind != Bag.Hisui)
        {
            var (storage, pockets) = Of(kind);
            // What Platinum does not have, or has no place for, does not fit.
            if (kind == Bag.Platinum && !pockets.Any(pocket => storage.GetItems(pocket.Type).Contains(item))) return -1;
            (var type, start) = pockets.First(pocket => pocket.Type == InventoryType.Items ||
                Goes(kind, storage, pocket.Type, item));
            slots = Places(kind, storage, type);
            if (kind == Bag.Platinum && type == InventoryType.TMHMs) most = 99;
        }
        int free = -1;
        for (int index = 0; index < slots; index++)
        {
            int offset = start + index * 4;
            ushort id = ReadUInt16LittleEndian(bag[offset..]);
            ushort count = ReadUInt16LittleEndian(bag[(offset + 2)..]);
            if (id == item && count > 0)
            {
                if (count >= most) return -1;
                WriteUInt16LittleEndian(bag[(offset + 2)..], (ushort)(count + 1));
                return offset;
            }
            if (free < 0 && (id == 0 || count == 0)) free = offset;
        }
        if (free < 0) return -1;
        WriteUInt16LittleEndian(bag[free..], item);
        WriteUInt16LittleEndian(bag[(free + 2)..], 1);
        return free;
    }

    // Takes every unit of these items out of the bag. Those behind move up, as the game does, so that no gap is left among them.
    internal static void TakeFromBag(Span<byte> bag, IReadOnlySet<ushort> items, Bag kind = Bag.Hoenn)
    {
        foreach (var (start, places) in Parts(kind))
        {
            var pocket = bag.Slice(start, places * 4);
            int kept = 0;
            for (int from = 0; from < pocket.Length; from += 4)
            {
                ushort id = ReadUInt16LittleEndian(pocket[from..]);
                if (id != 0 && items.Contains(id)) continue;
                if (kept != from) pocket.Slice(from, 4).CopyTo(pocket[kept..]);
                kept += 4;
            }
            pocket[kept..].Clear();
        }
    }

    // How many of an item the bag has.
    internal static int CountInBag(ReadOnlySpan<byte> bag, ushort item, Bag kind = Bag.Hoenn)
    {
        int count = 0;
        foreach (var (start, places) in Parts(kind))
            for (int index = 0; index < places; index++)
                if (ReadUInt16LittleEndian(bag[(start + index * 4)..]) == item) count += ReadUInt16LittleEndian(bag[(start + index * 4 + 2)..]);
        return count;
    }

    public static string Name(ushort item) =>
        GameInfo.GetStrings("es").Item is var names && item < names.Count ? names[item] : $"objeto {item}";
}
