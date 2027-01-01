using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherDIY.Core;

// Only what changes from one version to the next: "Cambios 0.3.45 a 0.3.46.zip". The new files go whole, and those that
// are big and only change in part, as the pieces of the old one they keep and the bytes that are new.
// The files that do not change are listed as well, to be sure that this computer has them. The emulators are another
// matter: each one may have updated its own, so the newer ones in the full zip are only for whoever starts with it.
public static class UpdateChanges
{
    private const string Index = "cambios.json", Emulators = "Emuladores/";
    // The runtime of the randomizer: many files that never change.
    private const string Runtime = "RandomizadorPokemon/Java/";
    private const int Block = 64, Small = 256 * 1024;
    private const ulong Prime = 0x9E3779B97F4A7C15;

    private enum How { Same, Whole, Pieces }
    private sealed record Item(string Name, How How, long Size, string Hash, string? OldHash);
    private sealed record Manifest(string From, string To, IReadOnlyList<Item> Files);

    public static string NameOf(Version from, Version to) => $"Cambios {from.ToString(3)} a {to.ToString(3)}.zip";

    // From the full zips of two versions. Each one has a single folder inside.
    public static void Create(string oldZip, Version from, string newZip, Version to, string target)
    {
        using var older = ZipFile.OpenRead(oldZip);
        using var newer = ZipFile.OpenRead(newZip);
        static string Inside(string name) => name[(name.IndexOf('/') + 1)..];
        static byte[] Bytes(ZipArchiveEntry entry)
        {
            var bytes = new byte[entry.Length];
            using var stream = entry.Open();
            stream.ReadExactly(bytes);
            return bytes;
        }
        var before = older.Entries.Where(entry => !entry.FullName.EndsWith('/')).ToDictionary(entry => Inside(entry.FullName), StringComparer.OrdinalIgnoreCase);
        var files = new List<Item>();
        using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
        foreach (var entry in newer.Entries.Where(entry => !entry.FullName.EndsWith('/')))
        {
            var name = Inside(entry.FullName);
            if (name.StartsWith(Emulators, StringComparison.OrdinalIgnoreCase)) continue;
            var bytes = Bytes(entry);
            var hash = Hash(bytes);
            var old = before.TryGetValue(name, out var known) ? Bytes(known) : null;
            var oldHash = old is null ? null : Hash(old);
            // The small ones of the app always go: some computers have old ones that an update left behind, and this puts them right.
            var own = bytes.Length < Small && !name.StartsWith(Runtime, StringComparison.OrdinalIgnoreCase);
            var how = oldHash == hash && !own ? How.Same : old is null || bytes.Length < Small ? How.Whole : How.Pieces;
            files.Add(new(name, how, bytes.Length, hash, how == How.Pieces ? oldHash : null));
            if (how == How.Same) continue;
            using var output = zip.CreateEntry("archivos/" + name, CompressionLevel.SmallestSize).Open();
            if (how == How.Whole) output.Write(bytes);
            else Compare(old!, bytes, output);
        }
        using var index = zip.CreateEntry(Index).Open();
        JsonSerializer.Serialize(index, new Manifest(from.ToString(3), to.ToString(3), files));
    }

    // Leaves in the target the files that change, already whole and checked. It fails when this program is not exactly the old one.
    public static void Apply(string changes, Version from, Version to, string program, string target, CancellationToken cancellation = default)
    {
        using var zip = ZipFile.OpenRead(changes);
        Manifest? manifest;
        using (var index = (zip.GetEntry(Index) ?? throw new InvalidDataException("No es un archivo de cambios.")).Open()) manifest = JsonSerializer.Deserialize<Manifest>(index);
        if (manifest?.Files is not { Count: > 0 } files || manifest.From != from.ToString(3) || manifest.To != to.ToString(3)) throw new InvalidDataException("Los cambios son de otra versión.");
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
        foreach (var file in files)
        {
            cancellation.ThrowIfCancellationRequested();
            var place = Path.GetFullPath(Path.Combine(target, file.Name));
            if (!place.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Los cambios no son válidos.");
            var mine = Path.Combine(program, file.Name);
            if (file.How == How.Same)
            {
                if (!file.Name.StartsWith(Emulators, StringComparison.OrdinalIgnoreCase) && !Is(mine, file.Hash)) throw new InvalidDataException($"Este PC no tiene igual {file.Name}.");
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(place)!);
            using (var input = (zip.GetEntry("archivos/" + file.Name) ?? throw new InvalidDataException($"Falta {file.Name}.")).Open())
            using (var output = File.Create(place))
            {
                if (file.How == How.Whole) input.CopyTo(output);
                else
                {
                    if (!Is(mine, file.OldHash!)) throw new InvalidDataException($"Este PC no tiene igual {file.Name}.");
                    using var old = new FileStream(mine, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    Join(old, input, output, file.Size);
                }
            }
            if (!Is(place, file.Hash)) throw new InvalidDataException($"{file.Name} no ha quedado bien.");
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static bool Is(string path, string hash)
    {
        if (!File.Exists(path)) return false;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20);
        return Convert.ToHexString(SHA256.HashData(file)) == hash;
    }

    // Pairs of new bytes (how many, and they) and a piece of the old file (how long, and where), up to the end.
    private static void Compare(byte[] old, byte[] now, Stream output)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        // Where each block of the old one is, by its hash. The zeros, which are everywhere, only once.
        var blocks = new Dictionary<ulong, int>(old.Length / Block);
        for (var at = 0; at + Block <= old.Length; at += Block) blocks.TryAdd(Roll(old, at), at);
        ulong power = 1;
        for (var i = 1; i < Block; i++) power *= Prime;
        int written = 0, place = 0;
        var hash = now.Length >= Block ? Roll(now, 0) : 0;
        while (place + Block <= now.Length)
        {
            if (blocks.TryGetValue(hash, out var from) && old.AsSpan(from, Block).SequenceEqual(now.AsSpan(place, Block)))
            {
                var back = 0;
                while (back < from && back < place - written && old[from - back - 1] == now[place - back - 1]) back++;
                var length = Block + old.AsSpan(from + Block).CommonPrefixLength(now.AsSpan(place + Block));
                writer.Write7BitEncodedInt(place - back - written);
                writer.Write(now, written, place - back - written);
                writer.Write7BitEncodedInt(length + back);
                writer.Write7BitEncodedInt(from - back);
                written = place += length;
                if (place + Block <= now.Length) hash = Roll(now, place);
                continue;
            }
            if (place + Block < now.Length) hash = (hash - (now[place] + 1UL) * power) * Prime + now[place + Block] + 1UL;
            place++;
        }
        writer.Write7BitEncodedInt(now.Length - written);
        writer.Write(now, written, now.Length - written);
        writer.Write7BitEncodedInt(0);
    }

    private static ulong Roll(byte[] bytes, int at)
    {
        ulong hash = 0;
        foreach (var value in bytes.AsSpan(at, Block)) hash = hash * Prime + value + 1UL;
        return hash;
    }

    private static void Join(Stream old, Stream changes, Stream output, long size)
    {
        using var reader = new BinaryReader(new BufferedStream(changes, 1 << 16));
        var buffer = new byte[1 << 16];
        long written = 0;
        void Copy(Stream from, int count)
        {
            if (count < 0 || (written += count) > size) throw new InvalidDataException("Los cambios no son válidos.");
            while (count > 0)
            {
                var part = Math.Min(count, buffer.Length);
                from.ReadExactly(buffer, 0, part);
                output.Write(buffer, 0, part);
                count -= part;
            }
        }
        do
        {
            Copy(reader.BaseStream, reader.Read7BitEncodedInt());
            var length = reader.Read7BitEncodedInt();
            if (length == 0) break;
            old.Position = reader.Read7BitEncodedInt();
            Copy(old, length);
        }
        while (true);
        if (written != size) throw new InvalidDataException("Los cambios no son válidos.");
    }
}
