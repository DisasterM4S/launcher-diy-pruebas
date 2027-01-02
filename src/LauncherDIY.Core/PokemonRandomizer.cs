using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

public enum PokemonRandomizerResult
{
    Success,
    EngineMissing,
    UnsupportedGame,
    InvalidRom,
    UnsupportedOptions,
    NoSpace,
    Failed,
}

public sealed class PokemonRandomizer(string toolsDirectory)
{
    // Where failed ZX runs leave their details, so a friend can send the file instead of a screenshot.
    public static string LogDirectory { get; set; } = Path.Combine(AppFolders.Root, "Registros");

    // The log of the last failed run of this engine, or null if it worked.
    public string? LastLogPath { get; private set; }

    public static bool Supports(Platform platform) =>
        platform.Id is "gb" or "gbc" or "gba" or "ds" or "dsi" or "3ds" or "switch";

    public static string? OutputExtension(Platform platform, string source)
    {
        if (!Supports(platform) || !platform.Accepts(source))
            return null;

        var extension = Path.GetExtension(source).ToLowerInvariant();
        return platform.Id switch
        {
            "dsi" when extension != ".nds" => null,
            "3ds" when extension != ".3dsx" => ".cxi",
            "3ds" => null,
            "switch" => extension is ".nsp" or ".xci" ? ArceusVariant.Extension : null,
            _ => extension,
        };
    }

    // SS Link only opens cartridges.
    public static string? OutputExtension(Platform platform, string source, IReadOnlySet<PokemonOption> options) =>
        OutputExtension(platform, source) is ".cxi" && options.Contains(PokemonOption.SsLink) ? ".3ds" : OutputExtension(platform, source);

    // Whether what the game has inside can be read.
    public static bool Reads(Platform platform, string path) => platform.Id == "switch" ? PokemonGames.Recognize(path) == "Arceus" : OutputExtension(platform, path) is not null;

    private static Task<T?> ReadArceusAsync<T>(string path, Func<IGameFiles, T?> read, CancellationToken cancellation) where T : class => Task.Run(() => ReadArceus(path, read), cancellation);

    internal static T? ReadArceus<T>(string path, Func<IGameFiles, T?> read) where T : class
    {
        try
        {
            return GameReport.Read(path, ArceusVariant.Is(path) ? ArceusEden.OriginalOf(path) ?? throw new FileNotFoundException("No se encuentra el juego original de esta versión.", path) : path, ArceusEden.Player(), read);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or GameUnreadableException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.ToString());
            return null;
        }
    }

    public async Task<PokemonRandomizerInspection> InspectAsync(Platform platform, GameEntry game,
        CancellationToken cancellation)
    {
        if (game.PlatformId != platform.Id || OutputExtension(platform, game.FilePath) is null)
            return new(PokemonRandomizerResult.UnsupportedGame, new HashSet<PokemonOption>());

        if (platform.Id == "switch")
        {
            if (PokemonGames.Recognize(game.FilePath) != "Arceus") return new(PokemonRandomizerResult.UnsupportedGame, new HashSet<PokemonOption>());
            var shiny = await Task.Run(() => { using var installed = new InstalledGame(game.FilePath, ArceusEden.Player()); return installed.HasShinyRate; }, cancellation).ConfigureAwait(false);
            return new(PokemonRandomizerResult.Success, Enum.GetValues<ArceusOption>().Where(option => shiny || option != ArceusOption.ShinyRate).Select(OfArceus).Concat(ArceusRules.Options).ToHashSet());
        }

        var (result, output) = await RunZxAsync(platform,
            ["inspect", platform.Id, Path.GetFullPath(game.FilePath)], Path.GetTempPath(), cancellation)
            .ConfigureAwait(false);
        var available = new HashSet<PokemonOption>();
        if (result == PokemonRandomizerResult.Success)
        {
            const string marker = "DIY_OPTIONS ";
            var options = output.Split('\n').LastOrDefault(line => line.StartsWith(marker, StringComparison.Ordinal));
            if (options is null)
                return new(PokemonRandomizerResult.Failed, available);

            foreach (var name in options[marker.Length..].Trim().Split(','))
            {
                if (Enum.TryParse<PokemonOption>(name, out var option))
                    available.Add(option);
            }
            var gen3 = PokemonGen3LevelCap.FindProfile(platform, game.FilePath);
            if (PokemonGen1Patches.FindProfile(platform, game.FilePath) is not null ||
                PokemonGen2LevelCap.FindProfile(platform, game.FilePath) is not null ||
                gen3 is not null)
                available.UnionWith([PokemonOption.LevelCap, PokemonOption.StartingRareCandies]);
            if (PokemonGen3LevelCap.SupportsPermadeath(gen3))
                available.Add(PokemonOption.Permadeath);
            if (PokemonFieldHms.FindGame(platform, game.FilePath) is not null)
                available.Add(PokemonOption.FieldHms);
        }

        return new(result, available);
    }

    public async Task<PokemonRandomizerResult> GenerateAsync(Platform platform, GameEntry game, string destination,
        PokemonRandomizerOptions options, CancellationToken cancellation)
    {
        var extension = OutputExtension(platform, game.FilePath, options.Selected);
        if (game.PlatformId != platform.Id || extension is null)
            return PokemonRandomizerResult.UnsupportedGame;
        if (options.Selected.Count == 0)
            throw new ArgumentException("Selecciona al menos una opción.", nameof(options));
        if (!File.Exists(game.FilePath))
            throw new FileNotFoundException("El juego cambió de ubicación.", game.FilePath);

        destination = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(destination), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"La variante debe usar la extensión {extension}.", nameof(destination));
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Ya existe un archivo o carpeta con ese nombre. Elige otro destino.");

        if (platform.Id == "switch") return await GenerateArceusAsync(game.FilePath, destination, options, cancellation).ConfigureAwait(false);

        var cap = options.Selected.Contains(PokemonOption.LevelCap);
        var candies = options.Selected.Contains(PokemonOption.StartingRareCandies);
        var faster = options.Selected.Contains(PokemonOption.FasterLevels);
        var permadeath = options.Selected.Contains(PokemonOption.Permadeath);
        var zxRules = platform.Id is "ds" or "dsi" or "3ds";
        var profile = cap || candies ? PokemonGen1Patches.FindProfile(platform, game.FilePath) : null;
        var gen2 = (cap || candies) && profile is null ? PokemonGen2LevelCap.FindProfile(platform, game.FilePath) : null;
        var gen3 = (cap || candies || permadeath) && profile is null && gen2 is null
            ? PokemonGen3LevelCap.FindProfile(platform, game.FilePath) : null;
        if (permadeath && !zxRules && !PokemonGen3LevelCap.SupportsPermadeath(gen3))
            return PokemonRandomizerResult.UnsupportedOptions;
        if ((candies || cap) && !zxRules && profile is null && gen2 is null && gen3 is null)
            return PokemonRandomizerResult.UnsupportedOptions;

        var hms = options.Selected.Contains(PokemonOption.FieldHms) && !zxRules;
        var hmsGame = hms ? PokemonFieldHms.FindGame(platform, game.FilePath) : null;
        if (hms && hmsGame is null)
            return PokemonRandomizerResult.UnsupportedOptions;

        if (MissingSpace(game.FilePath, destination) > 0)
            return PokemonRandomizerResult.NoSpace;

        cancellation.ThrowIfCancellationRequested();
        var staging = Path.Combine(Path.GetDirectoryName(destination)!, $".diy-pokemon-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        var stagedFile = Path.Combine(staging, "variante" + extension);
        try
        {
            var zxOptions = options.Selected
                .Where(option => (option != PokemonOption.Permadeath || zxRules) &&
                    (zxRules || option is not (PokemonOption.StartingRareCandies or PokemonOption.LevelCap or PokemonOption.FieldHms)))
                .Order().ToArray();
            if (zxOptions.Length == 0)
            {
                File.Copy(game.FilePath, stagedFile);
            }
            else
            {
                var (result, _) = await RunZxAsync(platform,
                    ["generate", platform.Id, Path.GetFullPath(game.FilePath), stagedFile,
                        options.Seed.ToString(CultureInfo.InvariantCulture), string.Join(",", zxOptions)],
                    staging, cancellation).ConfigureAwait(false);
                if (result != PokemonRandomizerResult.Success)
                    return result;
            }

            cancellation.ThrowIfCancellationRequested();
            if (!File.Exists(stagedFile) || new FileInfo(stagedFile).Length == 0)
            {
                WriteLog(["generate", platform.Id, game.FilePath, destination], null, "ZX terminó sin escribir la variante.");
                return PokemonRandomizerResult.Failed;
            }
            if (profile is not null)
                PokemonGen1Patches.Apply(stagedFile, profile, cap, candies, faster);
            if (gen2 is not null)
                PokemonGen2LevelCap.Apply(stagedFile, gen2, cap, candies, faster);
            if (gen3 is not null)
                PokemonGen3LevelCap.Apply(stagedFile, gen3, cap, candies, permadeath, faster);
            if (hmsGame is not null)
                PokemonFieldHms.Apply(stagedFile, hmsGame);
            if (platform.Id == "3ds" && options.Selected.Contains(PokemonOption.SsLink))
                await Pokemon3dsCartridge.WrapAsync(stagedFile, cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            File.Move(stagedFile, destination);
            PokemonVariantFiles.MoveNotes(stagedFile, destination);
            return PokemonRandomizerResult.Success;
        }
        finally
        {
            try
            {
                // Recursivo: ZX puede dejar archivos auxiliares en la carpeta de trabajo.
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(error.Message);
            }
        }
    }

    private static PokemonOption OfArceus(ArceusOption option) => Enum.Parse<PokemonOption>(option.ToString());

    // Its variant has only what changes, and is made here: the engine of Java does not know this game.
    private static async Task<PokemonRandomizerResult> GenerateArceusAsync(string source, string destination, PokemonRandomizerOptions options, CancellationToken cancellation)
    {
        var known = Enum.GetValues<ArceusOption>().ToDictionary(OfArceus);
        if (options.Selected.Any(option => !known.ContainsKey(option) && !ArceusRules.Options.Contains(option))) return PokemonRandomizerResult.UnsupportedOptions;
        var staged = Path.Combine(Path.GetDirectoryName(destination)!, $".diy-pokemon-{Guid.NewGuid():N}{ArceusVariant.Extension}");
        try
        {
            await Task.Run(() => ArceusVariant.Create(staged, source, ArceusEden.Player(), options.Seed, options.Selected.Where(known.ContainsKey).Select(option => known[option]).ToHashSet(), cancellation), cancellation).ConfigureAwait(false);
            await Task.Run(() => GameReport.Read(staged, source, ArceusEden.Player(), files =>
            {
                var lines = GameReport.Species(files);
                WriteArceusNotes(staged, lines);
                ArceusRules.Write(staged, options.Selected, GameReport.Story(files).Select(one => one.Strongest).ToList(), lines);
                return true;
            }), cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            File.Move(staged, destination);
            PokemonVariantFiles.MoveNotes(staged, destination);
            return PokemonRandomizerResult.Success;
        }
        finally
        {
            foreach (var file in PokemonVariantFiles.Of(staged)) File.Delete(file);
            File.Delete(staged);
        }
    }

    // The bytes to free in the drive of the variant before creating it, 0 when it fits or when the drive cannot tell.
    // A variant takes as much as its game, plus some room for the files ZX unpacks.
    public static long MissingSpace(string source, string destination)
    {
        try
        {
            return MissingSpace(new FileInfo(source).Length, destination);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    public static long MissingSpace(long size, string destination)
    {
        const long margin = 300L * 1024 * 1024;
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(destination));
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return 0;
            return Math.Max(0, size + Math.Min(size, margin) - new DriveInfo(root).AvailableFreeSpace);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    // The teams of the Gym Leaders and the League, as they are in this game (generation 6). Takes a second or two and
    // writes nothing next to it. Null when they cannot be read.
    public async Task<AzaharRivals?> ReadRivalsAsync(Platform platform, string romPath, CancellationToken cancellation)
    {
        if (platform.Id == "switch") return await ReadArceusAsync(romPath, files => AzaharRivals.OfStory(GameReport.Story(files)), cancellation).ConfigureAwait(false);
        var (result, output) = await RunZxAsync(platform, ["leaders", platform.Id, Path.GetFullPath(romPath)],
            Path.GetTempPath(), cancellation).ConfigureAwait(false);
        return result == PokemonRandomizerResult.Success ? AzaharRivals.Parse(output.Split('\n')) : null;
    }

    // Where every Pokémon is found, as it is in this game. Null when it cannot be read.
    public async Task<WildAtlas?> ReadPlacesAsync(Platform platform, string romPath, CancellationToken cancellation)
    {
        if (platform.Id == "switch") return await ReadArceusAsync(romPath, files => WildAtlas.Of(GameReport.Places(files)), cancellation).ConfigureAwait(false);
        var (result, output) = await RunZxAsync(platform, ["places", platform.Id, Path.GetFullPath(romPath)],
            Path.GetTempPath(), cancellation).ConfigureAwait(false);
        return result == PokemonRandomizerResult.Success ? WildAtlas.Parse(output.Split('\n')) : null;
    }

    // What each species is like in a game. Null when it cannot be read.
    public async Task<SpeciesAtlas?> ReadSpeciesAsync(Platform platform, string romPath, CancellationToken cancellation)
    {
        if (platform.Id == "switch") return await ReadArceusAsync(romPath, files => SpeciesAtlas.Parse(GameReport.Species(files)), cancellation).ConfigureAwait(false);
        var (result, output) = await RunZxAsync(platform, ["species", platform.Id, Path.GetFullPath(romPath)],
            Path.GetTempPath(), cancellation).ConfigureAwait(false);
        return result == PokemonRandomizerResult.Success ? SpeciesAtlas.Parse(output.Split('\n')) : null;
    }

    // Variants made before the Move Reminder panel have no move data: read it from the variant itself.
    public async Task<PokemonRandomizerResult> WriteMoveDataAsync(Platform platform, string romPath,
        CancellationToken cancellation)
    {
        romPath = Path.GetFullPath(romPath);
        if (!File.Exists(romPath))
            throw new FileNotFoundException("El juego cambió de ubicación.", romPath);
        if (platform.Id == "switch")
        {
            if (await ReadArceusAsync(romPath, GameReport.Species, cancellation).ConfigureAwait(false) is not { } lines) return PokemonRandomizerResult.Failed;
            WriteArceusNotes(romPath, lines);
            return PokemonRandomizerResult.Success;
        }
        var staging = Path.Combine(Path.GetTempPath(), $"diy-pokemon-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var stagedRom = Path.Combine(staging, Path.GetFileName(romPath));
            var (result, _) = await RunZxAsync(platform, ["moves", platform.Id, romPath, stagedRom], staging, cancellation)
                .ConfigureAwait(false);
            var written = AzaharMoveReminder.SidecarPath(stagedRom);
            var evolutions = AzaharEvolutions.SidecarPath(stagedRom);
            if (result != PokemonRandomizerResult.Success || !File.Exists(written) || !File.Exists(evolutions))
                return result == PokemonRandomizerResult.Success ? PokemonRandomizerResult.Failed : result;
            // Older variants already have their move data; the same command also brings the evolutions.
            if (!File.Exists(AzaharMoveReminder.SidecarPath(romPath)))
                File.Move(written, AzaharMoveReminder.SidecarPath(romPath));
            File.Move(evolutions, AzaharEvolutions.SidecarPath(romPath), overwrite: true);
            return PokemonRandomizerResult.Success;
        }
        finally
        {
            try
            {
                Directory.Delete(staging, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning(error.Message);
            }
        }
    }

    // Beside the game, as the engine of Java does with the others.
    private static void WriteArceusNotes(string romPath, IReadOnlyList<string> lines)
    {
        File.WriteAllLines(AzaharMoveReminder.SidecarPath(romPath), lines.Where(line => line[..2] is "M " or "L "));
        File.WriteAllLines(AzaharEvolutions.SidecarPath(romPath), lines.Where(line => line[..2] is not ("M " or "L " or "T " or "N " or "C ")));
    }

    // ZX unpacks the game in "tmp_<name>" next to its jar: two runs at once over the same game would break each other.
    private static readonly SemaphoreSlim Turn = new(1, 1);

    private async Task<(PokemonRandomizerResult Result, string Output)> RunZxAsync(Platform platform,
        string[] arguments, string directory, CancellationToken cancellation)
    {
        await Turn.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            // Reading the rivals takes a second: it is left to finish and clean up after itself.
            return await RunZxNowAsync(platform, arguments, directory,
                arguments[0] is "leaders" or "places" or "species" ? CancellationToken.None : cancellation).ConfigureAwait(false);
        }
        finally
        {
            Turn.Release();
        }
    }

    private static void DeleteUnpacked(string tools)
    {
        try
        {
            foreach (var left in Directory.GetDirectories(tools, "tmp_*"))
                Directory.Delete(left, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
        }
    }

    private async Task<(PokemonRandomizerResult Result, string Output)> RunZxNowAsync(Platform platform,
        string[] arguments, string directory, CancellationToken cancellation)
    {
        var tools = Path.GetFullPath(toolsDirectory);
        var java = Path.Combine(tools, "Java", "bin", "java.exe");
        var jar = Path.Combine(tools, "PokeRandoZX.jar");
        if (!File.Exists(java) || !File.Exists(jar) || !File.Exists(Path.Combine(tools, "DiyPokemonRandomizer.class")))
            return (PokemonRandomizerResult.EngineMissing, "");

        cancellation.ThrowIfCancellationRequested();
        LastLogPath = null;
        var start = new ProcessStartInfo
        {
            FileName = java,
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var argument in new[]
        {
            "-Djava.awt.headless=true", platform.Id == "3ds" ? "-Xmx4g" : "-Xmx512m",
            "-cp", tools + Path.PathSeparator + jar, "DiyPokemonRandomizer",
        })
            start.ArgumentList.Add(argument);
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(start);
            if (process is null)
                return (PokemonRandomizerResult.Failed, "");

            var answers = arguments[0] is "inspect" or "leaders" or "places" or "species";
            var output = answers ? process.StandardOutput.ReadToEndAsync() : Task.FromResult("");
            var errors = process.StandardError.ReadToEndAsync();
            var drain = Task.WhenAll(output, errors,
                answers ? Task.CompletedTask : process.StandardOutput.BaseStream.CopyToAsync(Stream.Null));
            try
            {
                await process.WaitForExitAsync(cancellation).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill();
                await process.WaitForExitAsync().ConfigureAwait(false);
                DeleteUnpacked(tools);
                throw;
            }
            finally
            {
                await drain.ConfigureAwait(false);
            }

            var result = process.ExitCode switch
            {
                0 => PokemonRandomizerResult.Success,
                2 => PokemonRandomizerResult.UnsupportedGame,
                3 => PokemonRandomizerResult.InvalidRom,
                4 => PokemonRandomizerResult.UnsupportedOptions,
                _ => PokemonRandomizerResult.Failed,
            };
            if (result != PokemonRandomizerResult.Success)
                WriteLog(arguments, process.ExitCode, await errors.ConfigureAwait(false));
            return (result, await output.ConfigureAwait(false));
        }
        catch (Win32Exception error)
        {
            Trace.TraceWarning(error.Message);
            WriteLog(arguments, null, "No se pudo iniciar Java: " + error);
            return (PokemonRandomizerResult.Failed, "");
        }
    }

    private const int MaxLogErrorChars = 200_000;
    private const int MaxLogs = 20;

    // Never throws: a log that cannot be written must not hide the original error.
    private void WriteLog(IReadOnlyList<string> arguments, int? exitCode, string errors)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            var path = Path.Combine(LogDirectory, $"randomizador-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            var text = new System.Text.StringBuilder();
            var version = System.Reflection.Assembly.GetEntryAssembly()?
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
            text.AppendLine($"Launcher DIY {version?.Split('+')[0]}");
            text.AppendLine($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            text.AppendLine($"Windows: {Environment.OSVersion.VersionString} · {Environment.ProcessorCount} núcleos");
            text.AppendLine($"Operación: {string.Join(" | ", arguments)}");
            text.AppendLine($"Código de salida de Java: {(exitCode is { } code ? code.ToString(CultureInfo.InvariantCulture) : "-")}");
            text.AppendLine($"Memoria: {Gb(MemoryStatus.Available)} libres de {Gb(MemoryStatus.Total)}");
            var drives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in arguments.Where(Path.IsPathRooted).Append(Path.GetTempPath()).Append(Environment.SystemDirectory))
            {
                try
                {
                    var root = Path.GetPathRoot(Path.GetFullPath(folder));
                    if (string.IsNullOrEmpty(root) || !drives.Add(root)) continue;
                    var drive = new DriveInfo(root);
                    text.AppendLine($"Espacio libre en {root}: {Gb(drive.AvailableFreeSpace)} ({folder})");
                }
                catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException) { }
            }
            text.AppendLine();
            text.AppendLine("Salida de error de Java:");
            text.AppendLine(errors.Length <= MaxLogErrorChars ? errors : errors[^MaxLogErrorChars..]);
            File.WriteAllText(path, text.ToString());
            LastLogPath = path;
            // The name starts with the date, so the oldest go first.
            foreach (var old in Directory.GetFiles(LogDirectory, "randomizador-*.log").OrderDescending(StringComparer.Ordinal).Skip(MaxLogs))
                File.Delete(old);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Trace.TraceWarning(error.Message);
        }
    }

    private static string Gb(long bytes) => bytes < 0 ? "?" :
        (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    private static class MemoryStatus
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct Status
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref Status status);

        private static Status Read()
        {
            var status = new Status { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Status>() };
            return OperatingSystem.IsWindows() && GlobalMemoryStatusEx(ref status) ? status : default;
        }

        public static long Total => Read() is { TotalPhys: > 0 } s ? (long)s.TotalPhys : -1;
        public static long Available => Read() is { TotalPhys: > 0 } s ? (long)s.AvailPhys : -1;
    }
}
