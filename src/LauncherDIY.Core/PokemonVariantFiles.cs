using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The files of a randomized copy: the game itself and the notes written next to it ("<name> - Movimientos.txt"…).
// The save of the game and its copies live elsewhere and are not part of it.
public static partial class PokemonVariantFiles
{
    // Written only when a variant is created. The player can also get "Movimientos" and "Evoluciones" for an original game.
    private static readonly string[] OnlyVariants =
        ["Código.txt", "Megapiedras.txt", "Niveles.txt", "Viales.txt", "Liga.txt", "Prodigiosos.txt", "Gimnasios.txt"];

    private static readonly string[] Others = ["Movimientos.txt", "Evoluciones.txt", "Prodigiosos.json", "Gimnasios.json", "Estadísticas.json", "Nuzlocke.json", RunDiary.FileName, "Retos.json", "Reglas.json", PatchedGame.NoteName];

    // True only with proof that this app made the file: an original game must never be offered for deletion.
    public static bool IsVariant(GameEntry game) =>
        LauncherDIY.Arceus.ArceusVariant.Is(game.FilePath) || game.ExportShowdown || game.NuzlockeAssist || game.NuzlockeDuplicates || game.SaveReminder || game.BothBikes ||
        VariantName().IsMatch(Path.GetFileNameWithoutExtension(game.FilePath)) ||
        OnlyVariants.Any(note => File.Exists(Stem(game.FilePath) + note));

    // The default name of a variant includes the stem of the source file.
    public static string? SourceStem(string variantPath)
    {
        var stem = Path.GetFileNameWithoutExtension(variantPath);
        var suffix = VariantName().Match(stem);
        return suffix.Success && suffix.Index > 0 ? stem[..suffix.Index] : null;
    }

    // The notes that the engine writes next to a variant. The code is written by the app.
    private static readonly Func<string, string>[] EngineNotes =
    [
        AzaharWonderTrades.PoolPath, AzaharMoveReminder.SidecarPath, AzaharEvolutions.SidecarPath, AzaharMegaStones.SidecarPath,
        AzaharLevelCaps.SidecarPath, AzaharVials.SidecarPath, AzaharLeague.SidecarPath, AzaharGymRun.SidecarPath,
    ];

    // Takes them with the variant to its place. Those of an older variant with the same name do not describe this one,
    // so they never stay. The notes of a run (Nuzlocke, diary…) are of the player and are not touched.
    internal static void MoveNotes(string staged, string destination)
    {
        foreach (var note in EngineNotes)
        {
            if (File.Exists(note(staged))) File.Move(note(staged), note(destination), overwrite: true);
            else File.Delete(note(destination));
        }
        File.Delete(PokemonRandomizationCode.SidecarPath(destination));
        File.Delete(PatchedGame.NotePath(destination));
    }

    // The game first, then what goes with it.
    public static IReadOnlyList<string> Of(string romPath)
    {
        var stem = Stem(romPath);
        var files = OnlyVariants.Concat(Others).Select(note => stem + note).Prepend(Path.GetFullPath(romPath)).Where(File.Exists).ToList();
        if (Directory.Exists(stem + "Showdown")) files.Add(stem + "Showdown");
        return files;
    }

    private static string Stem(string romPath)
    {
        var path = Path.GetFullPath(romPath);
        return Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path)) + " - ";
    }

    [GeneratedRegex(@" - Randomizado -?\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex VariantName();
}
