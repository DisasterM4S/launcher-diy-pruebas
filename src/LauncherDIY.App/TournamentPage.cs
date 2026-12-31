using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The league of the friends: its matches by groups, one at a time, who won each one and how it goes. Anyone with the code changes it for all.
internal sealed class TournamentPage : UserControl
{
    private const string Example = "Gimnasio 1\nAna vs Luis\nMarta vs Pablo\n\nGimnasio 2\nAna vs Marta\nLuis vs Pablo";

    private readonly TournamentStore store;
    private readonly bool canChange;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly StackPanel side = new();
    private readonly StackPanel table = new();
    private readonly TextBlock news = Text("", 13, "MutedBrush", margin: new Thickness(4, 0, 4, 8));
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly Dictionary<string, (Button A, Button B)> rows = [];
    private readonly Grid columns = new();
    private readonly StackPanel group = new();
    private readonly Border hero = new() { CornerRadius = new CornerRadius(16), Padding = new Thickness(22, 16, 22, 18), Margin = new Thickness(4, 0, 4, 8), ClipToBounds = true };
    private readonly WrapPanel strip = new() { Margin = new Thickness(1, 0, 1, 2) };
    private readonly Dictionary<string, Button> tabs = [];
    private List<string> players = [];
    private string? chosen;
    // Until something is chosen or the first results arrive, the group is the one being played.
    private bool settled;
    private StackPanel? local;
    private TextBlock? played;
    private UniformGrid? fights;
    private readonly Button back;
    private TournamentRoom? room;
    private Tournament? shown;
    private bool reading;
    // Counts what is written from here: an answer asked for before it is already old.
    private int writes, writing;

    public TournamentPage(TournamentStore store, bool canChange)
    {
        (this.store, this.canChange) = (store, canChange);
        AutomationProperties.SetName(this, "Torneo");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (var page, back) = Pieces.Page("Torneo", Color.FromRgb(0x8A, 0x5A, 0x1E), body);
        Content = page;
        back.Click += (_, _) => BackRequested?.Invoke();
        AutomationProperties.SetLiveSetting(news, AutomationLiveSetting.Polite);
        side.Children.Add(table);
        // Apart from the table, that is made again with each result: what has the focus here keeps it.
        side.Children.Add(Panel(new StackPanel { Children = {
            Text("Quien tenga el código puede ver el torneo y cambiar los resultados.", 12.5, "MutedBrush"),
            new WrapPanel { Children = {
                Do("_Copiar el código", () => Say(PokemonRandomizerPage.TryCopy(room!.Code.ToString()) ? "Código copiado. Pégalo en vuestro chat con Ctrl + V." : "Otra aplicación está usando el portapapeles. Inténtalo de nuevo.")),
                Do("_Dejar este torneo", Leave) } } } }));
        columns.Children.Add(group);
        columns.Children.Add(side);
        SizeChanged += (_, _) => Place();
        timer.Tick += async (_, _) => { if (Window.GetWindow(this) is { IsActive: true }) await Refresh(); };
        Loaded += async (_, _) => { back.Focus(); if (room is not null) timer.Start(); await Refresh(); };
        Unloaded += (_, _) => timer.Stop();
        var state = store.Load();
        if (state.Codigo is { } text && TournamentCode.Parse(text) is { } code) Enter(new(code), state.Torneo);
        else Welcome();
    }

    public event Action? BackRequested;

    private void Say(string words, bool wrong = false)
    {
        news.Text = words;
        news.SetResourceReference(TextBlock.ForegroundProperty, wrong ? "WarningBrush" : "MutedBrush");
        news.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static TextBox Box(string name, int most, string text = "")
    {
        var box = new TextBox { Text = text, Padding = new Thickness(9, 7, 9, 7), MaxLength = most, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (property, brush) in new[] { (BackgroundProperty, "SurfaceBrush"), (ForegroundProperty, "TextBrush"), (BorderBrushProperty, "LineBrush"), (TextBoxBase.CaretBrushProperty, "TextBrush") }) box.SetResourceReference(property, brush);
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static Button Do(string words, Action press, bool main = false)
    {
        var button = new Button { Content = words, Margin = new Thickness(0, 12, 8, 0), HorizontalAlignment = HorizontalAlignment.Left };
        if (main) button.Style = (Style)Application.Current.FindResource("PrimaryButton");
        button.Click += (_, _) => press();
        return button;
    }

    // Without a tournament: to enter one of a friend, or to make it.
    private void Welcome()
    {
        timer.Stop();
        (room, shown, chosen) = (null, null, null);
        body.Children.Clear();
        Say("");
        body.Children.Add(news);
        if (!canChange)
        {
            body.Children.Add(Empty("Ahora no se pueden guardar cambios, así que no puedes entrar en un torneo."));
            return;
        }

        var code = Box("Código del torneo", 200);
        Button enter = null!;
        enter = Do("_Entrar", async () =>
        {
            if (TournamentCode.Parse(code.Text) is not { } known) { Say("Ese código no está completo. Cópialo entero, tal como te lo han pasado.", true); return; }
            await Try(enter, "Buscando el torneo…", async () =>
            {
                var next = new TournamentRoom(known);
                var found = await next.ReadAsync();
                store.Save(known, found);
                Enter(next, found);
                await Refresh();
            });
        }, true);
        body.Children.Add(Panel(new StackPanel { Children = {
            Heading("Entrar en un torneo"),
            Text("Pega el código que te ha pasado quien lo creó. Solo hay que hacerlo una vez.", 13, "MutedBrush"), code, enter } }));

        var name = Box("Nombre del torneo", Tournament.LongestName);
        var database = Box("Dirección de la base de datos", 200);
        var matches = Box("Combates", 20000, Example.Replace("\n", Environment.NewLine));
        (matches.AcceptsReturn, matches.MinHeight, matches.MaxHeight, matches.VerticalScrollBarVisibility, matches.VerticalContentAlignment) = (true, 180, 320, ScrollBarVisibility.Auto, VerticalAlignment.Top);
        var copyRules = Do("Copiar las _reglas", () => Say(PokemonRandomizerPage.TryCopy(TournamentRoom.Rules) ? "Reglas copiadas. Pégalas en Firebase, en la pestaña «Reglas»." : "Otra aplicación está usando el portapapeles. Inténtalo de nuevo.", false));
        var open = Do("_Abrir Firebase", () =>
        {
            try { using var _ = Process.Start(new ProcessStartInfo("https://console.firebase.google.com/") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { Say("No se ha podido abrir el navegador. Entra en console.firebase.google.com.", true); }
        });
        Button create = null!;
        create = Do("_Crear el torneo", async () =>
        {
            Tournament next;
            TournamentCode made;
            try { (next, made) = (Tournament.Read(name.Text, matches.Text), TournamentCode.Create(database.Text)); }
            catch (FormatException error) { Say(error.Message, true); body.BringIntoView(new Rect(0, 0, 1, 1)); return; }
            await Try(create, "Creando el torneo…", async () =>
            {
                var next2 = new TournamentRoom(made);
                await next2.CreateAsync(next);
                store.Save(made, next);
                Enter(next2, next);
                Say("Torneo creado. Pulsa «Copiar el código» y pásaselo a los demás.");
            });
        }, true);
        TextBlock Step(string words) => Text(words, 13, "TextBrush", margin: new Thickness(0, 4, 0, 0));
        TextBlock Label(string words) => Text(words, 13, "TextBrush", FontWeights.SemiBold, new Thickness(0, 14, 0, 0));
        body.Children.Add(Panel(new StackPanel { Children = {
            Heading("Crear un torneo"),
            Text("Lo hace una persona y los demás entran con su código. Los resultados se guardan en una base de datos gratuita de Firebase, de Google, a nombre de quien lo crea.", 13, "MutedBrush"),
            Step("1.  Abre Firebase, entra con tu cuenta de Google y crea un proyecto. No hace falta Google Analytics."),
            Step("2.  En el menú de la izquierda busca «Realtime Database» y pulsa «Crear una base de datos». Elige Bélgica y «modo bloqueado»."),
            Step("3.  En la pestaña «Reglas», borra lo que haya, pega las reglas de aquí abajo y pulsa «Publicar»."),
            Step("4.  En la pestaña «Datos», copia la dirección que empieza por «https://» y pégala aquí."),
            new WrapPanel { Children = { open, copyRules } },
            Label("Nombre"), name, Label("Dirección de la base de datos"), database,
            Label("Combates"), Text("Uno por línea, así: Ana vs Luis. Las líneas sin «vs» son los títulos de cada grupo. Si cada victoria de un grupo no vale un punto, pon cuánto vale al final del título, así: Liga (3 puntos) o Liga (1,5 puntos).", 13, "MutedBrush"), matches, create } }));
    }

    private async Task Try(Button button, string words, Func<Task> work)
    {
        button.IsEnabled = false;
        Say(words);
        try { await work(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Say(error.Message, true);
            body.BringIntoView(new Rect(0, 0, 1, 1));
        }
        finally { button.IsEnabled = true; }
    }

    private void Enter(TournamentRoom next, Tournament? known)
    {
        room = next;
        settled = false;
        Draw(known);
        if (!IsLoaded) return;
        timer.Start();
        // The button that brought here is gone.
        back.Focus();
        (body.Parent as ScrollViewer)?.ScrollToTop();
    }

    private void Draw(Tournament? known)
    {
        body.Children.Clear();
        shown = known;
        Say("Buscando los últimos resultados…");
        body.Children.Add(news);
        if (known is null)
        {
            body.Children.Add(Do("_Dejar este torneo", Leave));
            return;
        }
        // Everybody sees each player with the same colour: it goes by the order of the matches.
        players = known.Matches.SelectMany(match => new[] { match.A, match.B }).Distinct().ToList();
        var titles = known.Matches.Select(match => match.Group).Distinct().ToList();
        // It opens at the first group with something to play.
        if (chosen is null || !titles.Contains(chosen)) chosen = Playing(known);
        strip.Children.Clear();
        tabs.Clear();
        foreach (var title in titles)
        {
            var tab = new Button { Margin = new Thickness(3), Padding = new Thickness(4, 8, 4, 8), MinHeight = 0 };
            tab.Click += (_, _) => Choose(title);
            tabs[title] = tab;
            strip.Children.Add(tab);
        }
        strip.Visibility = titles.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        body.Children.Add(hero);
        body.Children.Add(strip);
        body.Children.Add(columns);
        DrawGroup();
        Place();
        Paint();
    }

    private Color ColorOf(string player) => TournamentLook.OfPlayer(Math.Max(0, players.IndexOf(player)));

    private static string Playing(Tournament known) => (known.Matches.FirstOrDefault(match => match.Winner is null) ?? known.Matches[^1]).Group;

    private void Choose(string title)
    {
        settled = true;
        if (chosen == title) return;
        chosen = title;
        Sounds.Play(Sounds.Kind.Choose);
        DrawGroup();
        Place();
        Paint();
        Motion.Enter(group, 10, 180);
    }

    // The matches of the group that is chosen.
    private void DrawGroup()
    {
        rows.Clear();
        group.Children.Clear();
        var titles = tabs.Keys.ToList();
        var index = titles.IndexOf(chosen!);
        var matches = shown!.Matches.Select((match, i) => (Match: match, Number: i + 1)).Where(item => item.Match.Group == chosen).ToList();
        var first = matches[0].Match;
        var color = TournamentLook.OfGroup(first.Title, index);
        var badge = TournamentLook.Badge(first.Title, index, 54);
        badge.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(badge, Dock.Left);
        var worth = TournamentLook.Pill($"{Points(first.Points)} por victoria", color, 13);
        DockPanel.SetDock(worth, Dock.Right);
        var title = Heading(first.Title, 20);
        title.Margin = new Thickness(0);
        played = Text("", 12.5, "MutedBrush");
        fights = new UniformGrid { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (match, number) in matches) fights.Children.Add(Row(match, number));
        local = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var panel = Panel(new StackPanel { Children = { new DockPanel { Children = { badge, worth, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, played } } } }, fights, local } });
        panel.BorderBrush = TournamentLook.Tint(color, 0x77);
        group.Children.Add(panel);
    }

    private Grid Row(TournamentMatch match, int number)
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var width in new[] { new GridLength(28), new GridLength(1, GridUnitType.Star), new GridLength(40), new GridLength(1, GridUnitType.Star) }) row.ColumnDefinitions.Add(new() { Width = width });
        Button Side(string winner)
        {
            var button = new Button { Padding = new Thickness(8, 6, 8, 6), MinHeight = 46, IsEnabled = canChange };
            button.Click += (_, _) => Mark(match.Id, winner);
            // The template of the buttons centres what they hold: this needs the whole width.
            button.SizeChanged += (_, _) => Fill(button);
            return button;
        }
        var (a, b, order) = (Side("a"), Side("b"), Text($"{number}", 12.5, "MutedBrush"));
        var versus = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Glass(0x14), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Child = Text("VS", 10.5, "MutedBrush", FontWeights.Bold, align: TextAlignment.Center) };
        order.VerticalAlignment = ((TextBlock)versus.Child).VerticalAlignment = VerticalAlignment.Center;
        var column = 0;
        foreach (var part in new UIElement[] { order, a, versus, b })
        {
            Grid.SetColumn(part, column++);
            row.Children.Add(part);
        }
        rows[match.Id] = (a, b);
        return row;
    }

    private static void Fill(Button button)
    {
        if (button.Content is FrameworkElement inside && (double.IsNaN(button.Width) ? button.ActualWidth : button.Width) is > 0 and var width) inside.Width = Math.Max(0, width - button.Padding.Left - button.Padding.Right - 2);
    }

    // The table goes beside the matches when it fits, and under them when it does not.
    private void Place()
    {
        var wide = ActualWidth >= 900;
        columns.ColumnDefinitions.Clear();
        columns.RowDefinitions.Clear();
        if (wide)
        {
            columns.ColumnDefinitions.Add(new());
            columns.ColumnDefinitions.Add(new() { Width = new GridLength(360) });
        }
        else
        {
            columns.RowDefinitions.Add(new() { Height = GridLength.Auto });
            columns.RowDefinitions.Add(new() { Height = GridLength.Auto });
        }
        Grid.SetColumn(side, wide ? 1 : 0);
        Grid.SetRow(side, wide ? 0 : 1);
        // All the groups in one line when they fit.
        var width = tabs.Count == 0 ? 0 : (ActualWidth - 68) / tabs.Count - 6;
        foreach (var tab in tabs.Values)
        {
            tab.Width = width < 92 ? 112 : Math.Min(150, width);
            Fill(tab);
        }
        if (fights is null) return;
        fights.Columns = ActualWidth >= 1400 ? 2 : 1;
        for (var i = 0; i < fights.Children.Count; i++) ((FrameworkElement)fights.Children[i]).Margin = new Thickness(fights.Columns == 2 && i % 2 == 1 ? 14 : 0, 4, 0, 4);
    }

    // The winners and the table, over what is already drawn: the focus stays where it was.
    private void Paint()
    {
        if (shown is null) return;
        foreach (var match in shown.Matches)
        {
            if (!rows.TryGetValue(match.Id, out var row)) continue;
            foreach (var (button, side, player, other) in new[] { (row.A, "a", match.A, match.B), (row.B, "b", match.B, match.A) })
            {
                var won = match.Winner == side;
                var color = ColorOf(player);
                var name = Text(player, 14.5, "TextBrush", won ? FontWeights.Bold : FontWeights.SemiBold);
                (name.TextWrapping, name.TextTrimming, name.VerticalAlignment, name.Margin) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, VerticalAlignment.Center, new Thickness(10, 0, 10, 0));
                if (side == "b") name.TextAlignment = TextAlignment.Right;
                var face = TournamentLook.Avatar(player, color, 32);
                DockPanel.SetDock(face, side == "a" ? Dock.Left : Dock.Right);
                var inside = new DockPanel { Opacity = match.Winner is null || won ? 1 : .5, Children = { face } };
                if (won)
                {
                    var gain = TournamentLook.Pill("✓ +" + Amount(match.Points), color);
                    DockPanel.SetDock(gain, side == "a" ? Dock.Right : Dock.Left);
                    inside.Children.Add(gain);
                }
                inside.Children.Add(name);
                button.Content = inside;
                Fill(button);
                if (won) (button.Background, button.BorderBrush) = (TournamentLook.Tint(color, 0x3C), TournamentLook.Tint(color));
                else
                {
                    button.SetResourceReference(BackgroundProperty, "SurfaceBrush");
                    button.SetResourceReference(BorderBrushProperty, "LineBrush");
                }
                button.ToolTip = won ? "Pulsa otra vez para quitar el resultado" : $"Gana {player}";
                AutomationProperties.SetName(button, won ? $"{player}, ha ganado a {other}" : $"Gana {player} a {other}");
            }
        }

        PaintHero();
        PaintGroups();
        PaintTable();
    }

    // The name and how far it has gone or, when it is decided, who has won it.
    private void PaintHero()
    {
        var champions = shown!.Champions();
        var decided = champions.Count > 0;
        var ink = decided ? "AccentTextBrush" : "TextBrush";
        hero.Background = decided ? new LinearGradientBrush(Color.FromRgb(0xF9, 0xDD, 0x82), Color.FromRgb(0xE0, 0x9A, 0x3A), 20)
            : new LinearGradientBrush([new(Color.FromRgb(0x7A, 0x4A, 0x1C), 0), new(Color.FromRgb(0x5A, 0x2F, 0x5E), .55), new(Color.FromRgb(0x2B, 0x35, 0x73), 1)], 15);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var faces = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        if (decided)
        {
            words.Children.Add(Text(champions.Count > 1 ? "Empate en el primer puesto" : shown.Finished ? "Gana el torneo" : "Ya no le alcanza nadie", 13.5, ink, FontWeights.SemiBold));
            words.Children.Add(Text(string.Join(" y ", champions), 28, ink, FontWeights.Bold));
            words.Children.Add(Text($"{shown.Name}, {shown.Played} de {shown.Matches.Count} combates jugados", 13, ink));
        }
        else
        {
            words.Children.Add(Text(shown.Name, 26, ink, FontWeights.Bold));
            words.Children.Add(Text($"{players.Count} participantes, {Count(shown.Matches.Count, "combate", "combates")}", 13.5, ink));
        }
        foreach (var player in (decided ? champions : players).Take(12))
        {
            var face = TournamentLook.Avatar(player, ColorOf(player), 34);
            (face.Margin, face.ToolTip) = (new Thickness(0, 0, 6, 0), player);
            faces.Children.Add(face);
        }
        words.Children.Add(faces);
        var cup = TournamentLook.Trophy(84, decided ? Glass(0xD8) : TournamentLook.Tint(TournamentLook.Gold));
        cup.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(cup, Dock.Right);
        var line = new DockPanel { Children = { cup } };
        if (!decided)
        {
            var percent = shown.Played * 100 / shown.Matches.Count;
            var progress = new StackPanel { Width = 190, Margin = new Thickness(16, 0, 26, 0), VerticalAlignment = VerticalAlignment.Center, Children = {
                Text($"{percent} %", 26, ink, FontWeights.Bold, align: TextAlignment.Right), Text($"{shown.Played} de {shown.Matches.Count} jugados", 12.5, ink, margin: new Thickness(0, 0, 0, 6), align: TextAlignment.Right),
                TournamentLook.Rail(shown.Played, shown.Matches.Count, TournamentLook.Gold, 7) } };
            DockPanel.SetDock(progress, Dock.Right);
            line.Children.Add(progress);
        }
        line.Children.Add(words);
        hero.Child = line;
    }

    // How each group goes, in its badge, and inside the one that is chosen.
    private void PaintGroups()
    {
        var index = 0;
        foreach (var (key, tab) in tabs)
        {
            var matches = shown!.Matches.Where(match => match.Group == key).ToList();
            var (title, color, on) = (matches[0].Title, TournamentLook.OfGroup(matches[0].Title, index), key == chosen);
            var done = matches.Count(match => match.Winner is not null);
            var best = Best(matches);
            var badge = TournamentLook.Badge(title, index++, 42);
            badge.Opacity = done > 0 || on ? 1 : .6;
            var name = Text(title, 12.5, "TextBrush", FontWeights.SemiBold, new Thickness(0, 5, 0, 0), TextAlignment.Center);
            var state = Text(done < matches.Count ? $"{done} de {matches.Count}" : best.Count == 1 ? "✓ " + best[0].Player : "✓ Empate", 11.5, "MutedBrush", margin: new Thickness(0, 1, 0, 5), align: TextAlignment.Center);
            foreach (var words in new[] { name, state }) (words.TextWrapping, words.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
            tab.Content = new StackPanel { Children = { badge, name, state, TournamentLook.Rail(done, matches.Count, color, 4) } };
            Fill(tab);
            if (on) (tab.Background, tab.BorderBrush) = (TournamentLook.Tint(color, 0x30), TournamentLook.Tint(color));
            else
            {
                tab.SetResourceReference(BackgroundProperty, "SurfaceBrush");
                tab.SetResourceReference(BorderBrushProperty, "LineBrush");
            }
            tab.ToolTip = $"{title}: {Points(matches[0].Points)} por victoria";
            AutomationProperties.SetName(tab, $"{title}, {done} de {matches.Count} jugados" + (done == matches.Count ? ", " + state.Text[2..] : ""));
            AutomationProperties.SetItemStatus(tab, on ? "Elegido" : "");
            if (!on || local is null || played is null) continue;
            played.Text = $"{done} de {Count(matches.Count, "combate jugado", "combates jugados")}";
            local.Children.Clear();
            if (done == 0) continue;
            local.Children.Add(Text(done < matches.Count ? "Victorias aquí" : best.Count == 1 ? $"{title} es de {best[0].Player}" : $"{title} acaba en empate", 13, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
            var line = new WrapPanel();
            foreach (var (player, wins) in Wins(matches))
            {
                var words = Text($"{player}  {wins}", 13, "TextBrush", FontWeights.SemiBold, new Thickness(7, 0, 4, 0));
                words.VerticalAlignment = VerticalAlignment.Center;
                var leads = best.Any(one => one.Player == player);
                line.Children.Add(new Border { CornerRadius = new CornerRadius(17), Padding = new Thickness(4, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6), Background = TournamentLook.Tint(ColorOf(player), (byte)(leads ? 0x3C : 0x16)),
                    BorderBrush = TournamentLook.Tint(ColorOf(player), (byte)(leads ? 0xFF : 0x40)), BorderThickness = new Thickness(1), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { TournamentLook.Avatar(player, ColorOf(player), 24), words } } });
            }
            local.Children.Add(line);
        }
    }

    private static List<(string Player, int Wins)> Wins(List<TournamentMatch> matches) => matches.SelectMany(match => new[] { match.A, match.B }).Distinct()
        .Select(player => (player, matches.Count(match => match.Won == player))).OrderByDescending(one => one.Item2).ToList();

    private static List<(string Player, int Wins)> Best(List<TournamentMatch> matches) => Wins(matches) is var wins && wins[0].Wins > 0 ? wins.Where(one => one.Wins == wins[0].Wins).ToList() : [];

    // The podium and, under it, everybody.
    private void PaintTable()
    {
        table.Children.Clear();
        var places = shown!.Places();
        var most = Math.Max(1, places[0].Points);
        var rank = new StackPanel { Children = { Heading("Clasificación") } };
        if (places[0].Points > 0) rank.Children.Add(Podium(places.Where(place => place.Points > 0).Take(3).ToList()));
        else rank.Children.Add(Text("El podio aparecerá con la primera victoria.", 13, "MutedBrush", margin: new Thickness(4, 0, 4, 4)));
        foreach (var place in places)
        {
            var color = ColorOf(place.Player);
            var mine = shown.Matches.Where(match => match.Winner is not null && (match.A == place.Player || match.B == place.Player)).ToList();
            var medal = place.Place <= 3 && place.Points > 0;
            var order = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center, Background = medal ? TournamentLook.Tint(TournamentLook.OfPlace(place.Place)) : Glass(0x16),
                Child = Text($"{place.Place}", 13, medal ? "AccentTextBrush" : "TextBrush", FontWeights.Bold, align: TextAlignment.Center) };
            order.Child.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            var face = TournamentLook.Avatar(place.Player, color, 38);
            face.Margin = new Thickness(0, 0, 10, 0);
            var points = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { Text(Amount(place.Points), 20, "TextBrush", FontWeights.Bold, align: TextAlignment.Right),
                Text(place.Points == 1 ? "punto" : "puntos", 11, "MutedBrush", align: TextAlignment.Right) } };
            DockPanel.SetDock(points, Dock.Right);
            // Its last ones, in the order of the list.
            var last = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var match in mine.TakeLast(8))
            {
                var won = match.Won == place.Player;
                last.Children.Add(new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 3, 0), Background = won ? TournamentLook.Tint(Color.FromRgb(0x5F, 0xD3, 0x9A)) : TournamentLook.Tint(Color.FromRgb(0xFF, 0x7A, 0x6B), 0x66),
                    ToolTip = $"{match.Title}: {(won ? "ganó" : "perdió")} contra {(match.A == place.Player ? match.B : match.A)}", Child = Text(won ? "V" : "D", 9.5, won ? "AccentTextBrush" : "TextBrush", FontWeights.Bold, align: TextAlignment.Center) });
            }
            var record = Text($"{mine.Count - place.Lost} V, {place.Lost} D" + (place.Left > 0 ? $", quedan {place.Left}" : ""), 12, "MutedBrush");
            record.ToolTip = $"{Count(mine.Count - place.Lost, "ganado", "ganados")}, {Count(place.Lost, "perdido", "perdidos")}, {place.Left} por jugar";
            var about = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line(place.Player, 15, "TextBrush", FontWeights.SemiBold), record } };
            if (mine.Count > 0) about.Children.Add(last);
            var card = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 9, 12, 9), Margin = new Thickness(0, 6, 0, 0), Background = medal && place.Place == 1 ? TournamentLook.Tint(TournamentLook.Gold, 0x1C) : Glass(0x09),
                BorderBrush = medal && place.Place == 1 ? TournamentLook.Tint(TournamentLook.Gold, 0x90) : Brushes.Transparent, BorderThickness = new Thickness(1),
                Child = new StackPanel { Children = { new DockPanel { Children = { order, face, points, about } }, new Border { Margin = new Thickness(0, 8, 0, 0), Child = TournamentLook.Rail((double)place.Points, (double)most, color, 4) } } } };
            AutomationProperties.SetName(card, $"{place.Place}: {place.Player}, {Points(place.Points)}");
            rank.Children.Add(card);
        }
        rank.Children.Add(Text("Si hay empate a puntos, cuentan los puntos de los combates entre quienes empatan.", 12, "MutedBrush", margin: new Thickness(4, 12, 4, 0)));
        table.Children.Add(Panel(rank));
    }

    // The first in the middle and higher. Those level stand at the same height.
    private Grid Podium(List<TournamentPlace> top)
    {
        var podium = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        for (var i = 0; i < 3; i++) podium.ColumnDefinitions.Add(new());
        for (var i = 0; i < top.Count; i++)
        {
            var place = top[i];
            var metal = TournamentLook.OfPlace(place.Place);
            var face = TournamentLook.Avatar(place.Player, ColorOf(place.Player), place.Place == 1 ? 54 : 44);
            var name = Line(place.Player, 13, "TextBrush", FontWeights.SemiBold);
            (name.TextAlignment, name.Margin) = (TextAlignment.Center, new Thickness(0, 5, 0, 5));
            var number = Text($"{place.Place}", 24, "AccentTextBrush", FontWeights.Bold, new Thickness(0, 5, 0, 0), TextAlignment.Center);
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3, 0, 3, 0) };
            if (place.Place == 1) column.Children.Add(TournamentLook.King(24));
            column.Children.Add(face);
            column.Children.Add(name);
            column.Children.Add(new Border { Height = place.Place switch { 1 => 74, 2 => 56, _ => 42 }, CornerRadius = new CornerRadius(8, 8, 3, 3), Background = new LinearGradientBrush(metal, Color.FromArgb(0xA0, metal.R, metal.G, metal.B), 90), Child = number });
            Grid.SetColumn(column, i switch { 0 => 1, 1 => 0, _ => 2 });
            podium.Children.Add(column);
        }
        return podium;
    }

    private static string Points(decimal points) => points == 1 ? "1 punto" : Amount(points) + " puntos";

    private static string Amount(decimal points) => points.ToString("0.#", Spanish);

    private static string Count(int count, string one, string more) => $"{count} {(count == 1 ? one : more)}";

    private async Task Refresh()
    {
        if (room is not { } asked || reading || writing > 0) return;
        reading = true;
        var before = writes;
        try
        {
            var found = await asked.ReadAsync();
            if (room != asked || writes != before) return;
            var same = shown is not null && shown.Name == found.Name && shown.Matches.SequenceEqual(found.Matches);
            if (canChange && !same) store.Save(asked.Code, found);
            if (shown is null || !shown.Matches.Select(match => match with { Winner = null }).SequenceEqual(found.Matches.Select(match => match with { Winner = null }))) Draw(found);
            else if (!same) Change(found);
            if (!settled && Playing(found) is var playing && playing != chosen)
            {
                chosen = playing;
                DrawGroup();
                Place();
                Paint();
            }
            settled = true;
            Say("Pulsa el nombre de quien gane cada combate. Los demás lo verán en unos segundos.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (room == asked) Say(shown is null ? error.Message : error.Message + " Estos son los últimos resultados que se vieron.", true);
        }
        finally { reading = false; }
    }

    private void Change(Tournament next)
    {
        var (before, old) = (shown!.Champions(), shown);
        shown = next;
        Paint();
        foreach (var (was, result) in old.Matches.Zip(next.Matches))
            if (was.Winner != result.Winner && result.Winner is { } side && rows.TryGetValue(result.Id, out var row)) Motion.Pop(side == "a" ? row.A : row.B, .94);
        if (next.Champions() is { Count: > 0 } now && !now.SequenceEqual(before)) Sounds.Play(Sounds.Kind.Medal);
    }

    // It is seen at once and, if it could not be saved for everybody, it goes back.
    private async void Mark(string id, string side)
    {
        if (room is not { } asked || shown?.Matches.FirstOrDefault(match => match.Id == id) is not { } match || writing > 0) return;
        var winner = match.Winner == side ? null : side;
        if (match.Winner is not null && !Dialog.Yes(Window.GetWindow(this), "Cambiar el resultado", winner is null ? "¿Quitar este resultado?" : $"¿Cambiar el resultado? Ganaría {(side == "a" ? match.A : match.B)}.",
            $"Ahora consta que {match.Won} ganó este combate. El cambio lo verán todos.", winner is null ? "_Quitar" : "_Cambiar", "_Cancelar")) return;
        settled = true;
        writes++;
        writing++;
        Sounds.Play(Sounds.Kind.Choose);
        Change(shown.With(id, winner));
        Say("Guardando para todos…");
        try
        {
            await asked.SetAsync(id, winner);
            if (room == asked) store.Save(asked.Code, shown);
            Say("Guardado. Los demás lo verán en unos segundos.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (room == asked && shown is not null) Change(shown.With(id, match.Winner));
            Say("No se ha guardado. " + error.Message, true);
        }
        finally { writes++; writing--; }
    }

    private void Leave()
    {
        if (!canChange || writing > 0 || !Dialog.Yes(Window.GetWindow(this), "Dejar el torneo", "¿Dejar este torneo en este PC?", "Los resultados siguen en su sitio para los demás. Para volver a verlo aquí te hará falta el código: cópialo antes si no lo tienes guardado.", "_Dejarlo", "_Cancelar")) return;
        try { store.Forget(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say(error.Message, true); return; }
        Welcome();
        back.Focus();
    }
}
