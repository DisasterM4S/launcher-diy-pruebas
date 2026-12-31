using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LauncherDIY.App;

public partial class RunCard : UserControl
{
    private RunCard() => InitializeComponent();

    internal static BitmapSource Draw(RunView run)
    {
        var card = new RunCard { DataContext = run };
        card.Resources["RunMenuButton"] = Hidden();
        run.Paint(card.Resources);
        run.ShowArt(card.Art);
        card.TeamSection.Visibility = Shown(run.Team.Count);
        card.MilestoneSection.Visibility = Shown(run.Milestones.Count);
        card.GraveSection.Visibility = Shown(run.Graves.Count);
        return Render(card);
    }

    // The pieces of the page, without what can be clicked in it.
    internal static ResourceDictionary Pieces()
    {
        var pieces = new RunCard().Resources;
        pieces["RunMenuButton"] = Hidden();
        return pieces;
    }

    private static Style Hidden()
    {
        var hidden = new Style(typeof(Button));
        hidden.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        return hidden;
    }

    internal static BitmapSource Render(UserControl card)
    {
        Arrange(card);
        // Bindings of something that is not in a window are resolved by the dispatcher.
        card.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        Arrange(card);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth), (int)Math.Ceiling(card.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        picture.Render(card);
        picture.Freeze();
        return picture;
    }

    private static void Arrange(UIElement card)
    {
        card.InvalidateMeasure();
        card.Measure(new Size(1200, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
    }

    private static Visibility Shown(int count) => count > 0 ? Visibility.Visible : Visibility.Collapsed;
}
