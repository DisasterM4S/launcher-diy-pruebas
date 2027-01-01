using System.Text;

namespace LauncherDIY.Core;

// What Azahar would refuse of a 3DS game, known before opening it.
public static class AzaharRom
{
    // Only when it is certain. Compressed games, homebrew and anything else that cannot be read here count as good.
    public static bool Encrypted(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var header = new byte[0x200];
            if (!Read(stream, 0, header)) return false;
            long start = 0;
            if (Magic(header) == "NCSD" && !Read(stream, start = (long)BitConverter.ToUInt32(header, 0x120) * 0x200, header)) return false;
            if (Magic(header) != "NCCH") return false;
            const int noCrypto = 4;
            if ((header[0x18F] & noCrypto) != 0 || BitConverter.ToUInt32(header, 0x180) == 0) return false;
            // Some tools decrypt without changing the mark. The id of the title is also inside what gets encrypted: it gives them away.
            var inside = new byte[8];
            return Read(stream, start + 0x200 + 0x1C8, inside) && BitConverter.ToUInt64(inside) != BitConverter.ToUInt64(header, 0x118);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string Magic(byte[] header) => Encoding.ASCII.GetString(header, 0x100, 4);

    private static bool Read(Stream stream, long from, byte[] into)
    {
        stream.Position = from;
        return stream.ReadAtLeast(into, into.Length, throwOnEndOfStream: false) == into.Length;
    }
}
