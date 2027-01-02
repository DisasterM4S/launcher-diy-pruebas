using System.IO.Compression;
using System.Text.Json;

namespace LauncherDIY.Arceus;

// A randomized copy: only the files that change, and which game they are for. Eden puts them over the original, which is not touched.
public sealed record ArceusVariant(string Title, string Original, long Size, uint Version)
{
    public const string Extension = ".diyswitch";
    // It only has what changes in the game: about eight megabytes.
    public const long MaximumSize = 20_000_000;
    private const string InfoEntry = "variante.json", FilesFolder = "romfs/", ProgramFolder = "exefs/";

    public static bool Is(string? path) => string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);

    // Null when it is not one, or is damaged.
    public static ArceusVariant? Read(string path)
    {
        if (!Is(path)) return null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            using var info = zip.GetEntry(InfoEntry)?.Open();
            return info is null ? null : JsonSerializer.Deserialize<ArceusVariant>(info);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null;
        }
    }

    // The types of each species, when they are not those of the original game. Null: they are, or nothing can be read.
    public static IReadOnlyDictionary<(int Species, int Form), int[]>? Types(string path)
    {
        if (!Is(path)) return null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            using var table = zip.GetEntry(FilesFolder + Traits.Personal)?.Open();
            if (table is null) return null;
            using var data = new MemoryStream();
            table.CopyTo(data);
            return FlatTable.Read(data.ToArray(), "PersonalTable").List("Table").Where(row => row["IsPresentInGame"] != 0)
                .ToDictionary(row => (row.Int("DexIndexNational"), row.Int("Form")), row => new[] { row.Int("Type1"), row.Int("Type2") }.Distinct().ToArray());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    // What it changes of the game, by its path in it.
    internal static Dictionary<string, byte[]> Files(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.Where(entry => entry.FullName.StartsWith(FilesFolder, StringComparison.Ordinal) && !entry.FullName.EndsWith('/')).ToDictionary(entry => entry.FullName[FilesFolder.Length..], entry =>
        {
            using var data = new MemoryStream();
            using var stream = entry.Open();
            stream.CopyTo(data);
            return data.ToArray();
        });
    }

    public static void Create(string path, string original, EdenFolder eden, long seed, IReadOnlySet<ArceusOption> options, CancellationToken cancellation)
    {
        using var game = new InstalledGame(original, eden);
        if (options.Contains(ArceusOption.ShinyRate) && !game.HasShinyRate) throw new GameUnreadableException("Más shiny solo funciona con la actualización 1.1.1 de Leyendas Pokémon: Arceus. Instálala en Eden o quita esa opción.");
        var files = ArceusRandomizer.Generate(game, seed, options, cancellation);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Add(InfoEntry, JsonSerializer.SerializeToUtf8Bytes(new ArceusVariant(SwitchTitle.Folder, Path.GetFullPath(original), new FileInfo(original).Length, game.Version)));
        foreach (var (name, data) in files)
        {
            cancellation.ThrowIfCancellationRequested();
            Add(FilesFolder + name, data);
        }
        if (options.Contains(ArceusOption.ShinyRate)) Add(ProgramFolder + ShinyRate.Name, ShinyRate.Patch());

        void Add(string name, byte[] data)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            // The same variant is always the same file.
            entry.LastWriteTime = new DateTimeOffset(2022, 1, 28, 0, 0, 0, TimeSpan.Zero);
            using var stream = entry.Open();
            stream.Write(data);
        }
    }

    // Puts its files in a folder of mods, and nothing else stays in it.
    public static void Unpack(string path, string folder)
    {
        folder = Path.GetFullPath(folder);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.Where(entry => (entry.FullName.StartsWith(FilesFolder, StringComparison.Ordinal) || entry.FullName.StartsWith(ProgramFolder, StringComparison.Ordinal)) && !entry.FullName.EndsWith('/')))
        {
            var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
            if (!target.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("La variante está dañada.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }
}
