using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

namespace LauncherDIY.Core;

public sealed partial class RomPatch
{
    // The sum that the game would have in one of the old copies.
    private static uint? OldSum(FileStream rom, CancellationToken cancellation)
    {
        if (OldCopy.Of(rom.SafeFileHandle, rom.Length) is not { } old) return null;
        var (sum, data) = (0u, new byte[1 << 18]);
        for (long at = 0; at < rom.Length;)
        {
            cancellation.ThrowIfCancellationRequested();
            var read = RandomAccess.Read(rom.SafeFileHandle, data, at);
            if (read == 0) throw new EndOfStreamException();
            old.Change(at, data.AsSpan(0, read));
            sum = Checksums.Crc32(sum, data.AsSpan(0, read));
            at += read;
        }
        return sum;
    }

    // How the first copies that went around of some DS games differ from a good one. Many patches were made with them.
    // Those of Platinum, HeartGold… lack the signatures of the header, that only a DSi or a 3DS looks at.
    // Black and White have a part only for the DSi, the last one, that the old readers could not see: they got the same 4 KB again and again up to the end.
    private sealed class OldCopy
    {
        private const int SignaturesAt = 0x200, SignaturesEnd = 0x1000, RepeatedAt = 0x8000, RepeatedEnd = 0x9000;
        private readonly byte[]? repeated;
        private readonly long from;

        private OldCopy(byte[]? repeated, long from) => (this.repeated, this.from) = (repeated, from);

        // Null if it is not a DS game or if its old copy would be the same.
        public static OldCopy? Of(SafeFileHandle file, long length)
        {
            var beginning = new byte[RepeatedEnd];
            for (int read = 0, more; read < beginning.Length; read += more)
                if ((more = RandomAccess.Read(file, beginning.AsSpan(read), read)) == 0) return null;
            // The sum of the logo, the same in every DS game.
            if (beginning[0x15C] != 0x56 || beginning[0x15D] != 0xCF) return null;
            if ((beginning[0x12] & 2) == 0) return beginning.AsSpan(SignaturesAt..SignaturesEnd).ContainsAnyExcept((byte)0) ? new(null, 0) : null;
            var from = BinaryPrimitives.ReadUInt16LittleEndian(beginning.AsSpan(0x92)) * 0x80000L;
            return from > 0 && from < length ? new(beginning[RepeatedAt..], from) : null;
        }

        // Leaves what was read from that place of a good copy as it is in the old one.
        public void Change(long at, Span<byte> data)
        {
            var end = at + data.Length;
            if (repeated is null)
            {
                var (first, last) = (Math.Max(at, SignaturesAt), Math.Min(end, SignaturesEnd));
                if (first < last) data[(int)(first - at)..(int)(last - at)].Clear();
                return;
            }
            for (var place = Math.Max(at, from); place < end;)
            {
                var piece = repeated.AsSpan((int)(place % repeated.Length));
                piece = piece[..(int)Math.Min(piece.Length, end - place)];
                piece.CopyTo(data[(int)(place - at)..]);
                place += piece.Length;
            }
        }
    }
}
