namespace Aliphaticus.KrakenDecoder;

// The blocks of a Kraken stream: 256 KB each once read, one after another in the same window.
internal static class Kraken
{
    private const int BlockSize = 0x40000, WholeBlock = 0x3FFFF;

    public static byte[] Decompress(ReadOnlySpan<byte> source, int size)
    {
        var output = new byte[size];
        int from = 0;
        for (int at = 0; at < size;)
        {
            int length = Math.Min(BlockSize, size - at);
            if ((source[from] & 0x0F) != 0x0C || (source[from + 1] & 0x7F) != 6) throw new InvalidDataException("No es un bloque de Kraken.");
            bool stored = (source[from] & 0x40) != 0, checksums = (source[from + 1] & 0x80) != 0;
            from += 2;
            if (stored)
            {
                source.Slice(from, length).CopyTo(output.AsSpan(at));
                from += length;
            }
            else
            {
                int header = source[from] << 16 | source[from + 1] << 8 | source[from + 2], packed = (header & WholeBlock) + 1;
                from += 3;
                if ((header & WholeBlock) == WholeBlock)
                {
                    if (header >> 18 != 1) throw new InvalidDataException("Bloque de Kraken desconocido.");
                    output.AsSpan(at, length).Fill(source[from++]);
                }
                else
                {
                    if (checksums) from += 3;
                    if (packed == length) source.Slice(from, length).CopyTo(output.AsSpan(at));
                    else new KrakenQuantumCore(source.Slice(from, packed), output.AsSpan(0, at + length), at).Decode();
                    from += packed;
                }
            }
            at += length;
        }
        if (from != source.Length) throw new InvalidDataException("Sobran datos tras el último bloque de Kraken.");
        return output;
    }
}
