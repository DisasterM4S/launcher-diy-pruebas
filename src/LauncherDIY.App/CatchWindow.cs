using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;
using Path = System.Windows.Shapes.Path;

namespace LauncherDIY.App;

// Which Poké Ball to throw. A window of its own, so it can stay beside the game.
internal sealed class CatchWindow : Window
{
    private sealed record Kind(ushort Species, string Name, string Folded, ImageSource? Sprite);

    private const int MostFound = 5, Throws = 5;
    private readonly Func<CatchOdds?> read;
    private readonly Func<DateTime> savedAt;
    private readonly List<Kind> kinds;
    private readonly TextBox search = new() { FontSize = 16, Padding = new Thickness(9, 7, 9, 8), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly TextBlock hint;
    private readonly ListBox found = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
    private readonly Image sprite = new() { Width = 72, Height = 72, Margin = new Thickness(-4, -4, 8, -4) };
    private readonly Slider level = new() { Minimum = 1, Maximum = 100, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, TickFrequency = 1 };
    private readonly Slider health = new() { Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 10, IsSnapToTickEnabled = true, TickFrequency = 1, Value = 100 };
    private readonly Slider turn = new() { Minimum = 1, Maximum = 31, SmallChange = 1, LargeChange = 5, IsSnapToTickEnabled = true, TickFrequency = 1, Value = 1 };
    private readonly TextBlock levelText = Text("", 13, "TextBrush", FontWeights.SemiBold), healthText = Text("", 13, "TextBrush", FontWeights.SemiBold), turnText = Text("", 13, "TextBrush", FontWeights.SemiBold);
    private readonly ComboBox state;
    private readonly CheckBox dark, water, owned, behind, alpha, high, outbreak, baited;
    private readonly ComboBox mood;
    internal static readonly string[] Moods = ["Tranquilo, sin haberte visto", "Receloso: se ha parado a mirar", "Te ha visto, huye o estás en combate", "Comiendo", "Comiendo un pastel", "Dormido", "Aturdido"];
    private readonly StackPanel results = new();
    private readonly ScrollViewer scroll;
    private CatchOdds odds;
    private Kind? chosen;
    private DateTime shownSave;
    private bool updating;

    public CatchWindow(string game, CatchOdds odds, int startLevel, Func<CatchOdds?> read, Func<DateTime> savedAt)
    {
        (this.odds, this.read, this.savedAt) = (odds, read, savedAt);
        shownSave = savedAt();
        Title = "Calculadora de captura";
        (Width, Height, MinWidth, MinHeight) = (450, Math.Min(760, SystemParameters.WorkArea.Height - 20), 380, 420);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        kinds = Enumerable.Range(1, odds.LastSpecies).Select(species => (Id: (ushort)species, Name: PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.Spanish)))
            .Select(one => new Kind(one.Id, one.Name, SearchPalette.Fold(one.Name), null)).ToList();
        level.Value = Math.Clamp(startLevel, 1, 100);

        var all = new StackPanel { Margin = new Thickness(18, 14, 14, 16) };
        var name = Line(game, 12.5, "MutedBrush");
        var front = new CheckBox { Content = "Siempre _delante", VerticalAlignment = VerticalAlignment.Center, ToolTip = "Se queda encima del emulador mientras juegas." };
        front.SetResourceReference(ForegroundProperty, "TextBrush");
        front.Click += (_, _) => Topmost = front.IsChecked == true;
        DockPanel.SetDock(front, Dock.Right);
        all.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { front, name } });

        hint = Text("¿Qué Pokémon tienes delante?", 16, "MutedBrush", margin: new Thickness(12, 7, 0, 0));
        hint.IsHitTestVisible = false;
        search.SetResourceReference(ForegroundProperty, "TextBrush");
        search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        AutomationProperties.SetName(search, "Pokémon");
        AutomationProperties.SetName(found, "Pokémon encontrados");
        var line = new Border { Child = new Grid { Children = { search, hint } }, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
        line.SetResourceReference(Border.BackgroundProperty, "SidebarBrush");
        line.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
        sprite.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(sprite, Dock.Left);
        all.Children.Add(new DockPanel { MinHeight = 64, Children = { sprite, line } });
        found.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "GameRow");
        all.Children.Add(found);

        state = new ComboBox { ItemsSource = new[] { "Sin problemas de estado", "Dormido o congelado", "Paralizado, quemado o envenenado" }[..(odds.IsHisui ? 1 : 3)].Concat(odds.IsHisui ? ["Con un problema de estado"] : Array.Empty<string>()).ToList(), SelectedIndex = 0, Margin = new Thickness(0, 6, 0, 2) };
        AutomationProperties.SetName(state, "Estado");
        all.Children.Add(Field("Vida", healthText, health));
        all.Children.Add(Field("Nivel", levelText, level));
        all.Children.Add(state);
        mood = new ComboBox { ItemsSource = Moods, SelectedIndex = 0, Margin = new Thickness(0, 6, 0, 2) };
        AutomationProperties.SetName(mood, "Qué está haciendo");
        if (odds.IsHisui) all.Children.Add(mood);
        else if (odds.Generation >= 3) all.Children.Add(Field("Turno", turnText, turn));
        CheckBox Box(string words)
        {
            var box = new CheckBox { Content = words, Margin = new Thickness(0, 5, 16, 3) };
            box.SetResourceReference(ForegroundProperty, "TextBrush");
            box.Click += (_, _) => Recompute();
            return box;
        }
        dark = Box("De _noche o en cueva");
        water = Box(odds.Generation == 3 ? "_Buceando" : "_En el agua o pescando");
        owned = Box("Ya lo _tengo");
        behind = Box("Por la _espalda");
        alpha = Box("Es _alfa");
        high = Box("_Vuela muy alto");
        outbreak = Box("Aparición _masiva");
        baited = Box("Ha comido una _Baya Frambu");
        var boxes = new WrapPanel();
        if (odds.IsHisui) foreach (var box in new[] { behind, alpha, high, outbreak, baited }) boxes.Children.Add(box);
        else if (odds.Generation >= 4) boxes.Children.Add(dark);
        if (odds.Generation >= 3 && !odds.IsHisui) { boxes.Children.Add(water); boxes.Children.Add(owned); }
        all.Children.Add(boxes);
        AutomationProperties.SetLiveSetting(results, AutomationLiveSetting.Polite);
        all.Children.Add(results);
        Content = scroll = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

        foreach (var slider in new[] { level, health, turn }) slider.ValueChanged += (_, _) => Recompute();
        state.SelectionChanged += (_, _) => Recompute();
        mood.SelectionChanged += (_, _) => Recompute();
        search.TextChanged += (_, _) => { if (!updating) Find(); };
        search.GotKeyboardFocus += (_, _) => search.SelectAll();
        search.PreviewKeyDown += SearchKey;
        found.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(found, source) is ListBoxItem { Tag: Kind kind }) Choose(kind);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && found.Visibility != Visibility.Visible) { e.Handled = true; Close(); } };
        Activated += async (_, _) => await ReadAgain();
        Loaded += (_, _) => search.Focus();
        Recompute();
    }

    public void Pick(string name)
    {
        if (kinds.FirstOrDefault(kind => kind.Folded == SearchPalette.Fold(name)) is { } one) Choose(one);
    }

    private static StackPanel Field(string words, TextBlock value, Slider slider)
    {
        AutomationProperties.SetName(slider, words);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(value, Dock.Right);
        return new StackPanel { Margin = new Thickness(0, 7, 0, 0), Children = { new DockPanel { Children = { value, Text(words, 13, "MutedBrush") } }, slider } };
    }

    // The bag and the Pokédex change when the player saves.
    private async Task ReadAgain()
    {
        if (savedAt() is var now && now == shownSave) return;
        shownSave = now;
        if (await Task.Run(read) is not { } fresh) return;
        odds = fresh;
        if (chosen is not null) owned.IsChecked = odds.Owns(chosen.Species);
        Recompute();
    }

    private void SearchKey(object sender, KeyEventArgs e)
    {
        if (found.Visibility != Visibility.Visible) return;
        switch (e.Key)
        {
            case Key.Escape: found.Visibility = Visibility.Collapsed; break;
            case Key.Enter when found.SelectedItem is ListBoxItem { Tag: Kind kind }: Choose(kind); break;
            case Key.Down or Key.Up when found.Items.Count > 0:
                found.SelectedIndex = Math.Clamp(found.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, found.Items.Count - 1);
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Find()
    {
        hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var typed = SearchPalette.Fold(search.Text.Trim());
        found.Items.Clear();
        if (typed.Length > 0)
            foreach (var kind in kinds.Where(kind => kind.Folded.Contains(typed, StringComparison.Ordinal)).OrderByDescending(kind => kind.Folded.StartsWith(typed, StringComparison.Ordinal)).ThenBy(kind => kind.Species).Take(MostFound))
            {
                var picture = new Image { Source = EvolutionPage.Sprite(kind.Species), Width = 38, Height = 38, Margin = new Thickness(0, -6, 8, -6) };
                var label = Text(kind.Name, 14, "TextBrush");
                label.VerticalAlignment = VerticalAlignment.Center;
                var item = new ListBoxItem { Tag = kind, Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, label } } };
                AutomationProperties.SetName(item, kind.Name);
                found.Items.Add(item);
            }
        found.SelectedIndex = found.Items.Count > 0 ? 0 : -1;
        found.Visibility = found.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Choose(Kind kind)
    {
        chosen = kind;
        updating = true;
        search.Text = kind.Name;
        updating = false;
        search.SelectAll();
        hint.Visibility = found.Visibility = Visibility.Collapsed;
        sprite.Source = EvolutionPage.Sprite(kind.Species);
        sprite.Visibility = Visibility.Visible;
        owned.IsChecked = odds.Owns(kind.Species);
        Recompute();
    }

    private void Recompute()
    {
        levelText.Text = $"{level.Value:0}";
        healthText.Text = health.Value < 1 ? "1 PS" : $"{health.Value:0} %";
        turnText.Text = turn.Value > 30 ? "Más de 30" : turn.Value < 2 ? "El primero" : $"{turn.Value:0}";
        results.Children.Clear();
        if (chosen is null)
        {
            results.Children.Add(new Border { Margin = new Thickness(-4, 10, -4, 0), Child = Empty("Escribe su nombre y te digo qué Ball lanzar. Tus Balls y tu Pokédex se leen de tu último guardado.") });
            return;
        }
        var target = new CatchOdds.Target(chosen.Species, (int)level.Value, health.Value / 100, (CatchState)state.SelectedIndex, (int)turn.Value, dark.IsChecked == true, water.IsChecked == true, owned.IsChecked == true)
            { Mood = (CatchMood)mood.SelectedIndex, Behind = behind.IsChecked == true, Alpha = alpha.IsChecked == true, High = high.IsChecked == true, Outbreak = outbreak.IsChecked == true, Baited = baited.IsChecked == true };
        var chances = odds.Of(target);
        var (best, any) = Best(chances);
        results.Children.Add(Advice(odds, best, any));
        foreach (var chance in chances) results.Children.Add(Row(chance, any));
        var notes = new List<string> { "Las demás Balls valen lo mismo que una Poké Ball." };
        if (odds.Generation == 2) notes[0] = "No cuenta las Balls de Bonguri. En este juego solo ayuda dormirlo o congelarlo.";
        if (odds.Generation == 4 || odds.Generation == 7) notes[0] = "No cuenta las Balls de Bonguri; las demás valen lo mismo que una Poké Ball.";
        if (odds.IsHisui) notes[0] = (odds.Rank is { } rank ? $"Cuenta con tu rango, {rank}: los de más nivel que él se resisten más." : "No cuenta con tu rango, que no he podido leer.") + " En combate es un cálculo aproximado.";
        if (odds.Generation == 1) notes[0] = "En este juego, a veces una Super Ball es mejor que una Ultra Ball.";
        if (odds.Easier) notes.Add("Cuenta con «Facilitar capturas», que lleva esta variante.");
        if (!odds.BagKnown) notes.Add("No he podido leer tu mochila: guarda dentro del juego para ver cuántas llevas.");
        results.Children.Add(Text(string.Join(" ", notes), 12, "MutedBrush", margin: new Thickness(2, 10, 0, 0)));
    }

    // The one to throw, and whether the player carries any. The Master Ball is theirs to decide: it is only told when nothing else is at hand.
    internal static (CatchOdds.Chance Best, bool Carried) Best(IReadOnlyList<CatchOdds.Chance> chances)
    {
        var carried = chances.Where(chance => chance.Have > 0).ToList();
        return (carried.FirstOrDefault(chance => chance.Ball != CatchBall.Master) ?? (carried.Count > 0 ? carried[0] : chances[0]), carried.Count > 0);
    }

    internal static Border Advice(CatchOdds odds, CatchOdds.Chance best, bool carried)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text(carried ? "De las que llevas, lanza" : odds.BagKnown ? "No llevas Balls. La mejor sería" : "La mejor es", 12.5, "MutedBrush"));
        words.Children.Add(Text($"{best.Name}: {Percent(best.Each)}", 20, "TextBrush", FontWeights.SemiBold));
        if (best is { Each: < 1, Ball: not CatchBall.Veloz })
            words.Children.Add(Text($"Con {Throws} seguidas, {Percent(1 - Math.Pow(1 - best.Each, Throws))}.", 12.5, "MutedBrush"));
        else if (best.Ball == CatchBall.Veloz && best.Each < 1) words.Children.Add(Text("Solo en el primer turno.", 12.5, "MutedBrush"));
        var ball = Picture(best.Ball, 40);
        ball.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(ball, Dock.Left);
        var panel = Panel(new DockPanel { Children = { ball, words } });
        panel.Margin = new Thickness(0, 10, 0, 8);
        panel.SetResourceReference(Border.BorderBrushProperty, "MintBrush");
        return panel;
    }

    internal static DockPanel Row(CatchOdds.Chance chance, bool carrying)
    {
        var ball = Picture(chance.Ball, 22);
        ball.Margin = new Thickness(2, 0, 10, 0);
        DockPanel.SetDock(ball, Dock.Left);
        var percent = Text(Percent(chance.Each), 14, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Right);
        (percent.Width, percent.VerticalAlignment) = (58, VerticalAlignment.Center);
        DockPanel.SetDock(percent, Dock.Right);
        var detail = string.Join(" · ", new[] { chance.Have switch { null => "", 0 => "no llevas", var have => $"llevas {have}" }, chance.Note }.Where(part => part.Length > 0));
        var name = Text(chance.Name, 13.5, "TextBrush", FontWeights.SemiBold);
        var words = new StackPanel { Children = { name } };
        if (detail.Length > 0) words.Children.Add(Text(detail, 12, "MutedBrush"));
        var track = Track(Math.Max(chance.Each, 0.005), 1);
        track.Margin = new Thickness(0, 3, 0, 0);
        words.Children.Add(track);
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 4), Opacity = carrying && chance.Have == 0 ? 0.5 : 1, Children = { ball, percent, words } };
        AutomationProperties.SetName(row, $"{chance.Name}, {Percent(chance.Each)}. {detail}");
        return row;
    }

    private static string Percent(double part) => part >= 1 ? "100 %" : part >= 0.995 ? "99 %" : part < 0.1 ? (part * 100).ToString("0.0", Spanish) + " %" : $"{part * 100:0} %";

    // Drawn like the icons of the bag: its upper half says which one it is.
    private static Viewbox Picture(CatchBall ball, double size)
    {
        var tone = (Color)ColorConverter.ConvertFromString(ball switch
        {
            CatchBall.Super => "#4C8DE8", CatchBall.Ultra => "#3A3A44", CatchBall.Master => "#8E55C7", CatchBall.Malla => "#3FA9B5", CatchBall.Nido => "#6FAE4A", CatchBall.Buceo => "#5AB4E8",
            CatchBall.Acopio => "#E8813C", CatchBall.Turno => "#B9BDC9", CatchBall.Ocaso => "#2F6B45", CatchBall.Veloz => "#E9C22F", CatchBall.Ente => "#3357C4",
            CatchBall.Pluma => "#8CC7EE", CatchBall.Ala => "#4E9BD8", CatchBall.Aero => "#2C6FB7", CatchBall.Peso => "#8A8F9C", CatchBall.Kilo => "#646977", CatchBall.Quintal => "#3F4350", _ => "#E8504F",
        });
        var ink = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x3A));
        var drawing = new Grid { Width = 48, Height = 48 };
        drawing.Children.Add(new Ellipse { Fill = Brushes.White });
        drawing.Children.Add(new Path { Data = Geometry.Parse("M0,24 A24,24 0 0 1 48,24 Z"), Fill = new SolidColorBrush(tone) });
        if (ball == CatchBall.Ultra) drawing.Children.Add(new Path { Data = Geometry.Parse("M9,8 L15,4 V24 H9 Z M39,8 L33,4 V24 H39 Z"), Fill = new SolidColorBrush(Color.FromRgb(0xF2, 0xC9, 0x3B)) });
        drawing.Children.Add(new Rectangle { Height = 4, Fill = ink, VerticalAlignment = VerticalAlignment.Center });
        drawing.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.5 });
        drawing.Children.Add(new Ellipse { Width = 17, Height = 17, Fill = Brushes.White, Stroke = ink, StrokeThickness = 4 });
        return new Viewbox { Child = drawing, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
    }
}
