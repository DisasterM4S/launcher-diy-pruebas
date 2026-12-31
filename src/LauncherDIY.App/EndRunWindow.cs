using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// How a run ended, to put it in the hall.
internal sealed class EndRunWindow : Window
{
    private readonly RadioButton[] ends;
    private readonly TextBox killer;

    public EndRunWindow(string name, RunHall.Entry? known, bool won, string? lastPlace)
    {
        Title = "Llevar al salón";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (470, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        var text = (Brush)FindResource("TextBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var all = new StackPanel { Margin = new Thickness(23) };
        all.Children.Add(new TextBlock { Text = $"¿Cómo acabó «{name}»?", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = text, TextWrapping = TextWrapping.Wrap });
        ends = new[] { "Terminada: he ganado la Liga", "Perdida: me han eliminado", "Abandonada: la dejo aquí" }
            .Select(label => new RadioButton { Content = label, Foreground = text, FontSize = 14, Margin = new Thickness(2, 10, 0, 0), GroupName = "Final" }).ToArray();
        ends[(int)(known?.Final ?? (won ? RunEnd.Terminada : RunEnd.Perdida))].IsChecked = true;
        foreach (var end in ends) all.Children.Add(end);
        var ask = new TextBlock { Text = "¿Quién te eliminó? (opcional)", Foreground = text, Margin = new Thickness(0, 16, 0, 5) };
        killer = new TextBox { Text = known?.Verdugo ?? "", Padding = new Thickness(9, 7, 9, 7), MaxLength = 80, Background = (Brush)FindResource("SurfaceBrush"), Foreground = text,
            BorderBrush = (Brush)FindResource("LineBrush"), CaretBrush = text };
        AutomationProperties.SetName(killer, "Quién te eliminó");
        var note = new TextBlock { Text = lastPlace is null ? "Por ejemplo: el Garchomp de Cintia." : $"Tu último caído fue en {lastPlace}.", Foreground = muted, FontSize = 12, Margin = new Thickness(0, 5, 0, 0) };
        var lost = new StackPanel();
        foreach (var part in new UIElement[] { ask, killer, note }) lost.Children.Add(part);
        all.Children.Add(lost);
        void Ask() => lost.Visibility = ends[1].IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        foreach (var end in ends) end.Checked += (_, _) => Ask();
        Ask();
        all.Children.Add(new TextBlock { Text = "Se guardan el equipo, las medallas y las horas de tu último guardado. Puedes seguir jugando y cambiarlo después.", Foreground = muted,
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) });
        var save = new Button { Content = "_Llevar al salón", IsDefault = true, Style = (Style)FindResource("PrimaryButton") };
        save.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(new Button { Content = "_Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) });
        buttons.Children.Add(save);
        all.Children.Add(buttons);
        Content = all;
    }

    public RunEnd End => (RunEnd)Array.FindIndex(ends, end => end.IsChecked == true);
    public string? Killer => End == RunEnd.Perdida ? killer.Text : null;
}
