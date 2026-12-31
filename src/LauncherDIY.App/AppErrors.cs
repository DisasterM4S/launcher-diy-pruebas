using System.IO;
using System.Text;
using System.Windows;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What nobody expected: it is written down, and the app goes on when it can instead of closing without a word.
internal static class AppErrors
{
    private const int Kept = 10;
    private static readonly Queue<DateTime> recent = new();
    private static bool showing;

    public static void Watch(Application app)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            var log = Write(e.Exception);
            // Over and over again is not going on: then it closes, with the reason written.
            while (recent.Count > 0 && recent.Peek() < DateTime.Now.AddSeconds(-20)) recent.Dequeue();
            recent.Enqueue(DateTime.Now);
            if (recent.Count > 3 || app.MainWindow is not { IsLoaded: true } window) return;
            e.Handled = true;
            if (showing) return;
            showing = true;
            try
            {
                if (Dialog.Yes(window, "Launcher DIY", "Algo ha fallado", "La app sigue abierta y tus partidas no se han tocado. Si se repite, ciérrala y vuelve a abrirla." +
                    (log is null ? "" : $"\n\nEl detalle está en:\n{log}"), log is null ? "_Entendido" : "_Abrir carpeta", "_Cerrar aviso") && log is not null) Folders.Show(log);
            }
            finally
            {
                showing = false;
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception);
    }

    private static string? Write(Exception? error)
    {
        try
        {
            var folder = Path.Combine(AppFolders.Root, "Registros");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"app-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            File.AppendAllText(path, $"Launcher DIY {AppUpdates.Current.ToString(3)}\nFecha: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\nWindows: {Environment.OSVersion.VersionString}\n\n{error}\n\n", Encoding.UTF8);
            foreach (var old in Directory.GetFiles(folder, "app-*.log").OrderDescending(StringComparer.Ordinal).Skip(Kept)) File.Delete(old);
            return path;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
