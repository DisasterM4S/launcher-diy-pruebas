using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LauncherDIY.App;

// Closed while a game is open, the app goes on beside the clock: it is what follows the game. It closes alone after it.
public partial class MainWindow
{
    private readonly DispatcherTimer backgroundTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private TrayIcon? tray;
    // Leaving: closed on purpose, game or not.
    private bool goingBackground, leaving, asking;
    // The games whose end is still being noted, and since when none is open.
    private int endings;
    private DateTime? over;

    private static string BackgroundMark => Path.Combine(DataRoot, "Segundo plano explicado.txt");

    private bool InBackground => tray is not null;

    private void StartBackground()
    {
        backgroundTimer.Tick += (_, _) => LeaveAfterGame();
        // Windows is closing: there is no time to go anywhere.
        Application.Current.SessionEnding += (_, _) => leaving = true;
    }

    // Whether closing the window only hides it.
    private bool StaysForGame => !leaving && !flushing && gamesOpen > 0 && activeRandomization is null && !((App)Application.Current).OpenAgain;

    private async void GoBackground()
    {
        if (goingBackground || InBackground) return;
        goingBackground = true;
        try
        {
            if (!File.Exists(BackgroundMark))
            {
                const string title = "Launcher DIY sigue en marcha mientras juegas";
                const string words = "Hace falta para el Nuzlocke, las copias de la partida, el menú de Select y lo demás. Lo tienes junto al reloj, quizá dentro de la flecha ˄, y se cierra solo cuando termines de jugar.";
                if (sofa is { } page) await page.Choose(title, words, [new("Entendido")]);
                else Dialog.Tell(this, "Launcher DIY", title, words);
                try { File.WriteAllText(BackgroundMark, ""); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            // The game may have ended meanwhile.
            if (!StaysForGame)
            {
                Close();
                return;
            }
            foreach (var window in OwnedWindows.OfType<Window>().ToList()) window.Close();
            // A game that waits for the player goes on.
            if (GameBreak.On) GameBreak.Return();
            over = null;
            tray = new TrayIcon(new WindowInteropHelper(this).Handle, "Launcher DIY sigue tu partida. Se cierra al terminar de jugar.");
            tray.Chosen += ComeBack;
            tray.Asked += OpenTrayMenu;
            Hide();
            backgroundTimer.Start();
        }
        finally
        {
            goingBackground = false;
        }
    }

    // From the icon, from Select or because the app has been opened again.
    internal void ComeBack()
    {
        if (!InBackground || asking) return;
        backgroundTimer.Stop();
        tray!.Dispose();
        tray = null;
        HoldMusic();
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        OverGame.Take(new WindowInteropHelper(this).Handle);
        Activate();
        // It may have been the active one all the time, and then nothing tells that it is back.
        if (IsActive && pendingFinale is { } won) PlayFinale(won);
    }

    private void OpenTrayMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), Placement = PlacementMode.MousePoint };
        var open = new MenuItem { Header = "_Abrir Launcher DIY" };
        open.Click += (_, _) => ComeBack();
        var close = new MenuItem { Header = "_Cerrar del todo" };
        close.Click += (_, _) => Dispatcher.BeginInvoke(CloseForGood);
        menu.Items.Add(open);
        menu.Items.Add(close);
        menu.IsOpen = true;
    }

    private void CloseForGood()
    {
        if (!InBackground || asking) return;
        asking = true;
        try
        {
            if (gamesOpen > 0 && !Dialog.Yes(null, "Launcher DIY", "¿Cerrar Launcher DIY del todo?",
                "El juego sigue abierto, pero dejan de funcionar el Nuzlocke, los Viales, la ruleta, las copias de la partida, el menú de Select, el tiempo de juego y el envío a tu otro PC.", "_Cerrar", "_Seguir en marcha", careful: true)) return;
        }
        finally
        {
            asking = false;
        }
        leaving = true;
        Close();
    }

    // Once the game has closed and everything that follows it has been noted and sent.
    private void LeaveAfterGame()
    {
        if (!InBackground || asking) return;
        if (gamesOpen > 0 || launching)
        {
            over = null;
            return;
        }
        over ??= DateTime.UtcNow;
        var busy = endings > 0 || sharedPlaying.Count > 0 || !sharedWork.IsCompleted || syncing;
        if (busy && DateTime.UtcNow - over < TimeSpan.FromMinutes(1)) return;
        // The League has just been won: that has to be seen.
        if (pendingFinale is not null) ComeBack();
        else
        {
            backgroundTimer.Stop();
            Close();
        }
    }

    private void StopBackground()
    {
        backgroundTimer.Stop();
        tray?.Dispose();
        tray = null;
    }
}
