using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

public partial class MainWindow : Window
{
    private const string CoverSearchNotice = "Buscando carátulas en Libretro y LaunchBox…";
    private readonly LibraryStore store;
    private readonly CoverImages coverImages;
    private readonly CancellationTokenSource coverCancellation = new();
    private readonly CancellationTokenSource updateCancellation = new();
    private readonly CancellationTokenSource showdownCancellation = new();
    private readonly Dictionary<Uri, Version> latestEmulatorVersions = [];
    private readonly SemaphoreSlim coverLookupGate = new(1, 1);
    private readonly LibraryLoadResult initialLoad;
    private LibraryState state;
    private bool launching;
    private CancellationTokenSource? activeRandomization;
    private bool manualCoverSearchPending;
    private int backdropRevision;
    private bool showCovers;
    private IInputElement? focusBeforePage;

    public MainWindow(LibraryStore store, string coversPath)
    {
        this.store = store;
        coverImages = new CoverImages(coversPath);
        initialLoad = store.Load();
        state = initialLoad.State;
        ArceusEden.Games = () => state.Games.Where(game => game.PlatformId == "switch").Select(game => game.FilePath).ToList();
        ArceusEden.Emulator = () => GetEngineExecutable(PlatformCatalog.Get("switch"));
        StartTheme();
        TextSize.Start(DataRoot);
        InitializeComponent();
        showCovers = !File.Exists(ListViewMark);
        (showCovers ? GridView : ListView).IsChecked = true;
        ApplyLibraryView();
        StartExtras();

        Platforms.ItemsSource = PlatformCatalog.All.Select(platform => new PlatformView(platform)).ToArray();
        if (LastGame is null) Platforms.SelectedIndex = 0;
        else ShowHome();
        if (initialLoad.Warning is { } warning)
            ShowStatus(warning, error: true);

        StartSofa();
        Loaded += CheckEmulatorUpdatesOnLoad;
        StartAutoCopy();
        StartShared();
        StartPad();
        StartDrop();
        StartCards();
        StartProfile();
        StartBackground();
        StartOutside();
        Activated += (_, _) =>
        {
            RefreshAvailability();
            if (Workspace.IsVisible && !atHome) UpdateDetails();
            RefreshHome();
            FollowGame();
            if (pendingFinale is { } won) PlayFinale(won);
        };
        Deactivated += (_, _) => { MoveLegend(); MoveHome(); };
        Activated += (_, _) => HeaderSky.Live = true;
        Deactivated += (_, _) => HeaderSky.Live = false;
        SizeChanged += (_, _) => UpdateLayoutForSize();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowAppearance.ApplyCaption(this, Current.CaptionColor);
        MinWidth = Math.Min(MinWidth, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(MinHeight, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        TextSize.Fit(this);
        TextSize.Changed += Refit;
    }

    // The window as big as it would be with letters of the normal size, which is what decides what fits in it.
    private double RoomWidth => ActualWidth / TextSize.Scale;
    private double RoomHeight => ActualHeight / TextSize.Scale;

    private void Refit()
    {
        TextSize.Refit(this);
        UpdateLayoutForSize();
    }

    protected override void OnClosed(EventArgs e)
    {
        (PageHost.Content as EvolutionPage)?.Cancel();
        (PageHost.Content as RunPage)?.Cancel();
        StopBackground();
        outsideTimer.Stop();
        // The game that waits for the player goes on without the app.
        GameBreak.Drop();
        showdownCancellation.Cancel();
        showdownCancellation.Dispose();
        updateCancellation.Cancel();
        updateCancellation.Dispose();
        coverCancellation.Cancel();
        // What was being taken out of an archive does not stay halfway.
        unpacking?.Wait(TimeSpan.FromSeconds(8));
        coverCancellation.Dispose();
        profileTimer.Stop();
        profileStop.Cancel();
        StopShared();
        StopAutoCopy();
        TextSize.Changed -= Refit;
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && StaysForGame)
        {
            e.Cancel = true;
            // A window cannot be hidden while it is closing.
            Dispatcher.BeginInvoke(GoBackground);
            return;
        }
        if (!e.Cancel && !flushed && activeRandomization is null && !initialLoad.IsReadOnly && profile.Active && !((App)Application.Current).OpenAgain)
        {
            e.Cancel = true;
            if (!flushing) _ = FlushProfile();
            return;
        }
        if (e.Cancel || activeRandomization is not { } randomization)
            return;

        e.Cancel = true;
        randomization.Cancel();
    }

    private void UpdateLayoutForSize()
    {
        var narrow = RoomWidth < 820;
        var shortWindow = RoomHeight < 570;
        var compact = narrow || shortWindow;
        SidebarColumn.Width = new GridLength(narrow ? 206 : 218);
        Navigation.Padding = compact ? new Thickness(8, 12, 7, 9) : new Thickness(14, 18, 14, 12);
        // The Pokémon reach the edges of the sidebar, and get fainter when the names of the consoles are over them.
        SidebarStickers.Margin = new Thickness(-Navigation.Padding.Left, 0, -Navigation.Padding.Right, -Navigation.Padding.Bottom);
        PreviousSticker.Opacity = NextSticker.Opacity = compact ? .055 : .10;
        SidebarSticker.Opacity = RoomHeight >= 850 ? .23 : .12;
        Brand.Margin = new Thickness(6, 0, 0, shortWindow ? 11 : 20);
        ContentGrid.Margin = compact ? new Thickness(14, 12, 14, 10) : new Thickness(24, 20, 24, 14);
        PlatformHeader.Padding = new Thickness(compact ? 10 : 14);
        HeaderSky.Margin = new Thickness(compact ? -10 : -14);
        ConsoleTile.Width = ConsoleTile.Height = compact ? 44 : 54;
        PlatformTitle.FontSize = compact ? 23 : 29;
        ConfigureButton.Content = narrow ? "_Emulador" : "Configurar _emulador";
        ImportButton.Content = narrow ? "+  _Añadir" : "+  _Añadir juegos";
        GameCount.Visibility = narrow || DetailsFit && RoomWidth < 1080 ? Visibility.Collapsed : Visibility.Visible;
        LibraryToolbar.Margin = new Thickness(0, shortWindow ? 10 : 18, 0, 8);
        HeaderSticker.Visibility = RoomWidth >= 900 && Games.HasItems ? Visibility.Visible : Visibility.Collapsed;
        ShowContinue();
        // Closer rows when "Seguir jugando" takes some of their room, so every console still fits.
        var tightRows = shortWindow || ResumeButton.Visibility == Visibility.Visible && RoomHeight < 850 || RoomHeight < 755;
        Platforms.ItemContainerStyle = (Style)FindResource(tightRows ? "CompactNavigationRow" : "NavigationRow");
        if (atHome) return;
        if (DetailsFit != Details.IsVisible) UpdateDetails();
        else PlaceDetails();
    }

    private PlatformView Current => (PlatformView)Platforms.SelectedItem;
    private GameRow? Selected => Games.SelectedItem as GameRow;

    private void PlatformChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Platforms.SelectedItem is not PlatformView view)
            return;

        LeaveHome();
        Motion.Glide(Platforms, e);
        var animate = IsLoaded && Workspace.DataContext is PlatformView;
        if (animate && Workspace.DataContext is PlatformView previous)
            PreviousColors.Background = previous.WorkspaceBrush;
        Workspace.DataContext = view;
        TiltStickers();
        WindowAppearance.ApplyCaption(this, view.CaptionColor);
        PlatformWarning.Visibility = view.Platform.IsExperimental ? Visibility.Visible : Visibility.Collapsed;
        FormatHint.Text = "Formatos admitidos  ·  " + view.Platform.FormatList;
        UpdateEngineStatus();
        RefreshGames();
        UpdateLayoutForSize();
        ShowStatus(initialLoad.IsReadOnly ? initialLoad.Warning : null, initialLoad.IsReadOnly);
        if (Platforms.IsMouseOver || Platforms.IsKeyboardFocusWithin) Sounds.Play(Sounds.Kind.Choose);
        if (animate)
        {
            Motion.Dissolve(PreviousColors, 260);
            Motion.Enter(ContentGrid, 10, 200);
            Motion.Cascade(Games);
            // The Pokémon behind it and those of the sidebar come in with it, instead of being already there.
            Motion.Enter(StickerLayer, 10, 200);
            Motion.Enter(SidebarStickers, 10, 200);
        }
    }

    // The grid is the default; this empty file remembers that the list was chosen.
    private static string ListViewMark => Path.Combine(DataRoot, "Vista en lista.txt");

    private void ChangeLibraryView(object sender, RoutedEventArgs e)
    {
        var covers = ReferenceEquals(sender, GridView);
        if (covers == showCovers)
            return;

        showCovers = covers;
        ApplyLibraryView();
        if (Games.SelectedItem is { } selected)
        {
            Games.UpdateLayout();
            Games.ScrollIntoView(selected);
        }
        UpdateCoverBackdrop();
        Motion.Enter(Games, 0, 180);
        Motion.Cascade(Games);
        try
        {
            if (covers)
                File.Delete(ListViewMark);
            else
            {
                Directory.CreateDirectory(DataRoot);
                File.WriteAllText(ListViewMark, "");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    private void ApplyLibraryView()
    {
        Games.ItemContainerStyle = (Style)FindResource(showCovers ? "GameCard" : "GameRow");
        Games.ItemTemplate = (DataTemplate)FindResource(showCovers ? "GameGridItem" : "GameListItem");
        Games.ItemsPanel = (ItemsPanelTemplate)FindResource(showCovers ? "GameGridPanel" : "GameListPanel");
        ScrollViewer.SetCanContentScroll(Games, !showCovers);
    }

    private void RefreshGames(Guid? preferred = null)
    {
        var view = Current;
        var selectedId = preferred ?? Selected?.Entry.Id;
        var rows = state.Games.Where(game => game.PlatformId == view.Platform.Id)
            .Select(game => new GameRow(game, view, File.Exists(game.FilePath), coverImages))
            .ToArray();
        libraryRows = Sorted(rows).ToArray();
        familyParents = GameFamilies.Parents(rows.Select(row => new GameFamilies.Member(row.Entry, row.Game?.Title, row.IsVariant, row.Hack, row.Patch?.Original)).ToArray());
        RefreshVisibleGames(selectedId);
        GameCount.Text = rows.Length == 1 ? "1 juego" : $"{rows.Length} juegos";
        EmptyLibrary.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshSteps();
        UpdateActions();
    }

    private void RefreshAvailability()
    {
        if (Platforms.SelectedItem is not PlatformView)
            return;

        UpdateEngineStatus();
        if (libraryRows.Any(row => row.Exists != File.Exists(row.FilePath)))
            RefreshGames();
    }

    private void UpdateActions()
    {
        var row = Selected;
        var platform = Current.Platform;
        PlayButton.IsEnabled = row?.Exists == true && !launching;
        RandomizeButton.Visibility = row?.Exists == true && PokemonGames.CanRandomize(platform, row.Entry)
            ? Visibility.Visible : Visibility.Collapsed;
        RandomizeButton.IsEnabled = !initialLoad.IsReadOnly && activeRandomization is null && RandomizeButton.Visibility == Visibility.Visible;
        ImportButton.IsEnabled = !initialLoad.IsReadOnly;
        GameActions.Visibility = MoreButton.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        LocateButton.Visibility = row?.Exists == false && !initialLoad.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
        RunButton.Visibility = row is { Exists: true, Game: not null } or { HasPcRun: true }
            ? Visibility.Visible : Visibility.Collapsed;
        EvolutionButton.Visibility = row is not null && HasEvolutions(row, platform) ? Visibility.Visible : Visibility.Collapsed;
        ShowShared();
    }

    private void OpenRun(object sender, RoutedEventArgs e)
    {
        if (Selected is { Exists: true } row) OpenRun(row, Current.Platform, Here);
    }

    // Of a game of PC, which is another page.
    private void OpenPcRun(GameRow row, Host host)
    {
        var accent = ((SolidColorBrush)row.Accent).Color;
        var page = new PcRunPage(row.FilePath, row.Name, new PcSaveCopies(row.FilePath, DataRoot), RunCard.Pieces(), accent, host.Window, initialLoad.IsReadOnly);
        page.BackRequested += host.Leave;
        page.PlayRequested += async () =>
        {
            if (host.Window != this)
            {
                GameBreak.Return();
                return;
            }
            HidePage();
            await LaunchSelected();
        };
        host.Show(page, PageColor);
    }

    private void OpenRun(GameRow row, Platform platform, Host host)
    {
        if (row.HasPcRun)
        {
            OpenPcRun(row, host);
            return;
        }
        var page = new RunPage(NewEngine(), platform, row.FilePath, row.Name, EmulatorOf(row.Entry),
            Path.Combine(DataRoot, "Partidas 3DS"), Path.Combine(DataRoot, CopiesFolder), hall);
        page.FinaleRequested += PlayFinale;
        page.CatchRequested += level => OpenCatch(row, platform, level, host.Window);
        page.BoxesRequested += () =>
        {
            page.Cancel();
            OpenBoxes(row, platform, host, back: () => OpenRun(row, platform, host));
        };
        page.BackRequested += () =>
        {
            page.Cancel();
            host.Leave();
        };
        page.PlayRequested += async () =>
        {
            page.Cancel();
            // Over the game, playing is going back to it.
            if (host.Window != this)
            {
                GameBreak.Return();
                return;
            }
            HidePage();
            await LaunchSelected();
        };
        host.Show(page, page.CaptionColor);
    }

    private const string CopiesFolder = "Copias de la partida";

    private static string DataRoot => AppFolders.Root;

    private void OpenEvolutions(object sender, RoutedEventArgs e)
    {
        if (Selected is { Exists: true } row) OpenEvolutions(row, Current.Platform, Here, null);
    }

    // Live: what was read of the game that is being played, when it cannot be asked now.
    private void OpenEvolutions(GameRow row, Platform platform, Host host, Func<Task<AzaharShowdownSession.Collection?>>? live)
    {
        var emulator = EmulatorOf(row.Entry);
        var page = new EvolutionPage(NewEngine(), platform, row.FilePath,
            () => PokemonSaves.FindSave(platform, row.FilePath, emulator, Path.Combine(DataRoot, "Partidas 3DS")), live, row.Entry.SsLink);
        page.BackRequested += () =>
        {
            page.Cancel();
            host.Leave();
        };
        host.Show(page, ((SolidColorBrush)FindResource("CanvasBrush")).Color);
    }

    // Editing: to change their EVs. Live: the Pokémon of the game before it stopped, newer than those of its save. Back: where to return, when it was opened from another page.
    private void OpenBoxes(GameRow row, Platform platform, Host? over = null, AzaharShowdownSession.Collection? live = null, Action? back = null, bool editing = false)
    {
        var host = over ?? Here;
        var emulator = EmulatorOf(row.Entry);
        var closing = new CancellationTokenSource();
        var reads = PokemonRandomizer.Reads(platform, row.FilePath);
        async Task<SpeciesAtlas?> Atlas()
        {
            try
            {
                return await ReadAtlas(platform, row.FilePath, closing.Token);
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        var page = new BoxesPage(row.Name, row.Made,
            () => Task.Run(() => PokemonBoxes.Read(row.FilePath, PokemonSaves.FindSave(platform, row.FilePath, emulator, Path.Combine(DataRoot, "Partidas 3DS")), row.Made is not null, live)),
            reads ? Atlas : null,
            // Over the game there is nothing to change: it would write its own save again.
            host.Window == this ? Write : null, editing);
        async Task<string?> Write(IReadOnlyList<PokemonEvs.Change> changes, SpeciesAtlas? atlas)
        {
            if (PokemonSaves.EmulatorOpen(platform, emulator)) return $"Cierra antes {PokemonSaves.EmulatorName(platform, emulator)}: si sigue abierto, escribiría encima de los cambios.";
            try
            {
                await Task.Run(() =>
                {
                    var save = PokemonSaves.FindSave(platform, row.FilePath, emulator, Path.Combine(DataRoot, "Partidas 3DS")) ?? throw new FileNotFoundException("No se encuentra el guardado.");
                    PokemonEvs.Write(row.FilePath, save, new AzaharSaveCopies(row.FilePath, save, Path.Combine(DataRoot, CopiesFolder)), changes, atlas is null ? null : atlas.Stats, row.Made is not null);
                });
                return null;
            }
            // A save that PKHeX does not understand can fail anywhere inside it. The one of the player is still as it was.
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                System.Diagnostics.Trace.TraceWarning(error.ToString());
                return $"No se ha guardado nada, y tu partida sigue como estaba. {error.Message}";
            }
        }
        void Show() => host.Show(page, PageColor);
        // Back from the sheet of a species, the same page with its filters.
        if (reads) page.SheetRequested += species => OpenSheet(row, platform, host, species, Show);
        page.BackRequested += () =>
        {
            closing.Cancel();
            (back ?? host.Leave)();
        };
        Show();
    }

    private void OpenWhere(GameRow row, Platform platform, Host? over = null, int? first = null, Action? back = null)
    {
        var host = over ?? Here;
        var closing = new CancellationTokenSource();
        var page = new WherePage(row.Name, async () =>
        {
            try
            {
                return await NewEngine().ReadPlacesAsync(platform, row.FilePath, closing.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }, first);
        page.SheetRequested += species =>
        {
            closing.Cancel();
            OpenSheet(row, platform, host, species, back);
        };
        page.BackRequested += () =>
        {
            closing.Cancel();
            (back ?? host.Leave)();
        };
        host.Show(page, PageColor);
    }

    // The last ones read, to go and come back between their pages without reading the game again.
    private readonly Dictionary<(string, DateTime), SpeciesAtlas> atlases = [];

    private async Task<SpeciesAtlas?> ReadAtlas(Platform platform, string path, CancellationToken cancellation)
    {
        var key = (path, File.GetLastWriteTimeUtc(path));
        if (atlases.TryGetValue(key, out var known)) return known;
        if (await NewEngine().ReadSpeciesAsync(platform, path, cancellation) is not { } read) return null;
        if (atlases.Count >= 4) atlases.Clear();
        return atlases[key] = read;
    }

    // The wheel and the cards say which TM is lost by its move. Once for each variant, while it opens.
    private async Task NameMachines(Platform platform, string path)
    {
        try
        {
            if (AzaharGymRun.NeedsNames(path) && await ReadAtlas(platform, path, CancellationToken.None) is { TechnicalMachines: { Count: > 0 } machines })
                AzaharGymRun.AddNames(path, machines);
        }
        // Without them, the number of the TM is shown.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    private void OpenSheet(GameRow row, Platform platform, Host? over = null, int? first = null, Action? back = null)
    {
        var host = over ?? Here;
        var closing = new CancellationTokenSource();
        var before = OriginalOf(row);
        var page = new SpeciesPage(row.Name, row.Made, async () =>
        {
            try
            {
                return (await ReadAtlas(platform, row.FilePath, closing.Token), before is null ? null : await ReadAtlas(platform, before.FilePath, closing.Token));
            }
            catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                return (null, null);
            }
        }, first);
        page.WhereRequested += species =>
        {
            closing.Cancel();
            OpenWhere(row, platform, host, species, back);
        };
        page.BackRequested += () =>
        {
            closing.Cancel();
            (back ?? host.Leave)();
        };
        host.Show(page, PageColor);
    }

    // Pages take the place of the library inside this window.
    private void ShowPage(UserControl page, Color caption)
    {
        // From one page to another, the place to go back to is still the same.
        if (PageHost.Content is null) focusBeforePage = Keyboard.FocusedElement;
        PageHost.Content = page;
        PageHost.Visibility = Visibility.Visible;
        Workspace.Visibility = Visibility.Collapsed;
        MoveHome();
        WindowAppearance.ApplyCaption(this, caption);
        Motion.Enter(PageHost, 18, 220);
    }

    private void HidePage()
    {
        Workspace.Visibility = Visibility.Visible;
        PageHost.Visibility = Visibility.Collapsed;
        PageHost.Content = null;
        WindowAppearance.ApplyCaption(this, Current.CaptionColor);
        Motion.Enter(Workspace, 0, 180);
        if (atHome) RefreshHome();
        else UpdateDetails();
        focusBeforePage?.Focus();
        focusBeforePage = null;
        QueueProfile();
    }

    private void GameChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e is { AddedItems.Count: > 0, RemovedItems.Count: > 0 } && Games.IsKeyboardFocusWithin) Sounds.Play(Sounds.Kind.Move);
        if (Games.IsLoaded) Motion.Glide(Games, e);
        UpdateActions();
        UpdateCoverBackdrop();
        UpdateDetails();
    }

    private bool Persist(LibraryState next)
    {
        if (initialLoad.IsReadOnly)
            return false;

        try
        {
            store.Save(next);
            state = next;
            if (!syncing) QueueProfile();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus("No se pudieron guardar los cambios. Comprueba el espacio y el acceso a la carpeta de datos.", true);
            return false;
        }
    }

    private void ShowStatus(string? message, bool error = false)
    {
        if (message is not null && message != StatusText.Text) Motion.Enter(StatusText, 8, 240);
        StatusText.Text = message ?? "";
        sofa?.Say(message, error);
        StatusText.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        StatusText.Foreground = (Brush)Application.Current.FindResource(error ? "WarningBrush" : "MutedBrush");
        UIElementAutomationPeer.CreatePeerForElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
