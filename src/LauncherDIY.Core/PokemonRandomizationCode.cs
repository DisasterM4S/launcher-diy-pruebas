using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

// A randomization as a short text to pass to a friend: with the same original game it makes the same variant, byte
// for byte. "DIY-" and groups of five Crockford base 32 characters (no I, L, O or U, so it can be read aloud) with:
// format, engine revision, game, fingerprint of the original ROM, seed, options (one bit each) and a checksum.
public sealed record PokemonRandomizationCode(byte Revision, byte Game, uint Rom, long Seed, IReadOnlySet<PokemonOption> Options)
{
    // Raise it with any change that makes the engine give a different variant for the same seed and options (the
    // DiyPokemon*.java files, ZX itself or the PokemonGen* patches): older codes then warn. A check in qa watches it.
    public const byte CurrentRevision = 14;
    private const byte Format = 1;
    private const int FixedBytes = 14;
    private const string Prefix = "DIY";
    private const int MaximumDigits = 70;
    private const string Digits = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public override string ToString()
    {
        var bits = new byte[(Options.Count == 0 ? 0 : (int)Options.Max() / 8 + 1)];
        foreach (var option in Options)
            bits[(int)option / 8] |= (byte)(1 << ((int)option % 8));
        var data = new byte[FixedBytes + bits.Length];
        data[0] = Format;
        data[1] = Revision;
        data[2] = Game;
        data[3] = (byte)(Rom >> 16);
        data[4] = (byte)(Rom >> 8);
        data[5] = (byte)Rom;
        BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(6), Seed);
        bits.CopyTo(data, FixedBytes);
        byte[] whole = [.. data, .. Checksum(data)];

        var text = new StringBuilder(Prefix);
        int count = (whole.Length * 8 + 4) / 5;
        for (int digit = 0; digit < count; digit++)
        {
            int value = 0;
            for (int bit = digit * 5; bit < digit * 5 + 5; bit++)
                value = value << 1 | (bit < whole.Length * 8 ? whole[bit / 8] >> (7 - bit % 8) & 1 : 0);
            if (digit % 5 == 0) text.Append('-');
            text.Append(Digits[value]);
        }
        return text.ToString();
    }

    // Finds a code in any pasted text (a whole chat message, for example). Null when there is none or it has a mistake.
    public static PokemonRandomizationCode? Parse(string? text)
    {
        text ??= "";
        for (int start = text.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase); start >= 0;
             start = text.IndexOf(Prefix, start + 1, StringComparison.OrdinalIgnoreCase))
        {
            var digits = text[(start + Prefix.Length)..].TakeWhile(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-' ||
                    char.IsWhiteSpace(letter)).Where(char.IsAsciiLetterOrDigit).Take(MaximumDigits).Select(letter =>
                Digits.IndexOf(char.ToUpperInvariant(letter) switch { 'O' => '0', 'I' or 'L' => '1', var upper => upper })).ToList();
            // Words after the code can look like more of it: try the longest reading first.
            for (int length = digits.Count; length >= 20; length--)
                if (Read(digits.GetRange(0, length)) is { } code) return code;
        }
        return null;
    }

    private static PokemonRandomizationCode? Read(List<int> digits)
    {
        if (digits.Contains(-1)) return null;
        var whole = new byte[digits.Count * 5 / 8];
        // Each length of data has one length of text.
        if ((whole.Length * 8 + 4) / 5 != digits.Count || whole.Length < FixedBytes + 2) return null;
        for (int bit = 0; bit < digits.Count * 5; bit++)
        {
            int value = digits[bit / 5] >> (4 - bit % 5) & 1;
            if (bit < whole.Length * 8) whole[bit / 8] |= (byte)(value << (7 - bit % 8));
            else if (value != 0) return null;
        }
        var data = whole[..^2];
        if (data[0] != Format || !Checksum(data).AsSpan().SequenceEqual(whole.AsSpan(whole.Length - 2))) return null;
        var options = new HashSet<PokemonOption>();
        for (int option = 0; option < (data.Length - FixedBytes) * 8; option++)
            if ((data[FixedBytes + option / 8] >> (option % 8) & 1) != 0) options.Add((PokemonOption)option);
        return new PokemonRandomizationCode(data[1], data[2], (uint)(data[3] << 16 | data[4] << 8 | data[5]),
            BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(6)), options);
    }

    private static byte[] Checksum(byte[] data) => SHA256.HashData(data)[..2];

    // 24 bits that identify the original game: the same for every dump of the same edition, whatever its container or
    // padding. 0 when it cannot tell.
    public static uint Fingerprint(string romPath)
    {
        try
        {
            // What changes in this game depends on its update.
            if (SwitchTitle.IsArceus(romPath))
                using (var game = new InstalledGame(romPath, ArceusEden.Player()))
                    return Math.Max(1u, BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.ASCII.GetBytes($"{SwitchTitle.Folder} {game.Version}"))) >> 8);
            using var file = File.OpenRead(romPath);
            var header = new byte[0x200];
            if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length) return 0;
            byte[] hash;
            var extension = Path.GetExtension(romPath).ToLowerInvariant();
            if (extension is ".gb" or ".gbc" or ".gba")
            {
                file.Position = 0;
                hash = SHA256.HashData(file);
            }
            else if (extension is ".nds" or ".dsi" or ".srl")
            {
                // Trimmed dumps lack the padding after the used size.
                long used = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x80));
                if (used < header.Length || used > file.Length) return 0;
                file.Position = 0;
                hash = HashFirst(file, used);
            }
            else
            {
                if (Encoding.ASCII.GetString(header, 0x100, 4) == "NCSD")
                {
                    file.Position = (long)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x120)) * 0x200;
                    if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length) return 0;
                }
                if (Encoding.ASCII.GetString(header, 0x100, 4) != "NCCH") return 0;
                // Title id, product code and the hashes of its parts; not the flags that decrypting changes.
                hash = SHA256.HashData([.. header[0x118..0x120], .. header[0x150..0x180], .. header[0x1C0..0x200]]);
            }
            return Math.Max(1u, (uint)(hash[0] << 16 | hash[1] << 8 | hash[2]));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static byte[] HashFirst(Stream stream, long length)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        while (length > 0)
        {
            int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
            if (read == 0) break;
            hash.AppendData(buffer, 0, read);
            length -= read;
        }
        return hash.GetHashAndReset();
    }

    // Next to each variant, so its code can be shared later.
    public static string SidecarPath(string variantPath) => Path.Combine(Path.GetDirectoryName(variantPath)!,
        Path.GetFileNameWithoutExtension(variantPath) + " - Código.txt");

    public static PokemonRandomizationCode? OfVariant(string variantPath)
    {
        try
        {
            var path = SidecarPath(variantPath);
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
