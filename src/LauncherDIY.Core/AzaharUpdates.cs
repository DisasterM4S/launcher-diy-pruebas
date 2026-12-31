using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

public sealed record AzaharPackage(Version Version, string Variant, string FolderName, Uri Download, long Bytes, string Sha256);

public static partial class EmulatorUpdates
{
    private const string AzaharExecutable = "azahar.exe";
    private const string AzaharReleasePath = "/azahar-emu/azahar/releases/download/";
    private const long MaximumExtractedAzaharBytes = 512L * 1024 * 1024;
    private static readonly Regex AzaharFolder = new(
        @"\Aazahar-windows-(?<variant>mxe|msvc)-(?<version>[0-9]+(?:\.[0-9]+){1,3})\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static (Version Version, string Variant)? ReadAzaharPortable(string? executable)
    {
        if (!string.Equals(Path.GetFileName(executable), AzaharExecutable, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(executable))
            return null;

        var match = AzaharFolder.Match(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(executable))) ?? "");
        if (!match.Success ||
            EmulatorUpdateCatalog.ParseVersion(match.Groups["version"].Value) is not { } version ||
            !IsX64Executable(executable))
            return null;

        return (version, match.Groups["variant"].Value.ToLowerInvariant());
    }

    private static AzaharPackage? FindAzaharPackage(string? executable, string tag, Version version, GitHubAsset[] assets) =>
        ReadAzaharPortable(executable) is { } local && local.Version < version
            ? AzaharPackageOf(local.Variant, tag, version, assets) : null;

    private static AzaharPackage? AzaharPackageOf(string variant, string tag, Version version, GitHubAsset[] assets)
    {
        var folder = $"azahar-windows-{variant}-{tag.TrimStart('v', 'V')}";
        return OfficialAsset(AzaharReleasePath, tag, folder + ".zip", assets) is var (download, bytes, sha256)
            ? new AzaharPackage(version, variant, folder, download, bytes, sha256) : null;
    }

    public static async Task<string> InstallAzaharAsync(string executable, AzaharPackage package, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress = null)
    {
        var current = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        var parent = Path.GetDirectoryName(current)!;
        var releaseFolder = AzaharFolder.Match(package.FolderName);
        if (ReadAzaharPortable(executable) is not { } local || local.Variant != package.Variant ||
            local.Version >= package.Version || !releaseFolder.Success ||
            releaseFolder.Groups["variant"].Value != package.Variant ||
            EmulatorUpdateCatalog.ParseVersion(releaseFolder.Groups["version"].Value) != package.Version)
            throw new InvalidOperationException("La instalación de Azahar necesita un ZIP compatible y más reciente.");

        foreach (var path in new[] { parent, current, executable })
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Actualiza esta carpeta vinculada desde las descargas oficiales.");
        }

        var destination = Path.Combine(parent, package.FolderName);
        if (Path.Exists(destination))
            throw new InvalidOperationException("Ya existe una carpeta para esta versión. Si está completa, selecciona su azahar.exe en los ajustes.");

        RequireClosedAzahar(executable);
        var suffix = Guid.NewGuid().ToString("N");
        var archive = Path.Combine(Path.GetTempPath(), $"LauncherDIY-azahar-{suffix}.zip");
        var staging = Path.Combine(parent, $".launcher-diy-azahar-{suffix}.tmp");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            await DownloadAsync(package.Download, package.Bytes, AzaharReleasePath, archive, timeout.Token, progress).ConfigureAwait(false);
            progress?.Report(new(EmulatorUpdatePhase.Verifying));
            await using var verified = File.OpenRead(archive);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(verified, timeout.Token).ConfigureAwait(false));
            if (!string.Equals(digest, package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El ZIP de Azahar no coincide con el SHA-256 oficial.");
            verified.Position = 0;

            Directory.CreateDirectory(staging);
            await ExtractAzaharAsync(verified, package.FolderName, staging, timeout.Token, progress).ConfigureAwait(false);
            if (!IsX64Executable(Path.Combine(staging, AzaharExecutable)))
                throw new InvalidDataException("El ZIP no contiene el ejecutable x64 esperado de Azahar.");

            RequireClosedAzahar(executable);
            var portableData = Path.Combine(current, "user");
            if (Directory.Exists(portableData))
            {
                progress?.Report(new(EmulatorUpdatePhase.CopyingData));
                await CopyPortableDirectoryAsync(portableData, Path.Combine(staging, "user"), timeout.Token)
                    .ConfigureAwait(false);
            }

            RequireClosedAzahar(executable);
            timeout.Token.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            return Path.Combine(destination, AzaharExecutable);
        }
        finally
        {
            DeleteTemporary(archive);
            try
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static async Task ExtractAzaharAsync(Stream input, string folder, string staging, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress = null)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is < 1 or > 2048)
            throw new InvalidDataException("El ZIP de Azahar contiene una distribución inesperada.");

        var prefix = folder + "/";
        var root = Path.TrimEndingDirectorySeparator(staging) + Path.DirectorySeparatorChar;
        var total = 0L;
        foreach (var entry in zip.Entries)
        {
            if (entry.Length < 0 || entry.Length > MaximumExtractedAzaharBytes - total)
                throw new InvalidDataException("Los archivos de Azahar superan el tamaño permitido.");
            total += entry.Length;
        }

        var reportInstall = ReportBytes(progress, EmulatorUpdatePhase.Installing, total);
        var extracted = 0L;
        foreach (var entry in zip.Entries)
        {
            cancellation.ThrowIfCancellationRequested();
            // The official ZIP of the msvc variant is made with Windows bars.
            var name = entry.FullName.Replace('\\', '/');
            if (name == prefix)
                continue;

            if (!name.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("El ZIP de Azahar contiene una carpeta inesperada.");

            var relative = name[prefix.Length..];
            if (relative.Contains(':') ||
                relative.TrimEnd('/').Split('/').Any(part => part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ')))
                throw new InvalidDataException("El ZIP de Azahar contiene una ruta no válida.");

            var path = Path.GetFullPath(Path.Combine(staging, relative));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El ZIP de Azahar contiene una ruta fuera de la carpeta de destino.");

            if (relative.EndsWith('/'))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await using var content = entry.Open();
            await CopyExactAsync(content, file, entry.Length, cancellation,
                reportInstall is null ? null : bytes => reportInstall(extracted + bytes)).ConfigureAwait(false);
            extracted += entry.Length;
        }
    }

    private static async Task CopyPortableDirectoryAsync(string source, string destination, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("La carpeta portátil de partidas contiene un vínculo que requiere una copia manual.");

        Directory.CreateDirectory(destination);
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
        {
            cancellation.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(path);
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("La carpeta portátil de partidas contiene un vínculo que requiere una copia manual.");

            var target = Path.Combine(destination, Path.GetFileName(path));
            if (attributes.HasFlag(FileAttributes.Directory))
            {
                await CopyPortableDirectoryAsync(path, target, cancellation).ConfigureAwait(false);
                continue;
            }

            await using var input = File.OpenRead(path);
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await input.CopyToAsync(output, cancellation).ConfigureAwait(false);
        }
    }

    private static bool IsX64Executable(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            using var reader = new PEReader(file);
            return reader.PEHeaders.PEHeader is not null && reader.PEHeaders.CoffHeader.Machine == Machine.Amd64;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return false;
        }
    }

    private static void RequireClosedAzahar(string executable)
    {
        if (EmulatorUpdateCatalog.IsRunning(executable))
            throw new InvalidOperationException("Cierra Azahar antes de instalar la actualización.");
    }
}
