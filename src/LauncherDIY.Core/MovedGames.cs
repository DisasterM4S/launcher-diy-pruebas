using System.Diagnostics;
using System.Text.Json;

namespace LauncherDIY.Core;

// What belongs to a game is kept under a key that depends on where its file is: when the file moves, all of it has to go behind.
public static class MovedGames
{
    // Only when it is the same file in another place. True when something was moved.
    public static bool Follow(string dataRoot, string oldPath, string newPath, string? emulator) =>
        File.Exists(newPath) && Carry(dataRoot, AzaharSaves.KeyAt(oldPath, newPath), newPath, emulator);

    public static bool Carry(string dataRoot, string oldKey, string romPath, string? emulator)
    {
        var key = AzaharSaves.Key(romPath);
        if (key == oldKey) return false;
        // A run already started with the new key is never written over: the older one stays where it was.
        var started = AzaharSaves.FindSave(emulator, romPath, Path.Combine(dataRoot, SafetyCopy.SaveFolder)) is not null || ArceusEden.HasSave(key);
        var moved = SafetyCopy.Rekey(dataRoot, oldKey, key, romPath, saveToo: !started);
        if (!started) moved |= AzaharSaves.ChangeOwner(emulator, romPath, oldKey);
        foreach (var name in new[] { "Salón de runs.json", "Pokédex personal.json", CardAlbum.FileName })
        {
            var file = Path.Combine(dataRoot, name);
            if (!File.Exists(file) || File.ReadAllText(file) is var text && !text.Contains($"\"{oldKey}\"", StringComparison.Ordinal)) continue;
            File.WriteAllText(file + ".tmp", text.Replace($"\"{oldKey}\"", $"\"{key}\""));
            File.Move(file + ".tmp", file, overwrite: true);
            moved = true;
        }
        return moved;
    }

    // The data folder took another name with games inside (those that came from another computer), and the library went on looking for them in the old one.
    // Before anything is read. It can be done as many times as wanted, and never stops the app from opening.
    public static void Mend(LibraryStore store, string dataRoot, string oldRoot, Func<LibraryState, string, string?> emulatorOf)
    {
        if (dataRoot.Equals(oldRoot, StringComparison.OrdinalIgnoreCase) || store.Peek() is not { } state) return;
        var (now, before) = (Path.GetFullPath(dataRoot) + Path.DirectorySeparatorChar, Path.GetFullPath(oldRoot) + Path.DirectorySeparatorChar);
        string Here(string path) => path.StartsWith(before, StringComparison.OrdinalIgnoreCase) && !File.Exists(path) && now + path[before.Length..] is var moved && File.Exists(moved) ? moved : path;
        try
        {
            var emulators = state.Emulators.ToDictionary(emulator => emulator.Key, emulator => Here(emulator.Value));
            var next = state with { Emulators = emulators, Games = state.Games.Select(game => Here(game.FilePath) is var path && path != game.FilePath ? game with { FilePath = path } : game).ToArray() };
            // Also those located by hand meanwhile: their save was left behind.
            foreach (var game in next.Games)
                if (game.FilePath.StartsWith(now, StringComparison.OrdinalIgnoreCase) && File.Exists(game.FilePath))
                    Follow(dataRoot, before + game.FilePath[now.Length..], game.FilePath, emulatorOf(next, game.PlatformId));
            // The last: if something failed before, it is all tried again the next time.
            if (next.Games.Zip(state.Games).Any(pair => pair.First.FilePath != pair.Second.FilePath) || emulators.Any(emulator => state.Emulators[emulator.Key] != emulator.Value)) store.Save(next);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { Trace.TraceWarning(error.Message); }
    }
}
