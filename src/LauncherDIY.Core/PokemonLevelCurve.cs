namespace LauncherDIY.Core;

/// <summary>«Progresión más rápida»: la misma curva que DiyPokemonLevelCurve.java, para los límites de nivel de las generaciones 1 a 3.</summary>
public static class PokemonLevelCurve
{
    private static readonly (int From, int To)[] Points =
        [(1, 1), (5, 5), (10, 11), (14, 16), (30, 43), (46, 68), (55, 85), (59, 90), (70, 98), (79, 100)];

    public static byte Scale(int level)
    {
        for (var i = 1; i < Points.Length; i++)
        {
            var (low, high) = (Points[i - 1], Points[i]);
            if (level <= high.From)
                return (byte)Math.Floor(low.To + (level - low.From) * (high.To - low.To) / (double)(high.From - low.From) + 0.5);
        }
        return 100;
    }

    internal static byte[] Scale(byte[] levels) => levels.Select(level => Scale(level)).ToArray();
}
