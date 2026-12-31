using System.Text.Json;

namespace LauncherDIY.Core;

public sealed record LibraryLoadResult(LibraryState State, string? Warning = null, bool IsReadOnly = false);

public sealed class LibraryStore(string filePath)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string path = Path.GetFullPath(filePath);

    private string BackupPath => path + ".bak";

    public LibraryLoadResult Load()
    {
        try
        {
            return new LibraryLoadResult(Read(path));
        }
        catch (FileNotFoundException)
        {
            return LoadBackup();
        }
        catch (DirectoryNotFoundException)
        {
            return new LibraryLoadResult(LibraryState.Empty);
        }
        catch (UnsupportedVersionException)
        {
            return new LibraryLoadResult(LibraryState.Empty,
                "La biblioteca pertenece a una versión más reciente. Actualiza Launcher DIY para abrirla.", true);
        }
        catch (JsonException)
        {
            try
            {
                File.Move(path, $"{path}.corrupt-{Guid.NewGuid():N}");
                return LoadBackup("Se conservó una copia de la biblioteca dañada.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return Unreadable();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }
    }

    // What Load would give when all is well, without mending anything. Null otherwise.
    internal LibraryState? Peek()
    {
        try { return Read(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or UnsupportedVersionException) { return null; }
    }

    public void Save(LibraryState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(file, state, Json);
                file.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
                File.Replace(temporary, path, BackupPath);
            else
                File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private LibraryLoadResult LoadBackup(string? warning = null)
    {
        try
        {
            return new LibraryLoadResult(Read(BackupPath), warning is null
                ? "Se ha recuperado la copia de seguridad de la biblioteca."
                : warning + " Se ha recuperado la copia de seguridad.");
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new LibraryLoadResult(LibraryState.Empty, warning);
        }
        catch (JsonException)
        {
            return new LibraryLoadResult(LibraryState.Empty,
                "No se pudo recuperar la copia de seguridad. Conserva los archivos de biblioteca para revisarlos.", true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UnsupportedVersionException)
        {
            return Unreadable();
        }
    }

    private static LibraryState Read(string source)
    {
        using var file = File.OpenRead(source);
        using var document = JsonDocument.Parse(file);
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var version) &&
            version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number) &&
            number > LibraryState.CurrentVersion)
        {
            throw new UnsupportedVersionException();
        }

        var state = root.Deserialize<LibraryState>(Json);

        if (state is null || state.Version != LibraryState.CurrentVersion ||
            state.Games is null || state.Emulators is null ||
            state.Games.Any(game => game is null || game.Id == Guid.Empty ||
                string.IsNullOrWhiteSpace(game.PlatformId) || !IsValidPath(game.FilePath)) ||
            state.Games.Select(game => game.Id).Distinct().Count() != state.Games.Count ||
            state.Emulators.Values.Any(path => !IsValidPath(path) || !LibraryState.IsExecutable(path)))
        {
            throw new JsonException("Invalid library");
        }

        return state;
    }

    private static bool IsValidPath(string? candidate) => !string.IsNullOrWhiteSpace(candidate) &&
        candidate.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathFullyQualified(candidate);

    private static LibraryLoadResult Unreadable() => new(LibraryState.Empty,
        "No se pudo leer la biblioteca. Comprueba el acceso a la carpeta de datos y vuelve a abrir la aplicación.", true);

    private sealed class UnsupportedVersionException : Exception;
}
