using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using Microsoft.Win32;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The emulator of a console: which one it is, and all the ways of having another.
internal sealed class EngineWindow : Window
{
    private readonly Platform platform;
    private readonly EmulatorStatus now;
    private readonly TextBlock problem = Text("", 13, "WarningBrush", margin: new Thickness(0, 12, 0, 0));

    public EngineWindow(EmulatorStatus now, IReadOnlyList<EmulatorChoice> others)
    {
        (platform, this.now) = (now.Platform, now);
        Title = "Configurar emulador";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (520, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        problem.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Assertive);

        var all = new StackPanel { Margin = new Thickness(23, 20, 23, 20) };
        var title = Text($"Emulador de {platform.Name}", 22, "TextBrush", FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        all.Children.Add(title);
        all.Children.Add(Current());
        all.Children.Add(Text(platform.SetupGuide, 13, "MutedBrush", margin: new Thickness(2, 12, 2, 0)));

        var options = new WrapPanel { Margin = new Thickness(0, 14, -8, 0) };
        void Option(string words, string tip, Action go, bool main = false)
        {
            var button = new Button { Content = words, ToolTip = tip, Margin = new Thickness(0, 0, 8, 8) };
            if (main) button.Style = (Style)FindResource("PrimaryButton");
            button.Click += (_, _) => go();
            options.Children.Add(button);
        }
        if (now.Ready && VisualRuntime.Missing(now.Executable!).Count > 0)
        {
            Warn($"{now.Name} necesita {VisualRuntime.Name}, y este PC no lo tiene o le falta una parte. Descárgalo e instálalo.");
            Option("_Descargar Visual C++", "Descarga el instalador oficial de Microsoft.", () => Open(new ProcessStartInfo(VisualRuntime.Download.AbsoluteUri) { UseShellExecute = true }, $"No se pudo abrir el navegador. Descárgalo de {VisualRuntime.Download}"), main: true);
        }
        var installs = !now.Ready && EmulatorUpdateCatalog.Resolve(platform, null).Sources is [{ } source] && EmulatorUpdates.CanInstall(source);
        if (installs) Option($"_Instalar {platform.Engine}", $"Descarga la versión oficial de {platform.Engine} y la deja lista.", OpenUpdates, main: true);
        Option("_Buscar en este PC", "Encuentra los emuladores que ya tienes y los configura.", () => Leave(search: true), main: !now.Ready && !installs);
        Option(now.Ready ? "_Elegir otro…" : "_Elegir su programa…", "Elige el archivo .exe del emulador.", Choose);
        if (now.Ready) Option("_Actualizar…", "Mira si hay una versión más nueva.", OpenUpdates);
        if (!installs) Option("Página _oficial", platform.ProjectSite.Host, () => Open(new ProcessStartInfo(platform.ProjectSite.AbsoluteUri) { UseShellExecute = true }, $"No se pudo abrir el navegador. La página es {platform.ProjectSite.Host}"));
        all.Children.Add(options);

        // Those of the other consoles that also open this one.
        foreach (var other in others.Where(other => EmulatorFinder.Suits(other.Executable, platform.Id) && !other.Executable.Equals(now.Executable, StringComparison.OrdinalIgnoreCase)))
        {
            var button = new Button { Content = new TextBlock { Text = $"Usar el mismo que en {other.Consoles}: {EmulatorFinder.NameOf(other.Executable) ?? Path.GetFileName(other.Executable)}", TextWrapping = TextWrapping.Wrap },
                ToolTip = other.Executable, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            AutomationProperties.SetName(button, $"Usar el emulador de {other.Consoles}");
            button.Click += (_, _) => Take(other.Executable);
            all.Children.Add(button);
        }
        all.Children.Add(problem);
        var close = new Button { Content = "_Cerrar", IsCancel = true, MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        all.Children.Add(close);
        Content = all;
        Loaded += (_, _) => ((Button)options.Children[0]).Focus();
    }

    public string? Executable { get; private set; }
    public bool EmulatorUpdated { get; private set; }
    public bool SearchRequested { get; private set; }

    private Border Current()
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text(now.Ready ? now.FullName : now.Words, 15.5, now.Ready ? "TextBrush" : "WarningBrush", FontWeights.SemiBold));
        words.Children.Add(now.Executable is { } path ? Line(now.Ready ? Path.GetDirectoryName(path)! : path, 12.5, "MutedBrush") : Text($"Para esta consola va bien {platform.Engine}.", 12.5, "MutedBrush"));
        var line = new DockPanel();
        if (now.Ready)
        {
            var open = new Button { Content = "A_brir", ToolTip = "Abre el emulador sin ningún juego, para configurar los mandos y lo demás.", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(open, $"Abrir {now.Name}");
            open.Click += (_, _) => Open(new ProcessStartInfo(now.Executable!) { WorkingDirectory = Path.GetDirectoryName(now.Executable!)!, UseShellExecute = false }, $"No se pudo abrir {now.Name}.");
            DockPanel.SetDock(open, Dock.Right);
            line.Children.Add(open);
        }
        line.Children.Add(words);
        var card = Panel(line);
        card.Margin = new Thickness(0, 14, 0, 0);
        return card;
    }

    private void Leave(bool search)
    {
        SearchRequested = search;
        DialogResult = false;
    }

    private void OpenUpdates()
    {
        var updates = new EngineUpdateWindow(platform, now.Ready ? now.Executable : null) { Owner = this };
        if (updates.ShowDialog() != true || updates.UpdatedExecutable is not { } updated) return;
        EmulatorUpdated = now.Ready;
        Take(updated);
    }

    private void Choose()
    {
        var picker = new OpenFileDialog { Title = $"Emulador para {platform.Name}", Filter = "Programas (*.exe)|*.exe", CheckFileExists = true, AddExtension = false };
        if (picker.ShowDialog(this) != true) return;
        if (EmulatorFinder.Suits(picker.FileName, platform.Id))
        {
            Take(picker.FileName);
            return;
        }
        var consoles = EmulatorFinder.PlatformsOf(picker.FileName).Select(id => PlatformCatalog.Get(id).Name);
        Warn($"{EmulatorFinder.NameOf(picker.FileName)} no abre juegos de {platform.Name}: es para {string.Join(" y ", consoles)}. Aquí hace falta {platform.Engine}.");
    }

    private void Take(string executable)
    {
        Executable = executable;
        DialogResult = true;
    }

    private void Open(ProcessStartInfo start, string error)
    {
        try
        {
            using var _ = Process.Start(start);
        }
        catch (Exception failed) when (failed is Win32Exception or IOException or InvalidOperationException)
        {
            Warn(error);
        }
    }

    private void Warn(string words)
    {
        problem.Text = words;
        problem.Visibility = Visibility.Visible;
    }
}
