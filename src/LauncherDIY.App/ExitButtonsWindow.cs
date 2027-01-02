using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Chooses the buttons that leave a game by holding them. The controller does not move the focus while it is open.
internal sealed class ExitButtonsWindow : Window
{
    private static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(1200);
    private readonly GamePad pad = new();
    private readonly DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly Border shown = new() { MinHeight = 34, Margin = new Thickness(0, 18, 0, 12), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock notice = Text("", 13.5, "MutedBrush");
    private readonly ScaleTransform full = new(0, 1);
    private List<PadButton> held = [];
    private DateTime since;
    // The button that opened this may still be down.
    private bool free;

    private IReadOnlyList<PadButton>? Chosen { get; set; }

    private ExitButtonsWindow(Window? owner)
    {
        Title = "Botones para salir del juego";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, Owner) = (500, SizeToContent.Height, ResizeMode.NoResize, false, owner);
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);

        var words = Text("Mantén juntos en el mando los botones que quieras", 18, "TextBrush", FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(words, AutomationHeadingLevel.Level1);
        var detail = Text("De dos a cuatro. Valen todos menos la cruceta y mover los sticks. Para dejarlo como estaba, mantén solo B (○ en PlayStation).", 13.5, "MutedBrush", margin: new Thickness(0, 7, 0, 0));
        notice.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        var progress = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Glass(0x24), ClipToBounds = true, Margin = new Thickness(0, 12, 0, 0),
            Child = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xB7, 0x31)), RenderTransform = full } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        if (!GameExit.IsUsual)
        {
            var usual = new Button { Content = "_Volver a los de siempre", Margin = new Thickness(0, 0, 8, 0) };
            usual.Click += (_, _) => End(GameExit.Usual);
            buttons.Children.Add(usual);
        }
        var cancel = new Button { Content = "_Cancelar", MinWidth = 96, IsCancel = true };
        buttons.Children.Add(cancel);
        Content = new StackPanel { Margin = new Thickness(23, 20, 23, 20), Children = { words, detail, shown, notice, progress, buttons } };
        Draw(GameExit.Buttons, PadGuide.Kind == PadKind.PlayStation ? PadKind.PlayStation : PadKind.Xbox, "Los de ahora", false);
        timer.Tick += (_, _) => Look();
        Loaded += (_, _) => { cancel.Focus(); timer.Start(); };
        Closed += (_, _) => timer.Stop();
    }

    // Until there are some that the player wants, or none.
    public static void Ask(Window? owner)
    {
        while (true)
        {
            var window = new ExitButtonsWindow(owner);
            if (window.ShowDialog() != true || window.Chosen is not { } chosen) return;
            if (Restarts(chosen) && !Dialog.Yes(owner, "Botones para salir del juego", "Muchos juegos de Pokémon se reinician con esos botones", "Al mantenerlos, el juego puede volver al título antes de cerrarse. ¿Los usas igualmente?", "_Usarlos", "_Elegir otros", careful: true)) continue;
            GameExit.Choose(chosen);
            return;
        }
    }

    // L+R with START or SELECT from the third generation on, and the four of the Game Boy.
    private static bool Restarts(IReadOnlyList<PadButton> chosen) => chosen.Contains(PadButton.Previous) && chosen.Contains(PadButton.Next) && (chosen.Contains(PadButton.Search) || chosen.Contains(PadButton.Sofa)) ||
        chosen.Contains(PadButton.Accept) && chosen.Contains(PadButton.Back) && chosen.Contains(PadButton.Search) && chosen.Contains(PadButton.Sofa);

    private void Look()
    {
        // The controller may be in use in the game or in another app.
        var down = IsActive ? pad.Held().Where(GameExit.Counts).ToList() : [];
        if (!free)
        {
            free = IsActive && down.Count == 0;
            return;
        }
        // In the order they were pressed.
        var now = held.Where(down.Contains).Concat(down.Except(held).Order()).ToList();
        if (!now.SequenceEqual(held))
        {
            (held, since) = (now, DateTime.UtcNow);
            if (now.Count == 0) Draw(GameExit.Buttons, pad.Kind, "Los de ahora", false);
            else if (now.Count > GameExit.Most) Draw(now, pad.Kind, "Como mucho, cuatro", false);
            else if (now is [PadButton.Back]) Draw(now, pad.Kind, "Sigue pulsando para dejarlo como estaba, o añade otro", true);
            else if (now.Count < GameExit.Fewest) Draw(now, pad.Kind, "Añade otro: con uno solo te saldrías sin querer", false);
            else Draw(now, pad.Kind, "Sigue pulsando para elegirlos", true);
            return;
        }
        if (now.Count == 0 || now.Count > GameExit.Most || DateTime.UtcNow - since < Hold) return;
        if (now.Count >= GameExit.Fewest) End(now);
        else if (now is [PadButton.Back]) Close();
    }

    private void Draw(IReadOnlyList<PadButton> buttons, PadKind kind, string words, bool counting)
    {
        shown.Child = SofaGlyphs.Together(buttons, kind);
        notice.Text = words;
        full.BeginAnimation(ScaleTransform.ScaleXProperty, counting ? new DoubleAnimation(0, 1, Hold) : null);
    }

    private void End(IReadOnlyList<PadButton> chosen)
    {
        timer.Stop();
        Chosen = chosen;
        Sounds.Play(Sounds.Kind.Choose);
        DialogResult = true;
    }
}
