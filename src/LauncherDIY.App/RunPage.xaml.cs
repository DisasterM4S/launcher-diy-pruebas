using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// "Mi partida": the team, badges, encounters and dead of a run, and an image of it to share. Page of the main window.
public partial class RunPage : UserControl
{
    private readonly PokemonRandomizer engine;
    private readonly Platform platform;
    private readonly CancellationTokenSource closing = new();
    // Rivals whose team the player has chosen to see. Hidden again the next time the page opens.
    private readonly HashSet<int> revealed = [];
    private Task<AzaharRivals?>? rivals;
    private readonly string romPath;
    private readonly bool badges;
    private readonly string name;
    private readonly string? emulator;
    private readonly string saveStore;
    private readonly string copyStore;
    private readonly RunHall hall;
    private AzaharRun? shown;
    private const int FewCopies = 4, FewPending = 24;
    private bool everyPending;
    private readonly bool changedTypes;
    private RunDiary? diary;
    private RunChallenges? challenges;
    private bool everyCopy;
    private IReadOnlyList<CopyView> copyRows = [];
    private readonly GameLook? look;
    private RunView? view;
    private Window? window;
    private bool busy;

    public RunPage(PokemonRandomizer engine, Platform platform, string romPath, string name, string? emulator, string saveStore, string copyStore, RunHall hall)
    {
        InitializeComponent();
        Theme.KeepNight(Resources);
        this.engine = engine;
        this.platform = platform;
        this.romPath = romPath;
        badges = PokemonGames.Recognize(romPath) != "Arceus";
        if (!badges) CopyHint.Text = "Launcher DIY guarda una cada vez que guardas dentro del juego. Conserva las 30 últimas.";
        this.name = name;
        this.emulator = emulator;
        this.saveStore = saveStore;
        this.copyStore = copyStore;
        this.hall = hall;
        look = GameLook.Of(romPath);
        if (look?.IsArceus == true)
        {
            CatchButton.Visibility = EmptyNote.Visibility = Visibility.Collapsed;
            EmptyWords.Text = "Juega y guarda dentro del juego: aquí verás tu equipo y las horas jugadas.";
        }
        changedTypes = RunChallenges.ChangesTypes(romPath);
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OpenNotes));
        RunView.Paint(Resources, look);
        RunView.ShowArt(HeaderArt, look);
        CaptionColor = RunView.PageColor(look);
        Background = (Brush)Resources["RunPageBrush"];
        ShareButton.IsEnabled = false;
        SizeChanged += (_, _) => FitToSize();
        Loaded += async (_, _) =>
        {
            window = Window.GetWindow(this);
            if (window is not null) window.Activated += WindowActivated;
            BackButton.Focus();
            await Refresh();
        };
        Unloaded += (_, _) =>
        {
            if (window is not null) window.Activated -= WindowActivated;
        };
    }

    public Color CaptionColor { get; }

    // Raised by «Volver» (or Esc): the main window goes back to the library.
    public event Action? BackRequested;

    // «Empezar a jugar», when there is nothing to show yet.
    public event Action? PlayRequested;

    // The run has just been put in the hall as won.
    public event Action<RunHall.Entry>? FinaleRequested;

    // «Captura», with the level of the team.
    public event Action<int?>? CatchRequested;

    // «Cajas»: every Pokémon of the run.
    public event Action? BoxesRequested;

    private void OpenCatch(object sender, RoutedEventArgs e) => CatchRequested?.Invoke(shown?.Team.Where(member => !member.Egg).Select(member => (int?)member.Level).Max());

    private void OpenBoxes(object sender, RoutedEventArgs e) => BoxesRequested?.Invoke();

    private void StartPlaying(object sender, RoutedEventArgs e) => PlayRequested?.Invoke();

    public void Cancel()
    {
        closing.Cancel();
        ShowEmpty(false);
    }

    private LegendPlayer? emptyLegend;

    // The page repeats the legend of the game: small in the header, or big when it is all there is.
    private void ShowEmpty(bool empty)
    {
        HeaderArt.Opacity = empty ? 0 : 0.9;
        EmptyStage.Look = EmptyLegend.Look = empty ? look : null;
        EmptyStage.Live = empty;
        if (!empty)
        {
            emptyLegend?.Stop();
            return;
        }
        if (EmptyArt.Source is null) RunView.ShowArt(EmptyArt, look);
        if (look is { IsPixelArt: false }) (emptyLegend ??= new LegendPlayer(EmptyArt)).Play(look);
    }

    private void GoBack(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    private void FitToSize()
    {
        var narrow = ActualWidth < 900;
        var small = ActualHeight < 570;
        PageBody.Margin = narrow || small ? new Thickness(12, 10, 12, 8) : new Thickness(20, 18, 20, 14);
        HeaderCard.Padding = small ? new Thickness(12, 7, 12, 7) : new Thickness(18, 14, 18, 14);
        HeaderCard.Margin = new Thickness(0, 0, 0, small ? 6 : 12);
        BackButton.Margin = new Thickness(0, 0, narrow ? 10 : 18, 0);
        PageTitle.FontSize = narrow ? 17 : 22;
        HeaderArt.Visibility = ActualWidth < 1060 ? Visibility.Collapsed : Visibility.Visible;
        BadgeRow.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        // The buttons leave room for the name and the badges. The page is also read again every time the window comes back.
        RefreshButton.Visibility = ActualWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in HeaderActions.Children.OfType<Button>())
        {
            button.Padding = narrow ? new Thickness(9, 8, 9, 8) : new Thickness(14, 8, 14, 8);
            button.Margin = new Thickness(button == RefreshButton ? 0 : narrow ? 5 : 8, 0, 0, 0);
        }
    }

    // The legend stands beside the buttons, however many there are.
    private void FitArt(object sender, SizeChangedEventArgs e) => HeaderArt.Margin = new Thickness(0, -12, HeaderActions.ActualWidth + 14, -12);

    // Coming back from the emulator: show what has changed.
    private async void WindowActivated(object? sender, EventArgs e) => await Refresh();

    private async void RefreshClick(object sender, RoutedEventArgs e) => await Refresh();

    // The reading in progress, or the last one.
    private Task reading = Task.CompletedTask;

    private Task Refresh() => busy ? reading : reading = Read();

    private async Task Read()
    {
        busy = true;
        try
        {
            var (run, rows, returns, rules) = await Task.Run(() =>
            {
                var save = FindSave();
                Note(() => diary = RunDiary.Refresh(romPath, save) ?? RunDiary.Open(romPath));
                var copied = ReadCopies(out var back);
                Note(() => diary?.Remember(copied.Select(row => row.Copy).ToList()));
                RunChallenges? chosen = null;
                Note(() => chosen = RunChallenges.Open(romPath));
                return (AzaharRun.Load(romPath, save), copied, back, chosen);
            });
            // The rest of the reading goes on below; a badge won since the last visit shines once.
            var fresh = Motion.Enabled && run.SavedAt is not null
                ? SeenBadges.Fresh(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(copyStore)!, "Medallas vistas"), AzaharSaves.Key(romPath), run.BadgeFlags)
                : 0;
            shown = run;
            if (fresh != 0) Sounds.Play(Sounds.Kind.Medal);
            HallButton.IsEnabled = run.Team.Count > 0;
            view = new RunView(run, name, look, returns, fresh, rules, changedTypes);
            challenges = rules;
            DataContext = view;
            // The same copies keep their rows: a click on one must not be lost when the window comes back.
            if (!rows.Select(row => (row.Copy.File, row.Current)).SequenceEqual(copyRows.Select(row => (row.Copy.File, row.Current))))
            {
                copyRows = rows;
                ShowCopies();
            }
            Body.Visibility = Shown(!run.IsEmpty || rows.Count > 0);
            EmptyRun.Visibility = Shown(run.IsEmpty && rows.Count == 0);
            ShowEmpty(EmptyRun.Visibility == Visibility.Visible);
            TeamSection.Visibility = Shown(view.Team.Count > 0);
            MilestoneSection.Visibility = Shown(view.Milestones.Count > 0);
            PlaceSection.Visibility = Shown(view.Places.Count > 0);
            GraveSection.Visibility = Shown(view.Graves.Count > 0);
            ChallengeSection.Visibility = Shown(!run.IsEmpty && rules is not null);
            ChallengeNote.Visibility = Shown(view.Challenges.Count == 0);
            ShowPending();
            ShareButton.IsEnabled = !run.IsEmpty;
            if (run.IsEmpty) RivalSection.Visibility = Visibility.Collapsed;
            else if (AzaharRun.HasRivals(romPath)) await ShowRivals(run);
            StatusText.Text = run.Unreadable.Count > 0
                ? $"No se pudo leer {string.Join(" ni ", run.Unreadable)}. Pulsa Actualizar para intentarlo de nuevo."
                : run.IsEmpty ? run.SavedAt is null ? "" : "Tu último guardado aún no tiene equipo. Lo verás aquí cuando elijas a tu primer Pokémon."
                : run.SavedAt is null ? "No se ha encontrado un guardado de este juego: faltan el equipo y las cajas de ahora."
                : "El equipo y las cajas son los de tu último guardado dentro del juego.";
        }
        finally
        {
            busy = false;
        }
    }

    // What cannot be read is told by AzaharRun; here it is only left as it was.
    private static void Note(Action work)
    {
        try
        {
            work();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    private bool Forgetful => RunView.Forgetful(romPath);

    private void ShowPending()
    {
        if (view is null || shown is not { } run) return;
        PendingSection.Visibility = Shown(!run.IsEmpty && view.Pending.Count > 0);
        PendingNote.Text = !run.PlacesFromSaves ? "Las apunta el Nuzlocke asistido. En las cuevas con varias plantas, puede quedarte captura en alguna aunque ya no salga aquí."
            : run.PlacesFromGame ? "Cada captura, y cada zona en la que se te escapó el Pokémon, se apunta sola cuando guardas."
            : Forgetful ? "Este juego no recuerda dónde capturaste cada Pokémon. Pulsa una zona cuando la gastes."
            : "Las capturas se apuntan solas cuando guardas. Pulsa una zona si el Pokémon se te escapó, para darla por gastada.";
        PendingList.ItemsSource = everyPending ? view.Pending : view.Pending.Take(FewPending).ToList();
        AllPendingButton.Visibility = Shown(view.Pending.Count > FewPending);
        AllPendingButton.Content = everyPending ? "Ver menos" : $"Ver las {view.Pending.Count} zonas";
    }

    private void ToggleAllPending(object sender, RoutedEventArgs e)
    {
        everyPending = !everyPending;
        ShowPending();
    }

    // The "⋯" of the cards and the pending places: what the player can note about each one.
    private void OpenNotes(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: "RunMenu" or "Pending" } button || diary is null) return;
        e.Handled = true;
        var options = new List<(string Text, Action Do)>();
        switch (button.DataContext)
        {
            case RunView.MemberCard member:
                options.Add(($"{member.Name} ha caído", () => diary.Bury(member.Key, member.Species, member.Name, member.Level, shown?.Seconds)));
                break;
            case AzaharRun.PendingPlace place when shown?.CanCorrectPlaces == true:
                options.Add((RunView.SpendWords(romPath), () => diary.Spend(place.Number)));
                break;
            case RunView.Note { Place: >= 0 } spent:
                if (spent.Key.Length > 0) options.Add(($"{spent.Detail} ha caído", () => diary.Bury(spent.Key, spent.Species, "", 0, shown?.Seconds)));
                if (shown?.PlacesFromGame != true) options.Add((spent.Species > 0 ? "Esta captura no cuenta: la zona sigue pendiente" : "La zona sigue pendiente", () =>
                {
                    diary.Free(spent.Place);
                    challenges?.Mark(Challenge.UnaPorZona, false, 0);
                }));
                break;
            case RunView.Note { Key.Length: > 0 } grave:
                options.Add(("Sigue vivo: quitarlo de aquí", () =>
                {
                    diary.Revive(grave.Key);
                    challenges?.Mark(Challenge.SinCaidos, false, 0);
                }));
                break;
        }
        if (options.Count == 0) return;
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (text, work) in options)
        {
            var item = new MenuItem { Header = text };
            item.Click += async (_, _) => await Write(work);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task Write(Action work)
    {
        await reading;
        try
        {
            work();
            Sounds.Play(Sounds.Kind.Choose);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"No se pudo apuntar. {error.Message}";
            return;
        }
        await Refresh();
    }

    private async void ChooseChallenges(object sender, RoutedEventArgs e)
    {
        if (challenges is not { } rules) return;
        var ask = new ChallengesWindow(rules.All, changedTypes, shown is { CanCorrectPlaces: false }) { Owner = window };
        if (ask.ShowDialog() == true) await Write(() => rules.Choose(ask.Chosen));
    }

    private async void MarkChallenge(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is RunView.ChallengeCard rule && challenges is { } rules)
            await Write(() => rules.Mark(rule.Challenge, !rule.Broken, shown?.Seconds ?? 0));
    }

    // The game does not change while the page is open: its rivals are read once.
    private async Task ShowRivals(AzaharRun run)
    {
        rivals ??= ReadRivals();
        if (!rivals.IsCompleted)
        {
            RivalHeading.Text = "Próximo rival";
            RivalNote.Text = "Leyendo su equipo en el juego…";
            RivalList.ItemsSource = null;
            RivalSection.Visibility = Visibility.Visible;
        }
        var read = await rivals;
        if (closing.IsCancellationRequested) return;
        if (read is null)
        {
            RivalHeading.Text = "Próximo rival";
            RivalNote.Text = "No se ha podido leer su equipo en este juego." +
                (engine.LastLogPath is { } log ? $" Registro: {log}" : "");
            RivalList.ItemsSource = null;
            RivalSection.Visibility = Visibility.Visible;
            return;
        }
        var next = new RivalView(run, read, revealed);
        RivalHeading.Text = next.Heading;
        RivalNote.Text = next.Note;
        RivalList.ItemsSource = next.Rivals;
        RivalSection.Visibility = Shown(next.Rivals.Count > 0);
    }

    private async Task<AzaharRivals?> ReadRivals()
    {
        try
        {
            return await engine.ReadRivalsAsync(platform, romPath, closing.Token);
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string? FindSave()
    {
        try
        {
            return PokemonSaves.FindSave(platform, romPath, emulator, saveStore);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private AzaharSaveCopies? Copies() => PokemonSaves.SaveFile(platform, romPath, emulator, saveStore) is { } file
        ? new AzaharSaveCopies(romPath, file, copyStore) : null;

    // The save of now gets its copy too, if it was made without Launcher DIY watching.
    private List<CopyView> ReadCopies(out IReadOnlyList<AzaharSaveCopies.Return> returns)
    {
        returns = [];
        try
        {
            if (Copies() is not { } copies) return [];
            try
            {
                copies.Take();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
            returns = copies.Returns();
            var now = copies.CurrentFingerprint();
            var all = copies.List();
            var current = all.FirstOrDefault(copy => copy.Huella == now);
            return all.Select(copy => new CopyView(copy, copy == current, badges)).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void ShowCopies()
    {
        CopySection.Visibility = CopiesButton.Visibility = Shown(copyRows.Count > 0);
        CopyHeading.Text = $"Copias de la partida ({copyRows.Count})";
        CopyList.ItemsSource = everyCopy ? copyRows : copyRows.Take(FewCopies).ToList();
        AllCopiesButton.Visibility = Shown(copyRows.Count > FewCopies);
        AllCopiesButton.Content = everyCopy ? "Ver menos" : $"Ver las {copyRows.Count} copias";
    }

    private void ToggleAllCopies(object sender, RoutedEventArgs e)
    {
        everyCopy = !everyCopy;
        ShowCopies();
    }

    private void GoToCopies(object sender, RoutedEventArgs e)
    {
        var top = CopySection.TranslatePoint(new Point(0, 0), (UIElement)Body.Content).Y;
        Body.ScrollToVerticalOffset(top);
    }

    private async void ReturnToCopy(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CopyView row) return;
        await reading;
        if (busy) return;
        // From here on: closing a message activates the window, which would start reading again.
        busy = true;
        try
        {
            if (!await ReturnTo(row)) return;
        }
        finally
        {
            busy = false;
        }
        var message = StatusText.Text;
        await Refresh();
        StatusText.Text = message;
    }

    // True when it has been tried, with the result in the status line.
    private async Task<bool> ReturnTo(CopyView row)
    {
        if (PokemonSaves.EmulatorOpen(platform, emulator))
        {
            Dialog.Tell(window, "Copias de la partida", $"Cierra antes {PokemonSaves.EmulatorName(platform, emulator)}", "Si sigue abierto, escribiría encima de la copia al guardar.");
            return false;
        }
        var undone = AzaharSaveCopies.Undone(copyRows.Count == 0 || view is null ? [] : view.Dead, row.Copy.Caidos);
        if (!Dialog.Yes(window, "Copias de la partida", $"¿Volver a la partida del {row.Title}?",
            (badges ? "También vuelven a ese momento los encuentros, las estadísticas y los equipos de cada medalla. " : "") +
            "Tu partida de ahora se guarda como otra copia, por si te arrepientes." +
            (undone.Count > 0 ? $"\n\nDeshace la muerte de {string.Join(", ", undone)}. Quedará anotado en «Mi partida»." : ""), "_Volver a ella", careful: true)) return false;
        try
        {
            await Task.Run(() =>
            {
                if (PokemonSaves.EmulatorOpen(platform, emulator)) throw new IOException($"{PokemonSaves.EmulatorName(platform, emulator)} está abierto.");
                Copies()!.Restore(row.Copy);
            });
            StatusText.Text = $"Listo: la próxima vez que abras el juego seguirás desde el {row.Title}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusText.Text = $"No se ha podido volver a esa copia, y tu partida sigue como estaba. {error.Message}";
        }
        return true;
    }

    private void PutInHall(object sender, RoutedEventArgs e)
    {
        if (shown is not { } run || look is null) return;
        // Closing the question activates the window, which reads the run again.
        try
        {
            var known = hall.Of(romPath);
            var ask = new EndRunWindow(name, known, run.LeagueWon, run.Deaths.LastOrDefault(death => death.Place is not null)?.Place) { Owner = window };
            if (ask.ShowDialog() != true) return;
            var entry = RunHall.Describe(romPath, look.Title, name, run, ask.End, ask.Killer);
            hall.Put(entry);
            if (ask.End == RunEnd.Terminada) FinaleRequested?.Invoke(entry);
            else Sounds.Play(Sounds.Kind.Medal);
            StatusText.Text = "Run guardada en el salón, en el trofeo de la barra lateral. En «Compartir» tienes su imagen de resumen.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"No se pudo guardar en el salón. {error.Message}";
        }
    }

    private void OpenShareMenu(object sender, RoutedEventArgs e)
    {
        var menu = ShareButton.ContextMenu!;
        menu.PlacementTarget = ShareButton;
        menu.IsOpen = true;
    }

    private void CopyPicture(object sender, RoutedEventArgs e) => Copy(view is null ? null : RunCard.Draw(view));

    private void SavePicture(object sender, RoutedEventArgs e) => Save(view is null ? null : RunCard.Draw(view), "Mi partida");

    private void CopyFinal(object sender, RoutedEventArgs e) => Copy(Final());

    private void SaveFinal(object sender, RoutedEventArgs e) => Save(Final(), "Resumen de la run");

    // With how it ended, if it is already in the hall.
    private BitmapSource? Final()
    {
        if (view is null || shown is null) return null;
        RunHall.Entry? ended = null;
        Note(() => ended = hall.Of(romPath));
        return FinalCard.Draw(shown, view, ended);
    }

    private void Copy(BitmapSource? picture)
    {
        if (picture is null) return;
        try
        {
            Clipboard.SetImage(picture);
            StatusText.Text = "Imagen copiada. Pégala en un chat con Ctrl + V.";
        }
        catch (ExternalException)
        {
            StatusText.Text = "Otra aplicación está usando el portapapeles. Inténtalo de nuevo.";
        }
    }

    private void Save(BitmapSource? picture, string title)
    {
        if (picture is null) return;
        var dialog = new SaveFileDialog
        {
            Title = "Guardar la imagen de la partida",
            Filter = "Imagen PNG|*.png",
            DefaultExt = ".png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            FileName = string.Concat($"{name} - {title}".Split(Path.GetInvalidFileNameChars())) + ".png",
        };
        if (dialog.ShowDialog(window) != true) return;
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var file = File.Create(dialog.FileName);
            encoder.Save(file);
            StatusText.Text = $"Imagen guardada en {dialog.FileName}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"No se pudo guardar la imagen. {error.Message}";
        }
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
}
