using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace LauncherDIY.App;

internal interface IHasLegend
{
    // The game whose legend stands in for the cover; null when the cover is there.
    GameLook? ShownLegend { get; }
}

// Covers of the grid come alive under the pointer: a gleam crosses them once, corner to corner, and legends move.
public static class LiveCover
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool),
        typeof(LiveCover), new PropertyMetadata(false, Attach));

    public static bool GetOn(DependencyObject target) => (bool)target.GetValue(OnProperty);
    public static void SetOn(DependencyObject target, bool value) => target.SetValue(OnProperty, value);

    private static void Attach(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not Decorator frame || e.NewValue is not true) return;
        TranslateTransform? slide = null;
        LegendPlayer? legend = null;

        frame.MouseEnter += (_, _) =>
        {
            if (!Motion.Enabled) return;
            if (slide is null && frame.Child is Panel panel)
            {
                slide = new TranslateTransform(-1, -1);
                var light = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 1), RelativeTransform = slide };
                light.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.30));
                light.GradientStops.Add(new GradientStop(Color.FromArgb(0x80, 255, 255, 255), 0.50));
                light.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.70));
                panel.Children.Add(new Rectangle { RadiusX = 7, RadiusY = 7, Fill = light, IsHitTestVisible = false });
            }
            // From beyond the top left corner to beyond the bottom right one, where it stays out of sight.
            var pass = new DoubleAnimation(-0.75, 0.75, TimeSpan.FromMilliseconds(650)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            slide?.BeginAnimation(TranslateTransform.XProperty, pass);
            slide?.BeginAnimation(TranslateTransform.YProperty, pass);
            if (frame.DataContext is IHasLegend { ShownLegend: { } look } && FindImage(frame) is { } image)
                (legend ??= new LegendPlayer(image)).Play(look);
        };
        frame.MouseLeave += (_, _) => legend?.Stop();
    }

    private static Image? FindImage(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as Image ?? FindImage(child)) is { } image) return image;
        }
        return null;
    }
}
