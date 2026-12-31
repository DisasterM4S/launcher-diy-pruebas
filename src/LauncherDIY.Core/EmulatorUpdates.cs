using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace LauncherDIY.Core;

public sealed record MelonDsPackage(Version Version, string Architecture, Uri Download, long Bytes, string Sha256);
public sealed record EmulatorRelease(string Tag, Version? Version, MelonDsPackage? Package, AzaharPackage? Azahar = null, MgbaPackage? Mgba = null)
{
    public bool Installs => Package is not null || Azahar is not null || Mgba is not null;
}

public enum EmulatorUpdatePhase { Downloading, Verifying, Installing, CopyingData }

public sealed record EmulatorUpdateProgress(EmulatorUpdatePhase Phase, int? Percent = null);

public static partial class EmulatorUpdates
{
    private const int MaximumPackageBytes = 128 * 1024 * 1024;
    private const string MelonExecutable = "melonDS.exe";
    private const string MelonReleasePath = "/melonDS-emu/melonDS/releases/download/";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = 2 * 1024 * 1024,
    };

    static EmulatorUpdates() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("LauncherDIY/1.0");

    public static async Task<EmulatorRelease> CheckLatestAsync(
        EmulatorUpdateSource source, string? executable, CancellationToken cancellation, bool install = false)
    {
        var uri = source.LatestReleaseApi
            ?? throw new InvalidOperationException("El proyecto no ofrece una consulta automática de versión.");
        using var response = await Http.GetAsync(uri, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellation).ConfigureAwait(false);
        if (release is not { Draft: false, Prerelease: false, Tag: { Length: > 0 and <= 100 } tag })
            throw new InvalidDataException("El proyecto no devolvió una publicación estable válida.");

        var version = source.GitHubRepository == EmulatorUpdateCatalog.FritchiiRepository
            ? EmulatorUpdateCatalog.ParseFritchiiVersion(tag.StartsWith("fritchii-v", StringComparison.OrdinalIgnoreCase) ? tag["fritchii-v".Length..] : tag)
            : EmulatorUpdateCatalog.ParseVersion(tag);
        var package = source.GitHubRepository == EmulatorUpdateCatalog.MelonDsRepository && version is not null
            ? install ? FindNewMelonDs(tag, version, release.Assets ?? []) : FindMelonDsPackage(executable, tag, version, release.Assets ?? [])
            : null;
        var azahar = source.GitHubRepository == EmulatorUpdateCatalog.AzaharRepository && version is not null
            ? install ? FindNewAzahar(tag, version, release.Assets ?? []) : FindAzaharPackage(executable, tag, version, release.Assets ?? [])
            : null;
        var mgba = source.GitHubRepository == EmulatorUpdateCatalog.MgbaRepository && version is not null && !install
            ? FindMgbaPackage(executable, tag, version, release.Assets ?? []) : null;
        return new EmulatorRelease(tag, version, package, azahar, mgba);
    }

    public static async Task<string> InstallMelonDsAsync(string executable, MelonDsPackage package, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress = null)
    {
        var initial = RequireMelonDs(executable, package);
        var archive = Path.Combine(Path.GetTempPath(), $"LauncherDIY-update-{Guid.NewGuid():N}.zip");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            await DownloadAsync(package.Download, package.Bytes, MelonReleasePath, archive, timeout.Token, progress).ConfigureAwait(false);
            progress?.Report(new(EmulatorUpdatePhase.Verifying));
            await using var downloaded = File.OpenRead(archive);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(downloaded, timeout.Token).ConfigureAwait(false));
            if (!string.Equals(digest, package.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("El paquete descargado no coincide con el SHA-256 oficial.");
            downloaded.Position = 0;

            using var updateLock = new FileStream(executable + ".launcher-diy-update.lock", FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            if (RequireMelonDs(executable, package) != initial)
                throw new InvalidOperationException("El ejecutable cambió. Vuelve a comprobar la versión antes de instalar.");
            return await ReplaceMelonDsAsync(executable, downloaded, package, timeout.Token, progress).ConfigureAwait(false);
        }
        finally
        {
            DeleteTemporary(archive);
        }
    }

    private static MelonDsPackage? FindMelonDsPackage(string? executable, string tag, Version version, GitHubAsset[] assets) =>
        File.Exists(executable) && ReadMelonDs(executable) is { } build && build.Version < version
            ? MelonDsPackageOf(build.Architecture, tag, version, assets) : null;

    private static MelonDsPackage? MelonDsPackageOf(string architecture, string tag, Version version, GitHubAsset[] assets)
    {
        var name = $"melonDS-{tag.TrimStart('v', 'V')}-windows-{architecture}.zip";
        return OfficialAsset(MelonReleasePath, tag, name, assets) is var (download, bytes, sha256)
            ? new MelonDsPackage(version, architecture, download, bytes, sha256) : null;
    }

    // Null when it is not in the release, or without what is needed to verify it.
    private static (Uri Download, long Bytes, string Sha256)? OfficialAsset(string releasePath, string tag, string name, GitHubAsset[] assets)
    {
        var asset = assets.FirstOrDefault(candidate => candidate.Name == name);
        var canonicalUrl = new Uri($"https://github.com{releasePath}{Uri.EscapeDataString(tag)}/{name}");
        if (asset is not { Bytes: > 0 and <= MaximumPackageBytes, Digest: { Length: 71 } digest } ||
            !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest.AsSpan(7).ToString().All(Uri.IsHexDigit) ||
            !Uri.TryCreate(asset.Url, UriKind.Absolute, out var download) || download != canonicalUrl)
        {
            return null;
        }

        return (canonicalUrl, asset.Bytes, digest[7..]);
    }

    private static (Version Version, string Architecture) RequireMelonDs(string executable, MelonDsPackage package)
    {
        if (!string.Equals(Path.GetFileName(executable), MelonExecutable, StringComparison.OrdinalIgnoreCase) ||
            ReadMelonDs(executable) is not { } build || build.Architecture != package.Architecture ||
            build.Version >= package.Version)
        {
            throw new InvalidOperationException("La instalación seleccionada necesita un paquete compatible y más reciente.");
        }

        if (File.GetAttributes(executable).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(Path.GetDirectoryName(executable)!).HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InvalidOperationException("Abre las descargas oficiales para actualizar esta carpeta vinculada.");
        }
        if (EmulatorUpdateCatalog.IsRunning(executable))
            throw new InvalidOperationException("Cierra melonDS antes de instalar la actualización.");
        return build;
    }

    private static (Version Version, string Architecture)? ReadMelonDs(string executable) => ReadBuild(executable, "melonDS");

    private static (Version Version, string Architecture)? ReadBuild(string executable, string product)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(executable);
            if (!string.Equals(info.ProductName, product, StringComparison.OrdinalIgnoreCase) ||
                EmulatorUpdateCatalog.InstalledVersion(executable) is not { } version)
                return null;

            using var stream = File.OpenRead(executable);
            using var reader = new PEReader(stream);
            var architecture = reader.PEHeaders.CoffHeader.Machine switch
            {
                Machine.Amd64 => "x86_64",
                Machine.Arm64 => "aarch64",
                _ => null,
            };
            return architecture is null ? null : (version, architecture);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or Win32Exception)
        {
            return null;
        }
    }

    private static async Task DownloadAsync(Uri destination, long bytes, string releasePath, string archive, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress)
    {
        if (destination.Scheme != Uri.UriSchemeHttps || destination.Host != "github.com" ||
            !destination.IsDefaultPort || destination.UserInfo.Length != 0 ||
            !destination.AbsolutePath.StartsWith(releasePath, StringComparison.Ordinal) ||
            bytes is <= 0 or > MaximumPackageBytes)
        {
            throw new InvalidDataException("La descarga no pertenece al canal oficial del emulador.");
        }

        var reportDownload = ReportBytes(progress, EmulatorUpdatePhase.Downloading, bytes);
        for (var hop = 0; hop < 4; hop++)
        {
            using var response = await Http.GetAsync(destination, HttpCompletionOption.ResponseHeadersRead, cancellation)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } redirect)
            {
                destination = new Uri(destination, redirect);
                if (destination.Scheme != Uri.UriSchemeHttps || !destination.IsDefaultPort ||
                    destination.UserInfo.Length != 0 ||
                    destination.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                {
                    throw new InvalidDataException("La descarga se redirigió fuera del canal oficial.");
                }
                continue;
            }

            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            await using var output = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await CopyExactAsync(input, output, bytes, cancellation, reportDownload).ConfigureAwait(false);
            return;
        }
        throw new InvalidDataException("El servidor redirigió la descarga demasiadas veces.");
    }

    private static async Task<string> ReplaceMelonDsAsync(
        string executable, Stream archive, MelonDsPackage package, CancellationToken cancellation,
        IProgress<EmulatorUpdateProgress>? progress)
    {
        var suffix = Guid.NewGuid().ToString("N");
        var staging = executable + $".{suffix}.tmp";
        var backup = executable + $".{suffix}.bak";
        try
        {
            using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
            var entry = zip.Entries.Count == 1 ? zip.Entries[0] : null;
            if (entry is not { FullName: MelonExecutable, Length: > 0 and <= MaximumPackageBytes })
                throw new InvalidDataException("El ZIP contiene una distribución diferente. Usa el paquete completo de las descargas oficiales.");

            var reportInstall = ReportBytes(progress, EmulatorUpdatePhase.Installing, entry.Length);
            await using (var input = entry.Open())
            await using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await CopyExactAsync(input, output, entry.Length, cancellation, reportInstall).ConfigureAwait(false);

            if (ReadMelonDs(staging) != (package.Version, package.Architecture))
                throw new InvalidDataException("La versión o arquitectura del ejecutable no coincide con la publicación.");
            RequireMelonDs(executable, package);
            cancellation.ThrowIfCancellationRequested();
            try
            {
                File.Replace(staging, executable, backup);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                RestorePreviousExecutable(executable, backup);
                throw;
            }
            return backup;
        }
        finally
        {
            DeleteTemporary(staging);
        }
    }

    private static void RestorePreviousExecutable(string executable, string backup)
    {
        // ReplaceFileW can move the original to its backup before an error moving the new file.
        if (File.Exists(executable) || !File.Exists(backup))
            return;

        try
        {
            File.Move(backup, executable);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"No se pudo restaurar el ejecutable. La copia original está en {backup}", error);
        }
    }

    private static async Task CopyExactAsync(Stream input, Stream output, long expected, CancellationToken cancellation,
        Action<long>? transferred = null)
    {
        var buffer = new byte[81920];
        var remaining = expected;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
        {
            remaining -= read;
            if (remaining < 0)
                throw new InvalidDataException("El tamaño del paquete no coincide con la publicación.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
            transferred?.Invoke(expected - remaining);
        }
        if (remaining != 0)
            throw new InvalidDataException("La descarga se recibió incompleta.");
    }

    private static Action<long>? ReportBytes(IProgress<EmulatorUpdateProgress>? progress, EmulatorUpdatePhase phase, long total)
    {
        if (progress is null)
            return null;

        var last = 0;
        progress.Report(new(phase, 0));
        return complete =>
        {
            var percent = total == 0 ? 100 : (int)Math.Clamp(complete * 100 / total, 0, 100);
            if (percent <= last)
                return;

            last = percent;
            progress.Report(new(phase, percent));
        };
    }

    private static void DeleteTemporary(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] GitHubAsset[]? Assets);

    private sealed record GitHubAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("size")] long Bytes,
        [property: JsonPropertyName("digest")] string? Digest,
        [property: JsonPropertyName("browser_download_url")] string? Url);
}
