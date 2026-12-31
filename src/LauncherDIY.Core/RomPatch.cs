using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace LauncherDIY.Core;

public enum RomPatchKind { Ips, Ups, Bps, Xdelta }

// Exact: the patch names this game by its sum. Likely: the beginning comes out right with it.
// Unknown: the patch does not tell. Done: the game already has it.
public enum RomPatchFit { Exact, Likely, Unknown, Done, No }

// A hack or a translation as fans share it: a file with only the changes. The original game is only read, the patched one is a new file.
public sealed partial class RomPatch
{
    public static IReadOnlyList<string> Extensions { get; } = [".ips", ".bps", ".ups", ".xdelta", ".xdelta3", ".vcdiff"];

    internal const string Damaged = "El parche está dañado o incompleto. Vuelve a descargarlo.";
    private const string DoesNotFit = "El parche no encaja con este juego: está hecho para otra versión.";
    private const int Footer = 12;
    private const long LargestForIps = 512L << 20;

    private RomPatch(string path, RomPatchKind kind) => (FilePath, Kind) = (path, kind);

    public string FilePath { get; }

    public RomPatchKind Kind { get; }

    // What the patch says of the original. An IPS says nothing; an xdelta, only how much of it it uses.
    public long? SourceSize { get; private init; }

    public uint? SourceSum { get; private init; }

    public long MinimumSource { get; private init; }

    // The names of the files of the author, that some xdelta keep.
    public string? SourceName { get; private init; }

    public string? TargetName { get; private init; }

    public long? TargetSize { get; private init; }

    private uint? TargetSum { get; init; }

    // Up to where it writes. Only for an IPS.
    private long Reach { get; init; }

    // The games that a patch can change: in the other formats the game is compressed or encrypted.
    private static readonly string[] Changeable = [".gb", ".gbc", ".gba", ".nds", ".dsi", ".3ds", ".cci", ".cxi", ".iso"];

    public static bool CanChange(string romPath) => Changeable.Contains(Path.GetExtension(romPath), StringComparer.OrdinalIgnoreCase);

    public static bool IsPatch(string path)
    {
        if (Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return true;
        if (PlatformCatalog.All.Any(platform => platform.Accepts(path))) return false;
        try
        {
            using var file = File.OpenRead(path);
            return KindOf(file) is not null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // What it is, by its content: many come with the wrong ending.
    private static RomPatchKind? KindOf(FileStream file)
    {
        Span<byte> magic = stackalloc byte[5];
        var read = file.ReadAtLeast(magic, magic.Length, throwOnEndOfStream: false);
        file.Position = 0;
        magic = magic[..read];
        return magic.SequenceEqual("PATCH"u8) ? RomPatchKind.Ips : magic.StartsWith("UPS1"u8) ? RomPatchKind.Ups : magic.StartsWith("BPS1"u8) ? RomPatchKind.Bps
            : magic.StartsWith(VcdiffMagic) ? RomPatchKind.Xdelta : null;
    }

    private static ReadOnlySpan<byte> VcdiffMagic => [0xD6, 0xC3, 0xC4, 0x00];

    // Throws an InvalidDataException that can be shown if it is not a patch, is spoiled or is of a kind that is not understood.
    public static RomPatch Open(string path, CancellationToken cancellation = default)
    {
        using var file = Read(path);
        return Whole(() => KindOf(file) switch
        {
            RomPatchKind.Ips => OpenIps(file),
            RomPatchKind.Ups => OpenSummed(file, RomPatchKind.Ups, cancellation),
            RomPatchKind.Bps => OpenSummed(file, RomPatchKind.Bps, cancellation),
            RomPatchKind.Xdelta => OpenXdelta(file, cancellation),
            _ => throw new InvalidDataException("Este archivo no es un parche IPS, BPS, UPS o xdelta."),
        });
    }

    // One that ends too soon did not download whole.
    private static T Whole<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException(Damaged, error);
        }
    }

    // Which Pokémon game it asks for, when its sum is that of one of them.
    public string? Wanted => SourceSum is { } sum ? KnownRoms.NameOf(sum) : null;

    // A game against the patch. Version: which one it is, if its sum had to be looked at and is known.
    public sealed record Candidate(string RomPath, RomPatchFit Fit, string? Version, int Likeness);

    // The best first. Those that the patch does not tell apart, by how much of their name is in the names of the patch, and the original ones before those that already have another patch.
    public IReadOnlyList<Candidate> Compare(IEnumerable<string> games, string? archive = null, CancellationToken cancellation = default)
    {
        var names = Letters($"{Path.GetFileNameWithoutExtension(FilePath)} {Path.GetFileNameWithoutExtension(archive)} {SourceName}");
        var all = new List<Candidate>();
        foreach (var game in games)
        {
            try
            {
                var (fit, sum) = Look(game, cancellation);
                all.Add(new(game, fit, sum is { } known ? KnownRoms.NameOf(known) : null, Likeness(game, names)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        return all.OrderBy(game => game.Fit).ThenBy(game => PatchedGame.Of(game.RomPath) is not null).ThenByDescending(game => game.Likeness).ToList();
    }

    // "Emerald Kaizo" goes over Emerald, whatever the file of the game is called.
    private static int Likeness(string game, string names) => Words().Matches(GameCovers.WithoutAccents(Path.GetFileNameWithoutExtension(game)))
        .Select(word => word.Value.ToLowerInvariant()).Except(CommonWords).Append(PokemonGames.Recognize(game)?.ToLowerInvariant() ?? "")
        .Distinct().Where(word => word.Length > 0 && names.Contains(word, StringComparison.Ordinal)).Sum(word => word.Length);

    private static readonly string[] CommonWords = ["pokemon", "version", "edicion", "edition", "europe", "spain", "spanish", "espanol", "english"];

    private static string Letters(string text) => string.Concat(GameCovers.WithoutAccents(text).Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();

    [GeneratedRegex("[A-Za-z0-9]{3,}")]
    private static partial Regex Words();

    // Whether this is the game that the patch asks for.
    public RomPatchFit Fit(string romPath, CancellationToken cancellation = default) => Look(romPath, cancellation).Fit;

    private (RomPatchFit Fit, uint? Sum) Look(string romPath, CancellationToken cancellation)
    {
        using var rom = Read(romPath);
        // It only reaches the first 16 MB, and nobody makes a game more than four times bigger with it.
        if (Kind == RomPatchKind.Ips) return (rom.Length is 0 or > LargestForIps || Reach > rom.Length * 4 ? RomPatchFit.No : RomPatchFit.Unknown, null);
        if (Kind == RomPatchKind.Xdelta) return (rom.Length < MinimumSource ? RomPatchFit.No : Whole(() => FitStart(rom, cancellation)), null);
        if (rom.Length != SourceSize && rom.Length != TargetSize) return (RomPatchFit.No, null);
        var sum = Checksums.Crc32(rom, rom.Length, cancellation);
        if (rom.Length == SourceSize && (sum == SourceSum || OldSum(rom, cancellation) == SourceSum)) return (RomPatchFit.Exact, sum);
        return (rom.Length == TargetSize && sum == TargetSum ? RomPatchFit.Done : RomPatchFit.No, sum);
    }

    // Leaves the patched game in destination, that must not exist, only when it is whole and right.
    public void Apply(string romPath, string destination, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        destination = Path.GetFullPath(destination);
        if (File.Exists(destination)) throw new IOException("Ya hay un archivo con ese nombre.");
        var old = false;
        if (SourceSum is not null)
        {
            var (fit, sum) = Look(romPath, cancellation);
            if (fit != RomPatchFit.Exact) throw new InvalidOperationException(fit == RomPatchFit.Done ? "Ese juego ya lleva puesto el parche." : DoesNotFit);
            old = sum != SourceSum;
        }

        // In the same drive, so that putting it in its place is only a change of name.
        var staged = Path.Combine(Path.GetDirectoryName(destination)!, $".diy-parche-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var patch = Read(FilePath))
            using (var rom = Read(romPath))
            using (var output = new Output(staged, TargetSize ?? rom.Length, progress, cancellation))
            {
                var source = new Pages(rom.SafeFileHandle, rom.Length);
                if (Kind == RomPatchKind.Ips) ApplyIps(patch, rom, output);
                else if (Kind == RomPatchKind.Xdelta) ApplyXdelta(patch, source, output);
                else
                {
                    if (old) source.BecomeOld();
                    Read(patch, 4);
                    Number(patch);
                    Number(patch);
                    if (Kind == RomPatchKind.Ups) ApplyUps(patch, source, output);
                    else ApplyBps(patch, source, output);
                    output.Finish();
                    if (output.Length != TargetSize || output.Sum != TargetSum) throw new InvalidDataException(Damaged);
                }
                output.Finish();
            }
            cancellation.ThrowIfCancellationRequested();
            File.Move(staged, destination);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException(Damaged, error);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    // IPS: pieces of up to 64 KB, each with its place. It does not carry any sum.

    private static RomPatch OpenIps(FileStream file)
    {
        long end = 0;
        foreach (var record in IpsRecords(file))
        {
            end = Math.Max(end, record.At + record.Length);
            if (record.Fill is null) file.Seek(record.Length, SeekOrigin.Current);
        }
        if (end == 0) throw new InvalidDataException("El parche está vacío: no cambia nada.");
        return new(file.Name, RomPatchKind.Ips) { Reach = end };
    }

    // Fill: the value repeated in the whole piece. Without it, its bytes come next and who asks reads or skips them.
    private static IEnumerable<(long At, int Length, byte? Fill)> IpsRecords(FileStream file)
    {
        const int End = 0x454F46;
        var number = new byte[3];
        file.Position = 5;
        while (true)
        {
            file.ReadExactly(number);
            var at = number[0] << 16 | number[1] << 8 | number[2];
            // "EOF" is also a possible place. At the end it can carry the size of the result.
            if (at == End && file.Length - file.Position is 0 or 3) yield break;
            file.ReadExactly(number, 0, 2);
            var length = number[0] << 8 | number[1];
            if (length > 0)
            {
                if (file.Length - file.Position < length) throw new EndOfStreamException();
                yield return (at, length, null);
                continue;
            }
            file.ReadExactly(number);
            yield return (at, number[0] << 8 | number[1], number[2]);
        }
    }

    private static void ApplyIps(FileStream patch, FileStream rom, Output output)
    {
        output.Copy(rom);
        var piece = new byte[ushort.MaxValue];
        foreach (var (at, length, fill) in IpsRecords(patch))
        {
            var data = piece.AsSpan(0, length);
            if (fill is { } value) data.Fill(value);
            else patch.ReadExactly(data);
            output.Replace(at, data);
        }
        if (patch.Position == patch.Length) return;
        var size = new byte[3];
        patch.ReadExactly(size);
        output.Cut(size[0] << 16 | size[1] << 8 | size[2]);
    }

    // UPS and BPS: both carry the size and the sum of the original, of the result and of the patch itself.

    private static RomPatch OpenSummed(FileStream file, RomPatchKind kind, CancellationToken cancellation)
    {
        if (file.Length < 4 + 2 + Footer) throw new EndOfStreamException();
        var sum = Checksums.Crc32(file, file.Length - 4, cancellation);
        file.Position = file.Length - Footer;
        var sums = new byte[Footer];
        file.ReadExactly(sums);
        if (BinaryPrimitives.ReadUInt32LittleEndian(sums.AsSpan(8)) != sum) throw new InvalidDataException(Damaged);
        file.Position = 4;
        return new(file.Name, kind)
        {
            SourceSize = Number(file), TargetSize = Number(file),
            SourceSum = BinaryPrimitives.ReadUInt32LittleEndian(sums), TargetSum = BinaryPrimitives.ReadUInt32LittleEndian(sums.AsSpan(4)),
        };
    }

    private static void ApplyUps(FileStream patch, Pages source, Output output)
    {
        var target = output.Expected;
        var piece = new byte[Pages.Size];
        long at = 0;
        Span<byte> one = stackalloc byte[1];

        while (patch.Position < patch.Length - Footer)
        {
            // How much is equal; from there on, the difference of each byte until a zero.
            Same(Number(patch));
            byte change;
            do
            {
                change = Byte(patch);
                one[0] = 0;
                if (at < source.Length) source.Read(at, one);
                one[0] ^= change;
                if (at++ < target) output.Write(one);
            }
            while (change != 0);
        }
        Same(target - at);

        // After the end of the original there are zeros. What goes beyond the result is only there to undo the patch.
        void Same(long length)
        {
            var end = at + length;
            while (at < Math.Min(end, target))
            {
                var data = piece.AsSpan(0, (int)Math.Min(piece.Length, Math.Min(end, target) - at));
                var known = (int)Math.Clamp(source.Length - at, 0, data.Length);
                if (known > 0) source.Read(at, data[..known]);
                data[known..].Clear();
                output.Write(data);
                at += data.Length;
            }
            at = Math.Max(at, end);
        }
    }

    private static void ApplyBps(FileStream patch, Pages source, Output output)
    {
        patch.Seek(Number(patch), SeekOrigin.Current);
        var piece = new byte[Pages.Size];
        long fromSource = 0, fromTarget = 0;
        while (patch.Position < patch.Length - Footer)
        {
            var action = Number(patch);
            var length = (action >> 2) + 1;
            if (length > output.Expected - output.Length) throw new InvalidDataException(Damaged);
            switch (action & 3)
            {
                case 0:
                    Copy(output.Length, length, source.Read);
                    break;
                case 1:
                    Copy(0, length, (_, data) => patch.ReadExactly(data));
                    break;
                case 2:
                    fromSource += Move(patch);
                    Copy(fromSource, length, source.Read);
                    fromSource += length;
                    break;
                default:
                    fromTarget += Move(patch);
                    // It can copy what it is writing itself, to repeat a pattern.
                    var distance = output.Length - fromTarget;
                    if (distance <= 0) throw new InvalidDataException(Damaged);
                    Copy(fromTarget, length, output.Read, distance);
                    fromTarget += length;
                    break;
            }
        }

        void Copy(long at, long length, ReadAt read, long limit = long.MaxValue)
        {
            while (length > 0)
            {
                var data = piece.AsSpan(0, (int)Math.Min(Math.Min(length, limit), piece.Length));
                read(at, data);
                output.Write(data);
                at += data.Length;
                length -= data.Length;
            }
        }
        static long Move(FileStream patch) => Number(patch) is var value && (value & 1) != 0 ? -(value >> 1) : value >> 1;
    }

    private delegate void ReadAt(long at, Span<byte> data);

    // How UPS and BPS write numbers.
    private static long Number(Stream patch)
    {
        long value = 0;
        for (var shift = 0; shift <= 49; shift += 7)
        {
            var next = Byte(patch);
            value += (long)(next & 0x7F) << shift;
            if ((next & 0x80) != 0) return value;
            value += 1L << shift + 7;
        }
        throw new InvalidDataException(Damaged);
    }

    private static byte Byte(Stream patch) => patch.ReadByte() is >= 0 and var value ? (byte)value : throw new EndOfStreamException();

    private static byte[] Read(Stream patch, int length)
    {
        var data = new byte[length];
        patch.ReadExactly(data);
        return data;
    }

    private static FileStream Read(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);

    // Any part of a file without having it whole in memory: patches jump around the game in tiny steps.
    private sealed class Pages(SafeFileHandle file, long length)
    {
        public const int Size = 1 << 16;
        private const int Slots = 1024;
        private readonly byte[]?[] pages = new byte[Slots][];
        private readonly long[] held = new long[Slots];
        private OldCopy? old;

        public long Length { get; set; } = length;

        // From now on the game is read as in the old copies. False if it already was, or if it would be the same.
        public bool BecomeOld()
        {
            if (old is not null) return false;
            old = OldCopy.Of(file, Length);
            Array.Clear(held);
            return old is not null;
        }

        public void Read(long at, Span<byte> data)
        {
            if (at < 0 || data.Length > Length - at) throw new InvalidDataException(DoesNotFit);
            while (data.Length > 0)
            {
                var (number, inside) = (at / Size, (int)(at % Size));
                var slot = number % Slots;
                var page = pages[slot] ??= new byte[Size];
                if (held[slot] != number + 1)
                {
                    held[slot] = 0;
                    for (int read = 0, more; read < Size && (more = RandomAccess.Read(file, page.AsSpan(read), number * Size + read)) > 0;) read += more;
                    old?.Change(number * Size, page);
                    held[slot] = number + 1;
                }
                var take = Math.Min(data.Length, Size - inside);
                page.AsSpan(inside, take).CopyTo(data);
                data = data[take..];
                at += take;
            }
        }
    }

    // The patched game while it is written, in order. What is already written can be read again.
    private sealed class Output : IDisposable
    {
        private readonly SafeFileHandle file;
        private readonly Pages written;
        private readonly byte[] page = new byte[Pages.Size];
        private readonly IProgress<double>? progress;
        private readonly CancellationToken cancellation;
        private int used;
        private double shown;

        public Output(string path, long expected, IProgress<double>? progress, CancellationToken cancellation)
        {
            file = File.OpenHandle(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, preallocationSize: expected);
            written = new(file, 0);
            Expected = expected;
            this.progress = progress;
            this.cancellation = cancellation;
        }

        public long Expected { get; }

        public long Length => written.Length + used;

        // Of what is written in order, up to the last call to Finish.
        public uint Sum { get; private set; }

        public void Write(ReadOnlySpan<byte> data)
        {
            while (data.Length > 0)
            {
                var take = Math.Min(data.Length, page.Length - used);
                data[..take].CopyTo(page.AsSpan(used));
                used += take;
                data = data[take..];
                if (used == page.Length) Finish();
            }
        }

        // Only whole pages are read again from the file, so none is remembered half written.
        public void Read(long at, Span<byte> data)
        {
            if (at < 0 || data.Length > Length - at) throw new InvalidDataException(Damaged);
            var before = (int)Math.Clamp(written.Length - at, 0, data.Length);
            if (before > 0) written.Read(at, data[..before]);
            if (before < data.Length) page.AsSpan((int)(at + before - written.Length), data.Length - before).CopyTo(data[before..]);
        }

        public void Finish()
        {
            cancellation.ThrowIfCancellationRequested();
            if (used == 0) return;
            var data = page.AsSpan(0, used);
            RandomAccess.Write(file, data, written.Length);
            Sum = Checksums.Crc32(Sum, data);
            written.Length += used;
            used = 0;
            if (Expected <= 0 || Math.Min(1, (double)written.Length / Expected) is var done && done < shown + 0.005) return;
            shown = done;
            progress?.Report(done);
        }

        public void Copy(FileStream source)
        {
            var piece = new byte[1 << 18];
            for (int read; (read = source.Read(piece)) > 0;) Write(piece.AsSpan(0, read));
            Finish();
        }

        public void Replace(long at, ReadOnlySpan<byte> data)
        {
            cancellation.ThrowIfCancellationRequested();
            RandomAccess.Write(file, data, at);
        }

        public void Cut(long length)
        {
            if (length < RandomAccess.GetLength(file)) RandomAccess.SetLength(file, length);
        }

        public void Dispose() => file.Dispose();
    }
}
