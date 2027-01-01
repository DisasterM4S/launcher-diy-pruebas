using System.Diagnostics;
using System.Text;

namespace LauncherDIY.Core;

// The saved states of the emulator, which are not the save of the game. An old one takes the game back, but not what the app has noted.
public static class SavedStates
{
    public enum Use { Saved, Loaded }

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2);

    // Azahar names them with the title, so all the variants of a game would see the same ones.
    public static IReadOnlyList<string> OfAzahar(string executable, ulong titleId) => In(Path.Combine(new AzaharConfig(executable).UserDirectory, "states"), $"{titleId:X16}.*.cst");

    // Those of melonDS are beside the game.
    public static IReadOnlyList<string> OfMelon(string romPath) => In(Path.GetDirectoryName(Path.GetFullPath(romPath))!, Path.GetFileNameWithoutExtension(romPath) + ".ml?");

    private static IReadOnlyList<string> In(string folder, string names)
    {
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder, names) : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    // Until the emulator closes. Azahar writes in its log when one is loaded; of melonDS only what is saved can be known.
    public static async Task WatchAsync(int processId, string platformId, string executable, string romPath, Action<Use> used, CancellationToken cancellation)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            var started = process.StartTime.ToUniversalTime();
            var title = platformId == "3ds" ? AzaharSaves.ReadTitleId(romPath) : null;
            if (platformId == "3ds" && title is null) return;
            var log = title is null ? null : new Log(Path.Combine(new AzaharConfig(executable).UserDirectory, "log", "azahar_log.txt"));
            var last = started;
            while (!process.HasExited)
            {
                await Task.Delay(Every, cancellation).ConfigureAwait(false);
                var saved = (title is { } id ? OfAzahar(executable, id) : OfMelon(romPath)).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
                if (saved > last)
                {
                    last = saved;
                    used(Use.Saved);
                }
                if (log?.Loaded(started) == true) used(Use.Loaded);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    // What is added to the log of Azahar.
    internal sealed class Log(string path)
    {
        private const string Line = "Begin load of slot";
        private long read;
        private string rest = "";

        // Whether a state has been loaded since the last time.
        public bool Loaded(DateTime started)
        {
            try
            {
                // That of the last time is still there until Azahar starts its own.
                if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < started) return false;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length < read) (read, rest) = (0, "");
                stream.Position = read;
                var fresh = new byte[Math.Min(stream.Length - read, 8 << 20)];
                var count = stream.ReadAtLeast(fresh, fresh.Length, throwOnEndOfStream: false);
                read += count;
                var text = rest + Encoding.UTF8.GetString(fresh, 0, count);
                var found = text.Contains(Line, StringComparison.Ordinal);
                // It may have been cut in two.
                rest = found ? "" : text[^Math.Min(text.Length, Line.Length)..];
                return found;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
