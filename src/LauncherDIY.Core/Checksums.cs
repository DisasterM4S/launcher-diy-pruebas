namespace LauncherDIY.Core;

// The sums that patches and compressed files carry to know that nothing is spoiled.
internal static class Checksums
{
    // Eight bytes at a time: a game can have hundreds of megabytes.
    private static readonly uint[] Table = Build();

    // Goes on from a previous sum. The first one starts from zero.
    public static uint Crc32(uint sum, ReadOnlySpan<byte> data)
    {
        sum = ~sum;
        var table = Table;
        while (data.Length >= 8)
        {
            sum ^= (uint)(data[0] | data[1] << 8 | data[2] << 16 | data[3] << 24);
            sum = table[7 * 256 + (byte)sum] ^ table[6 * 256 + (byte)(sum >> 8)] ^ table[5 * 256 + (byte)(sum >> 16)] ^ table[4 * 256 + (int)(sum >> 24)] ^
                table[3 * 256 + data[4]] ^ table[2 * 256 + data[5]] ^ table[256 + data[6]] ^ table[data[7]];
            data = data[8..];
        }
        foreach (var value in data) sum = sum >> 8 ^ table[(byte)(sum ^ value)];
        return ~sum;
    }

    public static uint Crc32(Stream stream, long length, CancellationToken cancellation = default)
    {
        uint sum = 0;
        var buffer = new byte[1 << 18];
        while (length > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
            if (read == 0) throw new EndOfStreamException();
            sum = Crc32(sum, buffer.AsSpan(0, read));
            length -= read;
        }
        return sum;
    }

    public static uint Adler32(ReadOnlySpan<byte> data)
    {
        const uint Prime = 65521;
        uint low = 1, high = 0;
        while (data.Length > 0)
        {
            // As many as fit without overflowing.
            var part = data[..Math.Min(data.Length, 5552)];
            foreach (var value in part)
            {
                low += value;
                high += low;
            }
            low %= Prime;
            high %= Prime;
            data = data[part.Length..];
        }
        return high << 16 | low;
    }

    private static uint[] Build()
    {
        var table = new uint[8 * 256];
        for (uint index = 0; index < 256; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? value >> 1 ^ 0xEDB88320 : value >> 1;
            table[index] = value;
        }
        for (var index = 256; index < table.Length; index++) table[index] = table[index - 256] >> 8 ^ table[(byte)table[index - 256]];
        return table;
    }
}
