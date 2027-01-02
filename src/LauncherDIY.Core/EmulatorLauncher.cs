using System.ComponentModel;
using System.Diagnostics;
using LauncherDIY.Arceus;

namespace LauncherDIY.Core;

public enum LaunchIssue
{
    None,
    EmulatorMissing,
    GameMissing,
    UnsupportedFile,
    CannotStart,
    EarlyExit,
    EndedNormally,
}

public sealed record LaunchResult(LaunchIssue Issue, int? ExitCode = null);

public static class EmulatorLauncher
{
    // The emulator chosen by the player while it is still there and is not one for other consoles. Otherwise the one that
    // came with the app, which also covers the app having been moved to another folder; and if there is none, the one
    // chosen, to be able to say what is wrong with it.
    public static string? ResolveExecutable(Platform platform, string? configured, string applicationDirectory) =>
        File.Exists(configured) && EmulatorFinder.Suits(configured, platform.Id) ? configured : EmulatorFinder.Bundled(platform.Id, applicationDirectory) ?? configured;

    public static LaunchIssue Validate(Platform platform, GameEntry game, string? executable)
    {
        if (platform.RunsAlone)
            return !File.Exists(game.FilePath) ? LaunchIssue.GameMissing : platform.Accepts(game.FilePath) ? LaunchIssue.None : LaunchIssue.UnsupportedFile;
        if (!LibraryState.IsExecutable(executable) || !File.Exists(executable))
            return LaunchIssue.EmulatorMissing;
        if (!File.Exists(game.FilePath))
            return LaunchIssue.GameMissing;
        if (game.PlatformId != platform.Id || !platform.Accepts(game.FilePath))
            return LaunchIssue.UnsupportedFile;
        return LaunchIssue.None;
    }

    public static ProcessStartInfo CreateStartInfo(Platform platform, GameEntry game, string executable)
    {
        if (platform.RunsAlone) return new(Path.GetFullPath(game.FilePath)) { WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(game.FilePath))!, UseShellExecute = false };
        if (SsLinkApp.Is(executable)) return SsLinkApp.StartInfo(executable, game.FilePath);
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false,
        };

        if (platform.LaunchOption is { } option)
            start.ArgumentList.Add(option);
        // That of a variant of Switch is the original: its changes are already in the Eden that opens it.
        start.ArgumentList.Add(ArceusVariant.Is(game.FilePath) ? ArceusEden.OriginalOf(game.FilePath) ?? game.FilePath : game.FilePath);
        return start;
    }

    public static async Task<LaunchResult> StartAsync(Platform platform, GameEntry game, string? executable,
                                                      Action<int>? onStarted = null)
    {
        var issue = Validate(platform, game, executable);
        if (issue != LaunchIssue.None)
            return new LaunchResult(issue);

        try
        {
            if (SsLinkApp.Is(executable)) SsLinkApp.MakeSaves();
            using var process = Process.Start(CreateStartInfo(platform, game, executable ?? game.FilePath));
            if (process is null)
                return new LaunchResult(LaunchIssue.CannotStart);
            onStarted?.Invoke(process.Id);

            using var observation = new CancellationTokenSource(TimeSpan.FromSeconds(1.2));
            try
            {
                await process.WaitForExitAsync(observation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return new LaunchResult(LaunchIssue.None);
            }

            return process.ExitCode == 0
                ? new LaunchResult(LaunchIssue.EndedNormally, process.ExitCode)
                : new LaunchResult(LaunchIssue.EarlyExit, process.ExitCode);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException
            or UnauthorizedAccessException)
        {
            return new LaunchResult(LaunchIssue.CannotStart);
        }
    }
}
