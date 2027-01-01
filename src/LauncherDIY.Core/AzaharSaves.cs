using System.Security.Cryptography;
using System.Text;

namespace LauncherDIY.Core;

/// <summary>
/// Azahar keeps one save per title id, so every randomized copy of a game would share it.
/// Before each launch this swaps the title's save folder so that each ROM file has its own:
/// the current save is parked under its owner and the launched ROM's save (or none) is restored.
/// </summary>
public static class AzaharSaves
{
    // It keeps the name of before: it tells whose is the save that is in Azahar.
    private const string OwnerFile = "emuladordiy-partida.txt";

    // Beside the store of the saves. They are big, so the safety copies do not take them.
    internal const string StatesFolder = "Estados 3DS";

    public enum Outcome { Unchanged, Restored, Fresh }

    public static Outcome Prepare(string executable, string romPath, string storeRoot, bool skipIfRunning = true)
    {
        if (skipIfRunning && AzaharRpc.IsOpen())
            return Outcome.Unchanged;
        if (ReadTitleId(romPath) is not { } titleId)
            return Outcome.Unchanged;

        var titleDir = TitleDirectory(executable, titleId);
        var data = Path.Combine(titleDir, "data");
        var ownerPath = Path.Combine(titleDir, OwnerFile);
        var key = Key(romPath);
        var owner = File.Exists(ownerPath) ? File.ReadAllLines(ownerPath).FirstOrDefault()?.Trim() : null;
        if (owner == key)
            return Outcome.Unchanged;

        if (Directory.Exists(data) && Directory.EnumerateFileSystemEntries(data).Any())
        {
            if (string.IsNullOrEmpty(owner) && LastWrite(data) > File.GetLastWriteTimeUtc(romPath))
            {
                // A save from before this feature existed, written after this ROM was made: it is this ROM's.
                WriteOwner(ownerPath, key, romPath);
                return Outcome.Unchanged;
            }

            var park = Path.Combine(storeRoot, string.IsNullOrEmpty(owner)
                ? "sin-identificar-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                : owner);
            Directory.CreateDirectory(park);
            var parked = Path.Combine(park, "data");
            if (Directory.Exists(parked))
                Directory.Delete(parked, true);
            MoveDirectory(data, parked);
        }
        else if (Directory.Exists(data))
        {
            Directory.Delete(data, true);
        }

        var stored = Path.Combine(storeRoot, key, "data");
        var outcome = Outcome.Fresh;
        if (Directory.Exists(stored))
        {
            Directory.CreateDirectory(titleDir);
            MoveDirectory(stored, data);
            outcome = Outcome.Restored;
        }

        // The saved states go with it: in another variant they would bring back the game they were made in.
        var states = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(storeRoot))!, StatesFolder);
        if (!string.IsNullOrEmpty(owner)) MoveStates(SavedStates.OfAzahar(executable, titleId), Path.Combine(states, owner));
        if (Directory.Exists(Path.Combine(states, key)))
            MoveStates(Directory.GetFiles(Path.Combine(states, key), "*.cst"), Path.Combine(new AzaharConfig(executable).UserDirectory, "states"));

        Directory.CreateDirectory(titleDir);
        WriteOwner(ownerPath, key, romPath);
        Directory.CreateDirectory(Path.Combine(storeRoot, key));
        File.WriteAllText(Path.Combine(storeRoot, key, "rom.txt"), romPath + Environment.NewLine);
        return outcome;
    }

    /// <summary>A ROM is identified by its path and its last write, so regenerating it starts a new game.</summary>
    public static string Key(string romPath) => KeyAt(romPath, romPath);

    // The key that the file of now had when it was in another place.
    public static string KeyAt(string place, string file)
    {
        var info = new FileInfo(file);
        var text = $"{Path.GetFullPath(place).ToUpperInvariant()}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    }

    public static ulong? ReadTitleId(string romPath)
    {
        try
        {
            using var stream = File.OpenRead(romPath);
            var header = new byte[0x200];
            if (stream.Read(header, 0, header.Length) != header.Length)
                return null;
            long ncch = 0;
            var magic = Encoding.ASCII.GetString(header, 0x100, 4);
            if (magic == "NCSD")
            {
                ncch = (long)BitConverter.ToUInt32(header, 0x120) * 0x200;
                stream.Position = ncch;
                if (stream.Read(header, 0, header.Length) != header.Length)
                    return null;
                magic = Encoding.ASCII.GetString(header, 0x100, 4);
            }
            if (magic != "NCCH")
                return null;
            var id = BitConverter.ToUInt64(header, 0x118);
            return id >> 32 == 0x00040000 ? id : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static string SdmcDirectory(string executable) => new AzaharConfig(executable).SdmcDirectory;

    private static string TitleDirectory(string executable, ulong titleId) =>
        Path.Combine(SdmcDirectory(executable), "Nintendo 3DS", new string('0', 32), new string('0', 32), "title",
            ((uint)(titleId >> 32)).ToString("x8"), ((uint)titleId).ToString("x8"));

    // Folder of the game's own save (written when the player saves in the game), or null for a non-3DS file.
    public static string? SaveDataDirectory(string executable, string romPath) =>
        ReadTitleId(romPath) is { } titleId ? Path.Combine(TitleDirectory(executable, titleId), "data") : null;

    // The save file of this ROM, wherever it is now: in Azahar when it was the last one played, or parked in the store.
    // Null when it has none. Nothing is moved.
    public static string? FindSave(string? executable, string romPath, string storeRoot) =>
        SaveFile(executable, romPath, storeRoot) is { } file && File.Exists(file) ? file : null;

    // The same, but also where it would be written when there is none. Null for a non-3DS file.
    public static string? SaveFile(string? executable, string romPath, string storeRoot)
    {
        if (ReadTitleId(romPath) is not { } titleId) return null;
        var key = Key(romPath);
        if (executable is not null)
        {
            var titleDir = TitleDirectory(executable, titleId);
            var owner = Path.Combine(titleDir, OwnerFile);
            if (File.Exists(owner) && File.ReadLines(owner).FirstOrDefault()?.Trim() == key)
                return Path.Combine(titleDir, "data", "00000001", "main");
        }
        return Path.Combine(storeRoot, key, "data", "00000001", "main");
    }

    // The save that is in Azahar goes on being of the same game, which has another key now.
    internal static bool ChangeOwner(string? executable, string romPath, string oldKey)
    {
        if (executable is null || ReadTitleId(romPath) is not { } titleId) return false;
        var owner = Path.Combine(TitleDirectory(executable, titleId), OwnerFile);
        if (!File.Exists(owner) || File.ReadLines(owner).FirstOrDefault()?.Trim() != oldKey) return false;
        WriteOwner(owner, Key(romPath), romPath);
        return true;
    }

    // Whose is the save that Azahar has now for this game. Null when nobody has noted it.
    public static (string Key, string? Rom)? OwnerOf(string executable, string romPath)
    {
        if (ReadTitleId(romPath) is not { } titleId || Path.Combine(TitleDirectory(executable, titleId), OwnerFile) is var file && !File.Exists(file)) return null;
        var lines = File.ReadAllLines(file);
        return lines.FirstOrDefault()?.Trim() is { Length: > 0 } key ? (key, lines.Length > 1 ? lines[1].Trim() : null) : null;
    }

    // Without them the game can be played all the same.
    private static void MoveStates(IReadOnlyList<string> states, string folder)
    {
        foreach (var state in states)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.Move(state, Path.Combine(folder, Path.GetFileName(state)), overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning(error.Message);
            }
        }
    }

    private static DateTime LastWrite(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();

    private static void WriteOwner(string path, string key, string romPath) =>
        File.WriteAllLines(path, new[] { key, romPath });

    private static void MoveDirectory(string from, string to)
    {
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(from)), Path.GetPathRoot(Path.GetFullPath(to)),
                StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(from, to);
            return;
        }
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
        Directory.Delete(from, true);
    }
}
