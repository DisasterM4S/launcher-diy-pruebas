using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace LauncherDIY.App;

// A screen that is moved with the controller in its own way: the sofa mode and the end of a run.
internal interface IPadScreen
{
    void PadPressed(PadButton button, PadKind kind);
}

// The controller in the whole app: the directions take the focus to what is on that side, whatever window or page it is, and A uses it.
internal static class PadGuide
{
    private const double Around = 3;
    private static readonly MethodInfo Click = typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static readonly GamePad Pad = new();
    private static Ring? ring;
    private static PadKeyboard? letters;
    private static Point? mouse;
    private static bool sending;
    // What was used last in a page, which can draw it again or take it away when it is used.
    private static (FrameworkElement Element, string Name, Point Middle, List<Panel> Around, UserControl Page)? last;
    private static readonly DispatcherTimer away = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public static PadKind Kind => Pad.Kind;
    // The last thing used was the controller, not the mouse or the keyboard.
    public static bool InUse { get; private set; }
    public static event Action? Used;

    // Only while a window of the app is in front: in the emulator, the controller belongs to the game.
    public static void Start(Application app)
    {
        app.Activated += (_, _) => { away.Stop(); Pad.Listen(true); };
        // A file dialog of Windows also takes the place of the app, although it is a part of it.
        away.Tick += (_, _) => { away.Stop(); if (Ours) Pad.Listen(true); };
        app.Deactivated += (_, _) => { Pad.Listen(false); letters?.Close(); away.Start(); };
        // Not inside the tick of the controller: a dialog opened from there would keep it waiting until it is closed.
        // Two apps that want the front at once can leave this one believing that it is still active: the buttons are of the one that is really there.
        Pad.Pressed += button => { if (Ours) Later(() => Press(button)); };
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((window, _) => { if (InUse && window is not MainWindow) Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Settle); }));
        // What had the focus is gone.
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((window, e) => { if (InUse && e.NewFocus == window) Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Stay); }));
        Pad.Scrolled += Scroll;
        InputManager.Current.PreProcessInput += (_, e) =>
        {
            if (!InUse || sending) return;
            if (e.StagingItem.Input is KeyEventArgs key && key.RoutedEvent == Keyboard.PreviewKeyDownEvent) Leave();
            else if (e.StagingItem.Input is MouseButtonEventArgs) Leave();
            else if (e.StagingItem.Input is MouseEventArgs)
            {
                // It also comes when what is under the pointer moves.
                GetCursorPos(out var now);
                var at = new Point(now.X, now.Y);
                if (mouse is { } before && (at - before).Length > 4) Leave();
                mouse ??= at;
            }
        };
    }

    private static void Leave()
    {
        InUse = false;
        Mark(null);
        letters?.Close();
    }

    private static Window? ActiveWindow => Application.Current.Windows.OfType<Window>().FirstOrDefault(window => window is { IsActive: true, IsVisible: true });

    private static void Press(PadButton button)
    {
        if (ActiveWindow is not { } window)
        {
            PressNative(button);
            return;
        }
        // What is over the window, such as what is new, is used before what is behind.
        if (window.OwnedWindows.OfType<Window>().LastOrDefault(one => one.IsVisible && one.IsEnabled) is { } over && (window as MainWindow)?.PadScreen is null)
        {
            over.Activate();
            window = over;
        }
        // It is reading the buttons by itself.
        if (window is ExitButtonsWindow) return;
        // The same button that brought the app over the game goes back to it.
        if (button == PadButton.Sofa && GameBreak.On)
        {
            GameBreak.Return();
            return;
        }
        if ((window as MainWindow)?.PadScreen is { } screen)
        {
            screen.PadPressed(button, Pad.Kind);
            return;
        }
        Take();
        Used?.Invoke();
        if (letters is { } keyboard)
        {
            keyboard.Press(button);
            return;
        }
        var scope = ScopeOf(window);
        var focused = Focused(scope);
        if (focused is not null) Remember(focused);
        // Menus and lists that drop down already know how to move by themselves.
        if (Keyboard.FocusedElement is (MenuItem or ContextMenu or ComboBoxItem) and UIElement inside)
        {
            Mark(null);
            if (KeyOf(button) is { } key) Send(inside, key);
            Later(() => Mark(Focused(ScopeOf(window))));
            return;
        }
        switch (button)
        {
            case <= PadButton.Down: Move(scope, focused, button); break;
            case PadButton.Accept: Accept(window, scope, focused); break;
            case PadButton.Back: Back(window, scope); break;
            default:
                if ((window as MainWindow)?.PadCommand(button) == true || button is not (PadButton.Previous or PadButton.Next)) break;
                Turn(scope, button == PadButton.Next ? 1 : -1);
                break;
        }
        // What was opened or closed has its own focus.
        Later(Settle);
    }

    // From now on it is the controller that is being used.
    public static void Take()
    {
        if (InUse) return;
        GetCursorPos(out var now);
        mouse = new Point(now.X, now.Y);
        InUse = true;
    }

    // A page that has just opened: a box to write in is not the best place to begin with the controller.
    public static void Arrive()
    {
        if (!InUse) return;
        if (letters is null && Keyboard.FocusedElement is TextBoxBase && ActiveWindow is MainWindow { PadScreen: null, PadCover: null } or BreakWindow && First(ActiveWindow!) is { } first) Go(first);
        Settle();
    }

    private static void Settle()
    {
        if (!InUse) return;
        Used?.Invoke();
        if (ActiveWindow is not { } now || (now as MainWindow)?.PadScreen is not null || Keyboard.FocusedElement is MenuItem or ContextMenu or ComboBoxItem) { Mark(null); return; }
        var place = ScopeOf(now);
        if (Focused(place) is { } there) Mark(there);
        else if ((Again(place) ?? First(place)) is { } next) Go(next);
    }

    private static void Stay()
    {
        if (InUse && Keyboard.FocusedElement is Window && ActiveWindow is { } now && (now as MainWindow)?.PadScreen is null && Again(ScopeOf(now)) is { } same) Go(same);
    }

    private static void Remember(FrameworkElement element)
    {
        // Dialogs and menus go away by themselves: what was used under them still counts.
        if (PresentationSource.FromVisual(element)?.RootVisual is not (MainWindow or BreakWindow)) return;
        last = null;
        if (Up<UserControl>(element) is not { } page) return;
        var around = new List<Panel>();
        for (var panel = Up<Panel>(element); panel is not null && panel.IsDescendantOf(page); panel = Up<Panel>(panel)) around.Add(panel);
        last = (element, NameOf(element), Middle(element, page), around, page);
    }

    // The same thing in the page as it is now or, when it is gone, the one next to it.
    private static FrameworkElement? Again(Visual scope)
    {
        if (last is not { Page: { IsVisible: true } page } was || page != scope && !page.IsDescendantOf(scope)) return null;
        var alike = Reachable(page).Where(one => one.GetType() == was.Element.GetType()).OrderBy(one => (Middle(one, page) - was.Middle).Length).ToList();
        return alike.FirstOrDefault(one => was.Name.Length > 0 && NameOf(one) == was.Name) ?? (was.Around.FirstOrDefault(panel => panel.IsVisible) is { } group ? alike.FirstOrDefault(one => one.IsDescendantOf(group)) : null);
    }

    private static string NameOf(FrameworkElement element) => AutomationProperties.GetName(element) is { Length: > 0 } name ? name : (element as ContentControl)?.Content as string ?? "";

    private static Point Middle(FrameworkElement element, Visual page) => element.TransformToAncestor(page).Transform(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

    private static void Later(Action action) => Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

    private static Key? KeyOf(PadButton button) => button switch
    {
        PadButton.Left => Key.Left, PadButton.Right => Key.Right, PadButton.Up => Key.Up, PadButton.Down => Key.Down, PadButton.Accept => Key.Enter, PadButton.Back => Key.Escape, _ => null,
    };

    // As if the key had been pressed on it. True when somebody made use of it.
    private static bool Send(UIElement target, Key key, bool previewOnly = false)
    {
        if (PresentationSource.FromVisual(target) is not { } source) return false;
        sending = true;
        try
        {
            var pressed = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(pressed);
            if (pressed.Handled || previewOnly) return pressed.Handled;
            pressed.RoutedEvent = Keyboard.KeyDownEvent;
            target.RaiseEvent(pressed);
            return pressed.Handled;
        }
        finally
        {
            sending = false;
        }
    }

    // Where the controller moves: a popup that is open, what covers the window, or the whole of it.
    private static Visual ScopeOf(Window window)
    {
        foreach (var source in PresentationSource.CurrentSources.OfType<HwndSource>().Reverse())
            if (source.RootVisual is FrameworkElement { IsVisible: true } root && root.GetType().Name == "PopupRoot" && PopupOf(root) is { IsOpen: true, Child: not (ToolTip or ContextMenu) } popup &&
                popup != letters?.Popup && Window.GetWindow(popup) == window && Reachable(root).Any()) return root;
        return (window as MainWindow)?.PadCover ?? window;
    }

    private static Popup? PopupOf(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Parent: Popup popup }) return popup;
            if (PopupOf(child) is { } deeper) return deeper;
        }
        return null;
    }

    private static FrameworkElement? Focused(Visual scope) =>
        Keyboard.FocusedElement is FrameworkElement { IsVisible: true, IsEnabled: true } element && Useful(element) && (element == scope || element.IsDescendantOf(scope)) ? element : null;

    private static bool Useful(FrameworkElement element) => element is ButtonBase or TextBoxBase or ComboBox or Slider or ListBoxItem or Border && element is not ComboBoxItem;

    private static List<FrameworkElement> Reachable(DependencyObject root)
    {
        var found = new List<FrameworkElement>();
        void Look(DependencyObject at)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = VisualTreeHelper.GetChild(at, i);
                if (child is UIElement { IsVisible: false } or UIElement { IsEnabled: false }) continue;
                if (child is FrameworkElement { Focusable: true, ActualWidth: > 1, ActualHeight: > 1 } element && Useful(element))
                {
                    found.Add(element);
                    // The parts of a button or a list that drops down are not things on their own.
                    if (element is ButtonBase or TextBoxBase or ComboBox or Slider) continue;
                }
                Look(child);
            }
        }
        Look(root);
        return found;
    }

    private static Rect Bounds(FrameworkElement element, Visual scope) => element.TransformToAncestor(scope).TransformBounds(new Rect(element.RenderSize));

    private static T? Up<T>(DependencyObject? from) where T : DependencyObject
    {
        for (var at = from is null ? null : VisualTreeHelper.GetParent(from); at is not null; at = VisualTreeHelper.GetParent(at)) if (at is T found) return found;
        return null;
    }

    // The nearest view around it that has more to show than what fits.
    private static ScrollViewer? ViewOf(DependencyObject? element)
    {
        for (var view = Up<ScrollViewer>(element); view is not null; view = Up<ScrollViewer>(view)) if (view.ScrollableHeight > 0.5) return view;
        return null;
    }

    private static bool InSight(FrameworkElement element, Rect bounds, Visual scope)
    {
        if (ViewOf(element) is { } view && (view == scope || view.IsDescendantOf(scope)))
        {
            var room = Bounds(view, scope);
            if (bounds.Bottom < room.Top + 4 || bounds.Top > room.Bottom - 4) return false;
        }
        return true;
    }

    private static FrameworkElement? First(Visual scope)
    {
        if (scope is MainWindow { PadHome: { } start }) return start;
        if (scope is MainWindow && Reachable(scope) is { } here && here.OfType<ListBoxItem>().LastOrDefault(item => item.IsSelected) is { } chosen) return chosen;
        var all = Reachable(scope).Where(element => InSight(element, Bounds(element, scope), scope)).ToList();
        // Going back is not the first thing one wants to do.
        return all.OrderBy(element => element is Button { IsCancel: true }).ThenBy(element => element is not Button { IsDefault: true }).ThenBy(element => Bounds(element, scope).Top).ThenBy(element => Bounds(element, scope).Left).FirstOrDefault();
    }

    private static void Move(Visual scope, FrameworkElement? from, PadButton way)
    {
        if (from is null)
        {
            if ((Again(scope) ?? First(scope)) is { } first) Go(first);
            return;
        }
        var key = KeyOf(way)!.Value;
        var across = way is PadButton.Left or PadButton.Right;
        if (from is Slider slider && across)
        {
            var step = slider.IsSnapToTickEnabled ? Math.Max(slider.SmallChange, slider.TickFrequency) : slider.SmallChange;
            slider.SetCurrentValue(RangeBase.ValueProperty, Math.Clamp(slider.Value + (way == PadButton.Right ? step : -step), slider.Minimum, slider.Maximum));
            return;
        }
        // The results under a search box are moved from it.
        if (from is TextBoxBase && !across && Send(from, key, previewOnly: true)) return;
        var list = from is ListBoxItem ? ItemsControl.ItemsControlFromItemContainer(from) as ListBox : null;
        if (list is not null)
        {
            Send(from, key);
            if (!ReferenceEquals(Keyboard.FocusedElement, from))
            {
                Sounds.Play(Sounds.Kind.Move);
                return;
            }
        }
        var here = Bounds(from, scope);
        var view = ViewOf(from);
        var best = Reachable(scope).Where(element => element != from && (list is null || element is not ListBoxItem || ItemsControl.ItemsControlFromItemContainer(element) != list))
            .Select(element => (Element: element, Bounds: Bounds(element, scope))).Select(one => (one.Element, one.Bounds, Same: view is not null && ViewOf(one.Element) == view))
            // From a row of choices, what comes next may only have its switch, at the other end.
            .Select(one => (one.Element, one.Bounds, Far: Distance(here, one.Bounds, way, far: from is Button { IsCancel: true } || from is RadioButton && one.Same), one.Same))
            // What is out of sight is reached only from inside its own view, which then moves.
            .Where(one => one.Far < double.MaxValue && (one.Same || InSight(one.Element, one.Bounds, scope))).OrderByDescending(one => !across && one.Same)
            // A list is entered by the one that is chosen in it, so a list at one side is hardly a way up or down.
            .ThenBy(one => one.Far + (!across && one.Element is ListBoxItem && Aside(here.Left, here.Right, one.Bounds.Left, one.Bounds.Right) > 0 ? 240 : 0)).ToList();
        var next = best.FirstOrDefault(one => !Covered(one.Element, one.Bounds, scope)).Element;
        if (!across && view is not null)
        {
            // A long text is read in steps, instead of jumping over it.
            var room = Bounds(view, scope);
            var down = way == PadButton.Down;
            var left = down ? view.ScrollableHeight - view.VerticalOffset : view.VerticalOffset;
            var gap = next is null || ViewOf(next) != view ? double.MaxValue : down ? Bounds(next, scope).Top - room.Bottom : room.Top - Bounds(next, scope).Bottom;
            if (left > 0.5 && gap > room.Height * 0.35 && !view.CanContentScroll)
            {
                view.ScrollToVerticalOffset(view.VerticalOffset + (down ? 1 : -1) * Math.Min(left, room.Height * 0.4));
                return;
            }
        }
        if (next is null) return;
        Sounds.Play(Sounds.Kind.Move);
        Go(next);
    }

    // How far something is to that side. What is straight ahead comes before what is nearer but aside.
    private static double Distance(Rect from, Rect to, PadButton way, bool far)
    {
        var (ahead, aside, centre) = way switch
        {
            PadButton.Right => (to.Left - from.Right, Aside(from.Top, from.Bottom, to.Top, to.Bottom), to.Left + to.Width / 2 - from.Left - from.Width / 2),
            PadButton.Left => (from.Left - to.Right, Aside(from.Top, from.Bottom, to.Top, to.Bottom), from.Left + from.Width / 2 - to.Left - to.Width / 2),
            PadButton.Down => (to.Top - from.Bottom, Aside(from.Left, from.Right, to.Left, to.Right), to.Top + to.Height / 2 - from.Top - from.Height / 2),
            _ => (from.Top - to.Bottom, Aside(from.Left, from.Right, to.Left, to.Right), from.Top + from.Height / 2 - to.Top - to.Height / 2),
        };
        // Down is not a way to get to the other end of the window, except from the button to go back, which is alone in its corner.
        if (way > PadButton.Right && aside > 240 && !far) return double.MaxValue;
        if (ahead < -Around && (centre <= Around || ahead < -Math.Min(way <= PadButton.Right ? to.Width : to.Height, way <= PadButton.Right ? from.Width : from.Height) / 2)) return double.MaxValue;
        var middle = way <= PadButton.Right ? Math.Abs(from.Top + from.Height / 2 - to.Top - to.Height / 2) : Math.Abs(from.Left + from.Width / 2 - to.Left - to.Width / 2);
        return Math.Max(0, ahead) + aside * 2.5 + middle * 0.12;
    }

    private static double Aside(double start, double end, double otherStart, double otherEnd) => Math.Max(0, Math.Max(otherStart - end, start - otherEnd));

    // Under something else, such as the search over the library.
    private static bool Covered(FrameworkElement element, Rect bounds, Visual scope)
    {
        if (scope is not UIElement surface || !InSight(element, bounds, scope)) return false;
        var hit = false;
        foreach (var point in new[] { new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2), new Point(bounds.Left + 5, bounds.Top + bounds.Height / 2), new Point(bounds.Right - 5, bounds.Top + bounds.Height / 2) })
        {
            if (surface.InputHitTest(point) is not DependencyObject top) continue;
            hit = true;
            for (var at = top; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at)) if (at == element) return false;
        }
        return hit;
    }

    private static void Go(FrameworkElement target)
    {
        // A list is entered by the one that is chosen in it.
        if (target is ListBoxItem item && ItemsControl.ItemsControlFromItemContainer(item) is ListBox { SelectedItem: { } selected } list)
        {
            list.ScrollIntoView(selected);
            list.UpdateLayout();
            if (list.ItemContainerGenerator.ContainerFromItem(selected) is ListBoxItem chosen) target = chosen;
        }
        else if (target is ListBoxItem { IsSelected: false } first) first.SetCurrentValue(ListBoxItem.IsSelectedProperty, true);
        target.Focus();
        Remember(target);
        // With some air around, so that what comes next is seen as well.
        target.BringIntoView(new Rect(-10, -70, target.ActualWidth + 20, target.ActualHeight + 140));
        Mark(target);
    }

    private static void Accept(Window window, Visual scope, FrameworkElement? focused)
    {
        switch (focused)
        {
            case null: if ((Again(scope) ?? First(scope)) is { } first) Go(first); break;
            case ButtonBase button: Click.Invoke(button, null); break;
            case ComboBox choice: choice.IsDropDownOpen = true; break;
            case TextBox { IsReadOnly: false } box: OpenLetters(box); break;
            case ListBoxItem item when !Send(item, Key.Enter): Move(scope, focused, PadButton.Right); break;
            case Border card: Send(card, Key.Enter); break;
        }
    }

    private static void OpenLetters(TextBox box)
    {
        Mark(null);
        letters = new PadKeyboard(box, Pad.Kind);
        letters.Closed += done =>
        {
            letters = null;
            // Done is also "search", or "choose the first one".
            if (done && box.IsVisible) Send(box, Key.Enter);
            Later(() => { if (InUse && ActiveWindow is { } window) Mark(Focused(ScopeOf(window))); });
        };
        letters.Open();
    }

    private static void Back(Window window, Visual scope)
    {
        Sounds.Play(Sounds.Kind.Back);
        if (scope is not Window && PopupOf(scope) is { } popup)
        {
            popup.SetCurrentValue(Popup.IsOpenProperty, false);
            return;
        }
        if (Send(Keyboard.FocusedElement as UIElement ?? window, Key.Escape)) return;
        if (Reachable(scope).OfType<Button>().FirstOrDefault(button => button.IsCancel) is { } cancel) Click.Invoke(cancel, null);
        else if (window is MainWindow main) main.PadCommand(PadButton.Back);
        else window.Close();
    }

    // The tabs of a page, or its list on the left.
    private static void Turn(Visual scope, int step)
    {
        var all = Reachable(scope);
        if (all.OfType<ListBoxItem>().Select(item => ItemsControl.ItemsControlFromItemContainer(item) as ListBox).FirstOrDefault(list => list?.Name == "CategoryList") is { SelectedIndex: >= 0 } sections)
        {
            sections.SelectedIndex = (sections.SelectedIndex + step + sections.Items.Count) % sections.Items.Count;
            sections.ScrollIntoView(sections.SelectedItem);
            sections.UpdateLayout();
            if (sections.ItemContainerGenerator.ContainerFromItem(sections.SelectedItem) is ListBoxItem now) Go(now);
        }
        else if (all.OfType<RadioButton>().GroupBy(tab => VisualTreeHelper.GetParent(tab)).FirstOrDefault(group => group.Count() > 1)?.ToList() is { } tabs)
        {
            var next = tabs[(tabs.FindIndex(tab => tab.IsChecked == true) + step + tabs.Count) % tabs.Count];
            next.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Go(next);
        }
        else return;
        Sounds.Play(Sounds.Kind.Choose);
    }

    // The right stick moves what is being read.
    private static void Scroll(double amount)
    {
        if (!Ours || ActiveWindow is not { } window || (window as MainWindow)?.PadScreen is not null || letters is not null) return;
        var scope = ScopeOf(window);
        var view = ViewOf(Focused(scope)) ?? Views(scope).OrderByDescending(one => one.ActualHeight * one.ActualWidth).FirstOrDefault();
        if (view is null) return;
        if (view.CanContentScroll) view.ScrollToVerticalOffset(view.VerticalOffset - amount * 0.5);
        else view.ScrollToVerticalOffset(view.VerticalOffset - amount * 34);
    }

    private static IEnumerable<ScrollViewer> Views(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { IsVisible: false }) continue;
            if (child is ScrollViewer { ScrollableHeight: > 0.5 } view) yield return view;
            foreach (var deeper in Views(child)) yield return deeper;
        }
    }

    private static void Mark(FrameworkElement? target)
    {
        if (target is not null && GetLit(target)) target = null;
        if (ReferenceEquals(ring?.AdornedElement, target) && target is not null) return;
        if (ring is not null) (VisualTreeHelper.GetParent(ring) as AdornerLayer)?.Remove(ring);
        ring = null;
        if (target is null || AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        ring = new Ring(target);
        layer.Add(ring);
    }

    // What already shows by itself that it is the chosen one needs no ring.
    public static readonly DependencyProperty LitProperty = DependencyProperty.RegisterAttached("Lit", typeof(bool), typeof(PadGuide), new PropertyMetadata(false));

    public static bool GetLit(DependencyObject target) => (bool)target.GetValue(LitProperty);
    public static void SetLit(DependencyObject target, bool value) => target.SetValue(LitProperty, value);

    // Around what the controller is on.
    private sealed class Ring : Adorner
    {
        public Ring(UIElement target) : base(target)
        {
            IsHitTestVisible = false;
            if (Motion.Enabled) BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(750)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        }

        protected override void OnRender(DrawingContext context)
        {
            var colour = (Brush)Application.Current.FindResource("MintBrush");
            var room = new Rect(AdornedElement.RenderSize);
            room.Inflate(1, 1);
            context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0x0C, 0x0D, 0x1A)), 6), room, 9, 9);
            context.DrawRoundedRectangle(null, new Pen(colour, 3), room, 9, 9);
        }
    }

    // The questions and the file dialogs of Windows only understand the keyboard. It is sent only to a window of this app.
    private static void PressNative(PadButton button)
    {
        if (!Ours)
        {
            Pad.Listen(false);
            return;
        }
        // A question of only yes or no does not listen to Escape.
        var question = GetForegroundWindow();
        if (button == PadButton.Back && GetDlgItem(question, 2) == 0 && GetDlgItem(question, 7) is var no && no != 0)
        {
            PostMessageW(question, 0x0111, 7, no);
            return;
        }
        byte key = button switch { PadButton.Left => 0x25, PadButton.Up => 0x26, PadButton.Right => 0x27, PadButton.Down => 0x28, PadButton.Accept => 0x0D, PadButton.Back => 0x1B, PadButton.Previous or PadButton.Next => 0x09, _ => 0 };
        if (key == 0) return;
        if (button == PadButton.Previous) keybd_event(0x10, 0, 0, 0);
        keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, 2, 0);
        if (button == PadButton.Previous) keybd_event(0x10, 0, 2, 0);
    }

    // What is in front belongs to this app, even if it is not one of its windows.
    private static bool Ours
    {
        get
        {
            _ = GetWindowThreadProcessId(GetForegroundWindow(), out var process);
            return process == Environment.ProcessId;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Place { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Place place);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern nint GetDlgItem(nint dialog, int id);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint window, uint message, nint first, nint second);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
}

// Letters on the screen to write in a box with the controller. The box keeps the focus, so what it finds is seen while writing.
internal sealed class PadKeyboard
{
    private static readonly string[] Lines = ["1234567890", "qwertyuiop", "asdfghjklñ", "zxcvbnm-_.", "áéíóúü:/'@"];
    private const string Shift = "⇧", Space = "Espacio", Erase = "⌫", Done = "Hecho";
    private readonly TextBox box;
    private readonly List<List<(string Words, Border Key, TextBlock Label)>> rows = [];
    private bool upper;
    private int row = 1, column;

    public PadKeyboard(TextBox box, PadKind kind)
    {
        this.box = box;
        upper = box.Text.Length == 0 && box.CharacterCasing != CharacterCasing.Lower;
        var all = new StackPanel();
        foreach (var line in Lines.Select(line => line.Select(letter => letter.ToString()).ToArray()).Append([Shift, Space, Erase, Done]))
        {
            var keys = new List<(string, Border, TextBlock)>();
            var panel = new UniformGrid { Rows = 1 };
            foreach (var words in line)
            {
                var label = new TextBlock { Text = words, FontSize = words.Length > 1 ? 14 : 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var key = new Border { Child = label, Height = 38, MinWidth = 40, CornerRadius = new CornerRadius(8), Margin = new Thickness(3) };
                keys.Add((words, key, label));
                panel.Children.Add(key);
            }
            rows.Add(keys);
            all.Children.Add(panel);
        }
        var hints = SofaGlyphs.Line([(PadButton.Accept, "Escribir"), (PadButton.Menu, "Borrar"), (PadButton.Favorite, "Espacio"), (PadButton.Search, "Hecho"), (PadButton.Back, "Cerrar")], kind);
        hints.LayoutTransform = new ScaleTransform(0.72, 0.72);
        hints.Margin = new Thickness(0, 8, 0, 2);
        all.Children.Add(hints);
        var sheet = new Border { Child = all, Width = 500, CornerRadius = new CornerRadius(16), Padding = new Thickness(12), Margin = new Thickness(8), BorderThickness = new Thickness(1.5), BorderBrush = Pieces.Glass(0x38), Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x1F, 0x35)),
            FlowDirection = FlowDirection.LeftToRight, LayoutTransform = TextSize.Transform() };
        AutomationProperties.SetName(sheet, "Teclado en pantalla");
        // Windows puts it above when it does not fit below.
        Popup = new Popup { Child = sheet, PlacementTarget = box, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = true, Focusable = false };
        Paint();
    }

    public Popup Popup { get; }
    // True when the player has finished writing, and not only left it.
    public event Action<bool>? Closed;

    public void Open()
    {
        box.Focus();
        box.CaretIndex = box.Text.Length;
        box.IsVisibleChanged += Gone;
        Popup.IsOpen = true;
    }

    public void Close() => End(false);

    private void Gone(object sender, DependencyPropertyChangedEventArgs e) => End(false);

    private void End(bool done)
    {
        if (!Popup.IsOpen) return;
        box.IsVisibleChanged -= Gone;
        Popup.IsOpen = false;
        Closed?.Invoke(done);
    }

    public void Press(PadButton button)
    {
        switch (button)
        {
            case PadButton.Left or PadButton.Right:
                column = (column + (button == PadButton.Left ? -1 : 1) + rows[row].Count) % rows[row].Count;
                break;
            case PadButton.Up or PadButton.Down:
                var next = (row + (button == PadButton.Up ? -1 : 1) + rows.Count) % rows.Count;
                // The last line has fewer and wider keys.
                column = Math.Clamp((int)((column + 0.5) / rows[row].Count * rows[next].Count), 0, rows[next].Count - 1);
                row = next;
                break;
            case PadButton.Accept: Use(rows[row][column].Words); break;
            case PadButton.Menu: Use(Erase); break;
            case PadButton.Favorite: Use(Space); break;
            case PadButton.Previous or PadButton.Next: upper = !upper; break;
            case PadButton.Search: End(true); return;
            case PadButton.Back: Sounds.Play(Sounds.Kind.Back); End(false); return;
        }
        if (!Popup.IsOpen) return;
        Sounds.Play(Sounds.Kind.Move);
        Paint();
    }

    private void Use(string words)
    {
        switch (words)
        {
            case Shift: upper = !upper; return;
            case Done: End(true); return;
            case Erase:
                if (box.SelectionLength > 0) box.SelectedText = "";
                else if (box.CaretIndex > 0)
                {
                    box.Select(box.CaretIndex - 1, 1);
                    box.SelectedText = "";
                }
                return;
        }
        var text = words == Space ? " " : upper ? words.ToUpperInvariant() : words;
        if (box.MaxLength > 0 && box.Text.Length - box.SelectionLength + text.Length > box.MaxLength) return;
        box.SelectedText = text;
        box.Select(box.SelectionStart + box.SelectionLength, 0);
        upper = false;
    }

    private void Paint()
    {
        var accent = (Brush)Application.Current.FindResource("MintBrush");
        for (var y = 0; y < rows.Count; y++)
            for (var x = 0; x < rows[y].Count; x++)
            {
                var (words, key, label) = rows[y][x];
                var on = y == row && x == column;
                key.Background = on ? accent : words == Shift && upper ? Pieces.Glass(0x50) : Pieces.Glass(0x14);
                label.Foreground = on ? new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x22)) : Brushes.White;
                if (words.Length == 1 && words is not (Shift or Erase)) label.Text = upper ? words.ToUpperInvariant() : words;
            }
    }
}
