using System.Buffers.Binary;

namespace LauncherDIY.Core;

// The randomizer writes the game alone (NCCH, .cxi). SS Link asks for the whole cartridge (NCSD, .3ds or .cci).
public static class Pokemon3dsCartridge
{
    private const int Unit = 0x200;
    // Where the game starts in a cartridge, after its header and the information of the card.
    public const int GameAt = 0x4000;

    // Puts the header of a cartridge before the game, in the same file: it moves the game from its end, so that it takes
    // no more space. The result depends only on the game, whatever the original was. Cancelled halfway, the file is lost.
    public static async Task WrapAsync(string path, CancellationToken cancellation)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, useAsync: true);
        var game = new byte[Unit];
        if (await file.ReadAtLeastAsync(game, Unit, throwOnEndOfStream: false, cancellation).ConfigureAwait(false) < Unit ||
            !game.AsSpan(0x100, 4).SequenceEqual("NCCH"u8))
            throw new InvalidDataException("La variante no tiene el formato esperado.");

        long length = file.Length;
        var units = checked((uint)((length + Unit - 1) / Unit));
        file.SetLength(GameAt + (long)units * Unit);
        var buffer = new byte[8 << 20];
        for (long end = length; end > 0;)
        {
            int count = (int)Math.Min(buffer.Length, end);
            end -= count;
            file.Position = end;
            await file.ReadExactlyAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
            file.Position = end + GameAt;
            await file.WriteAsync(buffer.AsMemory(0, count), cancellation).ConfigureAwait(false);
        }
        file.Position = 0;
        await file.WriteAsync(Header(game, units), cancellation).ConfigureAwait(false);
    }

    // The signature stays empty: emulators do not check it.
    private static byte[] Header(byte[] game, uint units)
    {
        var header = new byte[GameAt];
        "NCSD"u8.CopyTo(header.AsSpan(0x100));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x104), GameAt / Unit + units);
        var title = game.AsSpan(0x118, 8);
        title.CopyTo(header.AsSpan(0x108));
        // The only partition: the game.
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x120), GameAt / Unit);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x124), units);
        game.AsSpan(0x160, 0x20).CopyTo(header.AsSpan(0x160)); // Hash of the extended header.
        header[0x18C] = 1; // Platform: Nintendo 3DS.
        header[0x18D] = 1; // Type of card.
        title.CopyTo(header.AsSpan(0x190));
        return header;
    }
}
