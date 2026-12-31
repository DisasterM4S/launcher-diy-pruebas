using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The medals of the app, each group on its shelf.
internal sealed class AchievementsPage : UserControl
{
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly StackPanel sum = new() { VerticalAlignment = VerticalAlignment.Center, Width = 170 };

    public AchievementsPage(Func<Task<IReadOnlyList<Achievements.Status>>> read)
    {
        AutomationProperties.SetName(this, "Logros");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (Content, var back) = Pieces.Page("Logros", Color.FromRgb(0x8A, 0x5A, 0x1E), body, sum);
        back.Click += (_, _) => BackRequested?.Invoke();
        Loaded += async (_, _) =>
        {
            back.Focus();
            try { Fill(await read()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                body.Children.Clear();
                body.Children.Add(Empty(error.Message));
            }
        };
    }

    public event Action? BackRequested;

    internal static MedalFace Medal(Achievements.Achievement one, bool had) =>
        new(one.Species, CardFace.ColorOf(one.Rarity), SpeciesPage.TypeColors(CardAlbum.TypeOf(one.Species)).Color.Color, had, one.Rarity >= CardRarity.Epico);

    private void Fill(IReadOnlyList<Achievements.Status> all)
    {
        body.Children.Clear();
        sum.Children.Clear();
        var won = all.Count(one => one.Won is not null);
        var count = Text("", 20, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 5), TextAlignment.Right);
        Motion.Count(count, won, value => $"{value:0} / {all.Count}");
        sum.Children.Add(count);
        sum.Children.Add(Track(won, all.Count));
        foreach (var group in all.GroupBy(one => one.Achievement.Group))
        {
            var shelf = new StackPanel { Children = { Heading($"{group.Key switch { AchievementGroup.Partidas => "Tus partidas", AchievementGroup.Tiempo => "Tu tiempo", _ => "Tu colección" }}  {group.Count(one => one.Won is not null)}/{group.Count()}") } };
            var row = new CardsPanel { MinimumCard = 142, MaximumCard = 230, MaximumColumns = 6 };
            // Those won first, and then those that are nearer.
            foreach (var one in group.OrderByDescending(one => one.Won is not null).ThenByDescending(one => one.Value / one.Achievement.Goal))
            {
                var place = Place(one);
                Motion.Rise(place, row.Children.Count, 14);
                row.Children.Add(place);
            }
            shelf.Children.Add(row);
            body.Children.Add(Panel(shelf));
        }
    }

    private static Button Place(Achievements.Status one)
    {
        var (it, value, date) = one;
        var had = date is not null;
        var medal = Medal(it, had);
        medal.Height = 92;
        var inside = new StackPanel { Children = { medal, Text(it.Name, 13.5, had ? "TextBrush" : "MutedBrush", FontWeights.SemiBold, new Thickness(0, 8, 0, 1), TextAlignment.Center), Text(it.About, 12, "MutedBrush", align: TextAlignment.Center) } };
        var told = had ? $"Conseguido el {date!.Value.ToString("d 'de' MMMM 'de' yyyy", Spanish)}" : $"Da {PrizeLook.Words(it.Prize)}";
        if (!had && it.Goal > 1)
        {
            var bar = Track(value, it.Goal);
            bar.Margin = new Thickness(14, 8, 14, 3);
            inside.Children.Add(bar);
            inside.Children.Add(Text($"{Math.Floor(value).ToString("N0", Spanish)} / {it.Goal.ToString("N0", Spanish)}", 11.5, "MutedBrush", align: TextAlignment.Center));
        }
        var place = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(6, 10, 6, 8), Margin = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, VerticalAlignment = VerticalAlignment.Stretch, Content = inside, ToolTip = told };
        place.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 14);
        AutomationProperties.SetName(place, $"{it.Name}. {it.About}. {(had ? told : $"Llevas {Math.Floor(value):0} de {it.Goal:0}. {told}")}");
        place.Click += (_, _) => { Motion.Wobble(medal, had ? 9 : 4); Sounds.Play(had ? Sounds.Kind.Coin : Sounds.Kind.Notch); };
        return place;
    }
}

// Falls from the top when something has just been won, and leaves by itself.
internal sealed class AchievementToast : Button
{
    private readonly TranslateTransform slide = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(7) };

    public AchievementToast()
    {
        Style = (Style)Application.Current.FindResource("QuietButton");
        (HorizontalAlignment, VerticalAlignment, Margin, Padding) = (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(20, 14, 20, 0), new Thickness(12, 9, 22, 9));
        (Visibility, Focusable, MaxWidth, RenderTransform, BorderThickness) = (Visibility.Collapsed, false, 520, slide, new Thickness(1.5));
        Cursor = System.Windows.Input.Cursors.Hand;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        timer.Tick += (_, _) => Leave();
        Click += (_, _) => { Leave(); Pressed?.Invoke(); };
    }

    public event Action? Pressed;

    public void Show(IReadOnlyList<Achievements.Achievement> won)
    {
        var best = won.MaxBy(one => one.Rarity)!;
        var prize = won.Aggregate(ProfileBalance.Zero, (all, one) => all + one.Prize);
        var medal = AchievementsPage.Medal(best, true);
        (medal.Width, medal.Height, medal.Margin) = (62, 62, new Thickness(0, 0, 14, 0));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(won.Count == 1 ? "¡Logro conseguido!" : $"¡{won.Count} logros conseguidos!", 12, "MintBrush", FontWeights.Bold),
            Line(won.Count == 1 ? best.Name : $"{best.Name} y {won.Count - 1} más", 17, "TextBrush", FontWeights.SemiBold), PrizeLook.Row(prize) } };
        words.MaxWidth = 390;
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { medal, words } };
        var back = ((SolidColorBrush)Application.Current.FindResource("SurfaceBrush")).Color;
        Background = new SolidColorBrush(Color.FromRgb(back.R, back.G, back.B));
        BorderBrush = new SolidColorBrush(CardFace.ColorOf(best.Rarity));
        AutomationProperties.SetName(this, $"{(won.Count == 1 ? "Logro conseguido" : "Logros conseguidos")}: {string.Join(", ", won.Select(one => one.Name))}. Ganas {PrizeLook.Words(prize)}");
        Visibility = Visibility.Visible;
        if (Motion.Enabled) slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-130, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new BackEase { Amplitude = .45, EasingMode = EasingMode.EaseOut } });
        Motion.Wobble(medal, 10);
        Sounds.Play(Sounds.Kind.Medal);
        timer.Stop();
        timer.Start();
    }

    private void Leave()
    {
        timer.Stop();
        if (!Motion.Enabled) { Visibility = Visibility.Collapsed; return; }
        var going = new DoubleAnimation(-130, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        going.Completed += (_, _) => { if (!timer.IsEnabled) Visibility = Visibility.Collapsed; };
        slide.BeginAnimation(TranslateTransform.YProperty, going);
    }
}
