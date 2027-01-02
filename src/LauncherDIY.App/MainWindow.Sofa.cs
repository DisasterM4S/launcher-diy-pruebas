using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The sofa mode: everything that opens over it is answered with the controller.
public partial class MainWindow
{
    private SofaPage? sofa;
    private bool changelogWaits;

    private static string SofaMark => Path.Combine(DataRoot, "Abrir en modo sofá.txt");

    // Before the news of the version, which are windows and wait until the sofa is left.
    private void StartSofa() => Loaded += (_, _) =>
    {
        if (!File.Exists(SofaMark) || initialLoad.IsReadOnly || state.Games.Count == 0) return;
        changelogWaits = true;
        OpenSofa(this, new RoutedEventArgs());
    };

    private bool StartsInSofa
    {
        get => File.Exists(SofaMark);
        set
        {
            try
            {
                if (value) File.WriteAllText(SofaMark, "Launcher DIY se abre en modo sofá mientras exista este archivo.\n");
                else File.Delete(SofaMark);
                ShowStatus(value ? "La próxima vez, Launcher DIY se abrirá en modo sofá." : "Launcher DIY volverá a abrirse en la biblioteca.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                ShowStatus($"No se ha podido guardar. {error.Message}", true);
            }
        }
    }

    private void OpenSofa(object sender, RoutedEventArgs e)
    {
        if (sofa is not null) return;
        var page = sofa = new SofaPage(Shelves, SofaDetail, LookFromSofa, (DataTemplate)FindResource("GameTile"), RunCard.Pieces());
        page.BackRequested += CloseSofa;
        page.FavoriteRequested += row => SetFavorite(row.Entry);
        page.MenuRequested += OpenSofaMenu;
        page.SearchRequested += SearchFromSofa;
        page.PlayRequested += PlayFromSofa;
        HidePadHints();
        PlaceWaiting();
        EnterFullScreen();
        ShowPage(page, Current.CaptionColor);
        Sounds.Play(Sounds.Kind.Launch);
    }

    private void CloseSofa()
    {
        if (sofa is null) return;
        sofa = null;
        PlaceWaiting();
        LeaveFullScreen();
        HidePage();
        Sounds.Play(Sounds.Kind.Back);
        if (!changelogWaits) return;
        changelogWaits = false;
        ShowChangelogIfNew();
    }

    private async void PlayFromSofa(GameRow row)
    {
        if (launching) return;
        SelectGame(row.Entry);
        if (Selected?.Entry.Id == row.Entry.Id) await LaunchSelected();
    }

    private IReadOnlyList<SofaPage.Shelf> Shelves()
    {
        var all = EveryGame();
        var shelves = new List<SofaPage.Shelf>();
        void Add(string title, Brush accent, IEnumerable<GameRow> rows)
        {
            var games = rows.ToList();
            if (games.Count > 0) shelves.Add(new(title, accent, games));
        }
        Add("Seguir jugando", Current.Accent, all.Where(row => row.Exists && row.Entry.InProgress).OrderByDescending(row => row.Entry.LastPlayed).Take(12));
        Add("★ Favoritos", Current.Accent, all.Where(row => row.Favorite).OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase));
        // With their mark, one can be called as a console.
        foreach (var name in state.CollectionNames()) Add("◆ " + name, Current.Accent, Sorted(all.Where(row => LibraryState.IsIn(row.Entry, name)).ToList()));
        foreach (var view in Platforms.Items.OfType<PlatformView>())
            Add(view.Name, view.Accent, Sorted(all.Where(row => row.Entry.PlatformId == view.Platform.Id).ToList()));
        return shelves;
    }

    private string SofaDetail(GameRow row)
    {
        var parts = new List<string> { row.View.Name };
        if (row.Badge is { } badge) parts.Add(badge);
        if (LastPlayedText(row.Entry.Id) is { Length: > 0 } last) parts.Add(last);
        if (playTime.Total(row.Entry.Id) is >= 60 and var seconds) parts.Add($"{AzaharRun.Duration(seconds)} desde la app");
        if (InBothComputers(row)) parts.Add(courierClosed is { } closed ? $"⇄ {closed.Name} está cerrado" : sharedNow.GetValueOrDefault(row.Entry.Id)?.Reached is null ? "⇄ En tus dos PC" : "⇄ " + HowShared(row.Entry));
        if (InBothComputers(row) && SavedText(row.Entry) is { Length: > 0 } saved) parts.Add(saved.Split('\n')[0]);
        return string.Join("  ·  ", parts);
    }

    private bool InBothComputers(GameRow row) => shared.Active && shared.IdOf(row.Entry.Id) is not null;

    // The cover, for the games without a legend, and what the save tells of the run.
    private Task<SofaRest.Slide> LookFromSofa(GameRow row)
    {
        var emulator = row.Game is null ? null : EmulatorOf(row.Entry);
        return Task.Run(() =>
        {
            BitmapSource? cover = null;
            PokemonProgress? progress = null;
            try
            {
                if (row.Game is null) cover = coverImages.LoadTile(row.Entry);
                if (row.HasPcRun) progress = PcSave.Latest(row.FilePath)?.Progress;
                else if (row.Game is not null && row.Exists) progress = PokemonProgress.Of(LoadRun(row.FilePath, row.View.Platform, emulator));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException || CoverImages.IsImageError(error))
            {
                Trace.TraceWarning(error.Message);
            }
            return new SofaRest.Slide(row, cover, progress);
        });
    }

    private static AzaharRun LoadRun(string romPath, Platform platform, string? emulator, AzaharShowdownSession.Collection? now = null) => AzaharRun.Load(romPath, PokemonSaves.FindSave(platform, romPath, emulator, Path.Combine(DataRoot, "Partidas 3DS")), now is { Pokemon.Count: > 0 } ? now.Owned : null, now?.Spent);

    private async void OpenSofaMenu(GameRow row)
    {
        if (sofa is not { } page) return;
        var options = new List<(SofaMenu.Option Option, Action Do)>();
        void Add(string words, string detail, Action action, bool enabled = true) => options.Add((new(words, detail, enabled), action));
        Add("Jugar", "", () => PlayFromSofa(row), row.Exists);
        if (row is { Exists: true, Game: not null })
        {
            Add("Mi partida", "Equipo, próximo líder, zonas, caídos y retos", () => RunFromSofa(row));
            Add("¿Qué Ball lanzo?", "La calculadora de captura", () => CatchFromSofa(row));
        }
        if (row.Exists && SharedRuns.Supports(row.Entry.PlatformId) && !initialLoad.IsReadOnly)
        {
            if (InBothComputers(row))
            {
                Add("✓ En tus dos PC", string.Join("  ·  ", new[] { HowShared(row.Entry) }.Concat(SavedText(row.Entry).Split('\n')).Where(part => part.Length > 0)), () => { }, false);
                if (courierClosed is { Program: not null } closed) Add($"Abrir {closed.Name}", "Lleva la partida de un PC al otro", () => _ = OpenCourier());
            }
            else Add("Seguir en otro PC", "La misma partida en tus dos ordenadores", () => ShareFromSofa(row));
        }
        if (!initialLoad.IsReadOnly) Add(row.Favorite ? "Quitar de favoritos" : "Marcar como favorito", "", () => { SetFavorite(row.Entry); page.Refresh(); });
        if (!initialLoad.IsReadOnly && row.Entry.LastPlayed is not null)
            Add(row.Entry.SetAside ? "Volver a poner en «Seguir jugando»" : "Quitar de «Seguir jugando»", row.Entry.SetAside ? "" : "No borra nada: vuelve cuando lo juegues", () => { SetAside(row.Entry.Id, !row.Entry.SetAside); page.Refresh(); });
        if (!initialLoad.IsReadOnly) Add("Colecciones", CollectionsOf(row.Entry) is { Length: > 0 } names ? names : "Ponlo en un grupo tuyo: Nuzlockes, pendientes…", () => CollectionsFromSofa(row.Entry.Id, 0));
        Add($"Música: {(Music.Enabled ? "sí" : "no")}", "", () => Music.Turn(!Music.Enabled));
        Add($"Abrir siempre en modo sofá: {(StartsInSofa ? "sí" : "no")}", "", () => StartsInSofa = !StartsInSofa);
        Add("Cerrar Launcher DIY", "", Close);
        var chosen = await page.Choose(row.Name, "", options.Select(option => option.Option).ToList(), row.Exists ? 0 : options.Count - 1);
        if (chosen >= 0 && ReferenceEquals(sofa, page)) options[chosen].Do();
    }

    private void SearchFromSofa()
    {
        if (sofa is not { } page) return;
        var games = EveryGame().Select(row => (Row: row, Folded: SearchPalette.Fold(row.Name))).ToList();
        var search = new SofaKeyboard("Buscar", "Nombre del juego", Current.Accent, text =>
        {
            var typed = SearchPalette.Fold(text);
            return typed.Length == 0 ? [] : games.Where(game => game.Folded.Contains(typed, StringComparison.Ordinal)).OrderByDescending(game => game.Folded.StartsWith(typed, StringComparison.Ordinal)).ThenByDescending(game => game.Row.Favorite)
                .ThenBy(game => game.Row.Name, StringComparer.CurrentCultureIgnoreCase).Select(game => new SofaKeyboard.Found(game.Row.Name, game.Row.View.Name, null, game.Row.ConsoleIcon, game.Row)).ToList();
        });
        search.Chosen += row => page.Go((GameRow)row);
        page.Open(search);
    }

    private async void RunFromSofa(GameRow row)
    {
        if (sofa is not { } page) return;
        var platform = row.View.Platform;
        var emulator = EmulatorOf(row.Entry);
        var (run, rules, changedTypes) = await Task.Run(() => ReadRun(row.FilePath, platform, emulator));
        if (!ReferenceEquals(sofa, page)) return;
        if (run is null || run.IsEmpty)
        {
            page.Say("Todavía no hay ninguna partida guardada de este juego.");
            return;
        }
        var panel = new SofaRun(row, run, new RunView(run, row.Name, row.Game, null, 0, rules, changedTypes), page.PiecesOfRun);
        using var closed = new CancellationTokenSource();
        panel.Closed += () => { try { closed.Cancel(); } catch (ObjectDisposedException) { } };
        panel.Unloaded += (_, _) => { try { closed.Cancel(); } catch (ObjectDisposedException) { } };
        page.Open(panel);
        if (!AzaharRun.HasRivals(row.FilePath)) return;
        try
        {
            var engine = new PokemonRandomizer(Path.Combine(AppContext.BaseDirectory, "RandomizadorPokemon"));
            if (await engine.ReadRivalsAsync(platform, row.FilePath, closed.Token) is { } rivals && !closed.IsCancellationRequested)
                panel.Put(new RivalView(run, rivals, []));
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning(error.Message);
        }
    }

    // The notes of the run are read again first: the save may be newer than them.
    private static (AzaharRun? Run, RunChallenges? Rules, bool ChangedTypes) ReadRun(string romPath, Platform platform, string? emulator, AzaharShowdownSession.Collection? now = null)
    {
        AzaharRun? run = null;
        RunChallenges? rules = null;
        try
        {
            RunDiary.Refresh(romPath, PokemonSaves.FindSave(platform, romPath, emulator, Path.Combine(DataRoot, "Partidas 3DS")));
            rules = RunChallenges.Open(romPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { }
        try
        {
            run = LoadRun(romPath, platform, emulator, now);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return (run, rules, RunChallenges.ChangesTypes(romPath));
    }

    private async void CatchFromSofa(GameRow row)
    {
        if (sofa is not { } page) return;
        var platform = row.View.Platform;
        var emulator = EmulatorOf(row.Entry);
        var (odds, level) = await Task.Run(() =>
        {
            var save = PokemonSaves.FindSave(platform, row.FilePath, emulator, Path.Combine(DataRoot, "Partidas 3DS"));
            int? strongest = null;
            try { strongest = AzaharRun.Load(row.FilePath, save).Team.Where(member => !member.Egg).Select(member => (int?)member.Level).Max(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return (CatchOdds.Open(row.FilePath, save), strongest ?? 20);
        });
        if (!ReferenceEquals(sofa, page)) return;
        if (odds is null)
        {
            page.Say("La calculadora no reconoce este juego.");
            return;
        }
        var accent = new SolidColorBrush(RunView.AccentOf(row.Game));
        var panel = new SofaCatch(odds, level, accent);
        panel.SpeciesRequested += () =>
        {
            var letters = new SofaKeyboard("¿Qué Pokémon tienes delante?", "Nombre del Pokémon", accent, panel.Find);
            letters.Chosen += species => panel.Pick((ushort)species);
            page.Open(letters);
        };
        page.Open(panel);
    }

    private async void ShareFromSofa(GameRow row)
    {
        if (sofa is not { } page) return;
        const string title = "Seguir en otro PC";
        if (!shared.Active)
        {
            if (Carriers().FirstOrDefault() is not { } carrier)
            {
                await page.Choose(title, "No encuentro Syncthing ni OneDrive en este PC, que son los que llevan la partida al otro. Prepáralo una vez desde «Seguir en otro PC» en la biblioteca.", [new("Vale")]);
                return;
            }
            if (await page.Choose(title, $"«{row.Name}» y su partida viajarán por {carrier.Name}, en la carpeta «{SharedRuns.FolderIn(carrier.Root)}». En el otro PC solo hay que abrir Launcher DIY y decir que sí.", [new("Empezar"), new("Ahora no")]) != 0) return;
            try
            {
                shared.Start(carrier.Root);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                page.Say($"No se ha podido activar. {error.Message}");
                return;
            }
        }
        await ShareGame(row.Entry, null);
        if (ReferenceEquals(sofa, page)) page.Refresh();
    }

    // The run as it was before opening the game, to tell afterwards what has changed. Only for the sofa.
    private async Task<AzaharRun?> RunBeforePlaying(GameRow row, Platform platform, string? emulator)
    {
        if (sofa is null || row.Game is null) return null;
        try
        {
            return await Task.Run(() => LoadRun(row.FilePath, platform, emulator));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The emulator has closed: the sofa comes back, and tells how it went.
    private async Task ReturnToSofa(int processId, GameRow row, Platform platform, string? emulator, AzaharRun? before, CancellationToken cancellation)
    {
        var started = DateTime.Now;
        try
        {
            using var process = Process.GetProcessById(processId);
            await process.WaitForExitAsync(cancellation);
        }
        catch (Exception error) when (error is ArgumentException or OperationCanceledException or InvalidOperationException) { }
        if (cancellation.IsCancellationRequested || InBackground || sofa is not { } page) return;
        var seconds = (DateTime.Now - started).TotalSeconds;
        // What is noted while playing does not count the time the computer slept, and is noted every minute.
        if (playTime.Sessions.Where(session => session.Juego == row.Entry.Id && session.Inicio >= started.AddSeconds(-5)).Select(session => session.Segundos).LastOrDefault() is > 0 and var noted) seconds = Math.Min(seconds, noted + 65);
        AzaharRun? after = null;
        try
        {
            if (row.Game is not null) after = await Task.Run(() => LoadRun(row.FilePath, platform, emulator));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        if (!ReferenceEquals(sofa, page)) return;
        Activate();
        page.Forget();
        page.Refresh();
        // Shorter than this it was only a look, or an emulator that failed.
        if (seconds < SofaSummary.Shortest) return;
        var summary = new SofaSummary(row, PlaySummary.Of(seconds, before, after), row.Accent);
        summary.PlayRequested += () => PlayFromSofa(row);
        page.Open(summary);
    }
}
