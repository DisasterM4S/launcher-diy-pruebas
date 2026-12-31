using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Chooses the colours of the app. They change at once.
internal sealed class ThemePicker : CardsPanel
{
    private readonly Color? game;
    private readonly List<Theme.Choice> offered;
    private readonly Action<string> choose;

    // Game: the colour of the last game, for its theme. Whoever has it draws it again after each choice.
    // Won: those that came out of the capsules.
    public ThemePicker(Color? game, IReadOnlyList<string> won, Action<string> choose)
    {
        (this.game, this.choose) = (game, choose);
        (MinimumCard, MaximumCard, Margin) = (150, 190, new Thickness(-5, 8, -5, 0));
        offered = [.. Theme.All, .. Theme.Won.Where(theme => won.Contains(theme.Id) || theme.Id == Theme.Chosen)];
        foreach (var theme in offered) Children.Add(Card(theme));
    }

    public void FocusChosen() => Children[offered.FindIndex(theme => theme.Id == Theme.Chosen)].Focus();

    // A small drawing of the app: sidebar, a panel, two cards and the button to play.
    public static Canvas Drawing(Theme.Choice colors)
    {
        Border Block(uint night, double width, double height, double radius) => new() { Width = width, Height = height, CornerRadius = new CornerRadius(radius),
            Background = new SolidColorBrush(Theme.Shade(Color.FromRgb((byte)(night >> 16), (byte)(night >> 8), (byte)night), colors)) };
        void Put(Canvas on, FrameworkElement part, double left, double top) { Canvas.SetLeft(part, left); Canvas.SetTop(part, top); on.Children.Add(part); }
        var drawing = new Canvas { Width = 134, Height = 74, ClipToBounds = true };
        Put(drawing, Block(0x24253F, 134, 74, 7), 0, 0);
        Put(drawing, Block(0x131326, 34, 74, 7), 0, 0);
        for (var row = 0; row < 4; row++) Put(drawing, Block(0x41405C, 20, 5, 2.5), 7, 12 + row * 12);
        Put(drawing, Block(0x3A3A5E, 86, 30, 5), 41, 8);
        Put(drawing, Block(0x202038, 41, 24, 5), 41, 43);
        Put(drawing, Block(0x202038, 41, 24, 5), 86, 43);
        Put(drawing, new Border { Width = 30, Height = 10, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors.Accent)) }, 47, 22);
        return drawing;
    }

    private Button Card(Theme.Choice theme)
    {
        var on = Theme.Chosen == theme.Id;
        var drawing = Drawing(Theme.With(theme, game));
        var words = new StackPanel { Children = { drawing, Text((on ? "✓  " : "") + theme.Name, 14, "TextBrush", FontWeights.SemiBold, new Thickness(1, 8, 0, 0)), Text(theme.Hint, 12, "MutedBrush", margin: new Thickness(1, 1, 0, 0)) } };
        var card = new Button { Content = words, Padding = new Thickness(9, 9, 9, 10), Margin = new Thickness(5), BorderThickness = new Thickness(2), Background = Glass(0x10) };
        card.SetResourceReference(Control.BorderBrushProperty, on ? "MintBrush" : "LineBrush");
        AutomationProperties.SetName(card, theme.Name + (on ? ", elegido" : ""));
        AutomationProperties.SetHelpText(card, theme.Hint);
        card.Click += (_, _) =>
        {
            if (Theme.Chosen == theme.Id) return;
            choose(theme.Id);
        };
        return card;
    }
}
