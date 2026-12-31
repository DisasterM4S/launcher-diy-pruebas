using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Finds the emulators of this computer and sets them up for their consoles.
internal sealed class FinderWindow : Window
{
    private sealed record Option(string Executable, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private readonly Func<string, string?> emulatorOf;
    private readonly CancellationTokenSource closing = new();
    private readonly StackPanel list = new();
    private readonly TextBlock intro;
    private readonly ProgressBar bar = new() { Height = 6, IsIndeterminate = true, Margin = new Thickness(0, 14, 0, 4) };
    private readonly Button apply;
    private readonly List<(IReadOnlyList<Platform> Platforms, CheckBox Use, ComboBox Choice)> rows = [];

    public FinderWindow(Func<string, string?> emulatorOf)
    {
        this.emulatorOf = emulatorOf;
        Title = "Buscar emuladores";
        (Width, SizeToContent, MaxHeight, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (640, SizeToContent.Height, 640, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        intro = Words("Buscando en tus accesos directos y carpetas…", "MutedBrush");
        AutomationProperties.SetLiveSetting(intro, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(bar, "Buscando");
        apply = new Button { Content = "_Usar los marcados", IsDefault = true, IsEnabled = false, Style = (Style)FindResource("PrimaryButton") };
        apply.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(new Button { Content = "_Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) });
        buttons.Children.Add(apply);
        var page = new DockPanel { Margin = new Thickness(23, 18, 23, 20) };
        var title = Words("Emuladores de este PC", "TextBrush", 21, FontWeights.SemiBold);
        foreach (var top in new UIElement[] { title, intro, bar })
        {
            DockPanel.SetDock(top, Dock.Top);
            page.Children.Add(top);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        page.Children.Add(buttons);
        page.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) });
        Content = page;
        Loaded += async (_, _) => await Search();
        Closed += (_, _) => closing.Cancel();
    }

    public IReadOnlyList<(string PlatformId, string Executable)> Chosen => rows.Where(row => row.Use.IsChecked == true && row.Choice.SelectedItem is Option)
        .SelectMany(row => row.Platforms.Select(platform => (platform.Id, ((Option)row.Choice.SelectedItem).Executable))).ToList();

    private async Task Search()
    {
        IReadOnlyList<EmulatorFinder.Group> groups;
        try
        {
            groups = await Task.Run(() => EmulatorFinder.Search(EmulatorFinder.UsualRoots(AppContext.BaseDirectory), Limit, closing.Token));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        bar.Visibility = Visibility.Collapsed;
        foreach (var group in groups) list.Children.Add(Row(group));
        int found = groups.Count(group => group.Choices.Count > 0);
        intro.Text = found == 0 ? "No he encontrado ninguno. Descárgalo de su página o elige su ejecutable en «Configurar emulador»."
            : "Los que te faltan por configurar están marcados. Los que ya usas no cambian si no los marcas.";
        Mark();
    }

    private Border Row(EmulatorFinder.Group group)
    {
        var used = group.Platforms.Select(platform => (platform.Id, Path: emulatorOf(platform.Id))).Where(one => File.Exists(one.Path) && EmulatorFinder.Suits(one.Path, one.Id)).Select(one => one.Path!).ToList();
        var ready = used.Count == group.Platforms.Count;
        var options = group.Choices.Select(choice => new Option(choice.Executable, $"{choice.Name} {choice.VersionText} · {choice.Executable}".Replace("  ", " "))).ToList();
        foreach (var path in used.Distinct(StringComparer.OrdinalIgnoreCase))
            if (options.All(option => !option.Executable.Equals(path, StringComparison.OrdinalIgnoreCase))) options.Insert(0, new(path, $"El que usas · {path}"));

        var name = string.Join(", ", group.Platforms.Select(platform => platform.Name));
        var use = new CheckBox { IsChecked = !ready && options.Count > 0, IsEnabled = options.Count > 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        AutomationProperties.SetName(use, $"Usar {group.Engine} para {name}");
        use.Click += (_, _) => Mark();
        var words = new StackPanel { Children = { Words(name, "TextBrush", 14.5, FontWeights.SemiBold, 0) } };
        var state = Words(ready ? "Ya configurado" : options.Count > 0 ? "Encontrado" : $"{group.Engine}: no encontrado", ready || options.Count == 0 ? "MutedBrush" : "TextBrush", 12.5, null, 1);
        words.Children.Add(state);
        var choice = new ComboBox { ItemsSource = options, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(choice, $"Emulador para {name}");
        choice.SelectedItem = options.FirstOrDefault(option => used.Contains(option.Executable, StringComparer.OrdinalIgnoreCase)) ?? options.FirstOrDefault();
        choice.SelectionChanged += (_, _) =>
        {
            choice.ToolTip = (choice.SelectedItem as Option)?.Executable;
            use.IsChecked = true;
            Mark();
        };
        choice.ToolTip = (choice.SelectedItem as Option)?.Executable;
        if (options.Count > 0) words.Children.Add(choice);
        rows.Add((group.Platforms, use, choice));

        var row = new DockPanel();
        DockPanel.SetDock(use, Dock.Left);
        row.Children.Add(use);
        if (options.Count == 0)
        {
            var site = new Button { Content = "Ver descargas", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(site, $"Ver las descargas de {group.Engine}");
            site.Click += (_, _) =>
            {
                try
                {
                    using var _ = Process.Start(new ProcessStartInfo(group.Platforms[0].ProjectSite.AbsoluteUri) { UseShellExecute = true });
                }
                catch (Win32Exception)
                {
                    intro.Text = $"No se pudo abrir el navegador. La página es {group.Platforms[0].ProjectSite.Host}";
                }
            };
            DockPanel.SetDock(site, Dock.Right);
            row.Children.Add(site);
        }
        row.Children.Add(words);
        return new Border { Child = row, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 6, 7), Background = (Brush)FindResource("SurfaceBrush"),
            BorderBrush = (Brush)FindResource("LineBrush"), BorderThickness = new Thickness(1) };
    }

    private void Mark() => apply.IsEnabled = Chosen.Count > 0;

    private TextBlock Words(string text, string brush, double size = 14, FontWeight? weight = null, double top = 5) => new()
        { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = (Brush)FindResource(brush), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
}
