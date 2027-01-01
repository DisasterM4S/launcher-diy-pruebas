using System.Diagnostics;

namespace LauncherDIY.Core;

// Some options of a variant work because the app follows the game through the RPC server of Azahar, which comes turned off.
public static class AzaharRpc
{
    public static bool Needed(GameEntry game) => Options(game).Count > 0;

    // What does not work in this game without it, the most important first.
    public static IReadOnlyList<string> Options(GameEntry game) =>
    [
        .. new (bool Has, string Name)[]
        {
            (game.NuzlockeAssist, "Nuzlocke asistido"),
            (File.Exists(AzaharGymRun.SidecarPath(game.FilePath)), "premios y equipo tras cada medalla"),
            (File.Exists(AzaharVials.SidecarPath(game.FilePath)), "Viales"),
            (File.Exists(AzaharLeague.SidecarPath(game.FilePath)), "reglas de la Liga"),
            (AzaharWonderTrades.HasPool(game.FilePath), "Intercambio Prodigioso"),
            (game.BothBikes, "las dos bicis"),
            (game.ExportShowdown, "equipo para Showdown"),
        }.Where(option => option.Has).Select(option => option.Name),
    ];

    // Any Azahar counts: the saves of the games are not swapped while there is one.
    public static bool IsOpen()
    {
        var open = Process.GetProcessesByName("azahar");
        foreach (var process in open) process.Dispose();
        return open.Length > 0;
    }

    public enum Situation { Ready, Off, NeverOpened }

    public static Situation Of(string executable)
    {
        try
        {
            return new AzaharConfig(executable).RpcEnabled switch { true => Situation.Ready, false => Situation.Off, _ => Situation.NeverOpened };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Not being able to read it is not a reason to get in the way.
            return Situation.Ready;
        }
    }
}
