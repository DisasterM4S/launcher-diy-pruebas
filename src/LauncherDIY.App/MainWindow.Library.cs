using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// Adding, finding, renaming and removing the games of the library.
public partial class MainWindow
{
    private void ImportGames(object sender, RoutedEventArgs e) => OpenMenu(ImportMenu(), ImportButton, PlacementMode.Bottom);

    private ContextMenu ImportMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu") };
        Fill(menu, [Entry("Elegir _archivos…", async (_, _) => await ChooseFiles()), Entry("Una _carpeta entera…", async (_, _) => await ChooseFolder())],
            [Entry("Aplicar un _parche de fans…", async (_, _) => await ChoosePatch(null), can: activeRandomization is null)]);
        return menu;
    }

    private async Task ChooseFiles()
    {
        var picker = CreateGamePicker(Current.Platform, "Añadir juegos de " + Current.Platform.Name, multiple: true);
        picker.Filter = $"{Current.Platform.FileFilter};{string.Join(";", PatchArchive.Extensions.Select(extension => "*" + extension))}";
        if (picker.ShowDialog(this) == true) await Import(picker.FileNames);
    }

    private async Task ChooseFolder()
    {
        var picker = new OpenFolderDialog { Title = "Carpeta con juegos de cualquier consola", Multiselect = true };
        if (picker.ShowDialog(this) == true) await Import(picker.FolderNames);
    }

    private Task? unpacking;

    // The games of what was downloaded: where they have been left, and the archives that only have patches.
    private async Task<(List<string> Games, List<string> Others, string? Problem)> Unpack(IReadOnlyList<string> archives)
    {
        var (games, others) = (new List<string>(), new List<string>());
        string? problem = null;
        foreach (var archive in archives)
        {
            var name = Path.GetFileName(archive);
            ShowStatus($"Abriendo «{name}»…");
            var open = true;
            var progress = new Progress<double>(part => { if (open) ShowStatus($"Extrayendo «{name}»… {part:P0}"); });
            var steps = new Steps(progress);
            var work = Task.Run(() => GameArchive.ExtractAsync(archive, Path.Combine(DataRoot, GameArchive.Folder), steps, coverCancellation.Token));
            // Who closes the app waits for it: it cannot fail there.
            unpacking = work.ContinueWith(_ => { }, TaskScheduler.Default);
            try
            {
                var result = await work;
                if (result.State == GameArchive.Kind.Ready) games.Add(result.Folder!);
                else if (result.State == GameArchive.Kind.NoGames) others.Add(archive);
                else problem ??= result.Problem;
            }
            finally
            {
                open = false;
                unpacking = null;
            }
        }
        ShowStatus(null);
        return (games, others, problem);
    }

    // Only when the number that is seen changes.
    private sealed class Steps(IProgress<double> shown) : IProgress<double>
    {
        private int last = -1;

        public void Report(double value)
        {
            if ((int)(value * 100) is var now && now == last) return;
            last = now;
            shown.Report(now / 100.0);
        }
    }

    // Games go to the library, and patches to their page. The covers can wait.
    private async Task Import(IReadOnlyList<string> paths)
    {
        if (initialLoad.IsReadOnly || paths.Count == 0) return;
        if (unpacking is not null)
        {
            ShowStatus("Espera a que termine de extraerse el otro juego.", true);
            return;
        }
        var archives = paths.Where(path => PatchArchive.Is(path) && !Directory.Exists(path)).ToList();
        List<string> unpacked = [], others = [];
        string? problem = null;
        try
        {
            if (archives.Count > 0) (unpacked, others, problem) = await Unpack(archives);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        var patches = paths.Where(path => others.Contains(path) || !archives.Contains(path) && RomPatch.IsPatch(path)).ToList();
        var games = paths.Except(patches).Except(archives).ToList();
        var added = games.Count + unpacked.Count == 0 ? [] : await AddToLibrary(games, unpacked);
        if (problem is not null)
        {
            ShowStatus(added.Count > 0 ? $"{StatusText.Text} {problem}" : problem, true);
        }
        var covers = FindAll();
        if (patches.Count > 0) await ApplyPatches(patches, alone: patches.Count == paths.Count);
        await covers;

        async Task FindAll()
        {
            foreach (var (platform, entries) in added) await FindCovers(platform, entries, reportStatus: false);
        }
    }

    // Files and folders, each game to its console. A whole folder is asked about first: it may bring more than expected.
    // Unpacked: the folders of what came compressed, that was chosen one by one.
    private async Task<List<(Platform Platform, GameEntry[] Games)>> AddToLibrary(IReadOnlyList<string> paths, IReadOnlyList<string> unpacked)
    {
        var current = atHome ? null : Current.Platform;
        var folders = paths.Any(Directory.Exists);
        if (folders) ShowStatus("Buscando juegos en la carpeta…");
        LibraryImport.Found found;
        try
        {
            found = await Task.Run(() => LibraryImport.Look([.. paths, .. unpacked], current, coverCancellation.Token));
        }
        catch (OperationCanceledException)
        {
            return [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"No se pudo leer la carpeta. {error.Message}", true);
            return [];
        }
        if (folders) ShowStatus(null);

        var next = state;
        var added = new List<(Platform Platform, GameEntry[] Games)>();
        foreach (var (platform, files) in found.Groups)
        {
            next = next.AddGames(platform, files, out var count);
            if (count > 0) added.Add((platform, next.Games.TakeLast(count).ToArray()));
        }
        var total = added.Sum(group => group.Games.Length);
        if (total == 0)
        {
            ShowStatus(found.Count > 0 ? "Esos juegos ya están en la biblioteca."
                : found.Compressed ? "Los juegos de esa carpeta están comprimidos. Selecciona los archivos zip, 7z o rar en vez de la carpeta."
                : folders ? "No hay juegos en esa carpeta." : "Ese formato no es de ninguna de las consolas.", true);
            return [];
        }
        var games = total == 1 ? "1 juego" : $"{total} juegos";
        if (folders && !Dialog.Yes(this, "Añadir juegos", $"¿Añadir {games} a la biblioteca?",
                string.Join("\n", added.Select(group => $"{group.Platform.Name}: {group.Games.Length}")) + "\n\nLos archivos se quedan donde están.", "_Añadir")) return [];
        if (!Persist(next)) return [];

        // The console on the screen, if it got any.
        var shown = added.FirstOrDefault(group => group.Platform.Id == current?.Id);
        if (shown.Games is null) shown = added[0];
        SelectGame(shown.Games[^1]);
        RefreshGames(shown.Games[^1].Id);
        var repeated = found.Count - total;
        var newest = added.Where(group => group.Platform.Id == "3ds").SelectMany(group => group.Games).ToList();
        var encrypted = await Task.Run(() => newest.Where(game => AzaharRom.Encrypted(game.FilePath)).Select(game => GameRow.Title(game)).ToList());
        var closed = encrypted.Count switch
        {
            0 => "",
            1 when total == 1 => " " + EncryptedText,
            1 => $" «{encrypted[0]}» está cifrado y Azahar no puede abrirlo. Hace falta una copia descifrada de tu cartucho.",
            _ => $" {encrypted.Count} están cifrados y Azahar no puede abrirlos: {string.Join(", ", encrypted.Take(3).Select(name => $"«{name}»"))}{(encrypted.Count > 3 ? "…" : "")}. Hacen falta copias descifradas de tus cartuchos.",
        };
        ShowStatus($"{(total == 1 ? "Se añadió 1 juego" : $"Se añadieron {total} juegos")}{(added.Count > 1 ? $" en {added.Count} consolas" : current?.Id == shown.Platform.Id ? "" : $" en {shown.Platform.Name}")}." +
            (repeated > 0 ? $" {(repeated == 1 ? "Otro ya estaba" : $"Otros {repeated} ya estaban")} en la biblioteca." : "") + (unpacked.Count switch
            {
                0 => "",
                1 => $" Está extraído en {unpacked[0]}: no borres esa carpeta.",
                _ => " Están extraídos en carpetas junto a los archivos comprimidos: no las borres.",
            }) + closed, closed.Length > 0);
        return added;
    }

    private Border? dropHere;
    private readonly DispatcherTimer dropLeft = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private void StartDrop()
    {
        if (initialLoad.IsReadOnly) return;
        AllowDrop = true;
        DragEnter += (_, e) => Drag(e);
        DragOver += (_, e) => Drag(e);
        // Going from one part of the window to another also counts as leaving: it is left when nothing follows.
        dropLeft.Tick += (_, _) => HideDrop();
        DragLeave += (_, _) => dropLeft.Start();
        Drop += async (_, e) =>
        {
            HideDrop();
            if (!CanDrop(e) || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            e.Handled = true;
            Activate();
            await Import(paths);
        };
    }

    private bool CanDrop(DragEventArgs e) => Workspace.IsVisible && sofa is null && finale is null && activeRandomization is null && e.Data.GetDataPresent(DataFormats.FileDrop);

    private void Drag(DragEventArgs e)
    {
        dropLeft.Stop();
        e.Handled = true;
        e.Effects = CanDrop(e) ? DragDropEffects.Copy : DragDropEffects.None;
        if (e.Effects == DragDropEffects.None || dropHere is not null) return;
        var patch = e.Data.GetData(DataFormats.FileDrop) is string[] files && files.All(file => RomPatch.Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase));
        dropHere = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x15, 0x26)), BorderBrush = (Brush)FindResource("MintBrush"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(16),
            Margin = new Thickness(16), IsHitTestVisible = false,
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    Pieces.Text(patch ? "Suelta para aplicar el parche" : "Suelta para añadir a la biblioteca", 24, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center),
                    Pieces.Text(patch ? "Se crea un juego nuevo: el original no se toca." : "Juegos sueltos o comprimidos, carpetas enteras o parches de fans.", 14, "MutedBrush", margin: new Thickness(0, 6, 0, 0), align: TextAlignment.Center),
                },
            },
        };
        ((Grid)Content).Children.Add(dropHere);
        Motion.Enter(dropHere, 0, 140);
    }

    private void HideDrop()
    {
        dropLeft.Stop();
        if (dropHere is not null) ((Grid)Content).Children.Remove(dropHere);
        dropHere = null;
    }

    private void LocateGame(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row)
            return;

        var platform = Current.Platform;
        var picker = CreateGamePicker(platform, "Localizar " + row.Name, multiple: false);
        if (picker.ShowDialog(this) != true)
            return;

        try
        {
            if (Persist(state.RelocateGame(platform, row.Entry.Id, picker.FileName)))
            {
                // The same file in another folder goes on with its run.
                Try(() => MovedGames.Follow(DataRoot, row.Entry.FilePath, picker.FileName, EmulatorOf(platform.Id)));
                var recovered = PlaceParked(row.Entry.Id, platform, picker.FileName);
                RefreshGames(row.Entry.Id);
                ShowStatus(recovered ? "Se actualizó la ubicación del juego, y vuelve a tener la partida de tu copia de seguridad." : "Se actualizó la ubicación del juego.");
            }
        }
        catch (ArgumentException error)
        {
            ShowStatus(error.Message, true);
        }
    }

    private void RenameGame(object sender, RoutedEventArgs e) => RenameSelectedGame();

    private void RenameSelectedGame()
    {
        if (initialLoad.IsReadOnly || Selected is not { } row)
            return;

        var dialog = new GameNameWindow(row.Name) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        var next = state.RenameGame(row.Entry.Id, dialog.GameTitle);
        if (!ReferenceEquals(next, state) && Persist(next))
        {
            RefreshGames(row.Entry.Id);
            ShowStatus("Se actualizó el nombre en la biblioteca.");
        }
    }

    private void RemoveGame(object sender, RoutedEventArgs e)
    {
        if (initialLoad.IsReadOnly || Selected is not { } row)
            return;
        if (row.Made is { } what && File.Exists(row.FilePath))
        {
            RemoveMade(row, what);
            return;
        }

        if (Dialog.Yes(this, "Quitar juego", $"¿Quitar «{row.Name}» de la biblioteca?", "El archivo y tu partida se conservan: puedes volver a añadirlo cuando quieras.", "_Quitar", careful: true) &&
            Persist(state.RemoveGame(row.Entry.Id)))
        {
            RefreshGames();
            ShowStatus("Se quitó el juego de la biblioteca.");
        }
    }

    // One that this app made can also be deleted: the original is somewhere else.
    private void RemoveMade(GameRow row, string what)
    {
        var files = PokemonVariantFiles.Of(row.FilePath);
        var dialog = new RemoveVariantWindow(row.Name, what, new FileInfo(row.FilePath).Length) { Owner = this };
        if (dialog.ShowDialog() != true || initialLoad.IsReadOnly) return;

        var left = false;
        if (dialog.DeleteFiles)
        {
            var sent = RecycleBin.Send(new System.Windows.Interop.WindowInteropHelper(this).Handle, files);
            if (File.Exists(row.FilePath))
            {
                ShowStatus($"No se pudo borrar «{row.Name}», así que sigue en la biblioteca. Cierra el emulador si lo tiene abierto y vuelve a intentarlo.", true);
                return;
            }
            left = !sent;
        }

        var next = state.RemoveGame(row.Entry.Id);
        if (dialog.DeleteFiles)
            foreach (var game in state.Games.Where(game => StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, row.FilePath)))
                next = next.RemoveGame(game.Id);
        if (!Persist(next)) return;
        RefreshGames();
        ShowStatus(!dialog.DeleteFiles ? "Se quitó el juego de la biblioteca."
            : left ? $"Se borró el {what}, pero alguno de sus archivos de datos sigue en la carpeta."
            : $"Se quitó de la biblioteca y el {what} está en la papelera.", left);
    }

    private async void GamesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F2)
        {
            e.Handled = true;
            RenameSelectedGame();
        }
        else if (e.Key == Key.Delete)
        {
            e.Handled = true;
            RemoveGame(sender, e);
        }
        else if (e.Key == Key.Enter && !IsFamilyButton(e.OriginalSource))
        {
            e.Handled = true;
            await LaunchSelected();
        }
        else if (e.Key == Key.Space && e.OriginalSource is ListBoxItem && Selected is { FamilyCount: > 0 } family)
        {
            e.Handled = true;
            ToggleFamily(family);
        }
    }

    private static OpenFileDialog CreateGamePicker(Platform platform, string title, bool multiple) => new()
    {
        Title = title,
        Filter = platform.FileFilter,
        CheckFileExists = true,
        Multiselect = multiple,
        AddExtension = false,
    };
}
