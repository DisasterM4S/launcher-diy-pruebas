using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// Makes a copy of everything of the player in one file, and puts one back.
internal sealed class SafetyWindow : Window
{
    private const string Before = "Antes de restaurar ";
    private readonly string dataRoot;
    private readonly LibraryState state;
    private readonly Func<string, string?> emulatorOf;
    private readonly Action<LibraryState> save;
    private readonly TextBlock status;
    private readonly ProgressBar bar = new() { Height = 6, Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button[] buttons;
    private readonly CheckBox weekly = new() { VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock weeklyText;
    private readonly Button weeklyFolder = new() { Content = "Cambiar _carpeta…", Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private bool busy;

    public SafetyWindow(string dataRoot, LibraryState state, Func<string, string?> emulatorOf, Action<LibraryState> save)
    {
        (this.dataRoot, this.state, this.emulatorOf, this.save) = (dataRoot, state, emulatorOf, save);
        Title = "Copia de seguridad";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (560, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        TextBlock Words(string text, string brush = "MutedBrush", double size = 14) => new() { Text = text, FontSize = size, Foreground = (Brush)FindResource(brush), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
        var all = new StackPanel { Margin = new Thickness(23, 18, 23, 22) };
        var title = Words("Todo lo tuyo, en un archivo", "TextBrush", 21);
        title.FontWeight = FontWeights.SemiBold;
        all.Children.Add(title);
        all.Children.Add(Words("Guarda la biblioteca, las partidas y sus copias, los diarios, el salón, el tiempo jugado y las carátulas. Sirve para cambiar de PC o para tenerlo en la nube.", "TextBrush"));
        all.Children.Add(Words("No incluye los juegos, ni las partidas de Wii, Wii U y Switch, que guarda cada emulador en su carpeta."));
        var make = new Button { Content = "_Hacer una copia…", Style = (Style)FindResource("PrimaryButton"), IsDefault = true };
        make.Click += async (_, _) => await Make();
        var restore = new Button { Content = "_Restaurar una copia…", Margin = new Thickness(8, 0, 0, 0) };
        restore.Click += async (_, _) => await Restore();
        var close = new Button { Content = "_Cerrar", IsCancel = true };
        buttons = [make, restore, close, weeklyFolder];
        // The weekly one: on or off, and where.
        weekly.Content = Words("Hacer una copia sola cada semana", "TextBrush");
        ((TextBlock)weekly.Content).Margin = new Thickness(4, 0, 0, 1);
        ((TextBlock)weekly.Content).FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetName(weekly, "Hacer una copia sola cada semana");
        weekly.Click += (_, _) => TurnWeekly();
        weeklyFolder.Click += (_, _) => ChooseFolder();
        weeklyText = Words("", size: 12.5);
        DockPanel.SetDock(weeklyFolder, Dock.Right);
        var weeklyPanel = Pieces.Panel(new DockPanel { Children = { weeklyFolder, new StackPanel { Children = { weekly, weeklyText } } } });
        weeklyPanel.Margin = new Thickness(0, 16, 0, 0);
        all.Children.Add(weeklyPanel);
        ShowWeekly();
        var row = new DockPanel { Margin = new Thickness(0, 20, 0, 0), LastChildFill = false };
        DockPanel.SetDock(close, Dock.Right);
        foreach (var button in new[] { close, make, restore }) row.Children.Add(button);
        status = Words("");
        status.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(bar, "Progreso");
        foreach (var part in new UIElement[] { bar, status, row }) all.Children.Add(part);
        Content = all;
        // Halfway through a restoration the library would be mixed.
        Closing += (_, e) => e.Cancel = busy;
    }

    private void TurnWeekly()
    {
        var settings = AutoCopy.Load(dataRoot);
        if (weekly.IsChecked == true && !Directory.Exists(settings.Carpeta))
        {
            ChooseFolder();
            return;
        }
        Keep(settings with { Activa = weekly.IsChecked == true });
    }

    private void ChooseFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Carpeta para las copias semanales" };
        if (dialog.ShowDialog(this) != true) { }
        else if (!AutoCopy.Allowed(dataRoot, dialog.FolderName)) Say("Esa carpeta es la de los datos de la app. Elige otra, mejor de la nube o de otro disco.", "WarningBrush");
        else
        {
            var settings = AutoCopy.Load(dataRoot);
            // In a new folder there is no copy yet.
            Keep(new(true, dialog.FolderName, dialog.FolderName.Equals(settings.Carpeta, StringComparison.OrdinalIgnoreCase) ? settings.Ultima : null));
            return;
        }
        ShowWeekly();
    }

    private void Keep(AutoCopy.Settings settings)
    {
        try
        {
            AutoCopy.Save(dataRoot, settings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Say($"No se ha podido guardar el ajuste. {error.Message}", "WarningBrush");
        }
        ShowWeekly();
    }

    private void ShowWeekly()
    {
        var settings = AutoCopy.Load(dataRoot);
        weekly.IsChecked = settings.Activa;
        weeklyFolder.Visibility = settings.Activa ? Visibility.Visible : Visibility.Collapsed;
        weeklyText.Text = !settings.Activa ? "Tú eliges la carpeta. Mejor una de la nube o de otro disco, por si falla este PC."
            : (Directory.Exists(settings.Carpeta) ? $"En {settings.Carpeta}." : $"No encuentro {settings.Carpeta}: conecta ese disco o cambia la carpeta.") +
              (settings.Ultima is { } last ? $" Última: {last.ToString("d 'de' MMMM, HH:mm", Pieces.Spanish)}." : " La primera se hace al cerrar esta ventana.") + $" Se guardan las {AutoCopy.Kept} últimas.";
    }

    // The app has to open again to read what has been put back.
    public bool Done { get; private set; }

    private async Task Make()
    {
        if (EmulatorOpen()) return;
        var dialog = new SaveFileDialog { Title = "Guardar la copia de seguridad", Filter = "Copia de seguridad|*.zip", DefaultExt = ".zip", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            FileName = $"Launcher DIY - copia {DateTime.Now:yyyy-MM-dd}.zip" };
        if (dialog.ShowDialog(this) != true) return;
        await Work("Copiando…", async () =>
        {
            await Create(dialog.FileName);
            Say($"Copia hecha: {dialog.FileName} ({new FileInfo(dialog.FileName).Length / 1_000_000.0:0.#} MB). Guárdala fuera de este PC.", "TextBrush");
        });
    }

    private Task Create(string target)
    {
        var progress = new Progress<double>(part => bar.Value = part);
        return Task.Run(() => SafetyCopy.Create(target, dataRoot, state, emulatorOf, AppUpdates.Current.ToString(3), progress));
    }

    private async Task Restore()
    {
        if (EmulatorOpen()) return;
        var dialog = new OpenFileDialog { Title = "Elegir la copia de seguridad", Filter = "Copia de seguridad|*.zip", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        await Work("Leyendo la copia…", async () =>
        {
            var copy = await Task.Run(() => SafetyCopy.Read(dialog.FileName));
            var places = await Task.Run(() => SafetyCopy.Find(copy, state.Games.Select(game => Path.GetDirectoryName(game.FilePath)!).Distinct(StringComparer.OrdinalIgnoreCase)));
            int lost = copy.Juegos.Count - places.Count;
            if (lost > 0 && Dialog.Yes(this, "Restaurar una copia", $"No encuentro {(lost == 1 ? "1 juego" : $"{lost} juegos")} de los {copy.Juegos.Count} de la copia",
                "¿Quieres elegir la carpeta donde los tienes ahora? Si no, los localizas después desde la biblioteca y sus partidas te esperan.", "_Elegir carpeta", "_Más tarde"))
            {
                var folder = new OpenFolderDialog { Title = "Carpeta con tus juegos" };
                if (folder.ShowDialog(this) == true) places = await Task.Run(() => SafetyCopy.Find(copy, [folder.FolderName]).Concat(places).DistinctBy(game => game.Key).ToDictionary());
            }
            if (!Dialog.Yes(this, "Restaurar una copia", $"¿Restaurar la copia del {copy.Fecha:d 'de' MMMM 'de' yyyy, HH:mm}?",
                $"Tiene {copy.Juegos.Count} juegos ({places.Count} encontrados aquí). Sus partidas volverán a ese momento, y lo que solo tengas en este PC se queda.\n\nAntes se guarda una copia de cómo está todo ahora.", "_Restaurar", careful: true))
            {
                Say("No se ha cambiado nada.");
                return;
            }
            var safe = Path.Combine(dataRoot, SafetyCopy.Folder, $"{Before}{DateTime.Now:yyyy-MM-dd HH.mm.ss}.zip");
            Say("Guardando antes cómo está todo ahora…");
            await Create(safe);
            Prune();
            Say("Restaurando…");
            try
            {
                var restored = await Task.Run(() => SafetyCopy.Restore(dialog.FileName, dataRoot, state, places, emulatorOf, save));
                Done = true;
                Dialog.Tell(this, "Restaurar una copia", "Copia restaurada", "La app se cierra y se vuelve a abrir." + (restored.Missing.Count == 0 ? ""
                    : $"\n\nFaltan por localizar: {string.Join(", ", restored.Missing.Take(8))}{(restored.Missing.Count > 8 ? "…" : "")}. Usa «Localizar archivo» en cada uno y recuperará su partida."));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                throw new IOException($"{error.Message} Lo que tenías antes está en {safe}", error);
            }
        });
        if (Done) Close();
    }

    // The last three are enough.
    private void Prune()
    {
        foreach (var old in Directory.GetFiles(Path.Combine(dataRoot, SafetyCopy.Folder), Before + "*.zip").OrderDescending().Skip(3)) File.Delete(old);
    }

    private bool EmulatorOpen()
    {
        if (PlatformCatalog.All.FirstOrDefault(PokemonSaves.EmulatorOpen) is not { } open) return false;
        Say($"Cierra antes {open.Engine}: podría estar guardando la partida.", "WarningBrush");
        return true;
    }

    private async Task Work(string text, Func<Task> work)
    {
        busy = true;
        foreach (var button in buttons) button.IsEnabled = false;
        bar.Value = 0;
        bar.Maximum = 1;
        bar.Visibility = Visibility.Visible;
        Say(text);
        try
        {
            await work();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Say($"No se ha podido terminar. {error.Message}", "WarningBrush");
        }
        finally
        {
            busy = false;
            bar.Visibility = Visibility.Collapsed;
            foreach (var button in buttons) button.IsEnabled = true;
        }
    }

    private void Say(string text, string brush = "MutedBrush")
    {
        status.Text = text;
        status.Foreground = (Brush)FindResource(brush);
        status.Visibility = Visibility.Visible;
    }
}
