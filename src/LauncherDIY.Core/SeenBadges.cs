using System.Globalization;

namespace LauncherDIY.Core;

// Badges already shown in "Mi partida", one small file per run, to celebrate each new one once.
public static class SeenBadges
{
    // The badges won since the last time. None the first time: it is not known when they were won.
    public static int Fresh(string folder, string key, int badges)
    {
        try
        {
            var path = Path.Combine(folder, key + ".txt");
            int? seen = File.Exists(path) && int.TryParse(File.ReadAllText(path), NumberStyles.None, CultureInfo.InvariantCulture, out var stored)
                ? stored : null;
            if (seen == badges) return 0;
            Directory.CreateDirectory(folder);
            File.WriteAllText(path, badges.ToString(CultureInfo.InvariantCulture));
            return seen is { } before ? badges & ~before : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
