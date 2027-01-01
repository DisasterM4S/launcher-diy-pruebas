using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The home page, the statistics and the end of a run that was won.
public partial class MainWindow
{
    private const int RecentGames = 6;
    private HomePage? home;
    private bool atHome;
    private int homeRevision;
    private string shownHome = "";
    private Finale? finale;
    private RunHall.Entry? pendingFinale;
    private (WindowState State, WindowStyle Style, ResizeMode Resize) beforeFullScreen;

    private void GoHome(object sender, RoutedEventArgs e)
    {
        if (atHome || LastGame is null) return;
        Sounds.Play(Sounds.Kind.Choose);
        ShowHome();
        Motion.Enter(HomeHost, 10, 200);
    }

    private void ShowHome()
    {
        if (LastGame is not { } last) return;
        // Its colours are those of the console of the last game.
        SelectGame(last);
        if (home is null)
        {
            home = new HomePage(RunCard.Pieces(), (DataTemplate)FindResource("GameTile"), !initialLoad.IsReadOnly);
            home.PlayRequested += async row =>
            {
                if (launching) return;
                SelectGame(row.Entry);
                if (Selected?.Entry.Id == row.Entry.Id) await LaunchSelected();
            };
            home.RunRequested += row => { SelectGame(row.Entry); if (Selected?.Entry.Id == row.Entry.Id) OpenRun(this, new RoutedEventArgs()); };
            home.GameRequested += row => { SelectGame(row.Entry); Motion.Enter(LibraryArea, 10, 200); };
            home.AsideRequested += row => { SetAside(row.Entry.Id, true); Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, PadGuide.Arrive); };
            home.CatchRequested += (row, level) => OpenCatch(row, row.View.Platform, level);
            home.HallRequested += () => OpenHistory(this, new RoutedEventArgs());
            home.DexRequested += () => OpenDex(HidePage);
            home.CardsRequested += () => OpenCards(HidePage);
            home.AlbumRequested += () => OpenCards(HidePage, CardsPage.AlbumTab);
            home.CardRequested += ViewCard;
            home.StatisticsRequested += () => OpenStatistics(HidePage);
            home.TournamentRequested += OpenTournament;
            home.AchievementsRequested += () => OpenAchievements(HidePage);
            HomeHost.Content = home;
        }
        atHome = true;
        ShowStatus(initialLoad.IsReadOnly ? initialLoad.Warning : null, initialLoad.IsReadOnly);
        PlaceHome();
        RefreshHome();
    }

    // The console already chosen does not change the selection.
    private void PlatformClicked(object sender, MouseButtonEventArgs e)
    {
        if (!atHome || ItemsControl.ContainerFromElement(Platforms, (DependencyObject)e.OriginalSource) is null) return;
        Sounds.Play(Sounds.Kind.Choose);
        LeaveHome();
        Motion.Enter(LibraryArea, 10, 200);
    }

    private void PlatformKey(object sender, KeyEventArgs e)
    {
        if (atHome && e.Key is (Key.Enter or Key.Space)) LeaveHome();
    }

    private void LeaveHome()
    {
        if (!atHome) return;
        atHome = false;
        homeRevision++;
        PlaceHome();
        UpdateDetails();
    }

    private void PlaceHome()
    {
        HomeHost.Visibility = atHome ? Visibility.Visible : Visibility.Collapsed;
        LibraryArea.Visibility = atHome ? Visibility.Collapsed : Visibility.Visible;
        // At home no console is the current one.
        Platforms.Tag = atHome;
        ShowContinue();
        MoveHome();
    }

    private void MoveHome()
    {
        if (home is not null) home.Live = atHome && IsActive && Workspace.IsVisible && finale is null;
    }

    // Reads again what the page tells. It is only drawn again when something has changed.
    private async void RefreshHome()
    {
        if (!atHome || home is null || LastGame is not { } newest) return;
        var revision = ++homeRevision;
        var played = state.Games.Where(game => game.InProgress).OrderByDescending(game => game.LastPlayed).Select(game => game.Id).Take(RecentGames + 1).ToList();
        var rows = EveryGame().Where(row => played.Contains(row.Entry.Id)).OrderBy(row => played.IndexOf(row.Entry.Id)).ToList();
        if (rows.FirstOrDefault(row => row.Entry.Id == newest.Id) is not { } last) return;
        var playing = rows.FirstOrDefault(row => row is { Exists: true, Game: not null });
        var emulator = playing is null ? null : EmulatorOf(playing.Entry);
        var sessions = playTime.Sessions;
        var (picture, run, rules, changedTypes) = await Task.Run(() =>
        {
            ImageSource? picture = null;
            try
            {
                picture = last.Game?.LegendFrame() ?? coverImages.LoadTile(last.Entry);
            }
            catch (Exception error) when (CoverImages.IsImageError(error)) { }
            if (playing is null) return (picture, null, null, false);
            var (run, rules, changed) = ReadRun(playing.FilePath, playing.View.Platform, emulator);
            return (picture, run, rules, changed);
        });
        if (revision != homeRevision || !atHome) return;
        var now = string.Join("|", rows.Select(row => $"{row.Entry.Id} {row.Name} {row.Exists} {row.Favorite}")) + $"|{newest.LastPlayed}|{DateTime.Now:yyyyMMdd}|{DateTime.Now.Hour is >= 6 and < 13}{DateTime.Now.Hour is >= 13 and < 21}|" +
            $"{sessions.Sum(session => session.Segundos):F0}|{run?.SavedAt:O} {run?.Deaths.Count} {run?.Pending.Count} {run?.Places.Count}|" + string.Join(",", rules?.All.Select(rule => $"{rule}{rules.BreakOf(rule.Reto)}") ?? []);
        CardAlbum.State? showcase = null;
        if (!initialLoad.IsReadOnly)
            try
            {
                if (cards.Now is { Cromos.Count: > 0 } or { Recuerdos.Count: > 0 }) showcase = cards.Now;
            }
            // The page of the cards tells it.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        now += "|" + (showcase is null ? "" : "V" + showcase.Cromos.Count + ":" + string.Join(",", showcase.Showcase())) + "|" + Worn.Of(AspectKind.Paseo);
        if (now != shownHome)
        {
            shownHome = now;
            home.Show(new HomePage.Data(last, LastPlayedText(last.Entry.Id), playTime.Total(last.Entry.Id), playing, run,
                run is null || playing is null ? null : new RunView(run, playing.Name, playing.Game, null, 0, rules, changedTypes), sessions, rows.Where(row => !ReferenceEquals(row, last)).ToList()) { Cards = showcase },
                picture ?? last.View.Drawing());
        }
        MoveHome();
    }

    private void OpenStatistics(Action back)
    {
        var games = PokemonOfLibrary();
        var page = new StatsPage(() => RunStatistics.Of(EveryRun(games)));
        page.BackRequested += back;
        ShowPage(page, ((SolidColorBrush)FindResource("CanvasBrush")).Color);
    }

    // What is on the interface is read here; the saves, by the page, in the background.
    private List<(string FilePath, string Name, string Game, Platform Platform, string? Emulator)> PokemonOfLibrary() => EveryGame().Where(row => row is { Exists: true, Game: not null })
        .Select(row => (row.FilePath, row.Name, row.Game!.Title, row.View.Platform, EmulatorOf(row.Entry))).ToList();

    private void OpenTournament()
    {
        var page = new TournamentPage(new(Path.Combine(DataRoot, TournamentStore.FileName)), !initialLoad.IsReadOnly);
        page.BackRequested += HidePage;
        ShowPage(page, PageColor);
    }

    private void OpenDex(Action back)
    {
        var games = PokemonOfLibrary();
        var page = new DexPage(() => PersonalDex.Of(dex.Note(ReadDex(games), !initialLoad.IsReadOnly), hall.Entries));
        page.BackRequested += back;
        ShowPage(page, PageColor);
    }

    private static List<PersonalDex.Run> ReadDex(IReadOnlyList<(string FilePath, string Name, string Game, Platform Platform, string? Emulator)> games)
    {
        var seen = new List<PersonalDex.Run>();
        foreach (var game in games)
        {
            try
            {
                if (PokemonSaves.FindSave(game.Platform, game.FilePath, game.Emulator, Path.Combine(DataRoot, "Partidas 3DS")) is { } save && PersonalDex.Read(game.FilePath, save, game.Game, game.Name) is { } run) seen.Add(run);
            }
            // One that cannot be read does not hide the others.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { }
        }
        return seen;
    }

    // The runs of the hall, and those of the library that are not in it.
    private List<RunStatistics.Run> EveryRun(IReadOnlyList<(string FilePath, string Name, string Game, Platform Platform, string? Emulator)> games)
    {
        var ended = hall.Entries;
        var runs = new List<RunStatistics.Run>();
        var fallen = new Dictionary<string, IReadOnlyList<RunHall.Fallen>>();
        foreach (var game in games)
        {
            try
            {
                if (PokemonSaves.FindSave(game.Platform, game.FilePath, game.Emulator, Path.Combine(DataRoot, "Partidas 3DS")) is not { } save) continue;
                var run = AzaharRun.Load(game.FilePath, save);
                if (run.Team.Count == 0) continue;
                var key = AzaharSaves.Key(game.FilePath);
                if (ended.Any(entry => entry.Clave == key)) fallen[key] = RunHall.FallenOf(run);
                else runs.Add(new(game.Game, game.Name, null, run.Badges, run.BadgeSlots, run.Seconds, run.Team.Where(member => !member.Egg).Select(member => (int)member.Species).ToList(), RunHall.FallenOf(run), run.Deaths.Count, null));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        // The older ones of the hall say only how many fell: while the game is here, its save tells who.
        return ended.Select(entry => new RunStatistics.Run(entry.Juego, entry.Nombre, entry.Final, entry.Medallas, entry.Huecos, entry.Segundos, entry.Equipo.Select(member => member.Especie).ToList(),
            entry.Muertos ?? (fallen.GetValueOrDefault(entry.Clave) is { } known && known.Count == entry.Caidos ? known : null), entry.Caidos, entry.Verdugo)).Concat(runs).ToList();
    }

    // The whole screen, without a frame. From normal to maximized: otherwise the taskbar stays on top.
    private void EnterFullScreen()
    {
        beforeFullScreen = (WindowState, WindowStyle, ResizeMode);
        WindowState = WindowState.Normal;
        (WindowStyle, ResizeMode) = (WindowStyle.None, ResizeMode.NoResize);
        WindowState = WindowState.Maximized;
    }

    private void LeaveFullScreen()
    {
        WindowState = WindowState.Normal;
        (WindowState, WindowStyle, ResizeMode) = beforeFullScreen;
    }

    // At once if the player is looking; otherwise, when they come back to the app.
    private void PlayFinale(RunHall.Entry run)
    {
        if (finale is not null) return;
        // Hidden, Windows may still have it for the active one.
        if (!IsActive || !IsVisible)
        {
            pendingFinale = run;
            return;
        }
        pendingFinale = null;
        var root = (Grid)Content;
        var focused = Keyboard.FocusedElement;
        var full = sofa is null;
        if (full) EnterFullScreen();
        sofa?.Rest(true);
        finale = new Finale(run);
        MoveHome();
        finale.Closed += () =>
        {
            root.Children.Remove(finale);
            finale = null;
            if (full) LeaveFullScreen();
            sofa?.Rest(false);
            MoveHome();
            focused?.Focus();
        };
        root.Children.Add(finale);
    }
}
