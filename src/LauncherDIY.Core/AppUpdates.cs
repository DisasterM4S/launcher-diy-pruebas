using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace LauncherDIY.Core;

// Updates of Launcher DIY itself, published as GitHub releases of Repository: tag "v0.3.14" with the full zip
// ("Launcher DIY 0.3.14 - ….zip", one "Launcher DIY/" folder inside) and its SHA-256 ("….zip.sha256").
// Until 0.3.43 it was called Emulador DIY, and those versions look for a zip with that name, which is no longer uploaded
// since 0.3.67 (Subir-Version.ps1 -ConAntiguo still makes it).
// Whoever has the version before downloads only "Cambios 0.3.45 a 0.3.46.zip" (UpdateChanges), and the full zip when that
// one is not there or does not fit.
// The zip is downloaded and checked, unpacked next to the user data, and a small script copies it over the
// program folder once the app has closed (installed emulators and local files there are kept), then reopens it.
public static class AppUpdates
{
    public const string Repository = "DisasterM4S/launcher-diy";
    private const string Folder = "Launcher DIY";

    public sealed record Package(Uri Zip, long Size, Uri? Checksum, string? Digest);

    public sealed record Release(Version Version, string Tag, Uri Zip, long Size, Uri? Checksum, string? Digest, string Notes, Package? Changes = null)
    {
        // What will be downloaded, if all goes well.
        public long Weight => Changes?.Size ?? Size;
    }

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LauncherDIY/1.0");
        return client;
    }

    public static Version Current
    {
        get
        {
            var text = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                       ?? "0.0.0";
            return Parse(text) ?? new Version(0, 0, 0);
        }
    }

    // "v0.3.14", "0.3.14+abc": 0.3.14. Versions are compared by each number (0.3.9 < 0.3.10).
    public static Version? Parse(string text)
    {
        text = text.Trim().TrimStart('v', 'V').Split('+', '-', ' ')[0];
        return Version.TryParse(text, out var version) ? version : null;
    }

    // The newest release when it is newer than this program; null otherwise or when GitHub cannot be reached.
    // Who tries the versions before (TestVersions) also gets those.
    public static async Task<Release?> CheckAsync(string dataRoot, CancellationToken cancellation)
    {
        var (published, release) = await LookAsync(Repository, cancellation).ConfigureAwait(false);
        var before = TestVersions.Read(dataRoot);
        if (!TestVersions.Joins(before, published, Current)) return release;
        if (before is null) TestVersions.Write(dataRoot, true);
        return TestVersions.Newest(release, (await LookAsync(TestVersions.Repository, cancellation).ConfigureAwait(false)).Newer);
    }

    // The last version of a repository, and its release when it is newer than this program.
    private static async Task<(Version? Last, Release? Newer)> LookAsync(string repository, CancellationToken cancellation)
    {
        try
        {
            using var response = await Http.GetAsync($"https://api.github.com/repos/{repository}/releases/latest", cancellation)
                .ConfigureAwait(false);
            // GitHub answers 60 API requests an hour per connection, shared with the emulator updates.
            if (!response.IsSuccessStatusCode) return await CheckWebAsync(repository, Current, cancellation).ConfigureAwait(false);
            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellation).ConfigureAwait(false);
            return release is null ? default : (Parse(release.TagName ?? ""), Pick(release, Current));
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return default;
        }
    }

    // The same check without the API: the "latest" page redirects to the tag, and the files have fixed names.
    public static async Task<(Version? Last, Release? Newer)> CheckWebAsync(string repository, Version current, CancellationToken cancellation)
    {
        using var page = await Http.GetAsync($"https://github.com/{repository}/releases/latest",
            HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        var tag = page.RequestMessage?.RequestUri?.Segments[^1] ?? "";
        if (!page.IsSuccessStatusCode || Parse(tag) is not { } version) return default;
        if (version <= current) return (version, null);
        var zip = new Uri($"https://github.com/{repository}/releases/download/{tag}/Launcher.DIY.{version}.-.Pokemon.Nuzlocke.zip");
        async Task<Package?> Look(Uri file)
        {
            using var head = await Http.SendAsync(new HttpRequestMessage(HttpMethod.Head, file), cancellation).ConfigureAwait(false);
            return head.IsSuccessStatusCode ? new(file, head.Content.Headers.ContentLength ?? 0, new Uri(file + ".sha256"), null) : null;
        }
        var changes = new Uri($"https://github.com/{repository}/releases/download/{tag}/{UpdateChanges.NameOf(current, version).Replace(' ', '.')}");
        return (version, await Look(zip).ConfigureAwait(false) is { } full
            ? new Release(version, tag, zip, full.Size, full.Checksum, null, "", await Look(changes).ConfigureAwait(false))
            : null);
    }

    public static Release? Pick(GitHubRelease release, Version current)
    {
        if (release.Draft || release.Prerelease || Parse(release.TagName ?? "") is not { } version || version <= current)
            return null;
        var assets = release.Assets ?? [];
        var zip = assets.FirstOrDefault(asset => asset.Name?.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) == true &&
                                                 asset.Name.StartsWith("Launcher", StringComparison.OrdinalIgnoreCase));
        if (zip?.Url is null) return null;
        Package Of(GitHubAsset asset) => new(new Uri(asset.Url!), asset.Size, assets.FirstOrDefault(other => other.Name == asset.Name + ".sha256")?.Url is { } url ? new Uri(url) : null,
            asset.Digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true ? asset.Digest[7..] : null);
        // GitHub puts dots where the name had spaces.
        var wanted = UpdateChanges.NameOf(current, version).Replace(' ', '.');
        var changes = assets.FirstOrDefault(asset => asset.Url is not null && wanted.Equals(asset.Name?.Replace(' ', '.'), StringComparison.OrdinalIgnoreCase));
        var full = Of(zip);
        return new Release(version, release.TagName!, full.Zip, full.Size, full.Checksum, full.Digest, release.Body ?? "", changes is null ? null : Of(changes));
    }

    // Downloads, checks and unpacks the release. Returns the folder with the files to put over the program.
    public static async Task<string> DownloadAsync(Release release, Version current, string programFolder, string dataRoot, IProgress<double> progress,
                                                   CancellationToken cancellation)
    {
        var work = Path.Combine(dataRoot, "Actualizacion");
        if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        Directory.CreateDirectory(work);
        var zipPath = Path.Combine(work, $"Launcher DIY {release.Version}.zip");
        var unpacked = Path.Combine(work, "nueva");
        var program = Path.Combine(unpacked, Folder);
        var done = false;
        if (release.Changes is { } changes)
        {
            try
            {
                await FetchAsync(changes, zipPath, progress, cancellation).ConfigureAwait(false);
                await Task.Run(() => UpdateChanges.Apply(zipPath, current, release.Version, programFolder, program, cancellation), cancellation).ConfigureAwait(false);
                done = true;
            }
            // Files changed by hand, for example: the full zip always works.
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or System.Text.Json.JsonException or FormatException)
            {
                Trace.TraceWarning(error.Message);
                if (Directory.Exists(unpacked)) Directory.Delete(unpacked, recursive: true);
            }
        }
        if (!done)
        {
            await FetchAsync(new(release.Zip, release.Size, release.Checksum, release.Digest), zipPath, progress, cancellation).ConfigureAwait(false);
            await Task.Run(() => ZipFile.ExtractToDirectory(zipPath, unpacked), cancellation).ConfigureAwait(false);
            // The emulators that are already here stay as they are: with their settings, and maybe the saves inside.
            foreach (var mine in Directory.Exists(Path.Combine(programFolder, "Emuladores")) ? Directory.GetDirectories(Path.Combine(programFolder, "Emuladores")) : [])
                if (Path.Combine(program, "Emuladores", Path.GetFileName(mine)) is var extra && Directory.Exists(extra)) Directory.Delete(extra, recursive: true);
        }
        File.Delete(zipPath);
        if (!File.Exists(Path.Combine(program, "Launcher DIY.exe")))
            throw new InvalidDataException("La versión descargada no contiene Launcher DIY.exe.");
        return program;
    }

    private static async Task FetchAsync(Package package, string target, IProgress<double> progress, CancellationToken cancellation)
    {
        string? expected = package.Digest;
        if (expected is null && package.Checksum is { } checksumUri)
            expected = (await Http.GetStringAsync(checksumUri, cancellation).ConfigureAwait(false)).Trim().Split(' ', '\t', '\n')[0];
        if (expected is null || expected.Length != 64)
            throw new InvalidDataException("La versión publicada no trae su suma de comprobación.");

        using var response = await Http.GetAsync(package.Zip, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? package.Size;
        await using var input = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        await using var output = File.Create(target);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        long done = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
            hash.AppendData(buffer, 0, read);
            done += read;
            if (total > 0) progress.Report(Math.Min(1, (double)done / total));
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("La descarga llegó dañada. Vuelve a intentarlo.");
    }

    // Starts the script that waits for this process to end, copies the new files over the program folder and
    // reopens it. The caller closes the app right after.
    public static void Install(string newProgram, string programFolder, int processId)
    {
        var work = Path.GetDirectoryName(Path.GetDirectoryName(newProgram)!)!;
        var script = Path.Combine(work, "instalar.ps1");
        var log = Path.Combine(work, "instalar.log");
        File.WriteAllText(script, InstallScript, new UTF8Encoding(true));
        Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList =
            {
                "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", script,
                "-ProcessId", processId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-Source", newProgram, "-Target", programFolder, "-Log", log,
            },
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }

    // Everything is copied, also what has the same size and date (/IS /IT): until 0.3.47 such files stayed as they were
    // although they had changed inside.
    public const string InstallScript = """
        param([int]$ProcessId, [string]$Source, [string]$Target, [string]$Log)
        $ErrorActionPreference = 'Continue'
        "Actualizando $Target desde $Source" | Out-File -LiteralPath $Log -Encoding utf8
        try { Wait-Process -Id $ProcessId -Timeout 120 -ErrorAction SilentlyContinue } catch { }
        Start-Sleep -Milliseconds 500
        # robocopy leaves the old file when the new one has its size and its date, even with /IS and /IT.
        $now = Get-Date
        Get-ChildItem -LiteralPath $Source -Recurse -File -Force | ForEach-Object { try { $_.LastWriteTime = $now } catch { } }
        $ok = $false
        for ($attempt = 0; $attempt -lt 20 -and -not $ok; $attempt++) {
            & robocopy.exe $Source $Target /E /IS /IT /R:2 /W:1 /NFL /NDL /NJH /NP | Out-File -LiteralPath $Log -Append -Encoding utf8
            $ok = $LASTEXITCODE -lt 8
            if (-not $ok) { Start-Sleep -Seconds 1 }
        }
        "Resultado: $ok" | Out-File -LiteralPath $Log -Append -Encoding utf8
        if ($ok) { Remove-Item -LiteralPath (Split-Path $Source) -Recurse -Force -ErrorAction SilentlyContinue }
        Start-Process -FilePath (Join-Path $Target 'Launcher DIY.exe') -WorkingDirectory $Target
        """;

    public sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("assets")] public GitHubAsset[]? Assets { get; set; }
    }

    public sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("digest")] public string? Digest { get; set; }
        [JsonPropertyName("browser_download_url")] public string? Url { get; set; }
    }
}
