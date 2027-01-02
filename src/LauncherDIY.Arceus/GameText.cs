using System.Buffers.Binary;
using System.Text;

namespace LauncherDIY.Arceus;

// The message files of the game. A line is kept as the game has it, with its variables (0x10, count, code, arguments) as they are.
public static class GameText
{
    private const ushort FirstKey = 0x7C89, KeyStep = 0x2983, Variable = 0x10;
    private const int Lines = 0x14;

    // The number that a mark of the story has in the save.
    public static uint BlockKey(string name) => (uint)Hash(name);
    // And in the running game.
    public static ulong Hash(string name) => GfPack.Fnv(name);

    public static List<string> Read(byte[] data)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2));
        var lines = new List<string>(count);
        for (int line = 0; line < count; line++)
        {
            int at = 0x10 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(Lines + line * 8)), length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(Lines + line * 8 + 4));
            var text = new StringBuilder(length);
            var key = KeyOf(line);
            for (int letter = 0; letter < length; letter++, key = Next(key)) text.Append((char)(BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + letter * 2)) ^ key));
            // The last one is the end of the line.
            lines.Add(text.ToString(0, Math.Max(0, length - 1)));
        }
        return lines;
    }

    // The same file with other lines: as many as it had, each with its flags.
    public static byte[] Write(byte[] original, IReadOnlyList<string> lines)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(2));
        if (lines.Count != count) throw new ArgumentException("El texto no tiene las mismas líneas.");
        int length = Lines + count * 8;
        var starts = lines.Select(line => { int at = length; length += (line.Length + 1) * 2; length += length % 4; return at; }).ToArray();
        var data = new byte[length];
        original.AsSpan(0, Lines + count * 8).CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), length - 0x10);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x10), length - 0x10);
        for (int line = 0; line < count; line++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(Lines + line * 8), starts[line] - 0x10);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(Lines + line * 8 + 4), checked((ushort)(lines[line].Length + 1)));
            var key = KeyOf(line);
            for (int letter = 0; letter <= lines[line].Length; letter++, key = Next(key))
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(starts[line] + letter * 2), (ushort)((letter < lines[line].Length ? lines[line][letter] : 0) ^ key));
        }
        return data;
    }

    // Without its variables, for a name or to measure a line.
    public static string Plain(string line)
    {
        var text = new StringBuilder(line.Length);
        for (int at = 0; at < line.Length; at++)
            if (line[at] == Variable && at + 1 < line.Length) at += 1 + line[at + 1];
            else text.Append(line[at]);
        return text.ToString();
    }

    private static ushort KeyOf(int line) => unchecked((ushort)(FirstKey + KeyStep * line));
    private static ushort Next(ushort key) => (ushort)(key << 3 | key >> 13);
}
