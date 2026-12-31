using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace LauncherDIY.App;

// Room for a card whose drawing is made only when it comes near the visible part of its list, so that a library of
// hundreds of games opens as fast as a small one. The room has its final size from the start: nothing moves later.
public sealed class LazyTile : Decorator
{
    public static readonly DependencyProperty RatioProperty = DependencyProperty.Register(nameof(Ratio), typeof(double),
        typeof(LazyTile), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private bool asked;

    // Height divided by width.
    public double Ratio
    {
        get => (double)GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public DataTemplate? Template { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        if (!asked)
        {
            asked = true;
            DependencyObject? above = this;
            while (above is not null and not ScrollViewer) above = VisualTreeHelper.GetParent(above);
            if (above is ScrollViewer list) Waiting.In(list).Add(this);
            else Draw();
        }
        var size = new Size(available.Width, available.Width * Ratio);
        Child?.Measure(size);
        return size;
    }

    private void Draw()
    {
        var content = new ContentPresenter { ContentTemplate = Template };
        content.SetBinding(ContentPresenter.ContentProperty, new Binding());
        Child = content;
    }

    // The cards of one list that are not drawn yet.
    private sealed class Waiting
    {
        private static readonly ConditionalWeakTable<ScrollViewer, Waiting> Lists = [];

        private readonly ScrollViewer list;
        private readonly List<LazyTile> tiles = [];
        private (double, double, double, double) seen;
        private bool listening;

        private Waiting(ScrollViewer list) => this.list = list;

        public static Waiting In(ScrollViewer list) => Lists.GetValue(list, key => new Waiting(key));

        public void Add(LazyTile tile)
        {
            tiles.Add(tile);
            seen = default;
            if (listening) return;
            listening = true;
            // It comes after placing everything and before painting, so a visible card is never seen empty.
            list.LayoutUpdated += Look;
        }

        private void Look(object? sender, EventArgs e)
        {
            var now = (list.VerticalOffset, list.ViewportHeight, list.ExtentHeight, list.ActualWidth);
            if (now == seen || list.ActualHeight <= 0) return;
            seen = now;
            var margin = list.ActualHeight;
            tiles.RemoveAll(tile =>
            {
                // Its list has been filled again with other cards.
                if (!tile.IsDescendantOf(list)) return true;
                var top = tile.TranslatePoint(default, list).Y;
                if (top > list.ActualHeight + margin || top + tile.ActualHeight < -margin) return false;
                tile.Draw();
                return true;
            });
            if (tiles.Count > 0) return;
            listening = false;
            list.LayoutUpdated -= Look;
        }
    }
}
