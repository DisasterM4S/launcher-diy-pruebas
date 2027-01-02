using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Order, favourites and search of the library; safety copies, emulators, the hall and the end of each game.
public partial class MainWindow
{
    private enum GameOrder { Nombre, Reciente, Tiempo }

    private readonly PlayTime playTime = new(Path.Combine(DataRoot, "Tiempo de juego.json"));
    private readonly RunHall hall = new(Path.Combine(DataRoot, "Salón de runs.json"));
    private GameOrder order;

    private static string OrderMark => Path.Combine(DataRoot, "Orden de la biblioteca.txt");

    private void StartExtras()
    {
        Sounds.Start(DataRoot);
        Music.Start(DataRoot);
        GameExit.Start(DataRoot);
        GameSpeed.Start(DataRoot);
        StartBreak();
        ConsoleIntro.Start(DataRoot);
        SaveReminderWindow.Start(DataRoot);
        try
        {
            if (File.Exists(OrderMark)) Enum.TryParse(File.ReadAllText(OrderMark).Trim(), out order);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        PreviewKeyDown += (_, e) =>
        {
            if (finale is not null) return;
            if (e.Key == Key.F11 && sofa is null && Workspace.IsVisible) { e.Handled = true; OpenSofa(this, e); }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && Workspace.IsVisible) { e.Handled = true; OpenSearch(this, e); }
        };
    }

    // Favourites first, before arranging the related games together.
    private IEnumerable<GameRow> Sorted(IReadOnlyList<GameRow> rows)
    {
        var names = StringComparer.CurrentCultureIgnoreCase;
        var marked = rows.OrderByDescending(row => row.Favorite);
        switch (order)
        {
            case GameOrder.Reciente:
                return marked.ThenByDescending(row => row.Entry.LastPlayed ?? DateTime.MinValue).ThenBy(row => row.Name, names);
            case GameOrder.Tiempo:
                var played = playTime.Sessions.GroupBy(session => session.Juego).ToDictionary(game => game.Key, game => game.Sum(session => session.Segundos));
                return marked.ThenByDescending(row => played.GetValueOrDefault(row.Entry.Id)).ThenBy(row => row.Name, names);
            default:
                return marked.ThenBy(row => row.Name, names);
        }
    }

    private void OpenOrderMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), };
        foreach (var (value, label) in new[] { (GameOrder.Nombre, "Por nombre"), (GameOrder.Reciente, "Por último jugado"), (GameOrder.Tiempo, "Por tiempo jugado") })
        {
            var item = new MenuItem { Header = (value == order ? "✓  " : "     ") + label };
            item.Click += (_, _) =>
            {
                order = value;
                RefreshGames();
                Motion.Cascade(Games);
                try
                {
                    Directory.CreateDirectory(DataRoot);
                    File.WriteAllText(OrderMark, value.ToString());
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var grouping = new MenuItem { Header = "_Agrupar variantes", IsCheckable = true, IsChecked = GroupVariants };
        grouping.Click += (_, _) => ToggleVariantGrouping();
        menu.Items.Add(grouping);
        OpenMenu(menu, OrderButton, System.Windows.Controls.Primitives.PlacementMode.Bottom);
    }

    private void ToggleFavorite(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) SetFavorite(row.Entry);
    }

    private void SetFavorite(GameEntry game)
    {
        var now = state.Games.FirstOrDefault(entry => entry.Id == game.Id);
        if (now is null || !Persist(state.SetFavorite(game.Id, !now.Favorite))) return;
        Sounds.Play(Sounds.Kind.Choose);
        if (Current.Platform.Id == game.PlatformId) RefreshGames(Selected?.Entry.Id);
        Motion.Pop(FavoriteButton);
    }

    private void ShowFavorite(GameRow? row)
    {
        var on = row?.Favorite == true;
        FavoriteButton.Content = on ? "★" : "☆";
        FavoriteButton.Foreground = on ? new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x6B)) : Brushes.White;
        FavoriteButton.ToolTip = on ? "Quitar de favoritos" : "Marcar como favorito: sale el primero de su consola y en el buscador";
        AutomationProperties.SetName(FavoriteButton, on ? "Quitar de favoritos" : "Marcar como favorito");
        FavoriteButton.Visibility = initialLoad.IsReadOnly ? Visibility.Collapsed : Visibility.Visible;
    }

    private List<GameRow> EveryGame()
    {
        var views = Platforms.Items.OfType<PlatformView>().ToDictionary(view => view.Platform.Id);
        return state.Games.Where(game => views.ContainsKey(game.PlatformId))
            .Select(game => new GameRow(game, views[game.PlatformId], File.Exists(game.FilePath), coverImages)).ToList();
    }

    private void OpenSearch(object sender, RoutedEventArgs e)
    {
        var root = (Grid)Content;
        if (root.Children.OfType<SearchPalette>().Any()) return;
        var focused = Keyboard.FocusedElement;
        var palette = new SearchPalette(EveryGame());
        palette.Closed += row =>
        {
            root.Children.Remove(palette);
            if (row is null)
            {
                focused?.Focus();
                return;
            }
            Sounds.Play(Sounds.Kind.Choose);
            SelectGame(row.Entry);
            if (Games.SelectedItem is not { } chosen) return;
            Games.ScrollIntoView(chosen);
            Games.UpdateLayout();
            (Games.ItemContainerGenerator.ContainerFromItem(chosen) as ListBoxItem)?.Focus();
        };
        root.Children.Add(palette);
    }

    private string? EmulatorOf(string platformId) => GetEngineExecutable(PlatformCatalog.Get(platformId));

    // The one that opens this game, which also says where its save is.
    private string? EmulatorOf(GameEntry game) => game.SsLink ? SsLinkApp.Program : EmulatorOf(game.PlatformId);

    private void OpenSafety()
    {
        if (activeRandomization is not null)
        {
            ShowStatus("Espera a que termine la randomización.", true);
            return;
        }
        if (syncing)
        {
            ShowStatus("Espera a que termine de sincronizarse el perfil.");
            return;
        }
        var safety = new SafetyWindow(DataRoot, state, EmulatorOf, store.Save) { Owner = this };
        PauseAutoCopy();
        safety.ShowDialog();
        if (!safety.Done)
        {
            CheckAutoCopy();
            return;
        }
        ((App)Application.Current).OpenAgain = true;
        Application.Current.Shutdown();
    }

    private bool FindEmulators()
    {
        var finder = new FinderWindow(EmulatorOf) { Owner = this };
        if (finder.ShowDialog() != true || finder.Chosen is not { Count: > 0 } chosen) return false;
        try
        {
            var next = chosen.Aggregate(state, (library, emulator) => library.WithEmulator(emulator.PlatformId, emulator.Executable));
            if (!Persist(next)) return false;
        }
        catch (ArgumentException error)
        {
            ShowStatus(error.Message, true);
            return false;
        }
        UpdateEngineStatus();
        ShowStatus($"Emuladores configurados para {string.Join(", ", chosen.Select(emulator => PlatformCatalog.Get(emulator.PlatformId).Name))}.");
        return true;
    }

    // A game of a restored copy that was missing: its saves were waiting for it.
    private bool PlaceParked(Guid id, Platform platform, string romPath)
    {
        try
        {
            return SafetyCopy.PlaceParked(DataRoot, id, platform.Id, romPath, EmulatorOf(platform.Id));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowStatus($"No se pudo recuperar la partida de este juego: sigue guardada. {error.Message}", true);
            return false;
        }
    }

    private void OpenHistory(object sender, RoutedEventArgs e)
    {
        var page = new HistoryPage(hall, playTime);
        page.BackRequested += HidePage;
        page.StatisticsRequested += () => OpenStatistics(() => OpenHistory(this, new RoutedEventArgs()));
        page.DexRequested += () => OpenDex(() => OpenHistory(this, new RoutedEventArgs()));
        page.FinaleRequested += PlayFinale;
        ShowPage(page, ((SolidColorBrush)FindResource("CanvasBrush")).Color);
    }

    // The music of the sofa is not heard over a game, nor while it opens.
    private int gamesOpen;

    private void HoldMusic() => Music.Held = launching || gamesOpen > 0 || InBackground;

    // How often, in seconds: the tests cannot wait a quarter of an hour.
    private static readonly TimeSpan SaveEvery = int.TryParse(Environment.GetEnvironmentVariable("LAUNCHER_DIY_GUARDAR"), out var seconds) ? TimeSpan.FromSeconds(seconds) : SaveWatch.Every;

    private void RemindToSave(int processId, GameRow row, Platform platform, string? executable)
    {
        if (PokemonSaves.SaveFile(platform, row.FilePath, executable, Path.Combine(DataRoot, "Partidas 3DS")) is not { } save) return;
        // From the fourth generation on, the menu of the game opens with X.
        var menu = platform.Id is "gb" or "gbc" or "gba" ? "Start" : platform.Id == "switch" ? "la flecha ↑ de la cruceta" : "X";
        // The variants made to remind it do it always.
        var always = row.Entry.SaveReminder;
        _ = Task.Run(() => SaveWatch.WatchAsync(processId, row.FilePath, save, SaveEvery, () => (always || SaveReminderWindow.Enabled) && GameExit.InFront(processId),
            played => Dispatcher.BeginInvoke(() => SaveReminderWindow.ShowReminder(Math.Max(1, (int)played.TotalMinutes), menu)), showdownCancellation.Token));
    }

    private readonly PersonalDex dex = new(Path.Combine(DataRoot, "Pokédex personal.json"));

    // What the last save brings to the Pokédex of the player.
    private async Task NoteDex(GameRow row, string title, Platform platform, string? executable)
    {
        try
        {
            var name = row.Name;
            var fresh = await Task.Run(() =>
            {
                if (PokemonSaves.FindSave(platform, row.FilePath, executable, Path.Combine(DataRoot, "Partidas 3DS")) is not { } save || PersonalDex.Read(row.FilePath, save, title, name) is not { } run) return [];
                var before = PersonalDex.Of(dex.Note([]), hall.Entries);
                dex.Note([run]);
                // The first time everything would be new.
                return before.Runs == 0 ? [] : run.Tenidos.Where(species => !before.Had.ContainsKey(species)).ToList();
            });
            if (fresh.Count == 0) return;
            var first = PKHeX.Core.SpeciesName.GetSpeciesName((ushort)fresh[0], (int)PKHeX.Core.LanguageID.Spanish);
            ShowStatus(fresh.Count == 1 ? $"{first} es nuevo en tu Pokédex." : $"{fresh.Count} Pokémon nuevos en tu Pokédex, como {first}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    // Closed with the controller, the app comes back to the front to go on with it. The sofa already comes back by itself.
    private async Task LeaveWithPad(int processId, string emulator, CancellationToken cancellation)
    {
        if (!await GameExit.WatchAsync(processId, emulator, cancellation) || sofa is not null || InBackground) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    // What the line of the bottom said when the game was closed.
    private string saidAtEnd = "";

    // After a game closes: a League just won goes to the hall.
    private async Task WaitForEnd(int processId, GameRow row, Platform platform, string? executable, CancellationToken cancellation)
    {
        endings++;
        try
        {
            await FollowToEnd(processId, row, platform, executable, cancellation);
            // Its time is noted a moment later.
            await Task.Delay(TimeSpan.FromSeconds(3.5), cancellation);
            await CountCards(loud: true, before: StatusText.Text != saidAtEnd ? StatusText.Text : null);
        }
        catch (OperationCanceledException) { }
        finally { endings--; }
    }

    private async Task FollowToEnd(int processId, GameRow row, Platform platform, string? executable, CancellationToken cancellation)
    {
        try
        {
            gamesOpen++;
            HoldMusic();
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            await process.WaitForExitAsync(cancellation);
        }
        catch (Exception error) when (error is ArgumentException or OperationCanceledException or InvalidOperationException) { }
        gamesOpen--;
        HoldMusic();
        MoveBackdrop();
        saidAtEnd = StatusText.Text;
        if (cancellation.IsCancellationRequested || row.Game is not { } look) return;
        if (!initialLoad.IsReadOnly) await NoteDex(row, look.Title, platform, executable);
        try
        {
            var name = row.Name;
            var won = await Task.Run(() => hall.PutIfWon(row.FilePath, look.Title, name,
                AzaharRun.Load(row.FilePath, PokemonSaves.FindSave(platform, row.FilePath, executable, Path.Combine(DataRoot, "Partidas 3DS")))));
            if (!won) return;
            if (hall.Of(row.FilePath) is { } entry) PlayFinale(entry);
            ShowStatus($"¡Has ganado la Liga! «{name}» ya está en el salón de runs.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }
}
