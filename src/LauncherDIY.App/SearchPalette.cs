using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Finds a game in every console by part of its name. Empty, it offers the favourites and the last ones played.
internal sealed class SearchPalette : Grid
{
    private const int Most = 40;
    private readonly IReadOnlyList<GameRow> games;
    private readonly TextBox box = new() { FontSize = 18, Padding = new Thickness(12, 9, 12, 10), BorderThickness = new Thickness(0) };
    private readonly ListBox found = new() { BorderThickness = new Thickness(0), MaxHeight = 380, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock nothing = new() { Margin = new Thickness(14, 16, 14, 14), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };

    public SearchPalette(IReadOnlyList<GameRow> games)
    {
        this.games = games;
        Background = new SolidColorBrush(Color.FromArgb(0xA8, 0x0C, 0x0E, 0x1C));
        box.Background = Brushes.Transparent;
        box.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        box.SetResourceReference(TextBox.CaretBrushProperty, "TextBrush");
        nothing.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        AutomationProperties.SetName(box, "Buscar un juego en todas las consolas");
        AutomationProperties.SetName(found, "Juegos encontrados");
        found.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "GameRow");
        found.Background = Brushes.Transparent;
        ScrollViewer.SetHorizontalScrollBarVisibility(found, ScrollBarVisibility.Disabled);
        found.ItemTemplate = Row();
        var hint = new TextBlock { Text = "Buscar un juego en todas las consolas…", FontSize = 18, Margin = new Thickness(15, 10, 0, 0), IsHitTestVisible = false, Opacity = 0.7 };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(hint);
        var line = new Border { Child = field, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1) };
        line.SetResourceReference(Border.BackgroundProperty, "SidebarBrush");
        line.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        var all = new StackPanel();
        foreach (var part in new UIElement[] { line, found, nothing }) all.Children.Add(part);
        var panel = new Border { Child = all, CornerRadius = new CornerRadius(14), Padding = new Thickness(12), BorderThickness = new Thickness(1), MaxWidth = 620,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(24, 64, 24, 24) };
        panel.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        panel.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        panel.MouseLeftButtonDown += (_, e) => e.Handled = true;
        Children.Add(panel);

        MouseLeftButtonDown += (_, _) => Closed?.Invoke(null);
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Find();
        };
        PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Escape: Closed?.Invoke(null); break;
                case Key.Enter: Choose(); break;
                case Key.Down or Key.Up when found.Items.Count > 0:
                    found.SelectedIndex = Math.Clamp(found.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, found.Items.Count - 1);
                    found.ScrollIntoView(found.SelectedItem);
                    break;
                default: return;
            }
            e.Handled = true;
        };
        found.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(found, source) is ListBoxItem item)
            {
                found.SelectedItem = item.DataContext;
                Choose();
            }
        };
        Loaded += (_, _) => { box.Focus(); Find(); };
    }

    // With the game chosen, or null.
    public event Action<GameRow?>? Closed;

    public void Type(string text) => box.Text = text;

    private void Choose()
    {
        if (found.SelectedItem is GameRow row) Closed?.Invoke(row);
    }

    private void Find()
    {
        var words = Fold(box.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = words.Length == 0
            ? games.Where(row => row.Favorite || row.Entry.LastPlayed is not null).OrderByDescending(row => row.Favorite).ThenByDescending(row => row.Entry.LastPlayed).Take(8)
            : Matching(words, row => $"{row.Name} {row.View.Name}");
        // The name of the file only as a last resort ("emerald"): its notes, such as "Europe", match almost anything.
        if (words.Length > 0 && !rows.Any()) rows = Matching(words, row => row.FileName);
        found.ItemsSource = rows.Take(Most).ToList();
        found.SelectedIndex = found.Items.Count > 0 ? 0 : -1;
        nothing.Text = words.Length == 0 ? "Escribe parte del nombre de un juego o de una consola." : "Ningún juego de tu biblioteca se llama así.";
        nothing.Visibility = found.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // First those with a word that begins as each one typed.
    private IEnumerable<GameRow> Matching(string[] typed, Func<GameRow, string> read) =>
        games.Select(row => (Row: row, Text: " " + Fold(read(row)))).Where(game => typed.All(game.Text.Contains))
            .OrderByDescending(game => typed.All(word => game.Text.Contains(" " + word, StringComparison.Ordinal)))
            .ThenBy(game => game.Row.Name, StringComparer.CurrentCultureIgnoreCase).Select(game => game.Row);

    internal static string Fold(string text) => string.Concat(text.Normalize(NormalizationForm.FormD)
        .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

    private static DataTemplate Row() => (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <DockPanel MinHeight="38">
                <Path DockPanel.Dock="Left" Data="{Binding ConsoleIcon}" Fill="{Binding Accent}" Width="24" Height="24" Stretch="Uniform" Margin="2,0,12,0" />
                <TextBlock DockPanel.Dock="Right" Text="★" Foreground="#FFD66B" FontSize="16" VerticalAlignment="Center" Margin="8,0,4,0" x:Name="Star"
                           xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Visibility="Collapsed" />
                <StackPanel VerticalAlignment="Center">
                    <TextBlock Text="{Binding Name}" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" />
                    <TextBlock Text="{Binding View.Name}" FontSize="12" Foreground="{DynamicResource MutedBrush}" />
                </StackPanel>
            </DockPanel>
            <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding Favorite}" Value="True"><Setter TargetName="Star" Property="Visibility" Value="Visible" /></DataTrigger>
            </DataTemplate.Triggers>
        </DataTemplate>
        """);
}
