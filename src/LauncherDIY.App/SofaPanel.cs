using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Something that opens over the sofa mode and takes its buttons. Everything in it is drawn for a screen 1080 high.
internal abstract class SofaPanel : Grid
{
    protected SofaPanel(double dark = 0.72) => Background = new SolidColorBrush(Color.FromArgb((byte)(dark * 255), 0x0C, 0x0D, 0x1A));

    // What each button does here, for the line at the bottom.
    public abstract IReadOnlyList<(PadButton Button, string Words)> Hints { get; }
    // With a real keyboard, when it is not the same.
    public virtual IReadOnlyList<(PadButton Button, string Words)> KeyHints => Hints;
    public abstract void Press(PadButton button);
    // A letter of the keyboard. False when it is not wanted, and then it is the button it stands for.
    public virtual bool Type(Key key) => false;

    public event Action? Closed;
    protected void Close() => Closed?.Invoke();

    // A grid says nothing to a screen reader by itself.
    protected override AutomationPeer OnCreateAutomationPeer() => new Named(this);

    private sealed class Named(SofaPanel panel) : FrameworkElementAutomationPeer(panel)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;
        protected override bool IsControlElementCore() => true;
    }

    protected static Border Sheet(UIElement child, double width) => new() { Child = child, Width = width, CornerRadius = new CornerRadius(26), Padding = new Thickness(34, 28, 34, 32), VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1D, 0x1F, 0x35)), BorderBrush = Glass(0x26), BorderThickness = new Thickness(1.5) };

    protected static void Light(Border row, bool on, Brush accent)
    {
        row.Background = on ? accent : Glass(0x12);
        foreach (var shape in LogicalTreeHelper.GetChildren(row).OfType<DockPanel>().SelectMany(panel => panel.Children.OfType<Path>())) shape.Fill = on ? new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x22)) : shape.Tag as Brush;
        foreach (var text in Texts(row)) text.Foreground = on ? new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x22)) : (Brush)Application.Current.FindResource(text.Tag as string ?? "TextBrush");
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is TextBlock text) yield return text;
            foreach (var deeper in Texts(child)) yield return deeper;
        }
    }
}

// The drawings of the buttons, of the controller in use.
internal static class SofaGlyphs
{
    public static StackPanel Line(IEnumerable<(PadButton Button, string Words)> hints, PadKind kind)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (button, words) in hints)
        {
            var glyph = Of(button, kind);
            glyph.Margin = new Thickness(20, 0, 9, 0);
            line.Children.Add(glyph);
            var text = Text(words, 18, "TextBrush");
            text.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(text);
        }
        AutomationProperties.SetName(line, string.Join(", ", hints.Select(hint => hint.Words)));
        return line;
    }

    // The ones that are held at once.
    public static StackPanel Together(IReadOnlyList<PadButton> buttons, PadKind kind)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var button in buttons)
        {
            if (line.Children.Count > 0) line.Children.Add(Text("+", 18, "MutedBrush", margin: new Thickness(7, 0, 7, 0)));
            line.Children.Add(Of(button, kind));
        }
        AutomationProperties.SetName(line, Words(buttons, kind));
        return line;
    }

    public static string Words(IReadOnlyList<PadButton> buttons, PadKind kind)
    {
        var names = buttons.Select(button => NameOf(button, kind)).ToList();
        return names.Count < 2 ? string.Concat(names) : string.Join(", ", names.SkipLast(1)) + " y " + names[^1];
    }

    private static string NameOf(PadButton button, PadKind kind) => kind == PadKind.PlayStation
        ? button switch { PadButton.Accept => "✕", PadButton.Back => "○", PadButton.Menu => "□", PadButton.Favorite => "△", PadButton.Previous => "L1", PadButton.Next => "R1", PadButton.LeftTrigger => "L2", PadButton.RightTrigger => "R2",
            PadButton.LeftStick => "L3", PadButton.RightStick => "R3", PadButton.Search => "OPTIONS", PadButton.Sofa => "SHARE", _ => button.ToString() }
        : button switch { PadButton.Accept => "A", PadButton.Back => "B", PadButton.Menu => "X", PadButton.Favorite => "Y", PadButton.Previous => "LB", PadButton.Next => "RB", PadButton.LeftTrigger => "LT", PadButton.RightTrigger => "RT",
            PadButton.LeftStick => "LS", PadButton.RightStick => "RS", PadButton.Search => "☰", PadButton.Sofa => "⧉", _ => button.ToString() };

    public static FrameworkElement Of(PadButton button, PadKind kind)
    {
        if (button > PadButton.Sofa) return Key(NameOf(button, kind));
        if (kind == PadKind.Keyboard)
            return Key(button switch { PadButton.Accept => "Intro", PadButton.Back => "Esc", PadButton.Favorite => "F", PadButton.Menu => "X", PadButton.Search => "B", PadButton.Sofa => "F11", PadButton.Previous => "Re Pág", PadButton.Next => "Av Pág",
                PadButton.Left or PadButton.Right => "← →", _ => "↑ ↓" });
        if (button is PadButton.Left or PadButton.Right) return Key("◄ ►");
        if (button is PadButton.Up or PadButton.Down) return Key("▲ ▼");
        if (button is PadButton.Previous) return Key(kind == PadKind.Xbox ? "LB" : "L1");
        if (button is PadButton.Next) return Key(kind == PadKind.Xbox ? "RB" : "R1");
        if (button is PadButton.Search) return Key(kind == PadKind.Xbox ? "☰" : "OPTIONS");
        if (button is PadButton.Sofa) return Key(kind == PadKind.Xbox ? "⧉" : "SHARE");
        var face = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Center };
        if (kind == PadKind.Xbox)
        {
            var (letter, tone) = button switch { PadButton.Accept => ("A", "#74C657"), PadButton.Back => ("B", "#E8605A"), PadButton.Menu => ("X", "#4F97E8"), _ => ("Y", "#EFC23F") };
            face.Children.Add(new Ellipse { Fill = (Brush)new BrushConverter().ConvertFromString(tone)! });
            face.Children.Add(new TextBlock { Text = letter, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x14, 0x22)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            return face;
        }
        var (shape, colour) = button switch
        {
            PadButton.Accept => ("M10,10 L22,22 M22,10 L10,22", "#9CBCF5"), PadButton.Back => ("M16,9 A7,7 0 1 1 15.99,9 Z", "#F39393"),
            PadButton.Menu => ("M10,10 H22 V22 H10 Z", "#EBA6D8"), _ => ("M16,8.5 L23.4,21 H8.6 Z", "#86DDBE"),
        };
        face.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x23, 0x26, 0x3C)), Stroke = Glass(0x50), StrokeThickness = 1.5 });
        face.Children.Add(new Path { Data = Geometry.Parse(shape), Stroke = (Brush)new BrushConverter().ConvertFromString(colour)!, StrokeThickness = 2.6, StrokeLineJoin = PenLineJoin.Round });
        return face;
    }

    private static Border Key(string words) => new() { CornerRadius = new CornerRadius(8), MinWidth = 32, Height = 32, Padding = new Thickness(9, 0, 9, 1), Background = Glass(0x22), BorderBrush = Glass(0x50), BorderThickness = new Thickness(1.5),
        VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = words, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
}

// A question or a list of things to do. The answer is the position chosen, or -1.
internal sealed class SofaMenu : SofaPanel
{
    public sealed record Option(string Words, string Detail = "", bool Enabled = true);

    private readonly List<Border> rows = [];
    private readonly IReadOnlyList<Option> options;
    private readonly Brush accent;
    private int at;

    public SofaMenu(string title, string text, IReadOnlyList<Option> options, Brush accent, int start = 0)
    {
        (this.options, this.accent) = (options, accent);
        AutomationProperties.SetName(this, title);
        var all = new StackPanel();
        all.Children.Add(Text(title, 31, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 4, 2)));
        if (text.Length > 0) all.Children.Add(Text(text, 18, "MutedBrush", margin: new Thickness(4, 4, 4, 4)));
        for (var i = 0; i < options.Count; i++)
        {
            var (index, option) = (i, options[i]);
            var words = new StackPanel { Children = { Text(option.Words, 21, "TextBrush", FontWeights.SemiBold) } };
            if (option.Detail.Length > 0)
            {
                var detail = Text(option.Detail, 15.5, "MutedBrush");
                detail.Tag = "MutedBrush";
                words.Children.Add(detail);
            }
            var row = new Border { Child = words, CornerRadius = new CornerRadius(13), Padding = new Thickness(20, 11, 20, 12), Margin = new Thickness(0, 9, 0, 0), Cursor = Cursors.Hand, Opacity = option.Enabled ? 1 : 0.45 };
            AutomationProperties.SetName(row, option.Words);
            row.MouseEnter += (_, _) => Go(index);
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; Go(index); Press(PadButton.Accept); };
            rows.Add(row);
            all.Children.Add(row);
        }
        Children.Add(Sheet(all, 660));
        at = Math.Clamp(start, 0, options.Count - 1);
        Paint();
    }

    public event Action<int>? Chosen;
    public override IReadOnlyList<(PadButton, string)> Hints => [(PadButton.Accept, "Elegir"), (PadButton.Back, "Cancelar")];

    public override void Press(PadButton button)
    {
        switch (button)
        {
            case PadButton.Up: Go((at - 1 + rows.Count) % rows.Count); break;
            case PadButton.Down: Go((at + 1) % rows.Count); break;
            case PadButton.Accept when options[at].Enabled: Finish(at); break;
            case PadButton.Back or PadButton.Menu: Finish(-1); break;
        }
    }

    private void Finish(int answer)
    {
        Sounds.Play(answer < 0 ? Sounds.Kind.Back : Sounds.Kind.Choose);
        Close();
        Chosen?.Invoke(answer);
    }

    private void Go(int next)
    {
        if (next == at) return;
        at = next;
        Sounds.Play(Sounds.Kind.Move);
        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < rows.Count; i++) Light(rows[i], i == at, accent);
    }
}

// Letters on the screen, and what is found with them beside.
internal sealed class SofaKeyboard : SofaPanel
{
    public sealed record Found(string Title, string Detail, ImageSource? Picture, Geometry? Shape, object Value);

    private const int Columns = 7, Most = 8;
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private readonly Func<string, IReadOnlyList<Found>> find;
    private readonly Brush accent;
    private readonly List<Border> keys = [];
    private readonly StackPanel list = new();
    private readonly TextBlock typed = Text("", 27, "TextBrush", FontWeights.SemiBold);
    private readonly string hint;
    private IReadOnlyList<Found> found = [];
    private string text = "";
    private int key;
    // Of the results; -1 while the letters have the buttons.
    private int row = -1;

    public SofaKeyboard(string title, string hint, Brush accent, Func<string, IReadOnlyList<Found>> find)
    {
        (this.find, this.accent, this.hint) = (find, accent, hint);
        AutomationProperties.SetName(this, title);
        AutomationProperties.SetLiveSetting(typed, AutomationLiveSetting.Polite);
        var pad = new System.Windows.Controls.Primitives.UniformGrid { Columns = Columns, Margin = new Thickness(-5, 14, 25, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (var words in Letters.Select(letter => letter.ToString()).Append("␣").Append("⌫"))
        {
            var index = keys.Count;
            var label = Text(words, 25, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center);
            label.VerticalAlignment = VerticalAlignment.Center;
            var one = new Border { Child = label, Width = 66, Height = 60, CornerRadius = new CornerRadius(12), Margin = new Thickness(5), Cursor = Cursors.Hand };
            AutomationProperties.SetName(one, words == "␣" ? "Espacio" : words == "⌫" ? "Borrar" : words);
            one.MouseLeftButtonUp += (_, e) => { e.Handled = true; (row, key) = (-1, index); Press(PadButton.Accept); };
            keys.Add(one);
            pad.Children.Add(one);
        }
        var field = new Border { Child = typed, CornerRadius = new CornerRadius(13), Background = Glass(0x14), BorderBrush = Glass(0x30), BorderThickness = new Thickness(1.5), Padding = new Thickness(18, 9, 18, 11) };
        var body = new DockPanel();
        DockPanel.SetDock(pad, Dock.Left);
        body.Children.Add(pad);
        body.Children.Add(new StackPanel { Margin = new Thickness(0, 14, 0, 0), MinHeight = 580, Children = { list } });
        Children.Add(Sheet(new StackPanel { Children = { Text(title, 31, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 12)), field, body } }, 1220));
        Find();
    }

    public event Action<object>? Chosen;
    public override IReadOnlyList<(PadButton, string)> Hints =>
        [(PadButton.Accept, row < 0 ? "Escribir" : "Elegir"), (PadButton.Menu, "Borrar"), (PadButton.Favorite, "Espacio"), (PadButton.Next, row < 0 ? "Ir a los resultados" : "Volver a las letras"), (PadButton.Back, "Cerrar")];
    public override IReadOnlyList<(PadButton, string)> KeyHints => [(PadButton.Down, "Mover"), (PadButton.Accept, row < 0 ? "Escribir" : "Elegir"), (PadButton.Back, "Cerrar")];
    public event Action? HintsChanged;

    public override bool Type(Key pressed)
    {
        if (pressed is >= Key.A and <= Key.Z) Add(((char)('A' + (pressed - Key.A))).ToString());
        else if (pressed is >= Key.D0 and <= Key.D9) Add((pressed - Key.D0).ToString());
        else if (pressed is >= Key.NumPad0 and <= Key.NumPad9) Add((pressed - Key.NumPad0).ToString());
        else if (pressed == Key.Space) Add(" ");
        else if (pressed == Key.Back) Erase();
        else return false;
        // With a real keyboard, the arrows and Enter go to what is found.
        if (found.Count > 0) Turn(0);
        return true;
    }

    public override void Press(PadButton button)
    {
        switch (button)
        {
            case PadButton.Back: Sounds.Play(Sounds.Kind.Back); Close(); return;
            case PadButton.Menu: Erase(); return;
            case PadButton.Favorite: Add(" "); return;
            case PadButton.Previous or PadButton.Next: Turn(row < 0 && found.Count > 0 ? 0 : -1); return;
        }
        if (row >= 0)
        {
            switch (button)
            {
                case PadButton.Up: Turn(Math.Max(0, row - 1)); break;
                case PadButton.Down: Turn(Math.Min(found.Count - 1, row + 1)); break;
                case PadButton.Left: Turn(-1); break;
                case PadButton.Accept:
                    var value = found[row].Value;
                    Sounds.Play(Sounds.Kind.Choose);
                    Close();
                    Chosen?.Invoke(value);
                    break;
            }
            return;
        }
        var next = button switch { PadButton.Left => key % Columns == 0 ? key : key - 1, PadButton.Right => key + 1, PadButton.Up => key - Columns, PadButton.Down => key + Columns, _ => key };
        if (button == PadButton.Accept)
        {
            if (key < Letters.Length) Add(Letters[key].ToString());
            else if (key == Letters.Length) Add(" ");
            else Erase();
        }
        // From the last column, to what is found.
        else if (button == PadButton.Right && (key % Columns == Columns - 1 || next >= keys.Count))
        {
            if (found.Count > 0) Turn(0);
        }
        else if (next >= 0 && next != key)
        {
            key = Math.Min(next, keys.Count - 1);
            Sounds.Play(Sounds.Kind.Move);
            Paint();
        }
    }

    private void Turn(int to)
    {
        if (to == row) return;
        row = to;
        Sounds.Play(Sounds.Kind.Move);
        Paint();
        HintsChanged?.Invoke();
    }

    private void Add(string letter)
    {
        if (text.Length >= 24 || letter == " " && (text.Length == 0 || text[^1] == ' ')) return;
        text += letter;
        Find();
    }

    private void Erase()
    {
        if (text.Length == 0) return;
        text = text[..^1];
        Find();
    }

    private void Find()
    {
        typed.Text = text.Length == 0 ? hint : text + "▏";
        typed.Opacity = text.Length == 0 ? 0.55 : 1;
        found = find(text.Trim()).Take(Most).ToList();
        if (row >= found.Count) row = found.Count - 1;
        list.Children.Clear();
        if (found.Count == 0) list.Children.Add(Text(text.Length == 0 ? "Escribe con las letras y elige aquí." : "No hay nada con ese nombre.", 19, "MutedBrush", margin: new Thickness(8, 12, 0, 0)));
        foreach (var (one, index) in found.Select((one, index) => (one, index)))
        {
            FrameworkElement picture = one.Shape is not null ? new Path { Data = one.Shape, Tag = one.Value is GameRow game ? game.Accent : accent, Stretch = Stretch.Uniform, Width = 34, Height = 34 } : new Image { Source = one.Picture, Width = 46, Height = 46 };
            picture.Margin = new Thickness(0, 0, 16, 0);
            DockPanel.SetDock(picture, Dock.Left);
            var name = Pieces.Line(one.Title, 20, "TextBrush", FontWeights.SemiBold);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
            if (one.Detail.Length > 0)
            {
                var detail = Text(one.Detail, 14.5, "MutedBrush");
                detail.Tag = "MutedBrush";
                words.Children.Add(detail);
            }
            var line = new Border { Child = new DockPanel { Children = { picture, words } }, Height = 65, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 0, 7), Cursor = Cursors.Hand };
            AutomationProperties.SetName(line, one.Title);
            line.MouseLeftButtonUp += (_, e) => { e.Handled = true; row = index; Press(PadButton.Accept); };
            list.Children.Add(line);
        }
        Paint();
    }

    private void Paint()
    {
        for (var i = 0; i < keys.Count; i++) Light(keys[i], row < 0 && i == key, accent);
        for (var i = 0; i < found.Count; i++) Light((Border)list.Children[i], i == row, accent);
    }
}
