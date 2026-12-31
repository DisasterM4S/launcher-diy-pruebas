using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What the buttons of the controller do in the library, besides moving and choosing.
public partial class MainWindow
{
    private Border? padHints;
    private DispatcherTimer? padHintsOff;
    private object? padHintsFor;

    // The end of a run is over everything, also over the sofa.
    internal IPadScreen? PadScreen => finale ?? (IPadScreen?)sofa;

    // What is over the whole window: only that can be used.
    internal UIElement? PadCover => ((Grid)Content).Children.OfType<UIElement>().LastOrDefault(child => child is SearchPalette or LaunchCurtain);

    // Where the controller begins in the home page.
    internal FrameworkElement? PadHome => atHome && Workspace.IsVisible && home?.PlayLast is { IsVisible: true, IsEnabled: true } play ? play : null;

    private void StartPad()
    {
        PadGuide.Used += ShowPadHints;
        // Some pages take a moment to open.
        Workspace.IsVisibleChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, PadGuide.Arrive);
    }

    internal bool PadCommand(PadButton button)
    {
        if (PadCover is not null) return button is PadButton.Previous or PadButton.Next;
        // In a page only its own things.
        if (!Workspace.IsVisible) return false;
        switch (button)
        {
            case PadButton.Back:
                if (!atHome) GoHome(this, new RoutedEventArgs());
                return true;
            case PadButton.Previous or PadButton.Next:
                var step = button == PadButton.Next ? 1 : -1;
                Sounds.Play(Sounds.Kind.Choose);
                if (atHome) LeaveHome();
                else
                {
                    // The consoles without games are passed over, unless there is no other.
                    var full = state.Games.Select(game => game.PlatformId).ToHashSet();
                    var next = Platforms.SelectedIndex;
                    do next = (next + step + Platforms.Items.Count) % Platforms.Items.Count;
                    while (full.Count > 0 && next != Platforms.SelectedIndex && !full.Contains(((PlatformView)Platforms.Items[next]!).Platform.Id));
                    Platforms.SelectedIndex = next;
                }
                Platforms.ScrollIntoView(Platforms.SelectedItem);
                UpdateLayout();
                var list = Games.HasItems ? Games : Platforms;
                (list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem)?.Focus();
                return true;
            case PadButton.Search:
                OpenSearch(this, new RoutedEventArgs());
                return true;
            case PadButton.Sofa:
                OpenSofa(this, new RoutedEventArgs());
                return true;
            case PadButton.Favorite:
                if (!atHome && Selected is { } liked && !initialLoad.IsReadOnly) SetFavorite(liked.Entry);
                return true;
            case PadButton.Menu:
                if (!atHome) OpenPadMenu();
                else home?.OpenMenu();
                return true;
            default:
                return false;
        }
    }

    // What each button does, for a moment: when the controller is taken and on every page that opens.
    private void ShowPadHints()
    {
        // Those screens have their own.
        if (PadScreen is not null) HidePadHints();
        if (!IsActive || PadScreen is not null) return;
        object place = PadCover ?? (!Workspace.IsVisible ? PageHost.Content : atHome ? HomeHost : Workspace);
        if (ReferenceEquals(place, padHintsFor) && (padHints is not null || padHintsOff is not null)) return;
        HidePadHints();
        padHintsFor = place;
        List<(PadButton, string)> hints = [(PadButton.Accept, "Elegir"), (PadButton.Back, "Volver")];
        if (ReferenceEquals(place, Workspace)) hints.AddRange([(PadButton.Menu, "Opciones"), (PadButton.Favorite, "Favorito"), (PadButton.Next, "Consola"), (PadButton.Search, "Buscar"), (PadButton.Sofa, "Modo sofá")]);
        else if (ReferenceEquals(place, HomeHost)) hints.AddRange([(PadButton.Menu, "Opciones"), (PadButton.Next, "Biblioteca"), (PadButton.Search, "Buscar"), (PadButton.Sofa, "Modo sofá")]);
        else if (place is PokemonRandomizerPage or EvolutionPage) hints.Add((PadButton.Next, "Apartado"));
        // That button goes back to the game that waits.
        if (GameBreak.On) hints.RemoveAll(hint => hint.Item1 == PadButton.Sofa);
        var line = SofaGlyphs.Line(hints, PadGuide.Kind);
        line.LayoutTransform = new ScaleTransform(0.8, 0.8);
        padHints = new Border { Child = line, CornerRadius = new CornerRadius(20), Padding = new Thickness(6, 8, 20, 8), Margin = new Thickness(0, 0, 0, waitingStrip is null ? 14 : 76), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x16, 0x17, 0x2A)), BorderBrush = Pieces.Glass(0x38), BorderThickness = new Thickness(1.5), IsHitTestVisible = false };
        ((Grid)Content).Children.Add(padHints);
        Motion.Enter(padHints, 12, 200);
        padHintsOff = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        padHintsOff.Tick += (_, _) =>
        {
            padHintsOff?.Stop();
            if (padHints is not { } old) return;
            padHints = null;
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(Motion.Enabled ? 300 : 0));
            fade.Completed += (_, _) => ((Grid)Content).Children.Remove(old);
            old.BeginAnimation(OpacityProperty, fade);
        };
        padHintsOff.Start();
    }

    private void HidePadHints()
    {
        padHintsOff?.Stop();
        if (padHints is not null) ((Grid)Content).Children.Remove(padHints);
        (padHints, padHintsOff, padHintsFor) = (null, null, null);
    }
}
