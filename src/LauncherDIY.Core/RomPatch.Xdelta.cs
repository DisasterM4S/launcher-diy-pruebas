using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// VCDIFF (RFC 3284) as xdelta3 writes it: the result goes in windows, each one made of new bytes, repeated ones and copies of the original.
public sealed partial class RomPatch
{
    private const byte Djw = 1, Lzma = 2;
    private const int MaximumWindow = 1 << 29;

    private IReadOnlyList<Window> Windows { get; init; } = [];

    // What compresses the sections, if something does.
    private byte Compressor { get; init; }

    private List<(Window Window, Sections Sections)>? start;

    // At: where its three sections begin. The original part of a window can be, in theory, something already written of the result.
    private sealed record Window(long At, long SourceAt, long SourceLength, bool OfResult, int Length, byte Packed, int Data, int Steps, int Places, uint? Sum);

    private sealed record Sections(byte[] Data, byte[] Steps, byte[] Places);

    private enum StepKind : byte { None, Add, Fill, Copy }

    private readonly record struct Step(StepKind Kind, byte Length, byte Mode);

    private static readonly (Step First, Step Second)[] Codes = BuildCodes();

    // Each byte of the instructions is one step or two. Length 0: it is written after it.
    private static (Step, Step)[] BuildCodes()
    {
        var codes = new List<(Step, Step)>(256) { (new(StepKind.Fill, 0, 0), default) };
        for (byte add = 0; add <= 17; add++) codes.Add((new(StepKind.Add, add, 0), default));
        for (byte mode = 0; mode < 9; mode++)
        {
            codes.Add((new(StepKind.Copy, 0, mode), default));
            for (byte copy = 4; copy <= 18; copy++) codes.Add((new(StepKind.Copy, copy, mode), default));
        }
        for (byte mode = 0; mode < 9; mode++)
        for (byte add = 1; add <= 4; add++)
        for (byte copy = 4; copy <= (mode < 6 ? 6 : 4); copy++) codes.Add((new(StepKind.Add, add, 0), new(StepKind.Copy, copy, mode)));
        for (byte mode = 0; mode < 9; mode++) codes.Add((new(StepKind.Copy, 4, mode), new(StepKind.Add, 1, 0)));
        return [.. codes];
    }

    private static RomPatch OpenXdelta(FileStream file, CancellationToken cancellation)
    {
        file.Position = 4;
        var has = Byte(file);
        var compressor = (has & 1) != 0 ? Byte(file) : (byte)0;
        if ((has & ~5) != 0 || compressor is not (0 or Djw or Lzma))
            throw new InvalidDataException("Este parche xdelta está comprimido de una forma poco común y no se puede abrir aquí.");
        var (target, source) = (has & 4) != 0 ? Names(Read(file, Size(file, 1 << 20))) : (null, null);

        var windows = new List<Window>();
        long total = 0, needed = 0;
        while (file.Position < file.Length)
        {
            cancellation.ThrowIfCancellationRequested();
            var kind = Byte(file);
            if ((kind & ~7) != 0 || (kind & 3) == 3) throw new InvalidDataException(Damaged);
            long length = 0, at = 0;
            if ((kind & 3) != 0) (length, at) = (Base128(file), Base128(file));
            if ((kind & 1) != 0) needed = Math.Max(needed, at + length);
            // The size of all that comes next, that its parts already tell.
            Base128(file);
            var result = Size(file, MaximumWindow);
            var packed = Byte(file);
            int data = Size(file, MaximumWindow), steps = Size(file, MaximumWindow), places = Size(file, MaximumWindow);
            uint? sum = (kind & 4) != 0 ? BinaryPrimitives.ReadUInt32BigEndian(Read(file, 4)) : null;
            var end = file.Position + data + steps + places;
            if (end > file.Length || compressor == 0 && packed != 0) throw new EndOfStreamException();
            windows.Add(new(file.Position, at, length, (kind & 2) != 0, result, packed, data, steps, places, sum));
            file.Position = end;
            total += result;
        }
        if (total == 0) throw new EndOfStreamException();
        return new(file.Name, RomPatchKind.Xdelta) { Windows = windows, Compressor = compressor, TargetSize = total, MinimumSource = needed, TargetName = target, SourceName = source };
    }

    // "result//original/", as xdelta3 fills it if the author does not write something else. The latest ones add a sum to each name.
    private static (string? Target, string? Source) Names(byte[] header)
    {
        var parts = Encoding.UTF8.GetString(header).Split('/');
        return (parts.Length is 2 or 4 ? Name(parts[0]) : null, parts.Length == 4 ? Name(parts[2]) : null);

        static string? Name(string text) => NameSum().Replace(text[(text.LastIndexOf('\\') + 1)..], "").Trim() is { Length: > 1 and < 200 } name ? name : null;
    }

    [GeneratedRegex("#[0-9a-f]{64}$")]
    private static partial Regex NameSum();

    // Tries the first windows, until enough of the original has been used. A game that is not the right one gives another sum.
    private RomPatchFit FitStart(FileStream rom, CancellationToken cancellation)
    {
        const int Tries = 4, Enough = 1 << 18;
        if (start is null)
        {
            using var patch = Read(FilePath);
            var reader = new SectionReader(patch, Compressor);
            start = Windows.Take(Tries).TakeWhile(window => !window.OfResult).Select(window => (window, reader.Read(window))).ToList();
        }
        var source = new Pages(rom.SafeFileHandle, rom.Length);
        long used = 0;
        foreach (var (window, sections) in start)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!Fill(window, sections, source, source.Read, new byte[window.Length], out var copied)) return RomPatchFit.No;
            if (window.Sum is null) continue;
            used += copied;
            if (used >= Enough) break;
        }
        return used > 0 ? RomPatchFit.Likely : RomPatchFit.Unknown;
    }

    private void ApplyXdelta(FileStream patch, Pages source, Output output)
    {
        if (source.Length < MinimumSource) throw new InvalidDataException(DoesNotFit);
        var reader = new SectionReader(patch, Compressor);
        var all = new byte[Windows.Max(window => window.Length)];
        foreach (var window in Windows)
        {
            if (!Fill(window, reader.Read(window), source, window.OfResult ? output.Read : source.Read, all, out _)) throw new InvalidDataException(DoesNotFit);
            output.Write(all.AsSpan(0, window.Length));
        }
    }

    // False if it does not come out right, neither with the game as it is nor as the old copies had it. Those before this one were right, so they do not change.
    private static bool Fill(Window window, Sections sections, Pages source, ReadAt read, byte[] result, out long copied)
    {
        while (true)
        {
            copied = Decode(window, sections, read, result);
            if (window.Sum is not { } sum || Checksums.Adler32(result.AsSpan(0, window.Length)) == sum) return true;
            if (!source.BecomeOld()) return false;
        }
    }

    // Returns how many bytes are of the original.
    private static long Decode(Window window, Sections sections, ReadAt source, byte[] result)
    {
        var (data, steps, places) = sections;
        int inData = 0, inSteps = 0, inPlaces = 0, done = 0;
        long copied = 0;
        // The last places, that are cheaper to name again.
        var near = new long[4];
        var same = new long[3 * 256];
        var oldest = 0;
        while (inSteps < steps.Length)
        {
            var (first, second) = Codes[steps[inSteps++]];
            Do(first);
            if (second.Kind != StepKind.None) Do(second);
        }
        if (done != window.Length || inData != data.Length || inPlaces != places.Length) throw new InvalidDataException(Damaged);
        return copied;

        void Do(Step step)
        {
            var length = step.Length > 0 ? step.Length : Base128(steps, ref inSteps);
            if (length > window.Length - done) throw new InvalidDataException(Damaged);
            var into = result.AsSpan(done, (int)length);
            if (step.Kind == StepKind.Copy) Copy(Place(step.Mode), into);
            else if (step.Kind == StepKind.Fill) into.Fill(Take(data, ref inData, 1)[0]);
            else Take(data, ref inData, into.Length).CopyTo(into);
            done += into.Length;
        }

        // Places count the original part first and then what is done of the window.
        long Place(byte mode)
        {
            var here = window.SourceLength + done;
            var place = mode switch
            {
                0 => Base128(places, ref inPlaces),
                1 => here - Base128(places, ref inPlaces),
                < 6 => near[mode - 2] + Base128(places, ref inPlaces),
                _ => same[(mode - 6) * 256 + Take(places, ref inPlaces, 1)[0]],
            };
            if (place < 0 || place >= here) throw new InvalidDataException(Damaged);
            near[oldest] = place;
            oldest = (oldest + 1) % near.Length;
            same[place % same.Length] = place;
            return place;
        }

        void Copy(long place, Span<byte> into)
        {
            var at = done;
            if (place < window.SourceLength)
            {
                var part = (int)Math.Min(into.Length, window.SourceLength - place);
                source(window.SourceAt + place, into[..part]);
                copied += part;
                if (part == into.Length) return;
                into = into[part..];
                at += part;
                place += part;
            }
            // It can reach what it is writing itself, to repeat a pattern.
            var from = (int)(place - window.SourceLength);
            if (from + into.Length <= at) result.AsSpan(from, into.Length).CopyTo(into);
            else for (var index = 0; index < into.Length; index++) into[index] = result[from + index];
        }
    }

    // With LZMA each kind of section goes on from that of the window before, so windows are read in order.
    private sealed class SectionReader(FileStream patch, byte compressor)
    {
        private readonly XzSections[] kinds = [new(), new(), new()];

        public Sections Read(Window window)
        {
            patch.Position = window.At;
            return new(One(window.Data, 0), One(window.Steps, 1), One(window.Places, 2));

            byte[] One(int length, int kind)
            {
                var section = RomPatch.Read(patch, length);
                if ((window.Packed & 1 << kind) == 0) return section;
                var at = 0;
                var size = Base128(section, ref at);
                if (size is <= 0 or > MaximumWindow) throw new InvalidDataException(Damaged);
                var unpacked = new byte[size];
                if (compressor == Lzma) kinds[kind].Unpack(section.AsSpan(at), unpacked);
                else DjwSection.Unpack(section.AsSpan(at), unpacked);
                return unpacked;
            }
        }
    }

    private static ReadOnlySpan<byte> Take(byte[] data, ref int at, int length)
    {
        if (length > data.Length - at) throw new InvalidDataException(Damaged);
        at += length;
        return data.AsSpan(at - length, length);
    }

    // How VCDIFF writes numbers: the highest bits first.
    private static long Base128(byte[] data, ref int at)
    {
        long value = 0;
        for (var count = 0; count < 9; count++)
        {
            var next = Take(data, ref at, 1)[0];
            value = value << 7 | (long)(next & 0x7F);
            if ((next & 0x80) == 0) return value;
        }
        throw new InvalidDataException(Damaged);
    }

    private static long Base128(FileStream patch)
    {
        long value = 0;
        for (var count = 0; count < 8; count++)
        {
            var next = Byte(patch);
            value = value << 7 | (long)(next & 0x7F);
            if ((next & 0x80) == 0) return value;
        }
        throw new InvalidDataException(Damaged);
    }

    private static int Size(FileStream patch, int maximum) => Base128(patch) is var size && size <= maximum ? (int)size : throw new InvalidDataException(Damaged);
}
