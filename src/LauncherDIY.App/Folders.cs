using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace LauncherDIY.App;

internal static class Folders
{
    // Opens the folder of a file in the Explorer, with the file marked. False when it cannot.
    public static bool Show(string path)
    {
        if (!Path.Exists(path)) return false;
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false });
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
