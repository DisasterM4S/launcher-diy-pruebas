namespace LauncherDIY.Core;

// Where the app has been opened from: it has to be able to change its own folder, to update itself and to install emulators.
public static class AppPlace
{
    // Compressed: opened inside its zip, in a copy that Windows deletes. Locked: a protected folder, like Program Files.
    public enum Kind { Good, Compressed, Locked }

    public static Kind Of(string folder) => IsTemporary(folder) ? Kind.Compressed : CanWrite(folder) ? Kind.Good : Kind.Locked;

    // The Explorer, 7-Zip and WinRAR open there what is pressed inside an archive.
    public static bool IsTemporary(string folder)
    {
        var place = Whole(folder);
        return new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp") }
            .Any(temporary => place.StartsWith(Whole(temporary), StringComparison.OrdinalIgnoreCase));

        static string Whole(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar;
    }

    public static bool CanWrite(string folder)
    {
        try
        {
            using var _ = new FileStream(Path.Combine(folder, $".diy-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
