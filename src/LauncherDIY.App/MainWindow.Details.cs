using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The card of the selected game beside the library, and "Seguir jugando".
public partial class MainWindow
{
    private sealed record DetailMember(string Label, string Level, ImageSource? Sprite);

    private LegendPlayer? detailsLegend;
    private Guid? detailsGame;
    private GameLook? detailsLook;
    private int detailsRevision;
    private bool? detailsPlaced;
    private bool detailsHasRun;

    private GameBox? detailsBox;
    private bool boxed;
    // The games with a legend show it, unless their box is preferred.
    private bool? prefersBox;

    private static string BoxMark => Path.Combine(DataRoot, "Cajas en 3D.txt");

    private const string BoxIcon = "F0 M9,0 L18,4.5 V13.5 L9,18 L0,13.5 V4.5 Z M9,2.2 L3.4,5 L9,7.8 L14.6,5 Z M2,6.6 V12.3 L8,15.3 V9.6 Z M16,6.6 L10,9.6 V15.3 L16,12.3 Z",
        LegendIcon = "F0 M9,0 A9,9 0 0 1 9,18 A9,9 0 0 1 9,0 Z M2.1,8 H5.6 A3.5,3.5 0 0 1 12.4,8 H15.9 A7,7 0 0 0 2.1,8 Z M9,7 A2,2 0 0 0 9,11 A2,2 0 0 0 9,7 Z";

    private bool PrefersBox => prefersBox ??= File.Exists(BoxMark);

    private void ToggleBox(object sender, RoutedEventArgs e)
    {
        prefersBox = !PrefersBox;
        try
        {
            if (PrefersBox) File.WriteAllText(BoxMark, "");
            else File.Delete(BoxMark);
        }
        // It lasts while the app is open.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Sounds.Play(Sounds.Kind.Choose);
        UpdateDetails();
    }

    private void ShowBox(BoxArt? art, string name)
    {
        boxed = art is not null;
        if (art is not null && detailsBox is null) DetailsBoxHost.Child = detailsBox = new GameBox();
        detailsBox?.Show(art, name);
        DetailsBoxHost.Visibility = boxed ? Visibility.Visible : Visibility.Collapsed;
        DetailsLegend.Visibility = boxed ? Visibility.Collapsed : Visibility.Visible;
        BoxButton.Visibility = detailsLook is null ? Visibility.Collapsed : Visibility.Visible;
        BoxButton.Tag = boxed ? LegendIcon : BoxIcon;
        var words = boxed ? "Ver al Pokémon de la carátula" : "Ver su caja en 3D";
        BoxButton.ToolTip = words;
        System.Windows.Automation.AutomationProperties.SetName(BoxButton, words);
    }

    private bool DetailsFit => RoomWidth >= 1000 && RoomHeight >= 560;

    // The main actions live in the card when there is room for it, and around the library when there is not.
    private void PlaceDetails()
    {
        var show = DetailsFit && Selected is not null;
        Details.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (detailsPlaced != show)
        {
            detailsPlaced = show;
            // Around the library there is no room for the icons.
            foreach (var button in new[] { RandomizeButton, RunButton, EvolutionButton, MoreButton })
                ((StackPanel)button.Content).Children[0].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in new[] { LocateButton, PlayButton, RandomizeButton, RunButton, EvolutionButton, MoreButton })
                ((Panel)button.Parent).Children.Remove(button);
            if (show)
            {
                foreach (var button in new[] { LocateButton, PlayButton, RunButton, EvolutionButton, RandomizeButton, MoreButton })
                {
                    DetailsActions.Children.Add(button);
                    button.Margin = new Thickness(0, 0, 0, 7);
                }
                foreach (var button in new[] { RunButton, EvolutionButton, RandomizeButton, MoreButton })
                    button.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                PlayButton.MinHeight = 44;
                PlayButton.FontSize = 15;
            }
            else
            {
                LibraryActions.Children.Add(RandomizeButton);
                LibraryActions.Children.Add(PlayButton);
                foreach (var button in new[] { LocateButton, RunButton, EvolutionButton, MoreButton }) GameActions.Children.Add(button);
                RandomizeButton.Margin = new Thickness(0, 0, 8, 0);
                foreach (var button in new[] { LocateButton, PlayButton, RunButton, EvolutionButton, MoreButton }) button.Margin = new Thickness(0);
                foreach (var button in new[] { RunButton, EvolutionButton, RandomizeButton, MoreButton }) button.ClearValue(BackgroundProperty);
                PlayButton.ClearValue(MinHeightProperty);
                PlayButton.ClearValue(FontSizeProperty);
            }
        }
        // Without room below for the whole card, a lower scene and the team in one row; without a run, a bigger legend.
        var tall = RoomHeight >= 820;
        DetailsScene.Height = !tall ? 138 : detailsHasRun ? 196 : 262;
        DetailsTeam.Tag = tall ? 3 : 6;
        MoveLegend();
    }

    // Only while it can be seen: never behind a game being played.
    private void MoveLegend()
    {
        if (Details.IsVisible && IsActive && !boxed && detailsLook is { IsPixelArt: false } look)
            (detailsLegend ??= new LegendPlayer(DetailsArt)).Play(look);
        else
            detailsLegend?.Stop();
        if (detailsBox is not null) detailsBox.Live = Details.IsVisible && IsActive && boxed;
        DetailsStage.Live = Details.IsVisible && IsActive && detailsLook is not null;
    }

    // The artwork and the team of another game are still to come in.
    private bool arriving;

    private async void UpdateDetails()
    {
        var revision = ++detailsRevision;
        PlaceDetails();
        if (Selected is not { } row || !DetailsFit || atHome)
            return;

        var view = Current;
        var fresh = detailsGame != row.Entry.Id;
        if (fresh)
        {
            arriving = true;
            if (detailsGame is not null) Motion.Enter(Details, 7, 170);
            detailsGame = row.Entry.Id;
            detailsLook = null;
            detailsLegend?.Stop();
            DetailsArt.Source = null;
            DetailsStage.Look = null;
            DetailsBoxHost.Visibility = BoxButton.Visibility = Visibility.Collapsed;
            DetailsRun.Visibility = DetailsHint.Visibility = Visibility.Collapsed;
            DetailsGame.Text = view.Name;
        }
        DetailsName.Text = row.Name;
        ShowFavorite(row);
        ShowVariant(row);
        ShowShared();
        ShowRandomMode(row);
        ShowRpc(row);
        var hours = playTime.Total(row.Entry.Id);
        DetailsPlayed.Text = LastPlayedText(row.Entry.Id) + (hours >= 60 ? $" · {AzaharRun.Duration(hours)} en la app" : "");
        DetailsPlayed.Visibility = DetailsPlayed.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var emulator = EmulatorOf(row.Entry);
        var box = PrefersBox;
        var words = new BoxArt.Words(row.Name, view.Name, view.Platform.Id,
            [.. new[] { LastPlayedText(row.Entry.Id), hours >= 60 ? $"{AzaharRun.Duration(hours)} jugadas" : "", hours < 60 && row.Entry.LastPlayed is null ? "Sin estrenar" : "" }.Where(fact => fact.Length > 0)],
            row.IsVariant && PokemonRandomizationCode.OfVariant(row.FilePath)?.Seed is { } seed ? $"{row.Badge}\nSemilla {seed}" : row.Badge);
        var (look, art, progress, printed) = await Task.Run(() =>
        {
            BoxArt? printed = null;
            GameLook? look = null;
            BitmapSource? art = null;
            PokemonProgress? progress = null;
            try
            {
                look = row.Exists ? GameLook.Of(row.FilePath) : null;
                art = look?.LegendFrame() ?? coverImages.LoadTile(row.Entry);
            }
            catch (Exception error) when (CoverImages.IsImageError(error)) { }
            try
            {
                if (box || look is null)
                    printed = BoxArt.Make(words, coverImages.LoadTile(row.Entry), look?.LegendFrame(), look?.IsPixelArt == true, look is null ? (Color)ColorConverter.ConvertFromString(view.Platform.Accent) : RunView.AccentOf(look));
            }
            catch (Exception error) when (CoverImages.IsImageError(error)) { }
            try
            {
                if (row.HasPcRun) progress = PcSave.Latest(row.FilePath)?.Progress;
                else if (look is not null)
                {
                    progress = PokemonProgress.Of(AzaharRun.Load(row.FilePath,
                        PokemonSaves.FindSave(view.Platform, row.FilePath, emulator, Path.Combine(DataRoot, "Partidas 3DS"))));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return (look, art, progress, printed);
        });
        if (revision != detailsRevision)
            return;

        RunView.Paint(Details.Resources, look is null ? ((SolidColorBrush)view.Accent).Color : RunView.AccentOf(look));
        DetailsGame.Text = look?.Title ?? view.Name;
        DetailsGame.Visibility = DetailsGame.Text == row.Name ? Visibility.Collapsed : Visibility.Visible;
        if (look is null || detailsLook != look)
        {
            DetailsArt.Source = art ?? view.Drawing();
            RenderOptions.SetBitmapScalingMode(DetailsArt, look?.IsPixelArt == true ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        }
        detailsLook = look;
        DetailsStage.Look = DetailsLegend.Look = look;
        detailsHasRun = progress is not null;
        ShowBox(printed, row.Name);
        PlaceDetails();
        DetailsLegend.InvalidateMeasure();
        if (progress is not null)
        {
            DetailsBadgeText.Text = progress.BadgeSlots == 0 ? "Tu equipo"
                : $"{progress.Badges} de {progress.BadgeSlots} medallas" + progress.Deaths switch { 0 => "", 1 => " · 1 caído", var dead => $" · {dead} caídos" };
            DetailsTime.Text = progress.Seconds >= 60 ? AzaharRun.Duration(progress.Seconds) : "";
            DetailsBadges.ItemsSource = Enumerable.Range(0, progress.BadgeSlots)
                .Select(badge => new RunView.Badge((progress.BadgeFlags >> badge & 1) != 0, false)).ToList();
            DetailsTeam.ItemsSource = progress.Team.Select(member =>
                new DetailMember(member.Label, member.Words, PcArt.Sprite(member))).ToList();
        }
        DetailsRun.Visibility = progress is null ? Visibility.Collapsed : Visibility.Visible;
        if (arriving)
        {
            arriving = false;
            Motion.Enter(boxed ? DetailsBoxHost : DetailsLegend, 16, 340);
            Motion.Cascade(DetailsBadges);
            Motion.Cascade(DetailsTeam);
        }
        DetailsHint.Text = !row.Exists || look is null && !row.HasPcRun || progress is not null ? "" : look?.IsArceus == true ? "Cuando guardes dentro del juego, aquí verás tu equipo y las horas jugadas." : "Cuando guardes dentro del juego, aquí verás tu equipo, tus medallas y las horas jugadas.";
        DetailsHint.Visibility = DetailsHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // This application does not randomize the games of PC, but some do it themselves.
    private void ShowRandomMode(GameRow row)
    {
        var mode = row.HasPcRun ? PcGame.RandomMode(row.FilePath) : null;
        RandomModeNotice.Text = mode?.Short ?? "";
        RandomModeNotice.ToolTip = mode?.Long;
        System.Windows.Automation.AutomationProperties.SetHelpText(RandomModeNotice, mode?.Long ?? "");
        RandomModeNotice.Visibility = mode is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // What would spoil the game and can be known before playing.
    private async void ShowRpc(GameRow row)
    {
        RpcNotice.Visibility = RpcButton.Visibility = Visibility.Collapsed;
        if (row.Entry.PlatformId != "3ds" || !row.Exists || row.Entry.SsLink || EngineOf(row.View.Platform).Executable is not { } engine || !IsAzahar(engine)) return;
        var (encrypted, missing) = await Task.Run(() => (AzaharRom.Encrypted(row.FilePath), MissingOptions(row, engine)));
        if (Selected?.Entry.Id != row.Entry.Id || !encrypted && missing is null) return;
        RpcNotice.Text = encrypted ? EncryptedText : $"Apagado en Azahar: {missing}.";
        RpcNotice.Visibility = Visibility.Visible;
        RpcButton.Visibility = encrypted ? Visibility.Collapsed : Visibility.Visible;
    }

    // How a randomized copy, or a game with a patch, was made.
    private void ShowVariant(GameRow row)
    {
        DetailsVariant.Visibility = row.Badge is null ? Visibility.Collapsed : Visibility.Visible;
        if (row.Patch is { } patch)
        {
            // By its name in the library, if it is still there.
            var original = familyParents.TryGetValue(row.Entry.Id, out var source) ? libraryRows.FirstOrDefault(one => one.Entry.Id == source)?.Name
                : patch.Original.Length == 0 ? null : libraryRows.FirstOrDefault(one => one.FileName.Equals(patch.Original, StringComparison.OrdinalIgnoreCase))?.Name
                ?? GameTitles.Of(row.Entry with { FilePath = patch.Original, CustomName = null }, null, false);
            DetailsVariant.Text = "Hecho con un parche" + (original is null ? "" : $" sobre {original}");
            DetailsVariant.ToolTip = patch.Patch.Length > 0 ? patch.Patch : null;
            return;
        }
        if (!row.IsVariant) return;
        var options = PokemonOptionNames.OfVariant(row.Entry);
        var seed = PokemonRandomizationCode.OfVariant(row.FilePath)?.Seed;
        DetailsVariant.Text = "Randomizado" + (seed is null ? "" : $" · semilla {seed}") + (options.Count == 0 ? "" : $"\n{string.Join(", ", options)}");
        DetailsVariant.ToolTip = options.Count == 0 ? null : string.Join("\n", options);
    }

    private string LastPlayedText(Guid id)
    {
        if (state.Games.FirstOrDefault(game => game.Id == id)?.LastPlayed is not { } played) return "";
        var days = (DateTime.Today - played.Date).Days;
        return "Jugado " + days switch
        {
            <= 0 => $"hoy a las {played:HH:mm}", 1 => $"ayer a las {played:HH:mm}", < 7 => $"hace {days} días",
            _ => $"el {played.ToString(played.Year == DateTime.Now.Year ? "d 'de' MMMM" : "d MMM yyyy", new System.Globalization.CultureInfo("es-ES"))}",
        };
    }

    private GameEntry? LastGame => state.Games.Where(game => game.InProgress && PlatformCatalog.All.Any(platform => platform.Id == game.PlatformId))
        .MaxBy(game => game.LastPlayed);

    private void ShowContinue()
    {
        var last = LastGame is { } game && File.Exists(game.FilePath) ? game : null;
        ResumeButton.Visibility = last is not null && !atHome && RoomHeight >= 800 ? Visibility.Visible : Visibility.Collapsed;
        HomeButton.Visibility = LastGame is null ? Visibility.Collapsed : Visibility.Visible;
        CollectionsLink.Visibility = state.Games.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        HomeButton.Background = atHome && Platforms.SelectedItem is PlatformView view ? view.NavigationSelection : Brushes.Transparent;
        HomeMark.Visibility = atHome ? Visibility.Visible : Visibility.Hidden;
        Motion.SetMarked(HomeMark, atHome);
        if (last is null) return;
        var name = GameRow.Title(last);
        ContinueName.Text = name;
        ResumeButton.ToolTip = $"Abrir {name}";
        System.Windows.Automation.AutomationProperties.SetName(ResumeButton, $"Seguir jugando a {name}");
    }

    // Out of "Seguir jugando", or back in it. The game, its save and its hours stay as they are.
    private void SetAside(Guid id, bool aside)
    {
        if (!Persist(state.SetAside(id, aside))) return;
        Sounds.Play(Sounds.Kind.Choose);
        if (state.Games.FirstOrDefault(game => game.Id == id) is { } game && Current.Platform.Id == game.PlatformId) RefreshGames(Selected?.Entry.Id);
        if (atHome)
        {
            // Without a game to go on with there is no home page.
            if (LastGame is null) LeaveHome();
            else ShowHome();
        }
        ShowContinue();
        FillTaskbar();
        var name = state.Games.FirstOrDefault(game => game.Id == id) is { } now ? GameRow.Title(now) : "";
        ShowStatus(aside ? $"«{name}» ya no sale en «Seguir jugando». Sigue en tu biblioteca, y volverá si lo juegas o desde su menú." : $"«{name}» vuelve a salir en «Seguir jugando».");
    }

    private void OpenResumeMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (LastGame is not { } game || initialLoad.IsReadOnly) return;
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu") };
        menu.Items.Add(Entry("_Quitar de «Seguir jugando»", (_, _) => SetAside(game.Id, true)));
        OpenMenu(menu, ResumeButton, System.Windows.Controls.Primitives.PlacementMode.Bottom);
    }

    private void SelectGame(GameEntry game)
    {
        LeaveHome();
        Platforms.SelectedItem = Platforms.Items.OfType<PlatformView>().First(view => view.Platform.Id == game.PlatformId);
        if (Games.Items.OfType<GameRow>().FirstOrDefault(row => row.Entry.Id == game.Id) is { } visible)
            Games.SelectedItem = visible;
        else if (libraryRows.Any(row => row.Entry.Id == game.Id))
            RefreshVisibleGames(game.Id);
    }

    private async void ContinueLast(object sender, RoutedEventArgs e)
    {
        if (LastGame is not { } game || launching) return;
        SelectGame(game);
        if (Selected?.Entry.Id == game.Id) await LaunchSelected();
    }

    private void RememberPlayed(Guid id)
    {
        if (Persist(state.PlayGame(id, DateTime.Now)))
        {
            ShowContinue();
            FillTaskbar();
            if (!atHome) UpdateDetails();
        }
    }
}
