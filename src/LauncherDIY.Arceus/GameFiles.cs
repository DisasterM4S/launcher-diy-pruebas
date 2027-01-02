namespace LauncherDIY.Arceus;

// The files of the game, by their path in it ("bin/pokemon/data/poke_add.bin").
public interface IGameFiles
{
    byte[] Read(string path);
    // The names of the files of a folder, in order.
    IReadOnlyList<string> List(string folder);
}

// Already out of the game, in a folder.
public sealed class FolderFiles(string root) : IGameFiles
{
    public byte[] Read(string path) => File.ReadAllBytes(Path.Combine(root, path));

    public IReadOnlyList<string> List(string folder) =>
        Directory.GetFiles(Path.Combine(root, folder)).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal).ToList();
}

// The files open while a variant is made: each one is read once, and what was changed is what goes to it.
internal sealed class OpenGame(IGameFiles files)
{
    public const string FieldPack = "bin/archive/field/resident_release.gfpak";

    private readonly Dictionary<string, (string Root, FlatTable Table, bool Packed)> tables = [];
    private readonly Dictionary<string, byte[]> raw = [];
    private readonly HashSet<string> changed = [];
    private readonly GfPack pack = new(files.Read(FieldPack));

    // A table of its own file, or of the pack of the field. Change is for the ones that are going to be touched.
    public FlatTable Open(string path, string root, bool change = false) => Open(path, root, change, false);
    public FlatTable Field(string path, string root, bool change = false) => Open(path, root, change, true);

    private FlatTable Open(string path, string root, bool change, bool packed)
    {
        if (!tables.TryGetValue(path, out var open))
            tables[path] = open = (root, FlatTable.Read(packed ? pack.Read(Index(path)) : files.Read(path), root), packed);
        if (change) changed.Add(path);
        return open.Table;
    }

    private int Index(string path) => pack.IndexOf(path) is >= 0 and var index ? index : throw new FileNotFoundException(path);

    public bool HasField(string path) => pack.IndexOf(path) >= 0;
    public IReadOnlyList<string> List(string folder) => files.List(folder);
    public byte[] Bytes(string path) => raw.TryGetValue(path, out var data) ? data : raw[path] = files.Read(path);

    public void Put(string path, byte[] data)
    {
        raw[path] = data;
        changed.Add(path);
    }

    public SortedDictionary<string, byte[]> Changed()
    {
        var result = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        bool field = false;
        foreach (var path in changed.Order(StringComparer.Ordinal))
            if (raw.TryGetValue(path, out var data)) result[path] = data;
            else if (tables[path].Packed) { pack.Replace(Index(path), tables[path].Table.Write()); field = true; }
            else result[path] = tables[path].Table.Write();
        if (field) result[FieldPack] = pack.Write();
        return result;
    }
}
