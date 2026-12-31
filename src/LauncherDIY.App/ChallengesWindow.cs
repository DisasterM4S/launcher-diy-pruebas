using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The rules that the player sets for a run.
internal sealed class ChallengesWindow : Window
{
    private readonly Dictionary<Challenge, CheckBox> boxes = [];
    private readonly ComboBox type;

    public ChallengesWindow(IReadOnlyList<RunChallenges.Chosen> chosen, bool changedTypes, bool liveJournal)
    {
        Title = "Retos de la partida";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (520, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        var text = (Brush)FindResource("TextBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var all = new StackPanel { Margin = new Thickness(23, 20, 23, 20) };
        all.Children.Add(new TextBlock { Text = "¿Con qué reglas juegas?", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = text });
        all.Children.Add(new TextBlock { Text = "La app las comprueba cada vez que guardas dentro del juego. No cambia nada del juego: solo te avisa.", Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 4) });
        type = new ComboBox { ItemsSource = RunChallenges.Types, Width = 130, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        AutomationProperties.SetName(type, "Tipo del reto Monotipo");
        type.SelectedIndex = chosen.FirstOrDefault(rule => rule.Reto == Challenge.Monotipo)?.Tipo ?? 10;
        foreach (var challenge in Enum.GetValues<Challenge>())
        {
            // Only the player knows it, or the app cannot tell in this variant.
            var note = challenge == Challenge.UnaPorZona && liveJournal ? " Ya lo vigila el Nuzlocke asistido."
                : RunChallenges.Checks(challenge, changedTypes) ? ""
                : challenge is Challenge.Monotipo or Challenge.SinRepetirTipo ? " Esta variante cambia los tipos, así que lo llevas tú." : " El guardado no lo dice, así que lo llevas tú.";
            var words = new StackPanel { Margin = new Thickness(6, -2, 0, 0) };
            var title = new TextBlock { Text = challenge == Challenge.Monotipo ? "Monotipo" : RunChallenges.Title(new(challenge)), FontWeight = FontWeights.SemiBold, Foreground = text, VerticalAlignment = VerticalAlignment.Center };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(title);
            words.Children.Add(line);
            words.Children.Add(new TextBlock { Text = RunChallenges.Rule(challenge) + note, FontSize = 12.5, Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) });
            var box = new CheckBox { Content = words, IsChecked = chosen.Any(rule => rule.Reto == challenge), Foreground = text, VerticalContentAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(box, title.Text);
            boxes[challenge] = box;
            var row = new DockPanel { Margin = new Thickness(0, 11, 0, 0) };
            if (challenge == Challenge.Monotipo)
            {
                DockPanel.SetDock(type, Dock.Right);
                row.Children.Add(type);
                type.IsEnabled = box.IsChecked == true;
                box.Click += (_, _) => type.IsEnabled = box.IsChecked == true;
            }
            row.Children.Add(box);
            all.Children.Add(row);
        }
        var save = new Button { Content = "_Guardar", IsDefault = true, Style = (Style)FindResource("PrimaryButton") };
        save.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        buttons.Children.Add(new Button { Content = "_Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) });
        buttons.Children.Add(save);
        all.Children.Add(buttons);
        Content = all;
    }

    public IReadOnlyList<RunChallenges.Chosen> Chosen => boxes.Where(box => box.Value.IsChecked == true)
        .Select(box => new RunChallenges.Chosen(box.Key, box.Key == Challenge.Monotipo ? type.SelectedIndex : -1)).ToList();
}
