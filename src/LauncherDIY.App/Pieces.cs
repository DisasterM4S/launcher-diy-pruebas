using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Parts shared by the pages made in code: home, hall and statistics.
internal static class Pieces
{
    public static readonly CultureInfo Spanish = new("es-ES");

    public static SolidColorBrush Glass(byte alpha) => new(Color.FromArgb(alpha, 255, 255, 255));

    public static TextBlock Text(string words, double size, string brush, FontWeight? weight = null, Thickness margin = default, TextAlignment align = TextAlignment.Left) =>
        new() { Text = words, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = (Brush)Application.Current.FindResource(brush), Margin = margin, TextWrapping = TextWrapping.Wrap, TextAlignment = align };

    // In one line, cut with dots, and whole under the pointer.
    public static TextBlock Line(string words, double size, string brush, FontWeight? weight = null)
    {
        var line = Text(words, size, brush, weight);
        (line.TextWrapping, line.TextTrimming, line.ToolTip) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, words);
        return line;
    }

    public static TextBlock Heading(string words, double size = 17)
    {
        var heading = Text(words, size, "TextBrush", FontWeights.SemiBold, new Thickness(4, 10, 0, 5));
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return heading;
    }

    public static Border Panel(UIElement child) => new() { Child = child, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(4),
        Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = (Brush)Application.Current.FindResource("LineBrush"), BorderThickness = new Thickness(1) };

    // One of several to choose from. The words have their own colour: that of the button does not reach them.
    public static Button Chip(string words, bool on, Action press)
    {
        var chip = new Button { Content = Text(words, 13, "TextBrush", FontWeights.SemiBold), Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6) };
        AutomationProperties.SetName(chip, words);
        Light(chip, on);
        chip.Click += (_, _) => press();
        return chip;
    }

    public static void Light(Button chip, bool on)
    {
        if (on && chip.IsLoaded && AutomationProperties.GetItemStatus(chip).Length == 0) Motion.Pop(chip, .9);
        chip.SetResourceReference(Control.BackgroundProperty, on ? "MintBrush" : "SurfaceBrush");
        ((TextBlock)chip.Content).SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextBrush");
        AutomationProperties.SetItemStatus(chip, on ? "Elegido" : "");
    }

    public static Border Empty(string words) => Panel(Text(words, 13.5, "MutedBrush"));

    // A whole page: its header with «Volver» and what goes beside the title, and the body that scrolls under it.
    public static (DockPanel Page, Button Back) Page(string words, Color tone, UIElement body, params UIElement[] actions)
    {
        var back = new Button { Content = "←  _Volver", IsCancel = true, Background = Glass(0x33), BorderThickness = new Thickness(0), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 18, 0) };
        var title = Text(words, 22, "TextBrush", FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        title.VerticalAlignment = VerticalAlignment.Center;
        var line = new DockPanel();
        line.Children.Add(back);
        foreach (var action in actions)
        {
            DockPanel.SetDock(action, Dock.Right);
            line.Children.Add(action);
        }
        line.Children.Add(title);
        var header = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 12), Child = line,
            Background = new LinearGradientBrush(tone, Theme.Shade(Color.FromRgb(0x2A, 0x28, 0x3C)), 0) };
        var page = new DockPanel { Margin = new Thickness(20, 18, 14, 10) };
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        if (body is System.Windows.Controls.Panel parts) Motion.Unfold(parts);
        page.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        return (page, back);
    }

    public sealed record Bar(string Label, double Value, string Shown, string Tip);

    public static Grid Bars(IReadOnlyList<Bar> values, double height, Brush? fill = null)
    {
        var most = Math.Max(1, values.Max(value => value.Value));
        var bars = new Grid { Height = height, Margin = new Thickness(0, 10, 0, 0) };
        for (var i = 0; i < values.Count; i++)
        {
            var (label, value, shown, tip) = values[i];
            bars.ColumnDefinitions.Add(new ColumnDefinition());
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, ToolTip = tip };
            AutomationProperties.SetName(column, tip);
            column.Children.Add(Text(value > 0 ? shown : "", 11, "TextBrush", align: TextAlignment.Center));
            var bar = new Border { Height = Math.Max(3, (height - 54) * value / most), CornerRadius = new CornerRadius(5, 5, 2, 2), MaxWidth = 45, Margin = new Thickness(5, 3, 5, 5),
                Background = value > 0 ? fill ?? (Brush)Application.Current.FindResource("MintBrush") : Glass(0x22) };
            if (value > 0) Motion.Grow(bar,i);
            column.Children.Add(bar);
            column.Children.Add(Text(label, 12, "MutedBrush", align: TextAlignment.Center));
            Grid.SetColumn(column, i);
            bars.Children.Add(column);
        }
        return bars;
    }

    // The time of the last seven days: the total, against the seven before, and a bar for each day.
    public static StackPanel Week(IReadOnlyList<PlayTime.Session> sessions, double height)
    {
        var now = DateTime.Now;
        var week = PlayTime.Week(sessions, now);
        var before = PlayTime.Week(sessions, now.AddDays(-7)).Sum(day => day.Seconds);
        var total = week.Sum(day => day.Seconds);
        var all = new StackPanel();
        var sum = Text("", 24, "TextBrush", FontWeights.SemiBold);
        Motion.Count(sum, total, seconds => total > 0 ? AzaharRun.Duration((long)seconds) : "Sin jugar");
        all.Children.Add(sum);
        all.Children.Add(Text("en los últimos siete días" + (before <= 0 ? "" : total >= before ? $", {AzaharRun.Duration(total - before)} más que en los siete anteriores" : $", {AzaharRun.Duration(before - total)} menos que en los siete anteriores"), 12.5, "MutedBrush"));
        all.Children.Add(Bars(week.Select((day, i) => new Bar(i == 6 ? "hoy" : day.Day.ToString("ddd", Spanish), day.Seconds, day.Seconds >= 3600 ? $"{(int)day.Seconds / 3600}h{(int)day.Seconds / 60 % 60:00}" : $"{(int)day.Seconds / 60}m",
            $"{day.Day.ToString("dddd d 'de' MMMM", Spanish)}: {AzaharRun.Duration(day.Seconds)}")).ToList(), height));
        return all;
    }

    // A game with its cover, that does something when it is pressed.
    public static Button Cover(GameRow row, DataTemplate cover, Action<GameRow> press)
    {
        var name = Line(row.Name, 12.5, "TextBrush", FontWeights.SemiBold);
        name.Margin = new Thickness(1, 6, 1, 0);
        var card = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(6), HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top, Content = new StackPanel { Children = { new ContentControl { Content = row, ContentTemplate = cover, Focusable = false }, name } } };
        AutomationProperties.SetName(card, row.Name);
        card.Click += (_, _) => press(row);
        // The template of the buttons centres what they hold: the cover needs the whole width.
        card.SizeChanged += (_, e) => ((FrameworkElement)card.Content).Width = Math.Max(0, e.NewSize.Width - 14);
        return card;
    }

    // A thin bar that fills a part of its rail.
    public static Grid Track(double part, double whole)
    {
        var track = new Grid { Height = 5 };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, whole - part), GridUnitType.Star) });
        var rail = new Border { CornerRadius = new CornerRadius(2.5), Background = Glass(0x1C) };
        Grid.SetColumnSpan(rail, 2);
        track.Children.Add(rail);
        var fill = new Border { CornerRadius = new CornerRadius(2.5), Background = (Brush)Application.Current.FindResource("MintBrush") };
        if (part > 0) Motion.Grow(fill,0,true);
        track.Children.Add(fill);
        return track;
    }
}
