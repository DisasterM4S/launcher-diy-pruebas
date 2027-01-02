using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using Microsoft.Win32;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Which games go on in the other computer, and through which folder.
internal sealed class SharedWindow : Window
{
    private readonly SharedRuns shared;
    private readonly IReadOnlyList<SharedRuns.Carrier> carriers;
    private readonly IReadOnlyList<GameEntry> games;
    private readonly GameEntry? first;
    private readonly Func<GameEntry, IProgress<double>?, Task<string?>> share;
    private readonly Func<GameEntry, string> saved;
    // What carries the folder, when it is closed, and how to open it.
    private readonly Func<SharedRuns.Courier?> closed;
    private readonly Func<Task<string?>> open;
    private readonly ProgressBar bar = new() { Height = 6, Maximum = 1, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock status = Text("", 13, "MutedBrush", margin: new Thickness(0, 9, 0, 0));
    private bool busy;

    public SharedWindow(SharedRuns shared, IReadOnlyList<SharedRuns.Carrier> carriers, IReadOnlyList<GameEntry> games, GameEntry? first, Func<GameEntry, IProgress<double>?, Task<string?>> share,
        Func<GameEntry, string> saved, Func<SharedRuns.Courier?> closed, Func<Task<string?>> open)
    {
        (this.shared, this.carriers, this.games, this.first, this.share, this.saved, this.closed, this.open) = (shared, carriers, games, first, share, saved, closed, open);
        Title = "Seguir en otro PC";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (580, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(bar, "Progreso");
        Closing += (_, e) => e.Cancel = busy;
        Draw();
    }

    private void Draw()
    {
        foreach (var part in new FrameworkElement[] { bar, status }) (part.Parent as Panel)?.Children.Remove(part);
        var all = new StackPanel { Margin = new Thickness(23, 18, 23, 20) };
        all.Children.Add(Text("La misma partida en tus dos PC", 21, "TextBrush", FontWeights.SemiBold));
        all.Children.Add(Text("Marca un juego y aparece solo en el otro, con su partida. Cada vez que guardas dentro del juego se envía, y al pulsar Jugar tienes siempre la última.", 14, "TextBrush", margin: new Thickness(0, 7, 0, 12)));
        if (shared.Active) Games(all);
        else Setup(all);
        all.Children.Add(bar);
        all.Children.Add(status);
        status.Visibility = status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var close = new Button { Content = "_Cerrar", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        all.Children.Add(close);
        Content = all;
    }

    private void Setup(StackPanel all)
    {
        var body = new StackPanel();
        body.Children.Add(Text(carriers.Count > 0 ? "Ya tienes una carpeta que viaja entre tus PC" : "Hace falta una carpeta que se vea en los dos PC", 14.5, "TextBrush", FontWeights.SemiBold));
        body.Children.Add(Text(carriers.Count > 0 ? "Las partidas irán dentro, en una carpeta aparte. No se toca nada más." : "Sirve cualquiera de OneDrive, Syncthing, Google Drive, Dropbox o de la red de casa.", 13, "MutedBrush", margin: new Thickness(0, 3, 0, 10)));
        var buttons = new WrapPanel();
        foreach (var carrier in carriers)
        {
            var use = new Button { Content = new AccessText { Text = $"Usar «{Path.GetFileName(carrier.Root).Replace("_", "__")}» ({carrier.Name})" }, ToolTip = carrier.Root, Margin = new Thickness(0, 0, 8, 6), IsDefault = carrier == carriers[0] };
            if (carrier == carriers[0]) use.Style = (Style)FindResource("PrimaryButton");
            AutomationProperties.SetName(use, $"Usar {carrier.Root}");
            use.Click += async (_, _) => await Begin(carrier.Root);
            buttons.Children.Add(use);
        }
        var other = new Button { Content = carriers.Count > 0 ? "Elegir _otra…" : "_Elegir carpeta…", Margin = new Thickness(0, 0, 0, 6) };
        if (carriers.Count == 0) other.Style = (Style)FindResource("PrimaryButton");
        other.Click += async (_, _) => { if (Pick() is { } folder) await Begin(folder); };
        buttons.Children.Add(other);
        body.Children.Add(buttons);
        all.Children.Add(Panel(body));
    }

    private static string? Pick()
    {
        var dialog = new OpenFolderDialog { Title = "Carpeta que comparten tus dos PC" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private async Task Begin(string folder)
    {
        try
        {
            shared.Start(folder);
            status.Text = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Say(error.Message, true);
            return;
        }
        Draw();
        // The one whose button brought here.
        if (first is not null && shared.IdOf(first.Id) is null) await Share(first);
    }

    private void Games(StackPanel all)
    {
        if (closed() is { } courier)
        {
            var warning = new StackPanel();
            warning.Children.Add(Text($"{courier.Name} está cerrado. Hasta que lo abras, las partidas no viajan entre tus PC.", 13.5, "WarningBrush"));
            if (courier.Program is not null)
            {
                var start = new Button { Content = $"Abrir {courier.Name}", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), IsEnabled = !busy };
                start.Click += async (_, _) =>
                {
                    var problem = await open();
                    Say(problem ?? $"{courier.Name} está abierto. La última partida puede tardar un poco en llegar.", problem is not null);
                    Draw();
                };
                warning.Children.Add(start);
            }
            var notice = Panel(warning);
            notice.Margin = new Thickness(4, 4, 4, 10);
            all.Children.Add(notice);
        }
        var list = new StackPanel();
        if (games.Count == 0) list.Children.Add(Text("Aún no hay juegos de Game Boy, GBA, DS o 3DS, ni Leyendas Pokémon: Arceus, en la biblioteca. Los que marques en el otro PC aparecerán solos.", 13, "MutedBrush"));
        foreach (var game in games)
        {
            var name = GameRow.Title(game);
            var words = new StackPanel { Margin = new Thickness(5, 0, 0, 1), Children = { new TextBlock { Text = $"{name}  ·  {PlatformCatalog.Get(game.PlatformId).Name}", TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 440, Foreground = (Brush)FindResource("TextBrush") } } };
            var when = shared.IdOf(game.Id) is null ? "" : saved(game);
            if (when.Length > 0) words.Children.Add(Text(when, 12.5, "MutedBrush"));
            var check = new CheckBox { IsChecked = shared.IdOf(game.Id) is not null, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5), Content = words };
            AutomationProperties.SetName(check, name);
            AutomationProperties.SetHelpText(check, when);
            check.Click += async (_, _) =>
            {
                if (check.IsChecked == true) await Share(game);
                else if (shared.IdOf(game.Id) is { } id)
                {
                    shared.Leave(id);
                    Say($"«{name}» ya no se comparte desde este PC. Su partida se queda como está.");
                }
            };
            list.Children.Add(check);
        }
        list.IsEnabled = shared.Reachable && !busy;
        all.Children.Add(Panel(new ScrollViewer { Content = list, MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }));
        var folder = Text(shared.Reachable ? $"Carpeta: {shared.Now.Carpeta}" : $"No encuentro {shared.Now.Carpeta}. Conecta ese disco o cambia la carpeta.", 12.5, shared.Reachable ? "MutedBrush" : "WarningBrush", margin: new Thickness(4, 10, 0, 6));
        all.Children.Add(folder);
        all.Children.Add(Text("En el otro PC solo tienes que abrir Launcher DIY y decir que sí. Mientras juegas, deja la app abierta: es la que envía la partida.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 8)));
        var change = new Button { Content = "Cambiar _carpeta…", Margin = new Thickness(0, 0, 8, 0), IsEnabled = !busy };
        change.Click += async (_, _) => { if (Pick() is { } other) await Begin(other); };
        var stop = new Button { Content = "_Desactivar", IsEnabled = !busy };
        stop.Click += (_, _) =>
        {
            shared.Stop();
            Say("Desactivado en este PC. Tus juegos y partidas se quedan como están.");
            Draw();
        };
        all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { change, stop } });
    }

    private async Task Share(GameEntry game)
    {
        var name = GameRow.Title(game);
        busy = true;
        Say($"Preparando «{name}»…");
        Draw();
        bar.Value = 0;
        bar.Visibility = Visibility.Visible;
        string? problem = null;
        try
        {
            problem = await share(game, new Progress<double>(part => bar.Value = part));
        }
        finally
        {
            busy = false;
            bar.Visibility = Visibility.Collapsed;
            Say(problem is null ? $"«{name}» ya va hacia tu otro PC. Si aún no ha llegado, allí aparecerá solo en unos minutos." : $"No se ha podido compartir «{name}». {problem}", problem is not null);
            Draw();
        }
    }

    private void Say(string text, bool error = false)
    {
        status.Text = text;
        status.Foreground = (Brush)FindResource(error ? "WarningBrush" : "TextBrush");
        status.Visibility = Visibility.Visible;
    }
}

// Both computers have played on their own: the player says which run goes on.
internal sealed class ChooseRunWindow : Window
{
    public ChooseRunWindow(string game, SharedRuns.Sent mine, IReadOnlyList<SharedRuns.Sent> others, bool story)
    {
        Title = "Hay dos partidas distintas";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (660, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        var all = new StackPanel { Margin = new Thickness(23, 18, 23, 20) };
        all.Children.Add(Text("¿Con cuál sigues?", 21, "TextBrush", FontWeights.SemiBold));
        all.Children.Add(Text($"Has jugado a «{game}» en los dos PC sin que se pusieran al día entre medias. La que elijas seguirá en ambos; la otra se guarda por si acaso.", 14, "TextBrush", margin: new Thickness(0, 7, 0, 12)));
        var newest = others.Append(mine).Max(run => run.Guardado);
        var cards = new Grid();
        foreach (var run in others.Prepend(mine))
        {
            var own = ReferenceEquals(run, mine);
            var body = new StackPanel();
            body.Children.Add(Text(own ? "Este PC" : run.Nombre, 16, "TextBrush", FontWeights.SemiBold));
            body.Children.Add(Text($"Guardada {MainWindow.When(run.Guardado)}" + (run.Guardado == newest ? " · la más reciente" : ""), 12.5, "MutedBrush"));
            var facts = new[] { run.Equipado.Count == 0 ? "" : $"{run.Medallas} {ArceusStory.Marks(run.Medallas, story)}", run.Segundos >= 60 ? AzaharRun.Duration(run.Segundos) : "" }.Where(part => part.Length > 0);
            body.Children.Add(Text(string.Join(" · ", facts), 13.5, "TextBrush", FontWeights.SemiBold, new Thickness(0, 6, 0, 0)));
            var team = new WrapPanel { Margin = new Thickness(-4, 4, 0, 8), MinHeight = 48 };
            foreach (var member in run.Equipado)
            {
                var label = $"{member.Nombre}, nivel {member.Nivel}";
                var sprite = new Image { Source = EvolutionPage.Sprite(member.Especie), Width = 46, Height = 46, ToolTip = label };
                AutomationProperties.SetName(sprite, label);
                team.Children.Add(sprite);
            }
            body.Children.Add(team);
            var pick = new Button { Content = new AccessText { Text = "Seguir con esta" }, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)FindResource("PrimaryButton") };
            AutomationProperties.SetName(pick, own ? "Seguir con la de este PC" : $"Seguir con la de {run.Nombre}");
            pick.Click += (_, _) =>
            {
                Chosen = run;
                DialogResult = true;
            };
            body.Children.Add(pick);
            var card = Panel(body);
            Grid.SetColumn(card, cards.ColumnDefinitions.Count);
            cards.ColumnDefinitions.Add(new ColumnDefinition());
            cards.Children.Add(card);
        }
        all.Children.Add(cards);
        all.Children.Add(new Button { Content = "_Ahora no", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) });
        Content = all;
    }

    public SharedRuns.Sent? Chosen { get; private set; }
}
