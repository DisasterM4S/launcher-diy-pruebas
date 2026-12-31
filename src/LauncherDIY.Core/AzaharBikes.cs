using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Omega Ruby gives one bike in Mauville and Rydel swaps it for the other. With "Las dos bicis", Launcher DIY adds
// the missing one to the Key Items pocket as soon as the bag holds one of them, so both can be used freely.
public static class AzaharBikes
{
    public const ushort MachBike = 718;
    public const ushort AcroBike = 719;
    // Key Items pocket: 0x640 bytes after the start of the bag (PKHeX MyItem6AO), 96 entries of item and count.
    internal const uint KeyPocketOffset = AzaharDeadItems.BagOffset + 0x640;
    internal const int KeyPocketLength = 0x180;

    // Adds the other bike to the first free entry when the pocket has exactly one; returns that entry's offset or -1.
    public static int Complete(Span<byte> pocket)
    {
        bool mach = false, acro = false;
        int free = -1;
        for (int offset = 0; offset + 4 <= pocket.Length; offset += 4)
        {
            ushort item = ReadUInt16LittleEndian(pocket[offset..]);
            ushort count = ReadUInt16LittleEndian(pocket[(offset + 2)..]);
            if (item == MachBike && count > 0) mach = true;
            else if (item == AcroBike && count > 0) acro = true;
            else if (item == 0 && free < 0) free = offset;
        }
        if (mach == acro || free < 0) return -1;
        WriteUInt16LittleEndian(pocket[free..], mach ? AcroBike : MachBike);
        WriteUInt16LittleEndian(pocket[(free + 2)..], 1);
        return free;
    }
}
