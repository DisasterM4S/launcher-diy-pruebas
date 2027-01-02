using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// "Mi partida" to be read from the sofa. Only to look at: what is noted by hand stays in the page of the library.
internal sealed class SofaRun : SofaPanel
{
    private readonly List<(string Title, FrameworkElement Page)> pages = [];
    private readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 22, 0, 18) };
    private readonly ScrollViewer view = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    private readonly Brush accent;
    private int page;

    public SofaRun(GameRow row, AzaharRun run, RunView shown, ResourceDictionary pieces) : base(0.95)
    {
        Resources = pieces;
        accent = new SolidColorBrush(RunView.AccentOf(row.Game));
        RunView.Paint(Resources, row.Game);
        AutomationProperties.SetName(this, "Mi partida");
        var top = new DockPanel();
        var badges = new ItemsControl { ItemsSource = shown.Badges, ItemTemplate = (DataTemplate)pieces["BadgePip"], ItemsPanel = (ItemsPanelTemplate)pieces["WrapRow"], Focusable = false, LayoutTransform = new ScaleTransform(1.9, 1.9), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(badges, Dock.Right);
        top.Children.Add(badges);
        top.Children.Add(new StackPanel { Children = { Text(row.Name, 42, "TextBrush", FontWeights.SemiBold), Text(shown.TeamHeading, 18, "MutedBrush") } });

        pages.Add(("Equipo", Team(shown)));
        pages.Add(($"Zonas ({run.Pending.Count})", Places(shown)));
        pages.Add(($"Caídos ({run.Deaths.Count})", Graves(shown)));
        pages.Add(($"Retos ({shown.Challenges.Count})", Rules(shown)));

        var all = new DockPanel { Margin = new Thickness(90, 54, 90, 84) };
        foreach (var part in new UIElement[] { top, tabs })
        {
            DockPanel.SetDock(part, Dock.Top);
            all.Children.Add(part);
        }
        all.Children.Add(view);
        Children.Add(all);
        Turn(0);
    }

    public override IReadOnlyList<(PadButton, string)> Hints => [(PadButton.Previous, ""), (PadButton.Next, "Cambiar de página"), (PadButton.Down, "Desplazar"), (PadButton.Back, "Volver")];

    public override void Press(PadButton button)
    {
        switch (button)
        {
            case PadButton.Left or PadButton.Previous: Step(-1); break;
            case PadButton.Right or PadButton.Next: Step(1); break;
            case PadButton.Up: view.ScrollToVerticalOffset(view.VerticalOffset - 150); break;
            case PadButton.Down: view.ScrollToVerticalOffset(view.VerticalOffset + 150); break;
            case PadButton.Back or PadButton.Menu: Sounds.Play(Sounds.Kind.Back); Close(); break;
        }
    }

    // It is read from the game, which takes a while: it comes when the page is already open.
    public void Put(RivalView rivals)
    {
        if (rivals.Rivals.Count == 0) return;
        pages.Insert(1, (rivals.Heading, Rivals(rivals)));
        if (page > 0) page++;
        ShowTabs();
    }

    private void Step(int by)
    {
        Sounds.Play(Sounds.Kind.Choose);
        Turn((page + by + pages.Count) % pages.Count);
    }

    private void Turn(int to)
    {
        page = to;
        view.Content = pages[page].Page;
        view.ScrollToTop();
        Motion.Enter(view, 14, 200);
        ShowTabs();
    }

    private void ShowTabs()
    {
        tabs.Children.Clear();
        foreach (var ((title, _), index) in pages.Select((one, index) => (one, index)))
        {
            var tab = new Border { Child = Text(title, 19, "TextBrush", FontWeights.SemiBold), CornerRadius = new CornerRadius(22), Padding = new Thickness(22, 9, 22, 11), Margin = new Thickness(0, 0, 9, 0), Cursor = System.Windows.Input.Cursors.Hand };
            Light(tab, index == page, accent);
            tab.MouseLeftButtonUp += (_, e) => { e.Handled = true; Turn(index); };
            tabs.Children.Add(tab);
        }
    }

    private static CardsPanel Cards(double least, int most) => new() { MinimumCard = least, MaximumCard = 900, MaximumColumns = most, Margin = new Thickness(-7) };

    private static Border Card(UIElement child, double opacity = 1) => new() { Child = child, CornerRadius = new CornerRadius(18), Background = Glass(0x14), BorderBrush = Glass(0x1E), BorderThickness = new Thickness(1.5), Padding = new Thickness(20, 16, 20, 18), Margin = new Thickness(7), Opacity = opacity };

    private static Image Sprite(ImageSource? source, double size)
    {
        var sprite = new Image { Source = source, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
        return sprite;
    }

    private static StackPanel Team(RunView run)
    {
        var team = Cards(260, 6);
        foreach (var member in run.Team)
        {
            var words = new StackPanel { Children = { Sprite(member.Sprite, 128), Text(member.Name + member.ShinyMark, 22, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center) } };
            foreach (var line in new[] { member.Detail, member.Item }.Where(line => line.Length > 0)) words.Children.Add(Text(line, 16, "MutedBrush", align: TextAlignment.Center));
            team.Children.Add(Card(words, member.Opacity));
        }
        var facts = Cards(260, 6);
        foreach (var fact in run.Facts)
        {
            var words = new StackPanel { Children = { Text(fact.Label, 16, "MutedBrush"), Text(fact.Value, 25, "TextBrush", FontWeights.SemiBold) } };
            if (fact.Detail.Length > 0) words.Children.Add(Text(fact.Detail, 15.5, "MutedBrush"));
            facts.Children.Add(Card(words));
        }
        facts.Margin = new Thickness(-7, 12, -7, -7);
        return new StackPanel { Children = { run.Team.Count == 0 ? Nothing("Cuando guardes dentro del juego, aquí verás tu equipo.") : team, facts } };
    }

    private static StackPanel Rivals(RivalView rivals)
    {
        var all = new StackPanel();
        if (rivals.Note.Length > 0) all.Children.Add(Text(rivals.Note, 20, "TextBrush", margin: new Thickness(4, 0, 0, 12)));
        foreach (var rival in rivals.Rivals) all.Children.Add(Card(new StackPanel { Children = { Text(rival.Title, 25, "TextBrush", FontWeights.SemiBold), Text(rival.Summary, 19, "MutedBrush", margin: new Thickness(0, 3, 0, 0)) } }));
        all.Children.Add(Text("Su equipo no se enseña aquí para no destriparte nada: puedes revelarlo en «Mi partida», fuera del modo sofá.", 16, "MutedBrush", margin: new Thickness(4, 14, 0, 0)));
        return all;
    }

    private static FrameworkElement Places(RunView run)
    {
        if (run.Pending.Count == 0) return Nothing(run.Places.Count > 0 ? "Ya has gastado todas las zonas conocidas." : "Cuando guardes dentro del juego, aquí verás las zonas que aún te dan captura.");
        var places = Cards(400, 4);
        foreach (var place in run.Pending) places.Children.Add(Card(Text(place.Name, 20, "TextBrush", FontWeights.SemiBold)));
        return new StackPanel { Children = { Text(run.PendingHeading, 20, "TextBrush", margin: new Thickness(4, 0, 0, 12)), places } };
    }

    private static FrameworkElement Graves(RunView run)
    {
        if (run.Graves.Count == 0) return Nothing("Todos siguen en pie.");
        var graves = Cards(400, 4);
        foreach (var grave in run.Graves)
        {
            var sprite = Sprite(grave.Sprite, 84);
            sprite.Margin = new Thickness(-6, -6, 14, -6);
            DockPanel.SetDock(sprite, Dock.Left);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(grave.Title, 20, "TextBrush", FontWeights.SemiBold) } };
            foreach (var line in new[] { grave.Detail, grave.Mark }.Where(line => line.Length > 0)) words.Children.Add(Text(line, 15.5, "MutedBrush"));
            graves.Children.Add(Card(new DockPanel { Children = { sprite, words } }));
        }
        return graves;
    }

    private static FrameworkElement Rules(RunView run)
    {
        if (run.Challenges.Count == 0) return Nothing("Esta partida no tiene retos. Se eligen en «Mi partida», fuera del modo sofá.");
        var rules = Cards(560, 2);
        foreach (var rule in run.Challenges)
            rules.Children.Add(Card(new StackPanel { Children = { Text((rule.Broken ? "✕  " : "✓  ") + rule.Title, 23, "TextBrush", FontWeights.SemiBold), Text(rule.Rule, 17, "MutedBrush", margin: new Thickness(0, 3, 0, 5)), Text(rule.State, 17, rule.Broken ? "WarningBrush" : "TextBrush") } }));
        return rules;
    }

    private static StackPanel Nothing(string words) => new() { Children = { Card(Text(words, 21, "MutedBrush")) } };
}

// Which Ball to throw, with the controller.
internal sealed class SofaCatch : SofaPanel
{
    private sealed record Field(string Name, Func<string> Value, Action<int> Change);

    private readonly CatchOdds odds;
    private readonly Brush accent;
    private readonly List<(Field Field, Border Row, TextBlock Value)> fields = [];
    private readonly StackPanel results = new();
    private readonly Image sprite = new() { Width = 104, Height = 104, Margin = new Thickness(-8, -8, 14, -8), Visibility = Visibility.Collapsed };
    private ushort species;
    private int level, health = 100, state, turn = 1, at;
    private bool dark, water, owned, behind, alpha, high, outbreak, baited;
    private int mood;

    public SofaCatch(CatchOdds odds, int startLevel, Brush accent) : base(0.8)
    {
        (this.odds, this.accent, level) = (odds, accent, Math.Clamp(startLevel, 1, 100));
        AutomationProperties.SetName(this, "Calculadora de captura");
        var left = new StackPanel { Width = 520 };
        void Add(string name, Func<string> value, Action<int> change)
        {
            var index = fields.Count;
            var shown = Text("", 20, "TextBrush", FontWeights.SemiBold);
            DockPanel.SetDock(shown, Dock.Right);
            var row = new Border { Child = new DockPanel { Children = { shown, Text(name, 20, "TextBrush") } }, CornerRadius = new CornerRadius(13), Padding = new Thickness(18, 11, 18, 13), Margin = new Thickness(0, 0, 0, 8), Cursor = System.Windows.Input.Cursors.Hand };
            row.MouseLeftButtonUp += (_, e) => { e.Handled = true; at = index; Press(PadButton.Accept); };
            fields.Add((new(name, value, change), row, shown));
            left.Children.Add(row);
        }
        static string Yes(bool on) => on ? "Sí" : "No";
        Add("Pokémon", () => species == 0 ? "Elegir…" : NameOf(species), _ => SpeciesRequested?.Invoke());
        Add("Vida", () => health < 1 ? "1 PS" : $"{health} %", by => health = Math.Clamp(health + by * 5, 0, 100));
        Add("Nivel", () => $"{level}", by => level = Math.Clamp(level + by, 1, 100));
        if (odds.IsHisui)
        {
            var moods = new[] { "Tranquilo", "Receloso", "Te ha visto", "Comiendo", "Con un pastel", "Dormido", "Aturdido" };
            Add("Problema de estado", () => Yes(state > 0), _ => state = 1 - state);
            Add("Qué hace", () => moods[mood], by => mood = (mood + by + moods.Length) % moods.Length);
            Add("Por la espalda", () => Yes(behind), _ => behind = !behind);
            Add("Es alfa", () => Yes(alpha), _ => alpha = !alpha);
            Add("Vuela muy alto", () => Yes(high), _ => high = !high);
            Add("Aparición masiva", () => Yes(outbreak), _ => outbreak = !outbreak);
            Add("Ha comido una Baya Frambu", () => Yes(baited), _ => baited = !baited);
        }
        else Add("Estado", () => new[] { "Ninguno", "Dormido o congelado", "Paralizado, quemado…" }[state], by => state = (state + by + 3) % 3);
        if (odds.Generation is >= 3 and < 8) Add("Turno", () => turn > 30 ? "Más de 30" : turn < 2 ? "El primero" : $"{turn}", by => turn = Math.Clamp(turn + by, 1, 31));
        if (odds.Generation is >= 4 and < 8) Add("De noche o en cueva", () => Yes(dark), _ => dark = !dark);
        if (odds.Generation is >= 3 and < 8)
        {
            Add(odds.Generation == 3 ? "Buceando" : "En el agua o pescando", () => Yes(water), _ => water = !water);
            Add("Ya lo tengo", () => Yes(owned), _ => owned = !owned);
        }
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        results.Margin = new Thickness(34, 0, 0, 0);
        // The rows of the window of the calculator, bigger.
        results.LayoutTransform = new ScaleTransform(1.3, 1.3);
        SetColumn(results, 1);
        body.Children.Add(left);
        body.Children.Add(results);
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 16), MinHeight = 88 };
        DockPanel.SetDock(sprite, Dock.Left);
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
        title.Children.Add(sprite);
        title.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text("¿Qué Ball lanzo?", 33, "TextBrush", FontWeights.SemiBold), Text("Tus Balls y tu Pokédex se leen de tu último guardado.", 17, "MutedBrush") } });
        Children.Add(Sheet(new StackPanel { MinHeight = 700, Children = { title, body } }, 1300));
        Show();
    }

    public event Action? SpeciesRequested;
    public override IReadOnlyList<(PadButton, string)> Hints => [(PadButton.Down, "Mover"), at == 0 || species == 0 ? (PadButton.Accept, "Elegir Pokémon") : (PadButton.Right, "Cambiar"), (PadButton.Back, "Volver")];

    public static string NameOf(ushort species) => PKHeX.Core.SpeciesName.GetSpeciesName(species, (int)PKHeX.Core.LanguageID.Spanish);

    public IReadOnlyList<SofaKeyboard.Found> Find(string text)
    {
        var typed = SearchPalette.Fold(text);
        return typed.Length == 0 ? [] : Enumerable.Range(1, odds.LastSpecies).Select(number => (Number: number, Name: NameOf((ushort)number))).Select(one => (one.Number, one.Name, Folded: SearchPalette.Fold(one.Name)))
            .Where(one => one.Folded.Contains(typed, StringComparison.Ordinal)).OrderByDescending(one => one.Folded.StartsWith(typed, StringComparison.Ordinal)).ThenBy(one => one.Number).Take(8)
            .Select(one => new SofaKeyboard.Found(one.Name, "", EvolutionPage.Sprite(one.Number), null, (ushort)one.Number)).ToList();
    }

    public void Pick(ushort chosen)
    {
        (species, owned) = (chosen, odds.Owns(chosen));
        (sprite.Source, sprite.Visibility) = (EvolutionPage.Sprite(species), Visibility.Visible);
        at = 1;
        Show();
    }

    public override void Press(PadButton button)
    {
        switch (button)
        {
            case PadButton.Up or PadButton.Down:
                at = (at + (button == PadButton.Up ? -1 : 1) + fields.Count) % fields.Count;
                break;
            // Only the first one opens something with an arrow.
            case PadButton.Left or PadButton.Right when at > 0: fields[at].Field.Change(button == PadButton.Left ? -1 : 1); break;
            case PadButton.Accept: fields[species == 0 ? 0 : at].Field.Change(1); break;
            case PadButton.Back or PadButton.Menu: Sounds.Play(Sounds.Kind.Back); Close(); return;
            default: return;
        }
        Sounds.Play(Sounds.Kind.Move);
        Show();
    }

    private void Show()
    {
        for (var i = 0; i < fields.Count; i++)
        {
            var (field, row, value) = fields[i];
            value.Text = field.Value();
            AutomationProperties.SetName(row, $"{field.Name}: {value.Text}");
            Light(row, i == at, accent);
        }
        results.Children.Clear();
        if (species == 0)
        {
            results.Children.Add(Text("Elige el Pokémon que tienes delante y te digo qué Ball lanzar.", 15, "MutedBrush"));
            return;
        }
        var chances = odds.Of(new(species, level, health / 100.0, (CatchState)state, turn, dark, water, owned) { Mood = (CatchMood)mood, Behind = behind, Alpha = alpha, High = high, Outbreak = outbreak, Baited = baited });
        var (best, carried) = CatchWindow.Best(chances);
        results.Children.Add(CatchWindow.Advice(odds, best, carried));
        // Those at hand first: from the sofa, the rest would only be in the way.
        foreach (var chance in chances.OrderByDescending(chance => chance.Have > 0).Take(6)) results.Children.Add(CatchWindow.Row(chance, carried));
    }
}

// Back from a game: how long it was, and what changed in the run.
internal sealed class SofaSummary : SofaPanel
{
    // In seconds. Less is not a session to tell about.
    public const double Shortest = 60;

    public SofaSummary(GameRow row, PlaySummary summary, Brush accent)
    {
        AutomationProperties.SetName(this, "Resumen de la sesión");
        var all = new StackPanel();
        all.Children.Add(Text(row.Name, 19, "MutedBrush", align: TextAlignment.Center));
        all.Children.Add(Text($"Has jugado {AzaharRun.Duration(Math.Max(60, summary.Seconds))}", 40, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 12), TextAlignment.Center));
        void Add(string words, string brush = "TextBrush", double size = 23) => all.Children.Add(Text(words, size, brush, FontWeights.SemiBold, new Thickness(0, 9, 0, 0), TextAlignment.Center));
        void Sprites(IEnumerable<(int Species, string Words, bool Dead)> members)
        {
            var line = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var (species, words, dead) in members)
            {
                var sprite = new Image { Source = dead ? RunView.Grey(species) : EvolutionPage.Sprite(species), Width = 96, Height = 96 };
                RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
                line.Children.Add(new StackPanel { Width = 150, Children = { sprite, Text(words, 16, "TextBrush", align: TextAlignment.Center) } });
            }
            all.Children.Add(line);
        }
        if (summary.NewBadges > 0) Add($"🏅  {(GameLook.Of(row.FilePath)?.IsArceus == true ? summary.NewBadges == 1 ? "Hito nuevo" : $"{summary.NewBadges} hitos nuevos" : summary.NewBadges == 1 ? "Medalla nueva" : $"{summary.NewBadges} medallas nuevas")}: ya son {summary.Badges} de {summary.BadgeSlots}");
        if (summary.Joined.Count > 0)
        {
            Add("Se han unido al equipo");
            Sprites(summary.Joined.Select(member => ((int)member.Species, $"{member.Name}\nNv. {member.Level}", false)));
        }
        if (summary.Grown.Count > 0)
        {
            Add("Han subido de nivel");
            Sprites(summary.Grown.Select(one => ((int)one.Pokemon.Species, $"{one.Pokemon.Name}\n{one.From} → {one.Pokemon.Level}", false)));
        }
        if (summary.Fallen.Count > 0)
        {
            Add(summary.Fallen.Count == 1 ? "Ha caído" : "Han caído", "WarningBrush");
            Sprites(summary.Fallen.Take(8).Select(member => ((int)member.Species, member.Name, true)));
        }
        if (row.Game is not null && !summary.Saved) Add("No has guardado dentro del juego en este rato.", "MutedBrush", 18);
        var sheet = Sheet(all, 1040);
        sheet.BorderBrush = accent;
        Children.Add(sheet);
    }

    public event Action? PlayRequested;
    public override IReadOnlyList<(PadButton, string)> Hints => [(PadButton.Accept, "Seguir"), (PadButton.Menu, "Volver a jugar")];

    public override void Press(PadButton button)
    {
        if (button is not (PadButton.Accept or PadButton.Back or PadButton.Menu)) return;
        Sounds.Play(button == PadButton.Menu ? Sounds.Kind.Choose : Sounds.Kind.Back);
        Close();
        if (button == PadButton.Menu) PlayRequested?.Invoke();
    }
}
