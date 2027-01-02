using System.Text;

namespace LauncherDIY.Arceus;

// Whether a file of Switch has the game inside, told without its keys.
public static class SwitchTitle
{
    public const ulong Arceus = 0x01001F5010DFA000, ArceusUpdate = Arceus | 0x800;
    public const string Folder = "01001F5010DFA000";

    public static bool IsArceus(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".nsp" or ".xci")) return false;
        // The tickets have the number of the title in their name. A cartridge, or a copy without tickets, only has it in that of the file.
        if (extension == ".nsp" && Entries(path) is { Count: > 0 } entries && entries.Where(entry => entry.EndsWith(".tik", StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } tickets)
            return tickets.Any(ticket => ticket.StartsWith(Folder, StringComparison.OrdinalIgnoreCase));
        var name = Path.GetFileName(path);
        return name.Contains(Folder, StringComparison.OrdinalIgnoreCase) || name.Contains("Legends Arceus", StringComparison.OrdinalIgnoreCase) && !name.Contains("Update", StringComparison.OrdinalIgnoreCase);
    }

    // The names of what an NSP has inside.
    private static List<string> Entries(string path)
    {
        using var file = new BinaryReader(File.OpenRead(path), Encoding.ASCII);
        if (file.BaseStream.Length < 16 || file.ReadUInt32() != 0x30534650) return [];
        int count = file.ReadInt32(), length = file.ReadInt32();
        if (count is < 1 or > 4096 || length is < 1 or > 1 << 20 || 16 + count * 24L + length > file.BaseStream.Length) return [];
        file.ReadInt32();
        var table = file.ReadBytes(count * 24);
        var names = Encoding.ASCII.GetString(file.ReadBytes(length));
        return Enumerable.Range(0, count).Select(index => BitConverter.ToInt32(table, index * 24 + 16)).Where(at => at >= 0 && at < length).Select(at => names[at..].Split('\0')[0]).ToList();
    }
}
