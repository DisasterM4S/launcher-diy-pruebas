using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LauncherDIY.Core;

// melonDS and Azahar for a computer that does not have them, from the same official packages as their updates.
public static partial class EmulatorUpdates
{
    public static bool CanInstall(EmulatorUpdateSource source) =>
        source.GitHubRepository is EmulatorUpdateCatalog.MelonDsRepository or EmulatorUpdateCatalog.AzaharRepository;

    // The package to install from nothing: the architecture is that of Windows instead of that of the current copy.
    private static MelonDsPackage? FindNewMelonDs(string tag, Version version, GitHubAsset[] assets)
    {
        var architecture = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "aarch64" : "x86_64";
        return MelonDsPackageOf(architecture, tag, version, assets);
    }

    private static AzaharPackage? FindNewAzahar(string tag, Version version, GitHubAsset[] assets) =>
        AzaharPackageOf("msvc", tag, version, assets);

    // Leaves it in "Emuladores", next to the app, where it is found on its own. Returns the program.
    public static async Task<string> InstallNewAsync(EmulatorRelease release, string applicationDirectory, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress = null)
    {
        var (download, bytes, sha256, releasePath, destination, program) = release switch
        {
            { Azahar: { } azahar } => (azahar.Download, azahar.Bytes, azahar.Sha256, AzaharReleasePath,
                Path.Combine(applicationDirectory, "Emuladores", "Azahar", azahar.FolderName), AzaharExecutable),
            { Package: { } melon } => (melon.Download, melon.Bytes, melon.Sha256, MelonReleasePath,
                Path.Combine(applicationDirectory, "Emuladores", "melonDS"), MelonExecutable),
            _ => throw new InvalidOperationException("Esta publicación no se puede instalar desde aquí."),
        };
        if (Path.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new InvalidOperationException($"Ya hay archivos en «{destination}». Si está completo, elige su {program}.");

        var suffix = Guid.NewGuid().ToString("N");
        var archive = Path.Combine(Path.GetTempPath(), $"LauncherDIY-nuevo-{suffix}.zip");
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, $".launcher-diy-{suffix}.tmp");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            await DownloadAsync(download, bytes, releasePath, archive, timeout.Token, progress).ConfigureAwait(false);
            progress?.Report(new(EmulatorUpdatePhase.Verifying));
            await using var verified = File.OpenRead(archive);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(verified, timeout.Token).ConfigureAwait(false));
            if (!string.Equals(digest, sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El paquete descargado no coincide con el SHA-256 oficial.");
            verified.Position = 0;

            Directory.CreateDirectory(staging);
            if (release.Azahar is { } package)
                await ExtractAzaharAsync(verified, package.FolderName, staging, timeout.Token, progress).ConfigureAwait(false);
            else
                await ExtractMelonDsAsync(verified, staging, timeout.Token, progress).ConfigureAwait(false);
            var installed = Path.Combine(staging, program);
            if (release.Azahar is not null ? !IsX64Executable(installed)
                : ReadMelonDs(installed) is not { } build || build != (release.Package!.Version, release.Package.Architecture))
                throw new InvalidDataException("El paquete no contiene el programa esperado.");

            timeout.Token.ThrowIfCancellationRequested();
            if (Directory.Exists(destination)) Directory.Delete(destination);
            Directory.Move(staging, destination);
            return Path.Combine(destination, program);
        }
        finally
        {
            DeleteTemporary(archive);
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task ExtractMelonDsAsync(Stream archive, string folder, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        if ((zip.Entries.Count == 1 ? zip.Entries[0] : null) is not { FullName: MelonExecutable, Length: > 0 and <= MaximumPackageBytes } entry)
            throw new InvalidDataException("El ZIP de melonDS contiene una distribución diferente.");
        await using var input = entry.Open();
        await using var output = new FileStream(Path.Combine(folder, MelonExecutable), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await CopyExactAsync(input, output, entry.Length, cancellation, ReportBytes(progress, EmulatorUpdatePhase.Installing, entry.Length)).ConfigureAwait(false);
    }
}
