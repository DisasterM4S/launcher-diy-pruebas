using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Everything that can be chosen about the app, in one place.
internal sealed class SettingsPage : UserControl
{
    // What the window knows and does. The texts are asked for again each time it is drawn.
    public sealed record Links(Func<Color?> Game, Func<IReadOnlyList<string>> WonThemes, Action<string> ChooseTheme, Func<bool> StartsInSofa, Action<bool> StartInSofa, Func<string> Copy, Action OpenSafety, Func<string> Shared, Action OpenShared, Func<string> Profile, Action OpenProfile,
        Func<IReadOnlyList<Emulator>> Emulators, Action FindEmulators, Func<string> Version, Action OpenNews, Action OpenCheckup, Func<bool> Tests, Action<bool> SetTests, bool ReadOnly);

    // Newer: the version that could be installed, if there is one.
    public sealed record Emulator(PlatformView View, EmulatorStatus Status, string? Newer, Action Set);

    private readonly Links links;

    public SettingsPage(Links links)
    {
        this.links = links;
        AutomationProperties.SetName(this, "Ajustes");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        Draw();
        Loaded += (_, _) => back?.Focus();
    }

    private Button? back;
    private ThemePicker? themes;

    public event Action? BackRequested;

    private void Draw()
    {
        var all = new StackPanel { Margin = new Thickness(0, 0, 10, 14), MaxWidth = 900 };
        themes = new ThemePicker(links.Game(), links.WonThemes(), id =>
        {
            links.ChooseTheme(id);
            // Everything here was painted with the colours of before. The card that was pressed is another one now.
            Redraw(() => themes!.FocusChosen());
        });
        all.Children.Add(Heading("Colores"));
        all.Children.Add(Panel(new StackPanel { Children = { Text("Cambian al momento. Cada juego conserva los suyos en sus propias pantallas. En las cápsulas hay más.", 13, "MutedBrush"), themes } }));

        all.Children.Add(Heading("Tamaño del texto"));
        all.Children.Add(Panel(new StackPanel { Children = { Text("Para el portátil o para verlo desde lejos. Crecen también los botones y las carátulas. El modo sofá ya tiene su propio tamaño.", 13, "MutedBrush"), Sizes() } }));

        all.Children.Add(Heading("Sonido"));
        var volume = new Slider { Minimum = 5, Maximum = 100, SmallChange = 5, LargeChange = 10, TickFrequency = 5, IsSnapToTickEnabled = true, Value = Music.Volume, Width = 190, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(volume, "Volumen de la música");
        var level = Row("Volumen de la música", "Se oye al entrar en el modo sofá.", volume);
        volume.ValueChanged += (_, e) => Music.Turn(true, (int)e.NewValue);
        level.IsEnabled = Music.Enabled;
        level.Opacity = Music.Enabled ? 1 : 0.45;
        all.Children.Add(Group(
            Switch("Sonidos de la app", "Al moverte por los menús, abrir un juego o conseguir algo.", Sounds.Enabled, on => { Sounds.Turn(on); Sounds.Play(Sounds.Kind.Choose); }),
            Switch("Música en el modo sofá", "Una melodía tranquila de fondo. Se calla al abrir un juego y al cambiar de ventana.", Music.Enabled, on =>
            {
                Music.Turn(on);
                level.IsEnabled = on;
                level.Opacity = on ? 1 : 0.45;
            }),
            level));

        all.Children.Add(Heading("Modo sofá y mando"));
        var leave = Row("Botones para salir del juego", $"Ahora, {SofaGlyphs.Words(GameExit.Buttons, PadKind.Xbox)} en el de Xbox, o {SofaGlyphs.Words(GameExit.Buttons, PadKind.PlayStation)} en el de PlayStation.",
            Go("Cambiar…", "Cambiar los botones para salir del juego", () => ExitButtonsWindow.Ask(Window.GetWindow(this)), always: true));
        void Leaving(bool on) => (leave.IsEnabled, leave.Opacity) = (on, on ? 1 : 0.45);
        Leaving(GameExit.Enabled);
        all.Children.Add(Group(
            Switch("Abrir siempre en modo sofá", "Launcher DIY arranca a pantalla completa, listo para el mando.", links.StartsInSofa(), links.StartInSofa, !links.ReadOnly),
            Switch("Salir del juego con el mando", "Mantén los botones elegidos unos tres segundos. Antes te avisa, y si sueltas sigues jugando.", GameExit.Enabled, on => { GameExit.Turn(on); Leaving(on); }),
            leave,
            Switch("Abrir Launcher DIY sobre el juego", "Mantén ⧉ en el de Xbox, o SHARE en el de PlayStation, un momento: el juego se queda en pausa y puedes mirar movimientos, capturas o tu partida. El mismo botón vuelve al juego.", GameBreak.Enabled, GameBreak.Turn),
            Switch("Cambiar la velocidad con LB y RB", "En Game Boy, GBA y DS: LB va más lento y RB más rápido, y al mantenerlos sigue cambiando. Si en tu emulador ya son la L y la R del juego, se usan LT y RT.", GameSpeed.Enabled, GameSpeed.Turn)));

        all.Children.Add(Heading("Al abrir un juego"));
        all.Children.Add(Group(Switch("Arranque de cada consola", "Un segundo de animación distinta en cada una, mientras se abre el emulador. No lo retrasa.", ConsoleIntro.Enabled, ConsoleIntro.Turn)));

        all.Children.Add(Heading("Tus partidas"));
        all.Children.Add(Group(
            Switch("Recordarme que guarde", "En los juegos de Pokémon, un aviso cuando llevas 15 minutos jugando sin guardar.", SaveReminderWindow.Enabled, SaveReminderWindow.Turn),
            Row("Copias de seguridad", links.Copy(), Go("Abrir copias…", "Copias de seguridad", links.OpenSafety)),
            Row("Mi perfil", links.Profile(), Go("Mi perfil…", "Mi perfil", links.OpenProfile)),
            Row("Seguir en otro PC", links.Shared(), Go("Elegir juegos…", "Seguir en otro PC", links.OpenShared))));

        all.Children.Add(Heading("Emuladores"));
        var emulators = links.Emulators();
        var ready = emulators.Count(emulator => emulator.Status.Ready);
        all.Children.Add(Group([
            Row("Emuladores de este PC", ready == emulators.Count ? "Todas las consolas tienen el suyo." : $"{ready} de {emulators.Count} consolas tienen el suyo. Busco los que ya tengas instalados.",
                Go("Buscar…", "Buscar emuladores en este PC", links.FindEmulators)),
            .. emulators.Select(EmulatorRow)]));

        all.Children.Add(Heading("Launcher DIY"));
        var news = Row(links.Version(), "Qué ha cambiado en cada versión.", Go("Novedades", "Novedades de cada versión", links.OpenNews, always: true));
        var help = Row("¿Algo no funciona?", "Revisa lo habitual, te dice cómo arreglarlo y prepara un informe para pedir ayuda.", Go("Revisar…", "Algo no funciona", links.OpenCheckup, always: true));
        all.Children.Add(Group(help, news, Switch("Recibir versiones de prueba", "Te ofrece cada versión antes que a los demás. Puede traer fallos. Se nota al volver a abrir Launcher DIY.", links.Tests(), links.SetTests)));

        (Content, back) = Pieces.Page("Ajustes", Theme.Shade(Color.FromRgb(0x3A, 0x3A, 0x5E)), all);
        back.Click += (_, _) => BackRequested?.Invoke();
    }

    // Each one is written as big as it leaves the letters.
    private WrapPanel Sizes()
    {
        var all = new WrapPanel { Margin = new Thickness(-5, 8, -5, 0) };
        foreach (var size in TextSize.All)
        {
            var on = size == TextSize.Chosen;
            var words = new StackPanel { Children = { Text("Aa", 25 * size.Scale, "TextBrush", FontWeights.SemiBold), Text((on ? "✓  " : "") + size.Name, 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 2, 0, 0)) } };
            foreach (TextBlock line in words.Children) line.HorizontalAlignment = HorizontalAlignment.Center;
            ((TextBlock)words.Children[0]).VerticalAlignment = VerticalAlignment.Bottom;
            var card = new Button { Content = words, MinWidth = 132, Padding = new Thickness(9, 7, 9, 10), Margin = new Thickness(5), BorderThickness = new Thickness(2), Background = Glass(0x10), VerticalContentAlignment = VerticalAlignment.Bottom };
            card.SetResourceReference(BorderBrushProperty, on ? "MintBrush" : "LineBrush");
            AutomationProperties.SetName(card, $"Texto {size.Name.ToLowerInvariant()}" + (on ? ", elegido" : ""));
            card.Click += (_, _) =>
            {
                if (TextSize.Chosen == size) return;
                TextSize.Choose(size);
                Redraw(() => Named(this, $"Texto {size.Name.ToLowerInvariant()}, elegido")?.Focus());
            };
            all.Children.Add(card);
        }
        return all;
    }

    // In the same place of the page.
    private void Redraw(Action then)
    {
        var place = Scroller?.VerticalOffset ?? 0;
        Draw();
        UpdateLayout();
        Scroller?.ScrollToVerticalOffset(place);
        then();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Scroller?.ScrollToVerticalOffset(place));
    }

    private ScrollViewer? Scroller => (Content as Panel)?.Children.OfType<ScrollViewer>().FirstOrDefault();

    // A window opens, and what it says here may have changed.
    private Button Go(string words, string name, Action go, bool always = false)
    {
        var button = new Button { Content = words, VerticalAlignment = VerticalAlignment.Center, MinWidth = 128, IsEnabled = always || !links.ReadOnly };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) =>
        {
            go();
            if (IsLoaded) Redraw(() => Named(this, name)?.Focus());
        };
        return button;
    }

    private static Button? Named(DependencyObject from, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is Button button && AutomationProperties.GetName(button) == name) return button;
            if (Named(child, name) is { } found) return found;
        }
        return null;
    }

    private static StackPanel Words(string title, string hint) => new() { VerticalAlignment = VerticalAlignment.Center, Children = { Text(title, 14.5, "TextBrush", FontWeights.SemiBold), Text(hint, 12.5, "MutedBrush", margin: new Thickness(0, 1, 0, 0)) } };

    private static CheckBox Switch(string title, string hint, bool on, Action<bool> turn, bool can = true)
    {
        var box = new CheckBox { Content = Words(title, hint), IsChecked = on, IsEnabled = can, Style = (Style)Application.Current.FindResource("Switch") };
        AutomationProperties.SetName(box, title);
        AutomationProperties.SetHelpText(box, hint);
        box.Checked += (_, _) => turn(true);
        box.Unchecked += (_, _) => turn(false);
        return box;
    }

    private static DockPanel Row(string title, string hint, FrameworkElement action)
    {
        action.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(action, Dock.Right);
        return new DockPanel { Children = { action, Words(title, hint) } };
    }

    private DockPanel EmulatorRow(Emulator emulator)
    {
        var (view, status, newer, set) = emulator;
        var tile = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Background = view.TileBrush, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new System.Windows.Shapes.Path { Data = view.Icon, Fill = view.Accent, Stretch = Stretch.Uniform, Width = 22, Height = 22 } };
        var row = Row(view.Name, status.Ready ? status.FullName + (newer is null ? "" : $"  ·  hay una versión nueva, la {newer}") : status.Words, Go(status.Ready ? "Cambiar…" : "Configurar…", $"Configurar el emulador de {view.Name}", set));
        var words = (StackPanel)row.Children[1];
        if (!status.Ready || newer is not null) ((TextBlock)words.Children[1]).SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        words.ToolTip = status.Executable;
        DockPanel.SetDock(tile, Dock.Left);
        row.Children.Insert(1, tile);
        return row;
    }

    // One under another, with a line between them.
    private static Border Group(params FrameworkElement[] rows)
    {
        var all = new StackPanel();
        foreach (var row in rows)
        {
            if (all.Children.Count > 0) all.Children.Add(new Border { Height = 1, Background = Glass(0x14), Margin = new Thickness(0, 11, 0, 11) });
            all.Children.Add(row);
        }
        return Panel(all);
    }
}
