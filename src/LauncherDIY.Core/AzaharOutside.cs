namespace LauncherDIY.Core;

// A game opened from Azahar itself: nobody has put its save in its place, nor follows it.
public static class AzaharOutside
{
    // OtherSave: it is playing with the save of another file. Owner: of which one, if it is known. Missing: the options that are not working.
    public sealed record Trouble(bool OtherSave, string? Owner, IReadOnlyList<string> Missing);

    // Null: there is nothing to tell.
    public static Trouble? Look(string executable, GameEntry game)
    {
        try
        {
            var owner = AzaharSaves.OwnerOf(executable, game.FilePath);
            if (owner is { } other && other.Key != AzaharSaves.Key(game.FilePath)) return new(true, other.Rom, AzaharRpc.Options(game));
            return AzaharRpc.Options(game) is { Count: > 0 } missing ? new(false, null, missing) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
