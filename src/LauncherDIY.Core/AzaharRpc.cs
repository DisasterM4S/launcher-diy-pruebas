namespace LauncherDIY.Core;

// Some options of a variant work because the app follows the game through the RPC server of Azahar, which comes turned off.
public static class AzaharRpc
{
    public static bool Needed(GameEntry game) =>
        game.ExportShowdown || game.NuzlockeAssist || game.BothBikes || AzaharWonderTrades.HasPool(game.FilePath) ||
        File.Exists(AzaharVials.SidecarPath(game.FilePath)) || File.Exists(AzaharLeague.SidecarPath(game.FilePath)) ||
        File.Exists(AzaharGymRun.SidecarPath(game.FilePath));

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
