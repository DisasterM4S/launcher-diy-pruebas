using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The games that are opened from the desktop, or from the icon of the app in the taskbar.
public partial class MainWindow
{
    private const int TaskbarGames = 6;
    // Asked for while another window was waiting for an answer, or before this one was on the screen.
    private Guid? wanted;

    private static string IconsFolder => Path.Combine(DataRoot, "Iconos");

    // Key: that of the library. First: the game the app was opened for.
    internal void StartLinks(string key, Guid? first)
    {
        wanted = first;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            Shortcuts.Sign(handle, key);
            HwndSource.FromHwnd(handle).AddHook(Listen);
        };
        Activated += (_, _) => PlayWanted();
        Loaded += (_, _) =>
        {
            PlayWanted();
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, FillTaskbar);
        };
    }

    private nint Listen(nint window, int message, nint first, nint second, ref bool handled)
    {
        if (message == Shortcuts.Back)
        {
            handled = true;
            Dispatcher.BeginInvoke(ComeBack);
            return 0;
        }
        if (Shortcuts.Asked(message, second) is not { } game) return 0;
        handled = true;
        wanted = game;
        PlayWanted();
        return 1;
    }

    // Later, so that whoever has asked does not wait.
    private void PlayWanted()
    {
        if (wanted is not null) Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, async () => await PlayFromLink());
    }

    private async Task PlayFromLink()
    {
        // With a window of the app open, once it is closed. While a game is opening, nothing else is.
        if (wanted is not { } id || !IsLoaded || !Shortcuts.Free(new WindowInteropHelper(this).Handle)) return;
        wanted = null;
        if (launching) return;
        if (state.Games.FirstOrDefault(game => game.Id == id) is not { } entry || PlatformCatalog.All.All(platform => platform.Id != entry.PlatformId))
        {
            Dialog.Tell(this, "Launcher DIY", "Ese juego ya no está en la biblioteca", "Puedes borrar su icono. Si vuelves a añadir el juego, crea otro desde su menú.");
            return;
        }
        if (activeRandomization is not null)
        {
            Dialog.Tell(this, "Launcher DIY", "Se está creando un randomizado", "Cuando termine, vuelve a abrir el juego.");
            return;
        }
        if (finale is not null) return;
        if (sofa is null && PageHost.IsVisible)
        {
            (PageHost.Content as EvolutionPage)?.Cancel();
            (PageHost.Content as RunPage)?.Cancel();
            HidePage();
        }
        SelectGame(entry);
        if (Selected?.Entry.Id == id) await LaunchSelected();
    }

    private async void CreateShortcut(GameRow row)
    {
        try
        {
            var icon = await Task.Run(() => Shortcuts.Icon(IconsFolder, row.Entry, coverImages));
            var made = Shortcuts.Create(row.Name, row.Entry.Id, row.View.Name, icon);
            Sounds.Play(Sounds.Kind.Choose);
            ShowStatus($"Listo: «{Path.GetFileNameWithoutExtension(made)}» está en el escritorio. Al abrirlo empieza el juego.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException || CoverImages.IsImageError(error))
        {
            ShowStatus($"No se ha podido crear el acceso directo. {error.Message}", true);
        }
    }

    private JumpList? taskbar;
    private int taskbarRevision;

    // The last games, with the right button on the icon of the app.
    private async void FillTaskbar()
    {
        if (!Shortcuts.Taskbar || initialLoad.IsReadOnly || Environment.ProcessPath is not { } program) return;
        var turn = ++taskbarRevision;
        var games = state.Games.Where(game => game.InProgress && PlatformCatalog.All.Any(platform => platform.Id == game.PlatformId))
            .OrderByDescending(game => game.LastPlayed).Take(TaskbarGames).ToList();
        try
        {
            var tasks = await Task.Run(() => games.Where(game => File.Exists(game.FilePath)).Select(game =>
            {
                var name = GameRow.Title(game);
                return (name, PlatformCatalog.Get(game.PlatformId).Name, GameLinks.Arguments(game.Id), Shortcuts.Icon(IconsFolder, game, coverImages));
            }).ToList());
            if (turn != taskbarRevision) return;
            var list = new JumpList { ShowRecentCategory = false, ShowFrequentCategory = false };
            foreach (var (name, console, arguments, icon) in tasks)
                list.JumpItems.Add(new JumpTask { Title = name, Description = $"Jugar en {console}", CustomCategory = "Seguir jugando", ApplicationPath = program, Arguments = arguments, IconResourcePath = icon });
            // Taken out of there with «Quitar de esta lista».
            list.JumpItemsRemovedByUser += (_, e) =>
            {
                var gone = e.RemovedItems.OfType<JumpTask>().Select(task => GameLinks.Parse(task.Arguments)).OfType<Guid>()
                    .Where(id => state.Games.Any(game => game.Id == id && game.InProgress)).ToList();
                if (gone.Count > 0) Dispatcher.BeginInvoke(() => { foreach (var id in gone) SetAside(id, true); });
            };
            taskbar = list;
            JumpList.SetJumpList(Application.Current, taskbar);
            taskbar.Apply();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException || CoverImages.IsImageError(error))
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }
}
