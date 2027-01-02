using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «Editar Pokémon de las cajas»: the EVs of each one, up and down, and all the changes to the save at once.
internal sealed partial class BoxesPage
{
    private bool Levels => boxes.IsLegends;
    private string Evs => Levels ? "niveles de esfuerzo" : "EVs";
    private int LeastOf(PokemonBoxes.Mon mon, int stat) => PokemonEvs.Least(mon, stat, boxes.EvRules);

    private string Waiting() => pending.Count == 1 ? "Hay 1 Pokémon" : $"Hay {pending.Count} Pokémon";

    private void BuildBar()
    {
        bar.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        bar.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        told.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(told, AutomationLiveSetting.Polite);
        var line = new DockPanel();
        foreach (var button in new[] { keep, drop })
        {
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
        }
        line.Children.Add(told);
        bar.Child = line;
        keep.Click += async (_, _) => await Keep();
        drop.Click += (_, _) =>
        {
            pending.Clear();
            foreach (var draw in marks.Values) draw();
            side.Child = Sheet(boxes.All[chosen]);
            ShowBar("Cambios descartados.");
            cells.GetValueOrDefault(chosen)?.Focus();
        };
    }

    // Words: what has just happened, when nothing is waiting to be saved.
    private void ShowBar(string? words = null)
    {
        bar.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        keep.IsEnabled = drop.IsEnabled = pending.Count > 0 && !writing;
        told.Text = words ?? (pending.Count > 0 ? $"{Waiting()} con cambios sin guardar." : $"Elige un Pokémon y mueve sus {Evs}. Antes de guardar se hace una copia de tu partida.");
    }

    private void StartEditing()
    {
        editing = true;
        heading.Text = "Editar Pokémon de las cajas";
        AutomationProperties.SetName(this, heading.Text);
        FitSide();
        Trim();
        Fill();
        side.Child = Sheet(boxes.All[chosen]);
        ShowBar();
        firstSlider?.Focus();
    }

    // Here one only looks for a Pokémon by its name or its box.
    private void Trim()
    {
        if (!editing) return;
        foreach (var filter in new UIElement[] { kinds, values, nature, order }) filter.Visibility = Visibility.Collapsed;
    }

    private async Task Keep()
    {
        if (writing || pending.Count == 0 || write is null) return;
        writing = true;
        side.IsEnabled = false;
        ShowBar("Guardando…");
        var changes = pending.Select(one => new PokemonEvs.Change(boxes.All[one.Key], one.Value)).ToList();
        string? wrong;
        try
        {
            wrong = await write(changes, atlas);
            if (wrong is null)
            {
                pending.Clear();
                if (await read() is { } now) boxes = atlas is null ? now : now.With(atlas);
                Fill();
                side.Child = Sheet(boxes.All[Math.Min(chosen, boxes.All.Count - 1)]);
            }
        }
        finally
        {
            writing = false;
            side.IsEnabled = true;
        }
        if (wrong is null) Sounds.Play(Sounds.Kind.Choose);
        ShowBar(wrong ?? (changes.Count == 1 ? $"Guardado: {changes[0].Mon.Name} ya tiene sus {Evs} nuevos." : $"Guardado: {changes.Count} Pokémon ya tienen sus {Evs} nuevos.") + " La copia de antes está en «Mi partida».");
        if (wrong is not null) keep.Focus();
        else (cells.GetValueOrDefault(chosen) ?? (UIElement)search).Focus();
    }

    // What has to be known to work out the stats of those of the team, which are written in the save.
    private bool CanEdit(PokemonBoxes.Mon mon) => mon.Box >= 0 || mon.Box == -1 && (atlas is not null || made is null);

    private string TotalWords(int[] values) => PokemonEvs.HighestTotal(boxes.EvRules) is { } most ? $"EVs  ·  {values.Sum()} de {most}" : Levels ? "Niveles de esfuerzo" : "EVs";

    // Only to be seen, with the way to change them.
    private StackPanel Efforts(PokemonBoxes.Mon mon)
    {
        var all = new StackPanel { Children = { Title(TotalWords([.. mon.Evs])) } };
        var words = string.Join("  ·  ", boxes.IvStats.Where(stat => mon.Evs[stat] > 0).Select(stat => $"{StatName(stat)} {mon.Evs[stat]}"));
        all.Children.Add(Text(words.Length > 0 ? words : "Todavía no tiene.", 13, "TextBrush"));
        if (write is null || mon.Box < -1) return all;
        var edit = SpeciesPage.Small($"Editar {Evs}", false);
        (edit.HorizontalAlignment, edit.Margin, edit.Background) = (HorizontalAlignment.Left, new Thickness(0, 6, 0, 0), Glass(0x1C));
        edit.Click += (_, _) => StartEditing();
        all.Children.Add(edit);
        return all;
    }

    private int[] EvsOf(PokemonBoxes.Mon mon) => pending.TryGetValue(mon.Id, out var waiting) ? waiting : [.. mon.Evs];

    // One colour for each: in its slider, in the bar of the total and in the cells.
    private static readonly SolidColorBrush[] Tones = [SpeciesPage.Frozen("#FF7B7B"), SpeciesPage.Frozen("#FFAC6B"), SpeciesPage.Frozen("#FFDD6E"), SpeciesPage.Frozen("#86B4FF"), SpeciesPage.Frozen("#8FE3A2"), SpeciesPage.Frozen("#FF9CCB")];

    private EvBar BarOf(double height) => new(boxes.IvStats, PokemonEvs.HighestTotal(boxes.EvRules) ?? PokemonEvs.Highest(boxes.EvRules) * boxes.IvStats.Count) { Height = height };

    // Under its name, how many it has and in what.
    private StackPanel CellEvs(PokemonBoxes.Mon mon, Grid top)
    {
        var mark = Text("●", 13, "MintBrush");
        (mark.HorizontalAlignment, mark.VerticalAlignment, mark.Margin, mark.ToolTip) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(4, 0, 0, 0), $"Con {Evs} sin guardar");
        top.Children.Add(mark);
        var bar = BarOf(5);
        bar.Margin = new Thickness(6, 3, 6, 1);
        var words = Text("", 11, "MutedBrush", align: TextAlignment.Center);
        void Draw()
        {
            var values = EvsOf(mon);
            var sum = boxes.IvStats.Sum(stat => values[stat]);
            mark.Visibility = pending.ContainsKey(mon.Id) ? Visibility.Visible : Visibility.Collapsed;
            bar.Show(values);
            words.Text = Levels ? $"Esfuerzo {sum}" : sum == 0 ? "Sin EVs" : $"{sum.ToString("N0", Spanish)} EVs";
        }
        marks[mon.Id] = Draw;
        Draw();
        return new StackPanel { Children = { bar, words } };
    }

    // Who it is, on the colour of its type. The nature stays: it says which stats are worth it.
    private Border Hero(PokemonBoxes.Mon mon)
    {
        var picture = Picture(mon, 96);
        Motion.Pop(picture, .8);
        var name = Text(mon.Name, 23, "TextBrush", FontWeights.Bold);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level2);
        if (mon.Shiny) name.Inlines.Add(new Run("  ★") { Foreground = Star, FontSize = 17 });
        var about = Text($"{(mon.Name == mon.Kind ? "" : mon.Kind + "  ·  ")}Nv. {mon.Level}{mon.Gender switch { 0 => " ♂", 1 => " ♀", _ => "" }}  ·  {Where(mon)}", 13, "TextBrush");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0), Children = { name, about } };
        if (mon.Nature >= 0)
        {
            var line = Text($"Naturaleza {PokemonBoxes.NatureName(mon.Nature)}", 13, "TextBrush", margin: new Thickness(0, 5, 0, 0));
            if (PokemonBoxes.Effect(mon.Nature) is var (up, down))
            {
                line.Inlines.Add(new Run($"   ▲\u00A0{StatName(up)}") { Foreground = Up, FontWeight = FontWeights.SemiBold });
                line.Inlines.Add(new Run($"   ▼\u00A0{StatName(down)}") { Foreground = Down, FontWeight = FontWeights.SemiBold });
            }
            words.Children.Add(line);
        }
        DockPanel.SetDock(picture, Dock.Left);
        var tone = mon.Types.Count > 0 ? SpeciesPage.TypeColors(mon.Types[0]).Color.Color : Color.FromRgb(0x2B, 0x4C, 0x7E);
        var other = mon.Types.Count > 1 ? SpeciesPage.TypeColors(mon.Types[1]).Color.Color : tone;
        return new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 14, 8), Child = new DockPanel { Children = { picture, words } },
            Background = new LinearGradientBrush(Color.FromArgb(0x78, tone.R, tone.G, tone.B), Color.FromArgb(0x16, other.R, other.G, other.B), 0),
        };
    }

    private Border Editor(PokemonBoxes.Mon mon)
    {
        var generation = boxes.EvRules;
        var all = new StackPanel { Children = { Hero(mon) } };
        var panel = Panel(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 8, 0) });
        panel.Padding = new Thickness(14, 14, 14, 14);
        if (!CanEdit(mon))
        {
            all.Children.Add(Text(readAtlas is null || started && !reading ? "Está en tu equipo y no se conocen sus estadísticas en este juego. Guárdalo en una caja para cambiar sus " + Evs + "." : "Leyendo las estadísticas de este juego…", 13.5, "MutedBrush", margin: new Thickness(4, 14, 4, 4)));
            return panel;
        }
        var values = EvsOf(mon).ToArray();
        var limit = PokemonEvs.HighestTotal(generation);

        // How many there are to share out, as large as what one looks at all the time.
        var sum = Text("", 30, "TextBrush", FontWeights.Bold);
        var of = Text(limit is null ? $"{Evs} en total" : $"de {limit} EVs", 14, "MutedBrush", margin: new Thickness(8, 0, 0, 5));
        var left = Text("", 14, "MintBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 5));
        of.VerticalAlignment = left.VerticalAlignment = VerticalAlignment.Bottom;
        AutomationProperties.SetLiveSetting(left, AutomationLiveSetting.Polite);
        DockPanel.SetDock(left, Dock.Right);
        all.Children.Add(new DockPanel { Margin = new Thickness(4, 10, 4, 4), Children = { left, new StackPanel { Orientation = Orientation.Horizontal, Children = { sum, of } } } });
        var shares = BarOf(14);
        shares.Margin = new Thickness(4, 0, 4, 10);
        all.Children.Add(shares);

        var rows = new List<(int Stat, Slider Slider, TextBox Box, Button Less, Button More, Button Top)>();
        var showing = false;

        void Show(TextBox? writingIn = null)
        {
            showing = true;
            foreach (var (stat, slider, box, less, more, top) in rows)
            {
                slider.Value = values[stat];
                if (box != writingIn) box.Text = values[stat].ToString(CultureInfo.InvariantCulture);
                less.IsEnabled = values[stat] > LeastOf(mon, stat);
                more.IsEnabled = top.IsEnabled = values[stat] < PokemonEvs.Most(mon, values, stat, generation);
            }
            var total = boxes.IvStats.Sum(stat => values[stat]);
            sum.Text = total.ToString("N0", Spanish);
            left.Text = limit is not { } most ? "" : total < most ? $"Te quedan {most - total}" : "Todos repartidos";
            left.SetResourceReference(TextBlock.ForegroundProperty, total < limit ? "MintBrush" : "WarningBrush");
            shares.Show(values);
            showing = false;
        }

        void Changed(TextBox? writingIn = null)
        {
            if (values.SequenceEqual(mon.Evs)) pending.Remove(mon.Id);
            else pending[mon.Id] = [.. values];
            marks.GetValueOrDefault(mon.Id)?.Invoke();
            Show(writingIn);
            ShowBar();
        }

        void Set(int stat, int value, TextBox? writingIn = null)
        {
            if (showing || writing) return;
            values[stat] = Math.Clamp(value, LeastOf(mon, stat), PokemonEvs.Most(mon, values, stat, generation));
            // Before the third generation there is one Special for both.
            if (generation < 3 && stat == 3) values[4] = values[3];
            Changed(writingIn);
        }

        var effect = PokemonBoxes.Effect(mon.Nature);
        var step = PokemonEvs.Step(generation);
        foreach (var stat in boxes.IvStats)
        {
            var name = StatName(stat);
            var words = Text(name, 14, "TextBrush", FontWeights.SemiBold);
            words.TextWrapping = TextWrapping.NoWrap;
            if (effect is var (up, down) && (stat == up || stat == down)) words.Inlines.Add(new Run(stat == up ? " ▲" : " ▼") { Foreground = stat == up ? Up : Down, FontSize = 11 });
            Button Press(string sign, string tells, double width, double size, Func<int> to)
            {
                var button = new Button { Content = sign, Width = width, MinHeight = 32, Height = 32, Padding = new Thickness(0), FontSize = size, Style = (Style)Application.Current.FindResource("QuietButton"), Background = Glass(0x16) };
                AutomationProperties.SetName(button, $"{tells} {name}");
                button.Click += (_, _) => Set(stat, to());
                return button;
            }
            // To the next step, also from a value in between.
            var less = Press("−", "Bajar", 32, 17, () => (values[stat] - 1) / step * step);
            var more = Press("+", "Subir", 32, 17, () => (values[stat] / step + 1) * step);
            var top = Press("Máx", "Al máximo", 44, 12.5, () => int.MaxValue);
            top.Margin = new Thickness(6, 0, 0, 0);
            var slider = new Slider { Style = (Style)Application.Current.FindResource("ThickSlider"), Foreground = Tones[stat], Maximum = Math.Max(PokemonEvs.Highest(generation), mon.Evs[stat]), SmallChange = step, LargeChange = step * 4, TickFrequency = step, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, Margin = new Thickness(4, 0, 10, 0) };
            AutomationProperties.SetName(slider, $"{Evs} de {name}");
            slider.ValueChanged += (_, e) => Set(stat, (int)Math.Round(e.NewValue));
            var box = new TextBox { Width = generation >= 3 ? 48 : 64, Height = 32, MaxLength = generation >= 3 ? 3 : 5, FontSize = 16, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), Margin = new Thickness(3, 0, 3, 0), Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            box.SetResourceReference(ForegroundProperty, "TextBrush");
            box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
            AutomationProperties.SetName(box, $"Número de {Evs} de {name}");
            box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            box.TextChanged += (_, _) => Set(stat, int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var typed) ? typed : 0, box);
            box.GotKeyboardFocus += (_, _) => box.SelectAll();
            box.LostKeyboardFocus += (_, _) => Show();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Show(); box.SelectAll(); } };

            var row = new Grid { Margin = new Thickness(4, 5, 4, 5) };
            foreach (var width in new[] { new GridLength(88), new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            var column = 0;
            foreach (var part in new FrameworkElement[] { words, slider, less, box, more, top })
            {
                part.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(part, column++);
                row.Children.Add(part);
            }
            // In a narrow window the slider keeps its room.
            row.SizeChanged += (_, e) => top.Visibility = e.NewSize.Width < 400 ? Visibility.Collapsed : Visibility.Visible;
            all.Children.Add(row);
            rows.Add((stat, slider, box, less, more, top));
        }
        firstSlider = rows[0].Slider;

        var zero = SpeciesPage.Small(Levels ? "Al mínimo" : "Todo a 0", false);
        var before = SpeciesPage.Small("Como estaba", false);
        zero.Click += (_, _) => { foreach (var stat in boxes.IvStats) values[stat] = LeastOf(mon, stat); if (generation < 3) values[4] = values[3]; Changed(); };
        before.Click += (_, _) => { mon.Evs.ToArray().CopyTo(values, 0); Changed(); };
        (zero.Margin, before.Margin, zero.Background, before.Background) = (new Thickness(0, 0, 6, 0), new Thickness(0), Glass(0x16), Glass(0x16));
        all.Children.Add(new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(4, 8, 4, 0), Children = { zero, before } });
        Show();
        return panel;
    }

    // A rail with the EVs of each stat, one after another, in its colour.
    private sealed class EvBar(IReadOnlyList<int> stats, double whole) : FrameworkElement
    {
        private int[] values = new int[6];

        public void Show(int[] now)
        {
            values = [.. now];
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext on)
        {
            var round = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), ActualHeight / 2, ActualHeight / 2);
            on.PushClip(round);
            on.DrawRectangle(Glass(0x1C), null, round.Rect);
            // What came from outside may be over the limit.
            var full = Math.Max(whole, stats.Sum(stat => (double)values[stat]));
            var at = 0.0;
            foreach (var stat in stats)
            {
                var width = ActualWidth * values[stat] / full;
                if (width <= 0) continue;
                on.DrawRectangle(Tones[stat], null, new Rect(at, 0, width, ActualHeight));
                at += width;
            }
            on.Pop();
        }
    }
}
