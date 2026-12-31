using System.Diagnostics;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Tells the player when they have gone too long without saving in a Pokémon game, whatever the emulator: it looks at the save file.
public sealed class SaveWatch(TimeSpan interval)
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(15);

    private TimeSpan played;
    private readonly TimeSpan every = interval;
    private TimeSpan next = interval;
    private string? last;

    // The time played since the last save when it is the moment to say it, and otherwise nothing.
    public TimeSpan? Tick(TimeSpan elapsed, string? save)
    {
        if (save != last)
        {
            (last, played, next) = (save, TimeSpan.Zero, every);
            return null;
        }
        played += elapsed;
        if (played < next) return null;
        next += every;
        return played;
    }

    // Changes only with a save made in the game. The date of the file is not enough: the first Game Boy games also write there while they are played.
    public static string? StampOf(string romPath, string saveFile)
    {
        try
        {
            return AzaharRun.OpenAny(romPath, saveFile) is { ChecksumsValid: true } save ? $"{RunDiary.TrainerOf(save)} {save.PlayedHours}:{save.PlayedMinutes}:{save.PlayedSeconds} {save.Money}" : null;
        }
        // Half written or damaged: whatever it is, it can fail anywhere inside the reader.
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    // While the emulator is open. Only the time with it in front counts.
    public static async Task WatchAsync(int processId, string romPath, string saveFile, TimeSpan every, Func<bool> playing, Action<TimeSpan> remind, CancellationToken cancellation)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            var stamp = StampOf(romPath, saveFile);
            var reminder = new SaveWatch(every);
            reminder.Tick(TimeSpan.Zero, stamp);
            var written = File.GetLastWriteTimeUtc(saveFile);
            var clock = Stopwatch.StartNew();
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellation).ConfigureAwait(false);
                var now = File.GetLastWriteTimeUtc(saveFile);
                if (now != written)
                {
                    // One read while it was being written says nothing: it is read again the next time.
                    if (StampOf(romPath, saveFile) is { } read) (stamp, written) = (read, now);
                }
                // A computer that was asleep does not count either.
                var elapsed = playing() ? TimeSpan.FromSeconds(Math.Min(clock.Elapsed.TotalSeconds, 5)) : TimeSpan.Zero;
                clock.Restart();
                if (reminder.Tick(elapsed, stamp) is { } played) remind(played);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }
}
