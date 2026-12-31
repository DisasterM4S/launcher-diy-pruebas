using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LauncherDIY.App;

// Shows Face with its template. When Face changes the card turns over: closes, takes the new face and opens.
public sealed class FlipCard : ContentControl
{
    public static readonly DependencyProperty FaceProperty = DependencyProperty.Register(nameof(Face), typeof(object),
        typeof(FlipCard), new PropertyMetadata(null, (card, _) => ((FlipCard)card).Turn()));

    private readonly ScaleTransform turn = new();

    public FlipCard()
    {
        Focusable = false;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = turn;
    }

    public object? Face
    {
        get => GetValue(FaceProperty);
        set => SetValue(FaceProperty, value);
    }

    private void Turn()
    {
        if (Content is null || !IsLoaded || !Motion.Enabled)
        {
            Content = Face;
            return;
        }
        var close = new DoubleAnimation(0, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        close.Completed += (_, _) =>
        {
            Content = Face;
            turn.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(190))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 } });
        };
        turn.BeginAnimation(ScaleTransform.ScaleXProperty, close);
    }
}
