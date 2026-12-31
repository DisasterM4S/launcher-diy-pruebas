using System.Windows;
using System.Windows.Controls;

namespace LauncherDIY.App;

// Cards in rows of as many columns as fit, stretched so that every row fills the whole width.
public class CardsPanel : Panel
{
    public static readonly DependencyProperty MinimumCardProperty = DependencyProperty.Register(nameof(MinimumCard),
        typeof(double), typeof(CardsPanel), new FrameworkPropertyMetadata(160.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty MaximumCardProperty = DependencyProperty.Register(nameof(MaximumCard),
        typeof(double), typeof(CardsPanel), new FrameworkPropertyMetadata(210.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MaximumColumnsProperty = DependencyProperty.Register(nameof(MaximumColumns),
        typeof(int), typeof(CardsPanel), new FrameworkPropertyMetadata(int.MaxValue, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int MaximumColumns
    {
        get => (int)GetValue(MaximumColumnsProperty);
        set => SetValue(MaximumColumnsProperty, value);
    }

    public double MinimumCard
    {
        get => (double)GetValue(MinimumCardProperty);
        set => SetValue(MinimumCardProperty, value);
    }

    public double MaximumCard
    {
        get => (double)GetValue(MaximumCardProperty);
        set => SetValue(MaximumCardProperty, value);
    }

    private (int Columns, double Width) Columns(double available)
    {
        if (double.IsInfinity(available)) available = 5 * MinimumCard;
        var columns = Math.Clamp((int)(available / MinimumCard), 1, MaximumColumns);
        return (columns, Math.Min(MaximumCard, available / columns));
    }

    protected override Size MeasureOverride(Size available)
    {
        var (columns, width) = Columns(available.Width);
        double height = 0, row = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(width, double.PositiveInfinity));
            row = Math.Max(row, InternalChildren[i].DesiredSize.Height);
            if ((i + 1) % columns != 0 && i != InternalChildren.Count - 1) continue;
            height += row;
            row = 0;
        }
        return new Size(columns * width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (columns, width) = Columns(final.Width);
        double top = 0;
        for (var start = 0; start < InternalChildren.Count; start += columns)
        {
            var row = InternalChildren.Cast<UIElement>().Skip(start).Take(columns).ToArray();
            var height = row.Max(card => card.DesiredSize.Height);
            for (var i = 0; i < row.Length; i++)
                row[i].Arrange(new Rect(i * width, top, width, height));
            top += height;
        }
        return final;
    }
}

// Gives its child the full width and a height in proportion to it.
public sealed class CoverFrame : Decorator
{
    public static readonly DependencyProperty RatioProperty = DependencyProperty.Register(nameof(Ratio), typeof(double),
        typeof(CoverFrame), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    // Height divided by width.
    public double Ratio
    {
        get => (double)GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        var size = new Size(available.Width, available.Width * Ratio);
        Child?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size final)
    {
        Child?.Arrange(new Rect(final));
        return final;
    }
}
