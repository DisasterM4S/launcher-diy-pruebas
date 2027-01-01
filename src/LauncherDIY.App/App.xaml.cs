using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

public partial class App : Application
{
    private Mutex? libraryMutex;
    private bool ownsLibrary;

    // A tip stays open for as long as int.MaxValue ms (24 days) unless told otherwise. When another timer is a little late at that
    // moment, WPF compares the two with an overflow, waits for the tip first, and every timer of the app stops: the one of the
    // controller as well, so it no longer answers.
    static App() => ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(DependencyObject), new FrameworkPropertyMetadata(60_000));

    // After restoring a safety copy: what is in memory is no longer what is on disk.
    internal bool OpenAgain { get; set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Gentle scrolling everywhere: WPF moves a fixed 48 px for every wheel event, so a touchpad (many small
        // events) or a fast wheel races through the lists.
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(GentleWheel));
        // The windows of questions and tools bring their content in softly; never those that go over a game.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (sender is Window { AllowsTransparency: false, ShowActivated: true, Content: UIElement content } window && window.Owner is MainWindow) Motion.Enter(content, 12, 230);
        }));
        // Under the name and the folder of before, so that an older version cannot be open at the same time either.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.Combine(AppFolders.OldRoot, "biblioteca.json").ToUpperInvariant())));
        var game = GameLinks.Parse(e.Args);
        libraryMutex = new Mutex(false, @"Local\EmuladorDIY-" + key);
        try
        {
            ownsLibrary = libraryMutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            ownsLibrary = true;
        }

        if (!ownsLibrary)
        {
            // The one that is open comes to the front, which is what was wanted.
            if (!ShowOpenWindow(key, game)) Dialog.Tell(null, "Launcher DIY", "Launcher DIY ya está abierto", "Búscalo en la barra de tareas. Si no aparece, ciérralo desde el Administrador de tareas y vuelve a abrirlo.");
            Shutdown();
            return;
        }

        // Inside the zip it would work from a copy that Windows deletes: it would lose its emulators and could not update itself.
        var place = AppPlace.Of(AppContext.BaseDirectory);
        if (place == AppPlace.Kind.Compressed)
        {
            Dialog.Tell(null, "Launcher DIY", "Extrae antes el zip de Launcher DIY", "Lo has abierto desde dentro del zip o desde una carpeta temporal, y así no funciona bien. Haz clic derecho en el zip, elige «Extraer todo…» y guárdalo en una carpeta normal, por ejemplo en Documentos. Después abre «Launcher DIY» desde allí.");
            Shutdown();
            return;
        }

        AppErrors.Watch(this);
        AppFolders.Prepare();
        ForgetOldGuide();
        var storagePath = Path.Combine(AppFolders.Root, "biblioteca.json");
        PadGuide.Start(this);
        var coversPath = Path.Combine(Path.GetDirectoryName(storagePath)!, "Caratulas");
        var store = new LibraryStore(storagePath);
        MovedGames.Mend(store, AppFolders.Root, AppFolders.OldRoot, (library, platform) => EmulatorLauncher.ResolveExecutable(PlatformCatalog.Get(platform), library.GetEmulator(platform), AppContext.BaseDirectory));
        var window = new MainWindow(store, coversPath);
        window.StartLinks(key, game);
        MainWindow = window;
        MainWindow.Show();
        if (place == AppPlace.Kind.Locked) TellLocked(window);
    }

    // Game: the one it has to open, if any.
    private static bool ShowOpenWindow(string key, Guid? game)
    {
        using var mine = System.Diagnostics.Process.GetCurrentProcess();
        foreach (var other in System.Diagnostics.Process.GetProcessesByName(mine.ProcessName))
        {
            using (other)
            {
                if (other.Id == mine.Id) continue;
                // Another copy of the app can be open with its own library.
                if (Shortcuts.Window(other.Id, key) is var window && window == 0) continue;
                // Beside the clock while a game is open.
                if (Shortcuts.BringBack(window, other.Id))
                {
                    if (game is { } asked) Shortcuts.Ask(window, asked);
                    return true;
                }
                if (IsIconic(window)) ShowWindow(window, 9); // SW_RESTORE
                // Or the one it has over it, waiting for an answer.
                var shown = SetForegroundWindow(GetLastActivePopup(window));
                if (game is { } wanted) Shortcuts.Ask(window, wanted);
                return shown || game is not null;
            }
        }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetLastActivePopup(IntPtr window);

    // Once for each folder: it can be used there, but not everything.
    private static void TellLocked(Window window)
    {
        var mark = Path.Combine(AppFolders.Root, "Carpeta protegida avisada.txt");
        try
        {
            if (File.Exists(mark) && File.ReadAllText(mark) == AppContext.BaseDirectory) return;
            Directory.CreateDirectory(AppFolders.Root);
            File.WriteAllText(mark, AppContext.BaseDirectory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Dialog.Tell(window, "Launcher DIY", "Mueve Launcher DIY a otra carpeta", "Está en una carpeta protegida, como Archivos de programa, y Windows no le deja escribir en ella: no podrá actualizarse ni instalar emuladores. Ciérralo y mueve su carpeta entera a otro sitio, por ejemplo a Documentos. Tus juegos y partidas no se pierden.");
    }

    // An update adds files but takes none away: the guide with the old name would stay beside the new one.
    private static void ForgetOldGuide()
    {
        try
        {
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "LEEME - Launcher DIY.txt"))) File.Delete(Path.Combine(AppContext.BaseDirectory, "LEEME - Emulador DIY.txt"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (ownsLibrary)
            libraryMutex?.ReleaseMutex();
        libraryMutex?.Dispose();
        base.OnExit(e);
        if (OpenAgain && Environment.ProcessPath is { } program)
            using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false })) { }
    }

    // Scrolls the innermost pixel-scrolling view under the pointer in proportion to the wheel or touchpad
    // movement (a wheel notch is about 30 px); lists that scroll by items keep WPF's own behaviour.
    private static void GentleWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled) return;
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = Parent(node))
        {
            if (node is not ScrollViewer viewer || viewer.CanContentScroll || viewer.ScrollableHeight <= 0) continue;
            // The many small events of a touchpad are already soft.
            if (!Motion.Scroll(viewer, -e.Delta * 0.25, soft: Math.Abs(e.Delta) >= 60)) continue;
            e.Handled = true;
            return;
        }
    }

    private static DependencyObject? Parent(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);
}
