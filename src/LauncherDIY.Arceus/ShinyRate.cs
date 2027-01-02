using System.Buffers.Binary;

namespace LauncherDIY.Arceus;

// Four times the rolls for a shiny, those that the game adds for research and mass outbreaks included: 1 in 1024 instead of 1 in 4096.
// It is in the program and not in its files, so it goes as a patch of Eden, which only works with the program it was made for.
public static class ShinyRate
{
    // That of the update 1.1.1, the last one.
    public const string Build = "AEE8F150DDA1B5A838806E1A5EA6827AD9F3C51E";

    public const string Name = Build + ".ips";

    // The two loops of rolls count up to w8. Instead, up to w8 * 4.
    private static readonly (uint Address, uint Instruction)[] Changes = [(0x2B8BC64, 0x6B08093F), (0x2B8C384, 0x6B080ABF)];

    public static byte[] Patch()
    {
        var patch = new List<byte>("IPS32"u8.ToArray());
        foreach (var (address, instruction) in Changes)
        {
            var one = new byte[10];
            // Eden counts from the header of the program.
            BinaryPrimitives.WriteUInt32BigEndian(one, address + 0x100);
            one[5] = 4;
            BinaryPrimitives.WriteUInt32LittleEndian(one.AsSpan(6), instruction);
            patch.AddRange(one);
        }
        patch.AddRange("EEOF"u8);
        return [.. patch];
    }
}
