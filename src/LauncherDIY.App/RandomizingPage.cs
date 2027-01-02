using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// While a variant is made: three reels of Pokémon spinning, as in the Game Corner. The Pokémon mean nothing, they are
// only for show. The player can go back to the library, and the variant goes on.
internal sealed class RandomizingPage : UserControl
{
    private const int Symbols = 14;
    private const double Side = 128;
    private readonly List<StackPanel> reels = [];
    private readonly TextBlock title;
    private readonly TextBlock detail;
    private readonly Button back;

    public RandomizingPage(string name, GameLook? look, bool slow)
    {
        CaptionColor = RunView.PageColor(look);
        Theme.KeepNight(Resources);
        RunView.Paint(Resources, look);
        SetResourceReference(BackgroundProperty, "RunPageBrush");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        AutomationProperties.SetName(this, "Randomizando");

        title = new TextBlock { Text = $"Randomizando {name}…", FontSize = 23, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Polite);
        detail = new TextBlock { Text = slow ? "En los juegos de 3DS puede tardar un minuto o más." : "Suele tardar unos segundos.", FontSize = 14,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        back = new Button { Content = "_Volver a la biblioteca", HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 0),
            IsCancel = true, ToolTip = "La variante se sigue creando mientras tanto." };
        back.Click += (_, _) => BackRequested?.Invoke();

        // Sprites of the Pokémon known in the generation of the game, up to the sixth.
        int known = look?.Platform switch { "Game Boy" => 151, "Game Boy Color" => 251, "Game Boy Advance" => 386, "Nintendo DS" => look.Region == "Teselia" ? 649 : 493, "Nintendo Switch" => 905, _ => 721 };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < 3; i++) row.Children.Add(Reel(known));
        var machine = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(14), Child = row, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 24) };
        machine.SetResourceReference(Border.BackgroundProperty, "RunHeaderBrush");
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20) };
        foreach (var part in new UIElement[] { machine, title, detail, back }) all.Children.Add(part);
        Content = new Viewbox { Child = all, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(10) };
        all.Width = 620;
        Loaded += (_, _) =>
        {
            back.Focus();
            for (var i = 0; i < reels.Count; i++) Spin(reels[i], 1150 + i * 170);
        };
    }

    public Color CaptionColor { get; }
    public event Action? BackRequested;

    private Border Reel(int known)
    {
        var strip = new StackPanel { RenderTransform = new TranslateTransform() };
        // The last one repeats the first, so the loop has no jump.
        var symbols = Enumerable.Range(0, Symbols - 1).Select(_ => Random.Shared.Next(1, known + 1)).ToList();
        symbols.Add(symbols[0]);
        foreach (var species in symbols)
        {
            var image = new Image { Source = EvolutionPage.Sprite(species), Width = Side, Height = Side, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
            strip.Children.Add(image);
        }
        reels.Add(strip);
        var window = new Canvas { Width = Side, Height = Side, ClipToBounds = true };
        window.Children.Add(strip);
        return new Border { CornerRadius = new CornerRadius(12), Margin = new Thickness(6), Padding = new Thickness(8), Child = window,
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x12, 0x13, 0x22)) };
    }

    private static void Spin(StackPanel reel, int milliseconds)
    {
        if (!Motion.Enabled) return;
        reel.RenderTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(-(Symbols - 1) * Side, 0, TimeSpan.FromMilliseconds(milliseconds)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    // The reels stop one after another.
    public async Task Finish()
    {
        title.Text = "¡Variante lista!";
        detail.Text = "";
        back.Visibility = Visibility.Hidden;
        if (!Motion.Enabled) return;
        foreach (var reel in reels)
        {
            var move = (TranslateTransform)reel.RenderTransform;
            var next = Math.Min(0, (Math.Ceiling(move.Y / Side) + 1) * Side);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(move.Y, next, TimeSpan.FromMilliseconds(320))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } });
            await Task.Delay(230);
        }
        await Task.Delay(700);
    }
}
