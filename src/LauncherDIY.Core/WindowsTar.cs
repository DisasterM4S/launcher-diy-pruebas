using System.ComponentModel;
using System.Diagnostics;

namespace LauncherDIY.Core;

// The tar.exe that Windows brings, which also opens .7z and .rar.
internal static class WindowsTar
{
    public static string Program => Path.Combine(Environment.SystemDirectory, "tar.exe");

    // It works in that folder and gets plain names in it, because it does not understand every path. Whether it went well.
    // Without tar.exe, a Win32Exception.
    public static async Task<bool> RunAsync(string place, IEnumerable<string> arguments, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(Program) { WorkingDirectory = place, UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var tar = Process.Start(start)!;
        try
        {
            await tar.WaitForExitAsync(cancellation).ConfigureAwait(false);
            return tar.ExitCode == 0;
        }
        catch (OperationCanceledException)
        {
            try
            {
                tar.Kill();
                tar.WaitForExit(5000);
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception) { }
            throw;
        }
    }
}
