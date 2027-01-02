using System.Buffers.Binary;
using System.Text;
using Aliphaticus.KrakenDecoder;

namespace LauncherDIY.Arceus;

// The archives of the game (GFLXPACK). They come compressed with Oodle Kraken, which here is only read: what changes is
// written again without compression, and the rest stays as it was, byte for byte.
// The game ignores an entry that is not marked as Kraken, so the uncompressed ones go in Kraken blocks of raw data.
public sealed class GfPack
{
    private const int Entry = 0x18, RawBlock = 0x40000;
    private readonly byte[] source;
    private readonly int table;
    private readonly Dictionary<ulong, int> byPath = [];
    private readonly SortedDictionary<int, byte[]> changed = [];

    public int Count { get; }

    public GfPack(byte[] data)
    {
        source = data;
        if (data.Length < 0x28 || Encoding.ASCII.GetString(data, 0, 8) != "GFLXPACK") throw new InvalidDataException("No es un archivo de datos de Arceus.");
        Count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x10));
        table = checked((int)BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(0x18)));
        int paths = checked((int)BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(0x20)));
        for (int index = 0; index < Count; index++)
            byPath[BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(paths + index * 8))] = index;
    }

    public int IndexOf(string path) => byPath.GetValueOrDefault(Fnv(path), -1);

    public byte[] Read(int index)
    {
        if (changed.TryGetValue(index, out var mine)) return mine;
        var entry = source.AsSpan(table + index * Entry, Entry);
        int size = BinaryPrimitives.ReadInt32LittleEndian(entry[4..]), packed = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]),
            at = BinaryPrimitives.ReadInt32LittleEndian(entry[0x10..]);
        var data = source.AsSpan(at, packed);
        return entry[2] switch
        {
            0 => data.ToArray(),
            3 => Kraken.Decompress(data, size),
            var other => throw new InvalidDataException($"Compresión {other} desconocida."),
        };
    }

    public void Replace(int index, byte[] data) => changed[index] = data;

    public byte[] Write()
    {
        using var output = new MemoryStream(source.Length * 2);
        var head = source.AsSpan(0, table + Count * Entry).ToArray();
        output.Write(head);
        for (int index = 0; index < Count; index++)
        {
            while (output.Position % 0x10 != 0) output.WriteByte(0);
            var entry = head.AsSpan(table + index * Entry, Entry);
            int at = (int)output.Position;
            if (changed.TryGetValue(index, out var data))
            {
                entry[2] = 3;
                BinaryPrimitives.WriteInt32LittleEndian(entry[4..], data.Length);
                for (int from = 0; from < data.Length; from += RawBlock)
                {
                    output.Write([0xCC, 0x06]);
                    output.Write(data, from, Math.Min(RawBlock, data.Length - from));
                }
                BinaryPrimitives.WriteInt32LittleEndian(entry[8..], (int)output.Position - at);
            }
            else output.Write(source, BinaryPrimitives.ReadInt32LittleEndian(entry[0x10..]), BinaryPrimitives.ReadInt32LittleEndian(entry[8..]));
            BinaryPrimitives.WriteInt32LittleEndian(entry[0x10..], at);
        }
        output.Position = 0;
        output.Write(head);
        return output.ToArray();
    }

    // FNV-1a of 64 bits, the one the game uses for its paths and names.
    public static ulong Fnv(string text)
    {
        ulong hash = 0xCBF29CE484222645;
        foreach (char letter in text) hash = (hash ^ letter) * 0x00000100000001B3;
        return hash;
    }
}
