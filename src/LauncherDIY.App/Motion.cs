using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LauncherDIY.App;

// Short, soft transitions of the main window. None when Windows has its animations turned off.
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    // The transform lives on the template, so the control remains a stable
    // target even while the player presses or moves between neighbouring buttons.
    public static readonly DependencyProperty FeedbackProperty = DependencyProperty.RegisterAttached("Feedback", typeof(int),
        typeof(Motion), new PropertyMetadata(0, FeedbackChanged));
    public static int GetFeedback(DependencyObject target) => (int)target.GetValue(FeedbackProperty);
    public static void SetFeedback(DependencyObject target, int value) => target.SetValue(FeedbackProperty, value);

    private static void FeedbackChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not FrameworkElement border) return;
        var state = Enabled ? (int)e.NewValue : 0;
        if (border.RenderTransform is not TransformGroup { IsFrozen: false } group)
        {
            if (state == 0) return;
            group = new TransformGroup { Children = { new ScaleTransform(), new TranslateTransform() } };
            border.RenderTransform = group;
        }
        var scale = (ScaleTransform)group.Children[0];
        var slide = (TranslateTransform)group.Children[1];
        var ms = state == 2 ? 70 : 155;
        var size = state == 2 ? .965 : 1;
        To(scale, ScaleTransform.ScaleXProperty, size, ms);
        To(scale, ScaleTransform.ScaleYProperty, size, ms);
        To(slide, TranslateTransform.YProperty, state == 2 ? 1 : state == 1 ? -1.5 : 0, ms);
    }

    public static void To(Animatable target, DependencyProperty property, double value, int ms)
    {
        var current = (double)target.GetValue(property);
        target.SetValue(property, value);
        target.BeginAnimation(property, Enabled ? Between(current,value,ms) : null);
    }

    public static void Fade(UIElement target, double value, int ms)
    {
        var current = target.Opacity;
        target.Opacity = value;
        target.BeginAnimation(UIElement.OpacityProperty, Enabled ? Between(current, value, ms) : null);
    }

    // A single entrance, staggered across a short row. No timer stays subscribed.
    public static void Rise(FrameworkElement item, int index, double height = 12)
    {
        if (!Enabled) return;
        var slide = new TranslateTransform();
        item.RenderTransform = slide;
        item.Loaded += Begin;
        void Begin(object sender, RoutedEventArgs args)
        {
            item.Loaded -= Begin;
            if (!Enabled) return;
            var delay = Math.Min(8, index) * 28;
            var movement = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            movement.KeyFrames.Add(new LinearDoubleKeyFrame(height, TimeSpan.Zero));
            movement.KeyFrames.Add(new LinearDoubleKeyFrame(height, TimeSpan.FromMilliseconds(delay)));
            movement.KeyFrames.Add(new EasingDoubleKeyFrame(0, TimeSpan.FromMilliseconds(delay+300), new CubicEase { EasingMode = EasingMode.EaseOut }));
            movement.Completed += (_, _) => AdornerLayer.GetAdornerLayer(item)?.Update();
            slide.BeginAnimation(TranslateTransform.YProperty, movement);
        }
    }

    public static readonly DependencyProperty SwitchedProperty = DependencyProperty.RegisterAttached("Switched",typeof(bool),
        typeof(Motion),new PropertyMetadata(false, (target,e) =>
        {
            if (target is not FrameworkElement item) return;
            if (item.RenderTransform is not TranslateTransform { IsFrozen: false } shift)
                item.RenderTransform = shift = new TranslateTransform();
            double x = e.NewValue is true ? 20 : 0;
            if (!item.IsLoaded) shift.X = x;
            else To(shift,TranslateTransform.XProperty,x,160);
        }));
    public static bool GetSwitched(DependencyObject target) => (bool)target.GetValue(SwitchedProperty);
    public static void SetSwitched(DependencyObject target, bool value) => target.SetValue(SwitchedProperty,value);

    public static void Grow(FrameworkElement bar, int index, bool horizontal = false)
    {
        if (!Enabled) return;
        var scale = new ScaleTransform();
        bar.RenderTransformOrigin = horizontal ? new Point(0,.5) : new Point(.5,1);
        bar.RenderTransform = scale;
        var property = horizontal ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty;
        bar.Loaded += Begin;
        void Begin(object sender, RoutedEventArgs args)
        {
            bar.Loaded -= Begin;
            if (!Enabled) return;
            var duration = TimeSpan.FromMilliseconds(Math.Min(index,8)*28);
            var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.Zero));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0,duration));
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(1,duration + TimeSpan.FromMilliseconds(380),new CubicEase { EasingMode = EasingMode.EaseOut }));
            scale.BeginAnimation(property,animation);
        }
    }

    // What is already on screen of a list, one after another.
    public static void Cascade(ItemsControl list, int most = 18)
    {
        if (!Enabled) return;
        list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            for (int i = 0, shown = 0; i < list.Items.Count && shown < most; i++)
            {
                if (list.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement { IsLoaded: true } item) continue;
                var place = item.TranslatePoint(new Point(), list);
                if (place.Y > list.ActualHeight || place.Y + item.ActualHeight < 0) continue;
                Arrive(item, 16, shown++, 22);
            }
        });
    }

    // Fades in while it goes up to its place, when its turn comes. Its opacity stays as it was.
    private static void Arrive(FrameworkElement item, double height, int turn, int wait)
    {
        var slide = new TranslateTransform();
        item.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, Late(height, 0, turn, wait, 320));
        item.BeginAnimation(UIElement.OpacityProperty, Late(0, item.Opacity, turn, wait, 240));
    }

    // The parts of a page, one after another from above. In a grid they come in diagonally.
    public static void Unfold(System.Windows.Controls.Panel parts, int most = 60)
    {
        if (!Enabled) return;
        // Hidden until it has been laid out, so that nothing shows before its turn.
        parts.Opacity = 0;
        parts.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            parts.Opacity = 1;
            var bottom = SystemParameters.PrimaryScreenHeight;
            var turn = 0;
            double row = double.NaN, first = 0;
            var column = 0;
            foreach (var item in parts.Children.OfType<FrameworkElement>().Take(most))
            {
                // What already moves on its own is left alone.
                if (item.ActualHeight < 1 || item.RenderTransform is { IsFrozen: false }) continue;
                var place = item.TranslatePoint(new Point(), parts);
                if (place.Y > bottom) break;
                if (double.IsNaN(row) || Math.Abs(place.Y - row) > 4 && place.X <= first + 1) (row, first, column, turn) = (place.Y, place.X, 0, double.IsNaN(row) ? 0 : turn + 1);
                else column++;
                Arrive(item, 18, Math.Min(turn + column, 14), 34);
            }
        });
    }

    // What opens over the rest: menus, their submenus and the notes beside the pointer. It comes from above or from the left.
    public static readonly DependencyProperty OpensProperty = DependencyProperty.RegisterAttached("Opens", typeof(Dock), typeof(Motion),
        new PropertyMetadata(Dock.Bottom, (target, e) =>
        {
            if (target is FrameworkElement item) item.IsVisibleChanged += (_, now) =>
            {
                if (now.NewValue is not true || !Enabled) return;
                var aside = (Dock)e.NewValue == Dock.Left;
                var slide = new TranslateTransform();
                item.RenderTransform = slide;
                slide.BeginAnimation(aside ? TranslateTransform.XProperty : TranslateTransform.YProperty, Between(-7, 0, 170));
                item.BeginAnimation(UIElement.OpacityProperty, Between(0, 1, 130));
            };
        }));
    public static Dock GetOpens(DependencyObject target) => (Dock)target.GetValue(OpensProperty);
    public static void SetOpens(DependencyObject target, Dock value) => target.SetValue(OpensProperty, value);

    // The mark of a list travels from the row that was chosen to the new one.
    public static void Glide(ListBox list, SelectionChangedEventArgs e)
    {
        if (!Enabled || e is not { AddedItems.Count: 1, RemovedItems.Count: 1 }) return;
        if (list.ItemContainerGenerator.ContainerFromItem(e.AddedItems[0]) is not ListBoxItem { IsVisible: true } now
            || list.ItemContainerGenerator.ContainerFromItem(e.RemovedItems[0]) is not ListBoxItem { IsVisible: true } before) return;
        if (now.Template?.FindName("SelectionMark", now) is not FrameworkElement mark) return;
        var far = before.TranslatePoint(new Point(), now).Y;
        if (Math.Abs(far) > list.ActualHeight) return;
        var stretch = new ScaleTransform();
        var slide = new TranslateTransform();
        mark.RenderTransformOrigin = new Point(.5, .5);
        mark.RenderTransform = new TransformGroup { Children = { stretch, slide } };
        slide.BeginAnimation(TranslateTransform.YProperty, Between(far, 0, 260));
        stretch.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, KeyFrames = {
            new LinearDoubleKeyFrame(1, TimeSpan.Zero), new EasingDoubleKeyFrame(1.5, TimeSpan.FromMilliseconds(80)),
            new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(300), new CubicEase { EasingMode = EasingMode.EaseOut }) } });
    }

    // A few swings, getting smaller, of something that hangs there waiting.
    public static void Wobble(FrameworkElement item, double degrees = 4)
    {
        if (!Enabled) return;
        var turn = new RotateTransform();
        item.RenderTransformOrigin = new Point(.5, .8);
        item.RenderTransform = turn;
        var swing = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        double[] reach = [0, -1, .8, -.5, .25, 0];
        for (var i = 0; i < reach.Length; i++)
            swing.KeyFrames.Add(new EasingDoubleKeyFrame(reach[i] * degrees, TimeSpan.FromMilliseconds(i * 105), new SineEase { EasingMode = EasingMode.EaseInOut }));
        turn.BeginAnimation(RotateTransform.AngleProperty, swing);
    }

    // From the first value to the last one, waiting for its turn.
    private static DoubleAnimationUsingKeyFrames Late(double from, double to, int turn, int wait, int milliseconds)
    {
        var delay = TimeSpan.FromMilliseconds(turn * wait);
        return new() { FillBehavior = FillBehavior.Stop, KeyFrames = { new LinearDoubleKeyFrame(from, TimeSpan.Zero), new LinearDoubleKeyFrame(from, delay),
            new EasingDoubleKeyFrame(to, delay + TimeSpan.FromMilliseconds(milliseconds), new CubicEase { EasingMode = EasingMode.EaseOut }) } };
    }

    // A small jump, for what has just been marked.
    public static void Pop(FrameworkElement item, double from = .55)
    {
        if (!Enabled) return;
        var scale = new ScaleTransform();
        item.RenderTransformOrigin = new Point(.5, .5);
        item.RenderTransform = scale;
        var jump = new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(420)) { FillBehavior = FillBehavior.Stop, EasingFunction = new BackEase { Amplitude = .9, EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, jump);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, jump);
    }

    // The mark beside what is chosen opens from its middle.
    public static readonly DependencyProperty MarkedProperty = DependencyProperty.RegisterAttached("Marked", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (target, e) =>
        {
            if (!Enabled || e.NewValue is not true || target is not FrameworkElement mark) return;
            var scale = new ScaleTransform();
            mark.RenderTransformOrigin = new Point(.5, .5);
            mark.RenderTransform = scale;
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Between(0, 1, 220));
        }));
    public static bool GetMarked(DependencyObject target) => (bool)target.GetValue(MarkedProperty);
    public static void SetMarked(DependencyObject target, bool value) => target.SetValue(MarkedProperty, value);

    // A number that goes up to its value the first time it is seen.
    private static readonly DependencyProperty CountProperty = DependencyProperty.RegisterAttached("Count", typeof(double), typeof(Motion),
        new PropertyMetadata(0d, (target, e) => { if (target is TextBlock { Tag: Func<double, string> tell } text) text.Text = tell((double)e.NewValue); }));

    public static void Count(TextBlock text, double value, Func<double, string> tell)
    {
        text.Text = tell(value);
        if (!Enabled || value <= 0) return;
        text.Loaded += Begin;
        void Begin(object sender, RoutedEventArgs args)
        {
            text.Loaded -= Begin;
            if (!Enabled) return;
            text.Tag = tell;
            var going = Between(0, value, 700);
            going.FillBehavior = FillBehavior.HoldEnd;
            text.BeginAnimation(CountProperty, going);
        }
    }

    // The wheel: goes there softly, and another notch on the way adds to it.
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(Motion),
        new PropertyMetadata(0d, (target, e) => ((ScrollViewer)target).ScrollToVerticalOffset((double)e.NewValue)));
    private static readonly DependencyProperty GoalProperty = DependencyProperty.RegisterAttached("Goal", typeof(double), typeof(Motion), new PropertyMetadata(double.NaN));

    // False when there is nowhere to go in that direction.
    public static bool Scroll(ScrollViewer viewer, double by, bool soft)
    {
        var goal = (double)viewer.GetValue(GoalProperty);
        var moving = !double.IsNaN(goal);
        var from = moving ? goal : viewer.VerticalOffset;
        var target = Math.Clamp(from + by, 0, viewer.ScrollableHeight);
        if (Math.Abs(target - from) < 0.1) return moving;
        if (!Enabled || !soft && !moving)
        {
            viewer.ScrollToVerticalOffset(target);
            return true;
        }
        viewer.SetValue(GoalProperty, target);
        var going = Between(viewer.VerticalOffset, target, 170);
        // It stays at the end: without this it would go back to the top.
        going.FillBehavior = FillBehavior.HoldEnd;
        going.Completed += (_, _) => { if ((double)viewer.GetValue(GoalProperty) == target) viewer.ClearValue(GoalProperty); };
        viewer.BeginAnimation(OffsetProperty, going);
        return true;
    }

    // Fades the element in while it slides a few pixels up to its place.
    public static void Enter(UIElement element, double distance, int milliseconds)
    {
        if (!Enabled) return;
        var slide = new TranslateTransform(0, distance);
        element.RenderTransform = slide;
        element.Opacity = 0;
        // Once it has been laid out, so building the page does not eat the first frames.
        element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (element.RenderTransform != slide) return;
            element.Opacity = 1;
            slide.Y = 0;
            element.BeginAnimation(UIElement.OpacityProperty, Between(0, 1, milliseconds));
            var sliding = Between(distance, 0, milliseconds);
            // What is drawn around the one with the focus was placed where it was at the beginning.
            sliding.Completed += (_, _) => AdornerLayer.GetAdornerLayer(element)?.Update();
            slide.BeginAnimation(TranslateTransform.YProperty, sliding);
        });
    }

    // Shows the element and fades it out, to uncover what is under it.
    public static void Dissolve(UIElement element, int milliseconds)
    {
        element.Opacity = 0;
        if (Enabled) element.BeginAnimation(UIElement.OpacityProperty, Between(1, 0, milliseconds));
    }

    private static DoubleAnimation Between(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop,
        };
}
