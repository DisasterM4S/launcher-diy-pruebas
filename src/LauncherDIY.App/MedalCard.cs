using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// A card of a badge: face down until the player presses it. What is won, above on green; what is lost, below on red; and its stars tell how much is at stake.
internal sealed class MedalCard : Button
{
    private const double Wide = 318, High = 462, Below = 206, BelowTwo = 232;
    private readonly AzaharGymRun.Bargain card;
    private readonly int number;
    private readonly double closer;
    private readonly ScaleTransform turn = new(), size = new();
    private readonly TranslateTransform lift = new();
    private readonly Border halo = new() { CornerRadius = new CornerRadius(23), BorderThickness = new Thickness(4), Margin = new Thickness(-4), Opacity = 0, BorderBrush = new SolidColorBrush(GymLook.Star),
        Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 34, Color = GymLook.Star } };
    private readonly ContentControl side = new() { Focusable = false };

    public bool Seen { get; private set; }

    // Of: how many there are. More than three are small, and the chosen one comes closer to be read, without leaving by the sides.
    public MedalCard(int number, AzaharGymRun.Bargain card, bool seen, int of = 3)
    {
        (this.number, this.card, Seen) = (number, card, seen);
        closer = of > 3 ? 1.5 : 1.02;
        Style = (Style)Application.Current.FindResource("QuietButton");
        (Padding, Margin, VerticalAlignment) = (new Thickness(0), new Thickness(of > 3 ? 5 : 12, 0, of > 3 ? 5 : 12, 0), VerticalAlignment.Center);
        side.RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransformOrigin = new Point(of > 3 ? (number - 1.0) / (of - 1) : 0.5, 0.5);
        side.RenderTransform = turn;
        side.Content = seen ? Face() : Back();
        RenderTransform = new TransformGroup { Children = { size, lift } };
        Content = new Grid { Width = Wide, Height = High, Children = { side, halo } };
        Tell(false);
    }

    private void Tell(bool chosen) => AutomationProperties.SetName(this, !Seen ? $"Carta {number}, boca abajo" :
        $"Carta {number}, {card.Stars} de {AzaharGymRun.MostStars} estrellas. Ganas: {card.Gain.Title}. {card.Gain.Detail} {(card.Bad == GymPrize.Spared ? "Sin nada a cambio." : "A cambio: " + string.Join(" Y además: ", card.Prices.Select(price => $"{price.Loss.Title}. {price.Loss.Detail}")))}" + (chosen ? " Elegida." : ""));

    public void Uncover()
    {
        if (Seen) return;
        Seen = true;
        Tell(false);
        Sounds.Play(card.Stars switch { 5 => Sounds.Kind.Gold, 4 => Sounds.Kind.Epic, _ => Sounds.Kind.Flip });
        if (!Motion.Enabled)
        {
            side.Content = Face();
            return;
        }
        var close = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        close.Completed += (_, _) =>
        {
            side.Content = Face();
            turn.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(230)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 } });
        };
        turn.BeginAnimation(ScaleTransform.ScaleXProperty, close);
    }

    // Another: the player has chosen one, and it is not this.
    public void Mark(bool chosen, bool another)
    {
        halo.Opacity = chosen ? 1 : 0;
        Motion.Fade(this, another ? 0.66 : 1, 200);
        Motion.To(size, ScaleTransform.ScaleXProperty, chosen ? closer : 1, 200);
        Motion.To(size, ScaleTransform.ScaleYProperty, chosen ? closer : 1, 200);
        Motion.To(lift, TranslateTransform.YProperty, chosen ? -4 : 0, 200);
        System.Windows.Controls.Panel.SetZIndex(this, chosen ? 1 : 0);
        Tell(chosen);
    }

    // The same for all of them: it does not say what is on the other side.
    private static Border Back()
    {
        var stripes = new DrawingBrush(new GeometryDrawing(new SolidColorBrush(GymLook.Of("#332F66")), null, new RectangleGeometry(new Rect(0, 0, 14, 28))))
            { TileMode = TileMode.Tile, Viewbox = new Rect(0, 0, 28, 28), ViewboxUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 28, 28), ViewportUnits = BrushMappingMode.Absolute, Transform = new RotateTransform(45) };
        var ball = new Grid { Width = 104, Height = 104, Children = {
            new Ellipse { Fill = new SolidColorBrush(GymLook.Of("#232247")), Stroke = new SolidColorBrush(GymLook.Of("#8F8AD0")), StrokeThickness = 5 },
            new Rectangle { Height = 5, Fill = new SolidColorBrush(GymLook.Of("#8F8AD0")), Margin = new Thickness(3, 0, 3, 0) },
            new Ellipse { Width = 34, Height = 34, Fill = new SolidColorBrush(GymLook.Of("#232247")), Stroke = new SolidColorBrush(GymLook.Of("#8F8AD0")), StrokeThickness = 5 } } };
        return Frame(new LinearGradientBrush(GymLook.Of("#8F8AD0"), GymLook.Of("#2C2A5C"), 55),
            new Border { CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(GymLook.Of("#2B2A55")), Child = new Border { CornerRadius = new CornerRadius(15), Background = stripes, Child = ball } });
    }

    private static Border Frame(Brush metal, UIElement inside) => new() { CornerRadius = new CornerRadius(20), Background = metal, Padding = new Thickness(6), Child = inside };

    private Border Face()
    {
        var metal = GymLook.Metal(card.Stars);
        var stars = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (int index = 0; index < AzaharGymRun.MostStars; index++)
            stars.Children.Add(new Path { Data = Geometry.Parse("M12,1.8 L15.1,8.4 L22.3,9.3 L17,14.3 L18.4,21.4 L12,17.9 L5.6,21.4 L7,14.3 L1.7,9.3 L8.9,8.4 Z"), Stretch = Stretch.Uniform, Width = 18, Height = 18, Margin = new Thickness(2.5, 0, 2.5, 0),
                Fill = index < card.Stars ? new SolidColorBrush(GymLook.Star) : Glass(0x30) });
        var all = new Grid();
        all.RowDefinitions.Add(new RowDefinition());
        all.RowDefinitions.Add(new RowDefinition { Height = new GridLength(card.More is null ? Below : BelowTwo) });
        var won = Half(card.Good, card.Gain, 104, 21, new CornerRadius(15, 15, 0, 0), new Thickness(14, 12, 14, 20), stars, "#3FAE93", "#1D6457", "#164840");
        bool free = card.Bad == GymPrize.Spared;
        var lost = card.More is not null ? Both() : free ? Half(card.Bad, card.Loss, 72, 19, new CornerRadius(0, 0, 15, 15), new Thickness(14, 20, 14, 12), null, "#5B6C99", "#38436A", "#262E4B") : Half(card.Bad, card.Loss, 72, 19, new CornerRadius(0, 0, 15, 15), new Thickness(14, 20, 14, 12), null, "#97374E", "#602538", "#451A2A");
        Grid.SetRow(lost, 1);
        all.Children.Add(won);
        all.Children.Add(lost);
        // On the line between the two.
        all.Children.Add(new Border { Background = metal, CornerRadius = new CornerRadius(15), Padding = new Thickness(16, 4, 16, 6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -15),
            Child = new TextBlock { Text = free ? "Sin castigo" : card.More is null ? "A cambio" : "Dos castigos", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x17, 0x1B, 0x23)) } });
        System.Windows.Controls.Panel.SetZIndex(all.Children[^1], 1);
        return Frame(metal, all);
    }

    // Two punishments, one under the other.
    private Border Both()
    {
        var rows = new StackPanel { Width = 282 };
        foreach (var price in card.Prices)
        {
            var picture = new Viewbox { Width = 62, Height = 52, Margin = new Thickness(0, 0, 10, 0), Child = GymLook.Picture(price.Bad, price.Loss, 60) };
            DockPanel.SetDock(picture, Dock.Left);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(price.Loss.Title, 16.5, "TextBrush", FontWeights.SemiBold), Text(price.Loss.Detail, 13.5, "TextBrush") } };
            words.Children[1].Opacity = 0.88;
            rows.Children.Add(new DockPanel { Margin = new Thickness(0, rows.Children.Count > 0 ? 12 : 0, 0, 0), Children = { picture, words } });
        }
        return new Border { CornerRadius = new CornerRadius(0, 0, 15, 15), Padding = new Thickness(12, 22, 12, 10), Background = GymLook.Glow(new Point(0.5, 0.36), 0.75, 0.8, "#97374E", "#602538", "#451A2A"),
            Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = rows } };
    }

    // Long names make everything a little smaller, never cut.
    private static Border Half(GymPrize prize, AzaharGymRun.Outcome outcome, double picture, double title, CornerRadius corners, Thickness air, UIElement? above, params string[] tones)
    {
        var words = new StackPanel { Width = 278 };
        if (above is not null) words.Children.Add(above);
        words.Children.Add(GymLook.Picture(prize, outcome, picture));
        words.Children.Add(Text(outcome.Title, title, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 3), TextAlignment.Center));
        words.Children.Add(Text(outcome.Detail, 15.5, "TextBrush", align: TextAlignment.Center));
        words.Children[^1].Opacity = 0.88;
        return new Border { CornerRadius = corners, Padding = air, Background = GymLook.Glow(new Point(0.5, 0.36), 0.75, 0.8, tones), Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = words } };
    }
}
