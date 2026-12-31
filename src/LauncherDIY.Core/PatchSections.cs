using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace LauncherDIY.Core;

// The two ways in which xdelta compresses what a patch carries.

// LZMA: all the sections of the same kind are one .xz without end, cut where each window finishes. What one left is used by the next.
internal sealed class XzSections
{
    private const int States = 12, MaximumPast = 1 << 28;
    private const ushort Even = 1024;

    // The last bytes unpacked, that new ones copy. It goes round.
    private byte[] past = [];
    private int at;
    private long total;
    private bool started;

    // How likely each decision is, learnt while reading.
    private readonly ushort[] isMatch = new ushort[States << 4], isRepeat = new ushort[States], isNotLast = new ushort[States], isLong = new ushort[States << 4],
        isNotSecond = new ushort[States], isFourth = new ushort[States];
    private readonly ushort[] slots = new ushort[4 << 6], middle = new ushort[115], low = new ushort[16];
    private readonly Lengths newLengths = new(), repeatLengths = new();
    private ushort[] literals = [];
    private int previousBits, state;
    private uint literalMask, positionMask;
    private uint last, second, third, fourth;

    // Fills output with one section, that has to use the whole of input.
    public void Unpack(ReadOnlySpan<byte> input, Span<byte> output)
    {
        if (!started) input = Start(input);
        while (output.Length > 0)
        {
            var control = Take(ref input, 1)[0];
            if (control is 0 or > 2 and < 0x80) throw Damaged();
            var length = ((control < 0x80 ? 0 : control & 0x1F) << 16 | BinaryPrimitives.ReadUInt16BigEndian(Take(ref input, 2))) + 1;
            if (length > output.Length) throw Damaged();
            var piece = output[..length];
            output = output[length..];
            if (control is 1 or >= 0xE0) (at, total) = (0, 0);
            if (control < 0x80)
            {
                Take(ref input, length).CopyTo(piece);
                foreach (var value in piece) Keep(value);
                continue;
            }
            var packed = BinaryPrimitives.ReadUInt16BigEndian(Take(ref input, 2)) + 1;
            if (control >= 0xC0) Shape(Take(ref input, 1)[0]);
            if (control >= 0xA0) Reset();
            if (literals.Length == 0) throw Damaged();
            var reader = new Reader(Take(ref input, packed));
            Unpack(ref reader, piece);
        }
        if (input.Length > 0) throw Damaged();
    }

    // The headers of the file and of its only block, that tell how far back a copy can go.
    private ReadOnlySpan<byte> Start(ReadOnlySpan<byte> input)
    {
        if (!Take(ref input, 12).StartsWith((ReadOnlySpan<byte>)[0xFD, (byte)'7', (byte)'z', (byte)'X', (byte)'Z', 0])) throw Damaged();
        if (input.Length == 0) throw Damaged();
        var block = Take(ref input, (input[0] + 1) * 4);
        // One filter, that is LZMA2, and no sizes, that nobody knew yet.
        if (block[1] != 0 || block[2] != 0x21 || block[3] != 1 || block[4] > 40) throw Damaged();
        var size = (2L | block[4] & 1) << block[4] / 2 + 11;
        if (size > MaximumPast) throw Damaged();
        past = new byte[size];
        started = true;
        return input;
    }

    private void Shape(byte properties)
    {
        if (properties >= 9 * 5 * 5) throw Damaged();
        previousBits = properties % 9;
        var positionBits = properties / 9 % 5;
        literalMask = (1u << positionBits) - 1;
        positionMask = (1u << properties / 45) - 1;
        literals = new ushort[0x300 << previousBits + positionBits];
    }

    private void Reset()
    {
        foreach (var chances in new[] { isMatch, isRepeat, isNotLast, isLong, isNotSecond, isFourth, slots, middle, low, literals }) Array.Fill(chances, Even);
        newLengths.Reset();
        repeatLengths.Reset();
        state = 0;
        last = second = third = fourth = 0;
    }

    private void Unpack(ref Reader reader, Span<byte> output)
    {
        for (var done = 0; done < output.Length;)
        {
            var position = (int)((uint)total & positionMask);
            if (reader.Bit(ref isMatch[(state << 4) + position]) == 0)
            {
                Keep(output[done++] = Literal(ref reader));
                state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                continue;
            }
            int length;
            if (reader.Bit(ref isRepeat[state]) == 0)
            {
                (fourth, third, second) = (third, second, last);
                length = newLengths.Next(ref reader, position);
                last = Distance(ref reader, length);
                state = state < 7 ? 7 : 10;
            }
            else
            {
                if (reader.Bit(ref isNotLast[state]) == 0)
                {
                    if (reader.Bit(ref isLong[(state << 4) + position]) == 0)
                    {
                        Copy(1, output, ref done);
                        state = state < 7 ? 9 : 11;
                        continue;
                    }
                }
                else if (reader.Bit(ref isNotSecond[state]) == 0) (last, second) = (second, last);
                else if (reader.Bit(ref isFourth[state]) == 0) (last, second, third) = (third, last, second);
                else (last, second, third, fourth) = (fourth, last, second, third);
                length = repeatLengths.Next(ref reader, position);
                state = state < 7 ? 8 : 11;
            }
            Copy(length + 2, output, ref done);
        }
    }

    private byte Literal(ref Reader reader)
    {
        var before = total > 0 ? past[(at > 0 ? at : past.Length) - 1] : 0;
        var chances = literals.AsSpan(0x300 * (int)((((uint)total & literalMask) << previousBits) + (uint)(before >> 8 - previousBits)), 0x300);
        var symbol = 1;
        if (state >= 7)
        {
            // After a copy, the byte that would have come next helps to guess.
            int expected = past[Back(last)];
            while (symbol < 0x100)
            {
                var bit = expected >> 7 & 1;
                expected <<= 1;
                var real = reader.Bit(ref chances[(1 + bit << 8) + symbol]);
                symbol = symbol << 1 | real;
                if (real != bit) break;
            }
        }
        while (symbol < 0x100) symbol = symbol << 1 | reader.Bit(ref chances[symbol]);
        return (byte)symbol;
    }

    private uint Distance(ref Reader reader, int length)
    {
        var slot = reader.Tree(slots.AsSpan(Math.Min(length, 3) << 6, 64), 6);
        if (slot < 4) return (uint)slot;
        var bits = (slot >> 1) - 1;
        var distance = (2u | (uint)slot & 1) << bits;
        return slot < 14 ? distance + reader.Backwards(middle.AsSpan((int)distance - slot), bits)
            : distance + (reader.Plain(bits - 4) << 4) + reader.Backwards(low, 4);
    }

    private void Copy(int length, Span<byte> output, ref int done)
    {
        if (length > output.Length - done) throw Damaged();
        for (var from = Back(last); length > 0; length--)
        {
            Keep(output[done++] = past[from]);
            if (++from == past.Length) from = 0;
        }
    }

    private int Back(uint distance)
    {
        if (distance >= total || distance >= past.Length) throw Damaged();
        var from = at - (int)distance - 1;
        return from < 0 ? from + past.Length : from;
    }

    private void Keep(byte value)
    {
        past[at] = value;
        if (++at == past.Length) at = 0;
        total++;
    }

    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> input, int length)
    {
        if (length > input.Length) throw Damaged();
        var taken = input[..length];
        input = input[length..];
        return taken;
    }

    private static InvalidDataException Damaged() => new(RomPatch.Damaged);

    private sealed class Lengths
    {
        private readonly ushort[] choice = new ushort[2], shorter = new ushort[16 << 3], medium = new ushort[16 << 3], longer = new ushort[256];

        public void Reset()
        {
            foreach (var chances in new[] { choice, shorter, medium, longer }) Array.Fill(chances, Even);
        }

        public int Next(ref Reader reader, int position) => reader.Bit(ref choice[0]) == 0 ? reader.Tree(shorter.AsSpan(position << 3, 8), 3)
            : reader.Bit(ref choice[1]) == 0 ? 8 + reader.Tree(medium.AsSpan(position << 3, 8), 3)
            : 16 + reader.Tree(longer, 8);
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> input;
        private int at;
        private uint range = uint.MaxValue, code;

        public Reader(ReadOnlySpan<byte> input)
        {
            if (input.Length < 5 || input[0] != 0) throw Damaged();
            this.input = input;
            code = BinaryPrimitives.ReadUInt32BigEndian(input[1..]);
            at = 5;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int Bit(ref ushort chance)
        {
            var limit = (range >> 11) * chance;
            int bit;
            if (code < limit)
            {
                range = limit;
                chance += (ushort)(2048 - chance >> 5);
                bit = 0;
            }
            else
            {
                range -= limit;
                code -= limit;
                chance -= (ushort)(chance >> 5);
                bit = 1;
            }
            if (range < 1 << 24) Next();
            return bit;
        }

        // Bits that cannot be guessed.
        public uint Plain(int count)
        {
            uint value = 0;
            for (; count > 0; count--)
            {
                range >>= 1;
                value <<= 1;
                if (code >= range)
                {
                    code -= range;
                    value |= 1;
                }
                if (range < 1 << 24) Next();
            }
            return value;
        }

        public int Tree(Span<ushort> chances, int bits)
        {
            var node = 1;
            for (var bit = 0; bit < bits; bit++) node = node << 1 | Bit(ref chances[node]);
            return node - (1 << bits);
        }

        public uint Backwards(Span<ushort> chances, int bits)
        {
            uint value = 0;
            for (int node = 1, bit = 0; bit < bits; bit++)
            {
                var next = Bit(ref chances[node]);
                node = node << 1 | next;
                value |= (uint)next << bit;
            }
            return value;
        }

        private void Next()
        {
            if (at == input.Length) throw Damaged();
            range <<= 8;
            code = code << 8 | input[at++];
        }
    }
}

// "DJW", the Huffman codes of xdelta: up to eight tables, and which one is used in each stretch of the section.
internal static class DjwSection
{
    // The order in which the lengths of the codes are expected.
    private static ReadOnlySpan<byte> LengthOrder => [0, 4, 5, 6, 7, 8, 9, 10, 3, 11, 2, 12, 13, 1, 14, 15, 16, 17, 18, 19, 20];

    public static void Unpack(ReadOnlySpan<byte> input, Span<byte> output)
    {
        var bits = new Bits(input);
        var count = bits.Number(3) + 1;
        var stretch = count > 1 ? (bits.Number(5) + 1) * 5 : output.Length;

        // The lengths of the codes of each table are also written with codes.
        Span<byte> sizes = stackalloc byte[22];
        sizes.Clear();
        var written = bits.Number(4) + 7;
        for (var index = 0; index < written; index++) sizes[index] = (byte)bits.Number(4);
        var lengths = new byte[256 * count];
        Runs(ref bits, new(sizes), LengthOrder.ToArray(), lengths, 256);
        var tables = Enumerable.Range(0, count).Select(index => new Codes(lengths.AsSpan(256 * index, 256))).ToArray();

        var chosen = new byte[count > 1 ? (output.Length - 1) / stretch + 1 : 1];
        if (count > 1)
        {
            for (var index = 0; index <= count; index++) sizes[index] = (byte)bits.Number(3);
            Runs(ref bits, new(sizes[..(count + 1)]), [.. Enumerable.Range(0, count + 1).Select(index => (byte)index)], chosen, int.MaxValue);
        }

        for (var part = 0; output.Length > 0; part++)
        {
            if (chosen[part] >= count) throw Damaged();
            var table = tables[chosen[part]];
            var piece = output[..Math.Min(stretch, output.Length)];
            for (var index = 0; index < piece.Length; index++) piece[index] = (byte)table.Next(ref bits);
            output = output[piece.Length..];
        }
    }

    // Values by how recently they appeared, with the repetitions counted apart. What a byte does not use in one table (0), it does not use in the next ones.
    private static void Runs(ref Bits bits, Codes codes, byte[] recent, byte[] values, int table)
    {
        int repeat = 0, weight = 0, place = 0;
        for (var index = 0; index < values.Length;)
        {
            if (index >= table && values[index - table] == 0) values[index++] = 0;
            else if (repeat > 0)
            {
                values[index++] = recent[0];
                repeat--;
            }
            else if (place > 0)
            {
                if (place >= recent.Length) throw Damaged();
                var value = recent[place];
                Array.Copy(recent, 0, recent, 1, place);
                values[index++] = recent[0] = value;
                place = 0;
            }
            else if (codes.Next(ref bits) is var symbol && symbol > 1) (place, weight) = (symbol - 1, 0);
            else if (weight < 30) repeat = symbol + 1 << weight++;
            else throw Damaged();
        }
        if (repeat > 0) throw Damaged();
    }

    private static InvalidDataException Damaged() => new(RomPatch.Damaged);

    private sealed class Codes
    {
        private readonly int[] counts = new int[21];
        private readonly byte[] symbols;

        // Only the length of each code is written: those of the same length go one after another.
        public Codes(ReadOnlySpan<byte> lengths)
        {
            foreach (var length in lengths) counts[length]++;
            counts[0] = 0;
            symbols = new byte[counts.Sum()];
            var next = new int[21];
            for (var length = 1; length < 21; length++) next[length] = next[length - 1] + counts[length - 1];
            for (var symbol = 0; symbol < lengths.Length; symbol++)
                if (lengths[symbol] > 0) symbols[next[lengths[symbol]]++] = (byte)symbol;
        }

        public int Next(ref Bits bits)
        {
            int code = 0, first = 0, before = 0;
            foreach (var count in counts.AsSpan(1))
            {
                code = code << 1 | bits.Next();
                first <<= 1;
                if (code - first < count) return symbols[before + code - first];
                before += count;
                first += count;
            }
            throw Damaged();
        }
    }

    // The lowest bit of each byte goes first, and the highest of each number.
    private ref struct Bits(ReadOnlySpan<byte> input)
    {
        private readonly ReadOnlySpan<byte> input = input;
        private int at;

        public int Next()
        {
            if (at >> 3 >= input.Length) throw Damaged();
            var bit = input[at >> 3] >> (at & 7) & 1;
            at++;
            return bit;
        }

        public int Number(int count)
        {
            var value = 0;
            for (; count > 0; count--) value = value << 1 | Next();
            return value;
        }
    }
}
