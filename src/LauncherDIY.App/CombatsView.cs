using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The leaders of each region, and the five cards that go against one of them. The combat itself is in BattleStage.
internal sealed class CombatsView : StackPanel
{
    private const int Step = 36;
    // It is still there when the page is opened again.
    private static string region = CardBattle.Regions[0];

    private readonly CardAlbum album;
    // Runs what may fail with the file; false when it did.
    private readonly Func<Action, bool> attempt;
    private readonly List<CardAlbum.Shown> team = [];
    private readonly Dictionary<int, Button> picks = [];
    private CardAlbum.State now = new();
    private CardBattle.Rival? rival;
    private IReadOnlyList<CardAlbum.Shown> ranked = [];
    private CardsPanel? slots;
    private Button? go;

    public CombatsView(CardAlbum album, Func<Action, bool> attempt) => (this.album, this.attempt) = (album, attempt);

    // The combat takes the whole page.
    public event Action<CardBattle>? Fight;

    public static Color ToneOf(CardBattle.Rival rival) => SpeciesPage.TypeColors(TypeOf(rival)).Color.Color;

    // The one that most of its team shares.
    private static int TypeOf(CardBattle.Rival rival) => rival.Team.SelectMany(species => new[] { CardAlbum.TypesOf(species).One, CardAlbum.TypesOf(species).Other }.Distinct()).CountBy(type => type).MaxBy(type => type.Value).Key;

    // Again: with the same rival, to try once more.
    public void Show(CardAlbum.State state, CardBattle.Rival? again = null)
    {
        now = state;
        if (again is null) Leaders();
        else Choose(again);
    }

    public void FocusFirst() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (rival is not null) (go is { IsEnabled: true } ? go : picks.Values.FirstOrDefault())?.Focus();
        else Children.OfType<CardsPanel>().LastOrDefault()?.Children.OfType<Button>().LastOrDefault(one => one.IsEnabled)?.Focus();
    });

    private void Leaders()
    {
        rival = null;
        Children.Clear();
        var top = new DockPanel();
        var left = now.PaidLeft(DateOnly.FromDateTime(DateTime.Now));
        var prizes = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, ToolTip = $"Las {CardBattle.PaidADay} primeras victorias de cada día dan polvos. La primera vez que vences a cada líder hay además un premio." };
        prizes.Children.Add(Text(left == 0 ? "Mañana, más premios" : "Premios de hoy", 12.5, "MutedBrush", margin: new Thickness(0, 0, 9, 0)));
        for (var i = 0; i < CardBattle.PaidADay; i++)
        {
            var icon = PrizeLook.Icon(PrizeLook.Kind.Polvo, 19);
            icon.Opacity = i < left ? 1 : .22;
            if (i < left) icon.Fill = icon.Stroke;
            prizes.Children.Add(icon);
        }
        AutomationProperties.SetName(prizes, $"Quedan {left} premios de hoy");
        DockPanel.SetDock(prizes, Dock.Right);
        top.Children.Add(prizes);
        top.Children.Add(new StackPanel { Children = { Text("Tus cromos contra los líderes", 20, "TextBrush", FontWeights.SemiBold), Text("Eliges cinco. Gana quien se lleva tres duelos.", 13.5, "MutedBrush") } });
        Children.Add(Panel(top));

        var chips = new WrapPanel { Margin = new Thickness(4, 8, 0, 2) };
        foreach (var one in CardBattle.Regions)
        {
            var all = CardBattle.Rivals.Where(other => other.Region == one).ToList();
            chips.Children.Add(Chip($"{one}  {all.Count(other => now.Derrotados.Contains(other.Id))}/{all.Count}", one == region, () =>
            {
                region = one;
                Sounds.Play(Sounds.Kind.Choose);
                Leaders();
                Children.OfType<WrapPanel>().First().Children.OfType<Button>().First(chip => AutomationProperties.GetItemStatus(chip).Length > 0).Focus();
            }));
        }
        Children.Add(chips);
        var list = new CardsPanel { MinimumCard = 118, MaximumCard = 260, MaximumColumns = 9 };
        foreach (var one in CardBattle.Rivals.Where(one => one.Region == region))
        {
            var place = Leader(one);
            Motion.Rise(place, list.Children.Count, 14);
            list.Children.Add(place);
        }
        Children.Add(list);
    }

    private Button Leader(CardBattle.Rival one)
    {
        var (beaten, open) = (now.Derrotados.Contains(one.Id), CardBattle.Open(now, one));
        var medal = new MedalFace(one.Star, beaten ? CardFace.ColorOf(one.Champion ? CardRarity.Legendario : CardRarity.Epico) : CardFace.Rgb(0x8A92AA), ToneOf(one), open, one.Champion) { Height = 92 };
        var kind = one.Champion ? "Campeón" : SpeciesPage.TypeName(TypeOf(one));
        var under = Text(beaten ? $"✓ {kind}" : kind, 12, beaten ? "MintBrush" : "MutedBrush", FontWeights.SemiBold, align: TextAlignment.Center);
        var inside = new StackPanel { Children = { medal, Text(one.Name, 15, open ? "TextBrush" : "MutedBrush", FontWeights.SemiBold, new Thickness(0, 8, 0, 0), TextAlignment.Center), under } };
        if (!beaten)
        {
            var prize = PrizeLook.Row(one.First, 12);
            (prize.HorizontalAlignment, prize.Margin, prize.Opacity) = (HorizontalAlignment.Center, new Thickness(9, 5, 0, 0), open ? 1 : .4);
            inside.Children.Add(prize);
        }
        var place = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(6, 12, 6, 10), Margin = new Thickness(4), IsEnabled = open, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, Content = inside };
        place.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        place.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 14);
        AutomationProperties.SetName(place, $"{one.Name}, {(one.Champion ? "campeón" : $"líder de tipo {kind}")} de {one.Region}{(beaten ? ". Ya le has vencido" : open ? $". La primera victoria da {PrizeLook.Words(one.First)}" : ". Antes tienes que vencer al anterior")}");
        place.Click += (_, _) => { Sounds.Play(Sounds.Kind.Choose); Choose(one); Motion.Enter(this, 14, 220); FocusFirst(); };
        return place;
    }

    // ---- The five

    private void Choose(CardBattle.Rival one)
    {
        rival = one;
        Children.Clear();
        picks.Clear();
        var back = new Button { Content = "←  Otros _líderes", Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(4, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
        back.Click += (_, _) => { Sounds.Play(Sounds.Kind.Back); Leaders(); Motion.Enter(this, 14, 220); FocusFirst(); };
        Children.Add(back);
        if (now.Cromos.Count < CardBattle.Hand)
        {
            go = null;
            Children.Add(Empty($"Necesitas cinco cromos distintos y tienes {now.Cromos.Count}. Abre algún sobre y vuelve."));
            return;
        }
        ranked = CardBattle.Ranked(now, one);
        // Those of the last time, if they are still had.
        team.Clear();
        team.AddRange(now.Equipo.Where(card => now.Cromos.ContainsKey(card.Especie)).Select(card => new CardAlbum.Shown(card.Especie, CardBattle.BestOf(now, card.Especie))).DistinctBy(card => card.Especie).Take(CardBattle.Hand));

        var sides = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() } };
        var its = new CardsPanel { MinimumCard = 48, MaximumCard = 108, MaximumColumns = CardBattle.Hand };
        foreach (var species in one.Team) its.Children.Add(new CardFace(species, CardVersion.Normal) { Margin = new Thickness(3) });
        slots = new CardsPanel { MinimumCard = 48, MaximumCard = 108, MaximumColumns = CardBattle.Hand };
        var against = Text("VS", 20, "MutedBrush", FontWeights.Bold, new Thickness(16, 26, 16, 0));
        against.VerticalAlignment = VerticalAlignment.Center;
        var mine = new StackPanel { Children = { Text("Tu equipo", 15, "TextBrush", FontWeights.SemiBold, new Thickness(3, 0, 0, 4)), slots } };
        var other = new StackPanel { Children = { Text($"Equipo de {one.Name}", 15, "TextBrush", FontWeights.SemiBold, new Thickness(3, 0, 0, 4)), its } };
        Grid.SetColumn(against, 1);
        Grid.SetColumn(other, 2);
        foreach (var part in new UIElement[] { mine, against, other }) sides.Children.Add(part);
        go = new Button { Content = "¡A _combatir!", MinHeight = 42, MinWidth = 150, FontSize = 15, Margin = new Thickness(3, 12, 9, 0), Style = (Style)Application.Current.FindResource("PrimaryButton") };
        go.Click += (_, _) => Begin();
        var advise = new Button { Content = "_Elegir por mí", MinHeight = 42, Padding = new Thickness(16, 8, 16, 9), Margin = new Thickness(0, 12, 0, 0) };
        advise.Click += (_, _) =>
        {
            team.Clear();
            team.AddRange(CardBattle.Advise(now, one));
            Sounds.Play(Sounds.Kind.Gather);
            Paint(all: true);
            go.Focus();
        };
        Children.Add(Panel(new StackPanel { Children = { sides, new WrapPanel { Children = { go, advise } } } }));

        Children.Add(Heading("Tus cromos"));
        Children.Add(Text("Cada punto verde es un rival al que gana. Primero, los que mejor van.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 4)));
        var list = new CardsPanel { MinimumCard = 100, MaximumCard = 132 };
        Children.Add(list);
        var more = new Button { Content = "Ver _más", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 8, 0, 0), Padding = new Thickness(16, 7, 16, 8) };
        void Fill()
        {
            var from = list.Children.Count;
            foreach (var card in ranked.Skip(from).Take(Step))
            {
                var pick = Pick(card, one);
                picks[card.Especie] = pick;
                Motion.Rise(pick, list.Children.Count - from, 10);
                list.Children.Add(pick);
            }
            more.Visibility = list.Children.Count < ranked.Count ? Visibility.Visible : Visibility.Collapsed;
        }
        more.Click += (_, _) => { var next = list.Children.Count; Fill(); Paint(); list.Children[next].Focus(); };
        Fill();
        Children.Add(more);
        Paint(all: true);
    }

    private Button Pick(CardAlbum.Shown card, CardBattle.Rival one)
    {
        var duels = one.Team.Select(its => CardBattle.Try(card, one, its)).ToList();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 2) };
        foreach (var duel in duels)
        {
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(2, 0, 2, 0), Background = Glass(0x2E) };
            if (duel.Won) dot.SetResourceReference(Border.BackgroundProperty, "MintBrush");
            dots.Children.Add(dot);
        }
        var inside = new StackPanel { Children = { new CardFace(card.Especie, card.Version), dots } };
        var pick = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4), Margin = new Thickness(2), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = inside };
        pick.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 14);
        AutomationProperties.SetName(pick, $"{CardFace.SpeciesName(card.Especie)}, {CardFace.NameOf(CardAlbum.RarityOf(card.Especie))}. Gana a {duels.Count(duel => duel.Won)} de {duels.Count}");
        pick.Click += (_, _) => Toggle(card);
        return pick;
    }

    private void Toggle(CardAlbum.Shown card)
    {
        if (team.RemoveAll(one => one.Especie == card.Especie) == 0)
        {
            if (team.Count == CardBattle.Hand)
            {
                // Full: the first button to look at is the one of the combat.
                Sounds.Play(Sounds.Kind.Notch);
                if (go is not null) Motion.Wobble(go, 3);
                return;
            }
            team.Add(card);
            Sounds.Play(Sounds.Kind.Land);
            Paint(newest: team.Count - 1);
        }
        else
        {
            Sounds.Play(Sounds.Kind.Back);
            Paint();
        }
    }

    // Newest: the place that has just been taken.
    private void Paint(int newest = -1, bool all = false)
    {
        slots!.Children.Clear();
        for (var i = 0; i < CardBattle.Hand; i++)
        {
            var card = i < team.Count ? team[i] : null;
            FrameworkElement face = card is not null ? new CardFace(card.Especie, card.Version)
                : new Viewbox { Child = new System.Windows.Shapes.Rectangle { Width = CardFace.Wide, Height = CardFace.Tall, RadiusX = 11, RadiusY = 11, Stroke = Glass(0x40), StrokeThickness = 2, StrokeDashArray = [4, 3], Fill = Glass(0x0A) } };
            face.Margin = new Thickness(3);
            if (card is not null)
            {
                var place = new Border { Child = face, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Quitar" };
                // With the keys it is taken out from the list.
                place.MouseLeftButtonUp += (_, _) => Toggle(card);
                slots.Children.Add(place);
                if (i == newest) Motion.Pop(place, .6);
                else if (all) Motion.Rise(place, i, 16);
            }
            else slots.Children.Add(face);
        }
        foreach (var (species, pick) in picks)
        {
            var on = team.Any(card => card.Especie == species);
            if (on) pick.SetResourceReference(Control.BorderBrushProperty, "MintBrush");
            else pick.BorderBrush = Brushes.Transparent;
            AutomationProperties.SetItemStatus(pick, on ? "En tu equipo" : "");
        }
        if (go is not null) go.IsEnabled = team.Count == CardBattle.Hand;
    }

    private void Begin()
    {
        if (rival is null || team.Count != CardBattle.Hand) return;
        var five = team.ToList();
        if (!attempt(() => album.Line(five))) return;
        Fight?.Invoke(new CardBattle(rival, five));
    }
}
