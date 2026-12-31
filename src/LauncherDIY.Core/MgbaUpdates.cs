using System.Diagnostics;
using System.Security.Cryptography;

namespace LauncherDIY.Core;

public sealed record MgbaPackage(Version Version, string FolderName, Uri Download, long Bytes, string Sha256);

// mGBA comes in a 7z, that .NET does not read but the tar.exe of Windows does. It is updated in its own folder: what the
// player has there (settings, saves, shaders) is not in the package and stays where it was.
public static partial class EmulatorUpdates
{
    private const string MgbaExecutable = "mGBA.exe";
    private const string MgbaReleasePath = "/mgba-emu/mgba/releases/download/";
    private const string MgbaPortable = "portable.ini";
    private const long MaximumExtractedMgbaBytes = 512L * 1024 * 1024;

    // That of Windows 10 and of the first Windows 11 cannot open them.
    private static readonly Lazy<bool> Opens7z = new(() =>
    {
        try
        {
            using var tar = Process.Start(new ProcessStartInfo(WindowsTar.Program, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            return tar.StandardOutput.ReadToEnd().Contains("liblzma", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    });

    private static MgbaPackage? FindMgbaPackage(string? executable, string tag, Version version, GitHubAsset[] assets)
    {
        if (!File.Exists(executable) || ReadMgba(executable) is not { } local || local >= version || FromInstaller(executable) || !Opens7z.Value) return null;
        var folder = $"mGBA-{tag.TrimStart('v', 'V')}-win64";
        return OfficialAsset(MgbaReleasePath, tag, folder + ".7z", assets) is var (download, bytes, sha256) ? new(version, folder, download, bytes, sha256) : null;
    }

    private static Version? ReadMgba(string executable) => ReadBuild(executable, "mGBA") is { Architecture: "x86_64" } build ? build.Version : null;

    // Windows keeps the account of what its installer put there: the installer is what updates it.
    private static bool FromInstaller(string executable) => File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "unins000.exe"));

    // Returns the same program, already new.
    public static async Task<string> InstallMgbaAsync(string executable, MgbaPackage package, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress = null)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        var initial = RequireMgba(executable, package);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var updateLock = new FileStream(executable + ".launcher-diy-update.lock", FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        // In the same drive as the program, so that putting each file in its place is only a change of name.
        var staging = Path.Combine(folder, $".launcher-diy-{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(staging);
            var archive = Path.Combine(staging, "paquete.7z");
            await DownloadAsync(package.Download, package.Bytes, MgbaReleasePath, archive, timeout.Token, progress).ConfigureAwait(false);
            progress?.Report(new(EmulatorUpdatePhase.Verifying));
            // Open until the end: nobody can change it after it is verified.
            await using var verified = File.OpenRead(archive);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(verified, timeout.Token).ConfigureAwait(false));
            if (!string.Equals(digest, package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El paquete descargado no coincide con el SHA-256 oficial.");

            progress?.Report(new(EmulatorUpdatePhase.Installing));
            var fresh = await ExtractMgbaAsync(staging, "paquete.7z", package.FolderName, timeout.Token).ConfigureAwait(false);
            if (ReadMgba(Path.Combine(fresh, MgbaExecutable)) != package.Version)
                throw new InvalidDataException("El paquete no contiene el programa esperado.");
            if (RequireMgba(executable, package) != initial)
                throw new InvalidOperationException("El ejecutable cambió. Vuelve a comprobar la versión antes de instalar.");
            timeout.Token.ThrowIfCancellationRequested();
            ReplaceMgba(fresh, folder, PreviousFolder(folder, initial));
            return executable;
        }
        finally
        {
            DeleteFolder(staging);
        }
    }

    private static Version RequireMgba(string executable, MgbaPackage package)
    {
        if (!string.Equals(Path.GetFileName(executable), MgbaExecutable, StringComparison.OrdinalIgnoreCase) ||
            ReadMgba(executable) is not { } version || version >= package.Version || FromInstaller(executable))
            throw new InvalidOperationException("La instalación seleccionada necesita un paquete compatible y más reciente.");
        if (File.GetAttributes(executable).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(Path.GetDirectoryName(Path.GetFullPath(executable))!).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("Abre las descargas oficiales para actualizar esta carpeta vinculada.");
        if (EmulatorUpdateCatalog.IsRunning(executable))
            throw new InvalidOperationException("Cierra mGBA antes de instalar la actualización.");
        return version;
    }

    // Everything in the package goes inside one folder. The names are given from the place itself: tar.exe does not
    // have to understand whatever its path has. Returns that folder.
    public static async Task<string> ExtractMgbaAsync(string place, string archive, string folderName, CancellationToken cancellation)
    {
        const string Inside = "dentro";
        var target = Path.Combine(place, Inside);
        Directory.CreateDirectory(target);
        try
        {
            if (!await WindowsTar.RunAsync(place, ["-xf", archive, "-C", Inside], cancellation).ConfigureAwait(false))
                throw new InvalidDataException("Windows no pudo abrir el paquete de mGBA. Usa las descargas oficiales.");
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new InvalidOperationException("Este Windows no puede abrir el paquete de mGBA. Usa las descargas oficiales.", error);
        }

        var root = Path.Combine(target, folderName);
        var all = new DirectoryInfo(target).GetFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 });
        if (Directory.GetFileSystemEntries(target) is not [var only] || !string.Equals(only, root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(root) ||
            all.Length > 2048 || all.Any(item => item.Attributes.HasFlag(FileAttributes.ReparsePoint)) || all.OfType<FileInfo>().Sum(file => file.Length) > MaximumExtractedMgbaBytes)
            throw new InvalidDataException("El paquete de mGBA contiene una distribución inesperada.");
        return root;
    }

    private static string PreviousFolder(string folder, Version version)
    {
        var name = Path.Combine(folder, $"Versión anterior {EmulatorUpdateCatalog.DisplayVersion(version)}");
        var free = name;
        for (var number = 2; Path.Exists(free); number++) free = $"{name} ({number})";
        return free;
    }

    // Puts the new files in the folder and what was in their place in the other one. If one cannot be put, all goes back.
    public static void ReplaceMgba(string fresh, string folder, string previous)
    {
        var done = new Stack<(string From, string To)>();
        void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
            done.Push((from, to));
        }
        try
        {
            Directory.CreateDirectory(previous);
            // With its settings as they were, the previous one can still be opened from there.
            foreach (var settings in new[] { MgbaPortable, "config.ini", "qt.ini" })
                if (File.Exists(Path.Combine(folder, settings))) File.Copy(Path.Combine(folder, settings), Path.Combine(previous, settings));

            // The program goes last: until then this is still the previous version.
            foreach (var file in Directory.GetFiles(fresh, "*", SearchOption.AllDirectories)
                .OrderBy(file => Path.GetFileName(file).Equals(MgbaExecutable, StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetRelativePath(fresh, file);
                // It decides where the settings are: with a new one, a copy without it would lose sight of its own.
                if (name.Equals(MgbaPortable, StringComparison.OrdinalIgnoreCase)) continue;
                var target = Path.Combine(folder, name);
                // A folder as well: until 0.10 each shader was a folder and now it is a file with the same name.
                if (Path.Exists(target)) Move(target, Path.Combine(previous, name));
                Move(file, target);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try
            {
                while (done.TryPop(out var step))
                {
                    if (Directory.Exists(step.To)) Directory.Move(step.To, step.From);
                    else File.Move(step.To, step.From);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"No se pudo dejar mGBA como estaba. Los archivos anteriores están en «{previous}».", failure);
            }
            DeleteFolder(previous);
            throw;
        }
    }

    private static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
