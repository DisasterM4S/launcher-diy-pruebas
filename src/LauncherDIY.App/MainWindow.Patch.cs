using System.IO;
using System.Windows;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// Hacks and translations of fans: from the patch to the new game in the library.
public partial class MainWindow
{
    private async Task ChoosePatch(GameRow? asked)
    {
        var picker = new OpenFileDialog
        {
            Title = asked is null ? "Elegir un parche de fans" : "Elegir un parche para " + asked.Name,
            Filter = $"Parches de fans|{string.Join(";", RomPatch.Extensions.Concat(PatchArchive.Extensions).Select(extension => "*" + extension))}|Todos los archivos|*.*",
            CheckFileExists = true,
            Multiselect = true,
            AddExtension = false,
        };
        if (picker.ShowDialog(this) == true) await ApplyPatches(picker.FileNames, asked);
    }

    // Patches, or what was downloaded with them inside. Asked: the game from whose menu it was opened. Alone: nothing else came with them, so that there are none is worth telling.
    private async Task ApplyPatches(IReadOnlyList<string> files, GameRow? asked = null, bool alone = true)
    {
        if (initialLoad.IsReadOnly || !Workspace.IsVisible) return;
        if (activeRandomization is not null)
        {
            ShowStatus("Se está creando otro juego. Cuando termine, vuelve a elegir el parche.", true);
            return;
        }
        var folder = Path.Combine(Path.GetTempPath(), $"LauncherDIY-parche-{Guid.NewGuid():N}");
        // Closing the app does not wait for the page.
        using var closing = coverCancellation.Token.Register(() => Discard(folder));
        try
        {
            ShowStatus("Abriendo el parche…");
            var (patches, problem) = await OpenPatches(files, folder, coverCancellation.Token);
            ShowStatus(null);
            if (patches.Count == 0)
            {
                if (alone || problem is not null) ShowStatus(problem ?? (files.Count == 1 ? $"En «{Path.GetFileName(files[0])}» no hay juegos ni parches que pueda abrir." : "En esos archivos no hay juegos ni parches que pueda abrir."), true);
                return;
            }
            // Something else may have been opened meanwhile.
            if (!Workspace.IsVisible) return;

            // A randomized copy is not what a patch asks for, except when the player says so. The same file can be in two consoles: the one on the screen counts more.
            var consoles = PlatformCatalog.All.Select(platform => platform.Id).ToList();
            var here = atHome ? null : Current.Platform.Id;
            var games = EveryGame().Where(row => row.Exists && RomPatch.CanChange(row.FilePath) && (!row.IsVariant || row.Entry.Id == asked?.Entry.Id))
                .OrderByDescending(row => row.Entry.Id == asked?.Entry.Id).ThenByDescending(row => row.Entry.PlatformId == here).ThenBy(row => consoles.IndexOf(row.Entry.PlatformId))
                .DistinctBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase).ToList();
            var page = new PatchPage(patches, games, asked, new((DataTemplate)FindResource("GameTile"), PickOriginal, PickFolder, CreatePatched));
            ShowPage(page, page.CaptionColor);
            var made = await page.Closed;
            HidePage();
            if (made is not null) await AddPatched(made);
        }
        catch (OperationCanceledException) { }
        finally
        {
            Discard(folder);
        }
    }

    // Those that can be used, and what is wrong with the first of the others.
    private static Task<(List<PatchPage.Source> Patches, string? Problem)> OpenPatches(IReadOnlyList<string> files, string folder, CancellationToken cancellation) => Task.Run(async () =>
    {
        var patches = new List<PatchPage.Source>();
        string? problem = null;
        foreach (var (turn, file) in files.Index())
        {
            var archive = PatchArchive.Is(file) ? file : null;
            var inside = archive is null ? [file] : await PatchArchive.UnpackAsync(file, Path.Combine(folder, turn.ToString()), cancellation);
            foreach (var patch in inside)
            {
                try
                {
                    patches.Add(new(RomPatch.Open(patch, cancellation), archive));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    problem ??= error is InvalidDataException ? error.Message : $"No se pudo abrir el parche. {error.Message}";
                }
            }
        }
        return (patches, problem);
    }, cancellation);

    private static void Discard(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    // A game that may not be in the library. It is only read, so it does not have to be added.
    private GameRow? PickOriginal()
    {
        var platforms = PlatformCatalog.All.Where(platform => platform.Extensions.Any(extension => RomPatch.CanChange("juego" + extension))).ToList();
        var picker = new OpenFileDialog
        {
            Title = "Elegir el juego original",
            Filter = $"Juegos|{string.Join(";", platforms.SelectMany(platform => platform.Extensions).Where(extension => RomPatch.CanChange("juego" + extension)).Distinct().Select(extension => "*" + extension))}",
            CheckFileExists = true,
            AddExtension = false,
        };
        if (picker.ShowDialog(this) != true || platforms.FirstOrDefault(platform => platform.Accepts(picker.FileName)) is not { } console) return null;
        var path = Path.GetFullPath(picker.FileName);
        return new GameRow(new GameEntry(Guid.NewGuid(), console.Id, path), Platforms.Items.OfType<PlatformView>().First(view => view.Platform.Id == console.Id), true, coverImages);
    }

    private string? PickFolder(string current)
    {
        var picker = new OpenFolderDialog { Title = "Carpeta para el juego nuevo", InitialDirectory = current };
        return picker.ShowDialog(this) == true ? picker.FolderName : null;
    }

    // What went wrong, or nothing.
    private async Task<string?> CreatePatched(PatchPage.Order order, IProgress<double> progress, CancellationToken leaving)
    {
        // Closing the app waits until nothing is left halfway.
        using var closing = new CancellationTokenSource();
        using var either = CancellationTokenSource.CreateLinkedTokenSource(closing.Token, leaving);
        activeRandomization = closing;
        UpdateActions();
        try
        {
            await Task.Run(() => PatchedGame.Make(order.Patch, order.Original.FilePath, order.Destination, order.Same, progress, either.Token));
            return null;
        }
        catch (OperationCanceledException)
        {
            return "Se ha cancelado.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            return error is UnauthorizedAccessException ? "No se puede escribir en esa carpeta. Elige otra." : error.Message;
        }
        finally
        {
            activeRandomization = null;
            UpdateActions();
            if (closing.IsCancellationRequested) Close();
        }
    }

    private async Task AddPatched(PatchPage.Order made)
    {
        var platform = made.Original.View.Platform;
        var source = state.Games.FirstOrDefault(game => game.PlatformId == platform.Id &&
            StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, made.Original.FilePath))?.Id;
        var next = state.AddGames(platform, [made.Destination], out _);
        // It was already there if an old one with that name was deleted outside.
        if (next.Games.FirstOrDefault(game => game.PlatformId == platform.Id && StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, made.Destination)) is not { } entry ||
            !Persist(next.LinkSource(entry.Id, source)))
        {
            ShowStatus($"Juego guardado en «{made.Destination}». Puedes añadirlo desde la biblioteca.", true);
            return;
        }
        SelectGame(entry);
        RefreshGames(entry.Id);
        PlayButton.Focus();
        ShowStatus($"«{GameRow.Title(entry)}» está en {platform.Name}, listo para jugar. El original sigue como estaba.");
        // Its own cover, when it is known. If not, that of the original.
        await FindCovers(platform, [entry], reportStatus: false);
        try
        {
            if (StillInLibrary(entry) && coverImages.Load(entry) is null && coverImages.Copy(made.Original.Entry, entry) is { } cover) ShowCover(entry, cover);
        }
        catch (Exception error) when (CoverImages.IsImageError(error))
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    // Some hacks go on being the same game inside and others do not: what was said when it was created can be changed.
    private void TurnPatchedRun(GameRow row)
    {
        if (row.Patch is not { } patch) return;
        try
        {
            (patch with { Same = !patch.Same }).Write(row.FilePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"No se pudo guardar. {error.Message}", true);
            return;
        }
        RefreshGames(row.Entry.Id);
        ShowStatus(patch.Same ? $"«{row.Name}» ya no usa «Mi partida»." : $"«{row.Name}» usa «Mi partida». Si salen datos falsos, es que por dentro es otro juego: apágalo en el mismo sitio.");
    }
}
