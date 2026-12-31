using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

public sealed record EmulatorUpdateSource(
    string Name, Uri Releases, string Instructions, bool HasNativeUpdater = false, string? GitHubRepository = null,
    Uri? ReleaseApi = null)
{
    public Uri? LatestReleaseApi => ReleaseApi ?? (GitHubRepository is null ? null :
        new Uri($"https://api.github.com/repos/{GitHubRepository}/releases/latest"));
}

public sealed record EmulatorUpdateOptions(IReadOnlyList<EmulatorUpdateSource> Sources, bool Recognized);

public static class EmulatorUpdateCatalog
{
    internal const string MelonDsRepository = "melonDS-emu/melonDS";
    internal const string AzaharRepository = "azahar-emu/azahar";
    internal const string MgbaRepository = "mgba-emu/mgba";
    internal const string FritchiiRepository = "Frizti/Fritchii";

    private static readonly EmulatorUpdateSource Mgba = new("mGBA", new("https://mgba.io/downloads.html"),
        "Abre mGBA y revisa su opción de buscar actualizaciones.", true, MgbaRepository);
    private static readonly EmulatorUpdateSource MelonDs = new("melonDS", new("https://github.com/melonDS-emu/melonDS/releases"),
        "Puedes consultar la última versión estable e instalar el paquete compatible en la carpeta actual.",
        GitHubRepository: MelonDsRepository);
    private static readonly EmulatorUpdateSource Dolphin = new("Dolphin", new("https://dolphin-emu.org/download/"),
        "Abre Dolphin y revisa el canal en Configuración → General → Actualizaciones automáticas.", true);
    private static readonly EmulatorUpdateSource Azahar = new("Azahar", new("https://github.com/azahar-emu/azahar/releases"),
        "Puedes instalar la actualización compatible si usas una distribución ZIP oficial.",
        GitHubRepository: AzaharRepository);
    private static readonly EmulatorUpdateSource Cemu = new("Cemu", new("https://github.com/cemu-project/Cemu/releases"),
        "Abre Cemu y usa Ayuda → Buscar actualizaciones.", true, "cemu-project/Cemu");
    private static readonly EmulatorUpdateSource Eden = new("Eden", new("https://git.eden-emu.dev/eden-emu/eden/releases"),
        "Abre Eden y usa su comprobador de actualizaciones disponible en las versiones recientes.", true,
        ReleaseApi: new("https://git.eden-emu.dev/api/v1/repos/eden-emu/eden/releases/latest"));
    private static readonly EmulatorUpdateSource Eglantine = new("Eglantine",
        new("https://github.com/Eglantine-Community/Eglantine/releases"),
        "Abre Eglantine y usa su actualizador para el canal de tu instalación.", true, "Eglantine-Community/Eglantine");
    private static readonly EmulatorUpdateSource Lichii = new("Lichii", new("https://github.com/zortos293/Lichii/releases"),
        "Abre Lichii y usa Ayuda → Buscar actualizaciones si tu compilación lo admite.", true, "zortos293/Lichii");
    private static readonly EmulatorUpdateSource Fritchii = new("Fritchii", new("https://github.com/Frizti/Fritchii/releases"),
        "Abre Fritchii para comprobar el aviso de actualización en las compilaciones compatibles.", true, FritchiiRepository);

    public static EmulatorUpdateOptions Resolve(Platform platform, string? executable)
    {
        EmulatorUpdateSource[] configured = Path.GetFileName(executable)?.ToLowerInvariant() switch
        {
            "mgba.exe" => [Mgba],
            "melonds.exe" => [MelonDs],
            "dolphin.exe" => [Dolphin],
            "azahar.exe" => [Azahar],
            "cemu.exe" => [Cemu],
            "eden.exe" => [Eden],
            "eglantine.exe" => [Eglantine],
            "lichii.exe" when ReadFritchiiPortableVersion(executable) is not null => [Fritchii],
            "lichii.exe" => [Lichii, Fritchii],
            "fritchii.exe" => [Fritchii],
            _ => [],
        };
        if (configured.Length > 0)
            return new(configured, true);

        var recommendation = platform.Id switch
        {
            "gb" or "gbc" or "gba" => Mgba,
            "ds" or "dsi" => MelonDs,
            "wii" => Dolphin,
            "3ds" => Azahar,
            "wii-u" => Cemu,
            "switch" => Eden,
            "switch-2" => Eglantine,
            _ => new EmulatorUpdateSource(platform.Engine, platform.ProjectSite, "Consulta las descargas del proyecto."),
        };
        return new([recommendation], false);
    }

    public static Version? ParseVersion(string? text)
    {
        if (!Version.TryParse(text?.Trim().TrimStart('v', 'V'), out var version))
            return null;

        var normalized = new Version(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
        return normalized == new Version(0, 0, 0, 0) ? null : normalized;
    }

    public static Version? InstalledVersion(string? executable)
    {
        if (!File.Exists(executable))
            return null;

        try
        {
            var information = FileVersionInfo.GetVersionInfo(executable);
            return ParseVersion(information.ProductVersion) ?? ParseVersion(information.FileVersion) ??
                EmulatorUpdates.ReadAzaharPortable(executable)?.Version ?? ReadFritchiiPortableVersion(executable);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception)
        {
            return null;
        }
    }

    // Its portable copies keep the file name of Lichii.
    internal static bool IsFritchii(string executable) =>
        Path.GetFileName(executable).Equals("fritchii.exe", StringComparison.OrdinalIgnoreCase) || ReadFritchiiPortableVersion(executable) is not null;

    private static Version? ReadFritchiiPortableVersion(string? executable)
    {
        if (!File.Exists(executable) || Path.GetFileName(executable).ToLowerInvariant() is not ("lichii.exe" or "fritchii.exe"))
            return null;

        var folder = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        if (!File.Exists(Path.Combine(folder, "FRITCHII-ADDITIONAL-TERMS.txt")))
            return null;

        // Its updater replaces the files without renaming the folder, so the folder is only trusted when the program does not say it.
        // In the recent ones lichii.exe is a small file that opens fritchii.exe.
        var program = Path.Combine(folder, "fritchii.exe");
        if (ReadFritchiiBuildVersion(File.Exists(program) ? program : executable) is { } built)
            return built;

        var match = Regex.Match(Path.GetFileName(folder), @"\AFritchii-v(?<version>[0-9]+(?:\.[0-9]+){0,3})\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success ? ParseFritchiiVersion(match.Groups["version"].Value) : null;
    }

    // Fritchii writes 6.0 as 6.
    internal static Version? ParseFritchiiVersion(string version) => ParseVersion(version.Contains('.') ? version : version + ".0");

    private static readonly ConcurrentDictionary<string, (long Length, DateTime Written, Version? Version)> FritchiiBuilds = new(StringComparer.OrdinalIgnoreCase);

    // The program has no version resource: it keeps its name as the text "Fritchii v6.5 " between two zeros.
    private static Version? ReadFritchiiBuildVersion(string program)
    {
        const int longest = 40;
        try
        {
            var file = new FileInfo(program);
            if (FritchiiBuilds.TryGetValue(program, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc)
                return known.Version;

            Version? version = null;
            using (var stream = new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
            {
                var buffer = new byte[1 << 20];
                int kept = 0, read;
                while (version is null && (read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
                {
                    var block = buffer.AsSpan(0, kept + read);
                    for (int start = 0, next; version is null && (next = block[start..].IndexOf("\0Fritchii v"u8)) >= 0; start += next + 1)
                    {
                        var text = block.Slice(start + next + 1, Math.Min(longest, block.Length - start - next - 1));
                        if (text.IndexOf((byte)0) is var end and > 0)
                            version = ParseFritchiiVersion(Encoding.ASCII.GetString(text["Fritchii v".Length..end]).TrimEnd());
                    }
                    kept = Math.Min(longest, block.Length);
                    block[^kept..].CopyTo(buffer);
                }
            }
            FritchiiBuilds[program] = (file.Length, file.LastWriteTimeUtc, version);
            return version;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string DisplayVersion(Version version) =>
        version.ToString(version.Revision > 0 ? 4 : version.Build > 0 ? 3 : 2);

    public static bool IsRunning(string executable)
    {
        var running = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            using (process)
            {
                try
                {
                    running |= string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase);
                }
                catch (InvalidOperationException) { }
                catch (Exception error) when (error is Win32Exception or NotSupportedException)
                {
                    running = true;
                }
            }
        }
        return running;
    }
}
