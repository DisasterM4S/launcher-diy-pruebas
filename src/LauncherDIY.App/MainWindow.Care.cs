using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The colours of the app, the weekly safety copy and the capture calculator.
public partial class MainWindow
{
    private void StartTheme() => Theme.Apply(Theme.Load(DataRoot), LastColor());

    // That of the game played last, or of its console when it is not a Pokémon one.
    private Color? LastColor() => LastGame is not { } game ? null
        : (Color)ColorConverter.ConvertFromString(GameLook.Of(game.FilePath)?.Accent ?? PlatformCatalog.Get(game.PlatformId).Accent);

    private void ChooseTheme(string id)
    {
        try
        {
            Theme.Save(DataRoot, id);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"El tema no se recordará la próxima vez. {error.Message}", true);
        }
        Paint(id);
    }

    // With «Último juego», another game has been played.
    private void FollowGame()
    {
        if (Theme.Chosen == Theme.OfGame && Workspace.IsVisible && LastColor() is { } color && color != Theme.GameColor) Paint(Theme.OfGame);
    }

    // The brushes change alone. The colours mixed with those of each console, and the home page, are made again.
    private void Paint(string id)
    {
        Theme.Apply(id, LastColor());
        var (console, game, wasHome) = (Platforms.SelectedIndex, Selected?.Entry.Id, atHome);
        shownHome = "";
        detailsGame = null;
        Platforms.ItemsSource = PlatformCatalog.All.Select(platform => new PlatformView(platform)).ToArray();
        Platforms.SelectedIndex = console;
        if (game is not null) RefreshGames(game);
        if (wasHome) ShowHome();
    }

    // A minute after opening, so it does not slow the start down, and then from time to time: the app can be open for days.
    private readonly DispatcherTimer autoCopyTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private CancellationTokenSource? autoCopy;
    private Task autoCopyWork = Task.CompletedTask;
    private DateTime autoCopyRetry;
    private bool autoCopyWarned;

    private void StartAutoCopy()
    {
        if (initialLoad.IsReadOnly) return;
        autoCopyTimer.Tick += (_, _) => CheckAutoCopy();
        autoCopyTimer.Start();
    }

    private void StopAutoCopy()
    {
        autoCopyTimer.Stop();
        PauseAutoCopy();
    }

    // The saves are about to change: a copy that is half made is left for later.
    private void PauseAutoCopy()
    {
        autoCopy?.Cancel();
        // It stops at the next file. Its half zip must be gone before the app closes or the game opens.
        try { autoCopyWork.Wait(TimeSpan.FromSeconds(3)); }
        catch (AggregateException) { }
    }

    private async void CheckAutoCopy()
    {
        if (initialLoad.IsReadOnly || launching || autoCopy is not null || activeRandomization is not null || DateTime.Now < autoCopyRetry) return;
        var settings = AutoCopy.Load(DataRoot);
        if (!AutoCopy.Due(settings, DateTime.Now) || PlatformCatalog.All.Any(PokemonSaves.EmulatorOpen)) return;
        using var cancellation = autoCopy = new CancellationTokenSource();
        try
        {
            var emulators = PlatformCatalog.All.ToDictionary(platform => platform.Id, platform => EmulatorOf(platform.Id));
            var (library, version, token) = (state, AppUpdates.Current.ToString(3), cancellation.Token);
            var work = Task.Run(() => AutoCopy.Make(DataRoot, settings, library, id => emulators.GetValueOrDefault(id), version, DateTime.Now, token));
            autoCopyWork = work;
            await work;
            autoCopyWarned = false;
            ShowStatus($"Copia de seguridad semanal guardada en {settings.Carpeta}");
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            autoCopyRetry = DateTime.Now.AddMinutes(30);
            // Once is enough.
            if (!autoCopyWarned) ShowStatus($"No se ha podido hacer la copia de seguridad semanal. {error.Message} Lo intentaré más tarde.", true);
            autoCopyWarned = true;
        }
        finally
        {
            autoCopy = null;
        }
    }

    private CatchWindow? catching;

    // The team in a window that can be taken to another screen. It stays when the game changes: it shows the one that is played.
    private LiveTeamWindow? live;

    private async void OpenLive(GameRow row, Platform platform)
    {
        // Azahar only lets the team be read with this turned on. Without it the window opens anyway, and says so.
        if (platform.Id == "3ds" && !row.Entry.SsLink && GetEngineExecutable(platform) is { } azahar) await AllowRpc(row, azahar, live: true);
        if (live is null)
        {
            var opened = live = new LiveTeamWindow(DataRoot);
            opened.Closed += (_, _) => { if (ReferenceEquals(live, opened)) live = null; };
            opened.Show();
        }
        else if (live.WindowState == WindowState.Minimized) live.WindowState = WindowState.Normal;
        live.Follow(row.FilePath, row.Name);
        live.Activate();
    }

    private async void OpenCatch(GameRow row, Platform platform, int? level, Window? beside = null)
    {
        var (romPath, name, emulator) = (row.FilePath, row.Name, EmulatorOf(row.Entry));
        string? Save() => PokemonSaves.FindSave(platform, romPath, emulator, Path.Combine(DataRoot, "Partidas 3DS"));
        CatchOdds? Read() => CatchOdds.Open(romPath, Save());
        if (await Task.Run(Read) is not { } odds)
        {
            ShowStatus("La calculadora solo funciona con los juegos de Pokémon.", true);
            return;
        }
        catching?.Close();
        catching = new CatchWindow(name, odds, level ?? 20, Read, () => Save() is { } save ? File.GetLastWriteTime(save) : default)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        // On the right of the app, or of the screen when it does not fit there.
        var area = SystemParameters.WorkArea;
        catching.Left = WindowState == WindowState.Maximized ? area.Right - catching.Width - 12 : Math.Min(Left + ActualWidth - 90, area.Right - catching.Width - 12);
        catching.Top = WindowState == WindowState.Maximized ? area.Top + 40 : Math.Clamp(Top + 30, area.Top, Math.Max(area.Top, area.Bottom - catching.Height));
        // Over a game it belongs to the window that is there, and it is as big as what is in it.
        var opened = catching;
        if (beside is BreakWindow { IsVisible: true } over)
        {
            var scale = Math.Clamp(over.ActualHeight / 820, 1, 2);
            opened.Owner = over;
            (opened.Width, opened.Height) = (opened.Width * scale, Math.Min(opened.Height * scale, over.ActualHeight * 0.94));
            opened.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            // After the size of the letters, which is put when it opens.
            opened.Loaded += (_, _) => ((FrameworkElement)opened.Content).LayoutTransform = new ScaleTransform(scale * TextSize.Scale, scale * TextSize.Scale);
        }
        opened.Closed += (_, _) => { if (ReferenceEquals(catching, opened)) catching = null; };
        opened.Show();
    }
}
