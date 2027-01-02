using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «Mi partida» of a fan game of PC: what each of its saves says, and the copies to go back to.
internal sealed class PcRunPage : UserControl
{
    private readonly string game, name;
    private readonly PcSaveCopies copies;
    private readonly Window window;
    private readonly bool readOnly;
    private readonly StackPanel all = new() { Margin = new Thickness(0, 0, 10, 14), MaxWidth = 900 };
    private readonly ResourceDictionary pieces;
    private string said = "";
    private bool busy, more;

    public event Action? BackRequested;
    public event Action? PlayRequested;

    public PcRunPage(string game, string name, PcSaveCopies copies, ResourceDictionary pieces, Color accent, Window window, bool readOnly)
    {
        (this.game, this.name, this.copies, this.pieces, this.window, this.readOnly) = (game, name, copies, pieces, window, readOnly);
        RunView.Paint(pieces, accent);
        AutomationProperties.SetName(this, "Mi partida");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        var play = new Button { Content = "▶  _Jugar", MinWidth = 110, Style = (Style)Application.Current.FindResource("PrimaryButton"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(play, $"Jugar a {name}");
        play.Click += (_, _) => PlayRequested?.Invoke();
        (Content, var back) = Page(name, Theme.Shade(Color.FromRgb(0x3A, 0x44, 0x5E)), all, play);
        back.Click += (_, _) => BackRequested?.Invoke();
        void Again(object? sender, EventArgs e) => _ = Draw();
        Loaded += async (_, _) =>
        {
            back.Focus();
            window.Activated += Again;
            await Draw();
        };
        Unloaded += (_, _) => window.Activated -= Again;
    }

    private async Task Draw()
    {
        if (busy) return;
        busy = true;
        try
        {
            if (all.Children.Count == 0) all.Children.Add(Panel(Text("Leyendo la partida…", 14, "MutedBrush")));
            var (saves, unread, kept, now) = await Task.Run(() =>
            {
                try { if (!readOnly) copies.Take(automaticToo: !PcGame.IsOpen(game)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { System.Diagnostics.Trace.TraceWarning(error.Message); }
                var files = PcGame.SaveFiles(game);
                var read = files.Select(file => PcSave.Read(game, file)).OfType<PcSave>().OrderByDescending(save => save.SavedAt).ToList();
                var prints = new HashSet<(string, string)>();
                foreach (var file in files)
                    try { prints.Add((Path.GetFileName(file).ToUpperInvariant(), PcSaveCopies.Fingerprint(PcSave.ReadShared(file)))); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
                return (read, files.Count - read.Count, copies.List(), prints);
            });
            all.Children.Clear();
            if (said.Length > 0) all.Children.Add(Said(said));
            if (saves.Count == 0)
                all.Children.Add(Empty(unread > 0 ? "Hay una partida guardada, pero no sé leerla. Sus copias se hacen igual." : "Aún no hay ninguna partida. Cuando guardes dentro del juego, aquí verás tu equipo, tus medallas y las horas jugadas."));
            foreach (var save in saves) all.Children.Add(Run(save, saves.Count > 1));
            if (kept.Count > 0) all.Children.Add(Heading("Copias de la partida"));
            all.Children.Add(Text(kept.Count > 0 ? "Se hace una cada vez que guardas jugando desde Launcher DIY." : "Cada vez que guardes jugando desde Launcher DIY se hará una copia, por si quieres volver atrás.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 6)));
            const int first = 8;
            foreach (var copy in more ? kept : kept.Take(first)) all.Children.Add(Kept(copy, now.Contains((copy.Archivo.ToUpperInvariant(), copy.Huella)), several: kept.Select(one => one.Archivo).Distinct().Count() > 1));
            if (!more && kept.Count > first)
            {
                var rest = new Button { Content = $"_Ver las {kept.Count}", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4) };
                rest.Click += async (_, _) => { more = true; await Draw(); };
                all.Children.Add(rest);
            }
            if (PcGame.SaveFolder(game) is { } folder && Directory.Exists(folder))
            {
                var open = new Button { Content = "_Abrir la carpeta de la partida", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 12, 4, 0) };
                open.Click += (_, _) => Folders.Show(PcGame.SaveFiles(game).FirstOrDefault() ?? folder);
                all.Children.Add(open);
            }
        }
        finally
        {
            busy = false;
        }
    }

    private static Border Said(string words)
    {
        var text = Text(words, 13.5, "TextBrush");
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        return Panel(text);
    }

    private Border Run(PcSave save, bool several)
    {
        var progress = save.Progress;
        var words = new StackPanel();
        words.Children.Add(Text(several ? PcGame.SlotName(save.File) : save.Trainer.Length > 0 ? $"La partida de {save.Trainer}" : "Tu partida", 17, "TextBrush", FontWeights.SemiBold));
        var facts = new[]
        {
            progress.BadgeSlots > 0 ? $"{progress.Badges} de {progress.BadgeSlots} medallas" : "", progress.Seconds >= 60 ? AzaharRun.Duration(progress.Seconds) : "",
            save.Boxed switch { 0 => "", 1 => "1 Pokémon en las cajas", var many => $"{many} Pokémon en las cajas" }, $"{save.Money:N0} ₽",
        };
        words.Children.Add(Text(string.Join("  ·  ", facts.Where(fact => fact.Length > 0)), 13.5, "TextBrush", margin: new Thickness(0, 4, 0, 0)));
        words.Children.Add(Text($"Guardada el {CopyView.When(save.SavedAt)}", 12.5, "MutedBrush", margin: new Thickness(0, 2, 0, 0)));
        if (progress.BadgeSlots > 0)
            words.Children.Add(new ItemsControl { ItemsSource = Enumerable.Range(0, progress.BadgeSlots).Select(badge => new RunView.Badge((progress.BadgeFlags >> badge & 1) != 0, false)).ToList(),
                ItemTemplate = (DataTemplate)pieces["BadgePip"], ItemsPanel = (ItemsPanelTemplate)pieces["WrapRow"], Focusable = false, Margin = new Thickness(0, 8, 0, 0), Resources = pieces });
        words.Children.Add(Team(progress.Team.Select(member => (member.Name, member.Words, member.Label, PcArt.Sprite(member))), 64));
        return Panel(words);
    }

    private static WrapPanel Team(IEnumerable<(string Name, string Level, string Label, ImageSource? Sprite)> team, double size)
    {
        var row = new WrapPanel { Margin = new Thickness(-4, 8, 0, 0) };
        foreach (var member in team)
        {
            var sprite = new Image { Source = member.Sprite, Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
            var one = new StackPanel { Width = size + 34, ToolTip = member.Label, Children = { sprite } };
            AutomationProperties.SetName(one, member.Label);
            var called = Line(member.Name, 12.5, "TextBrush", FontWeights.SemiBold);
            called.TextAlignment = TextAlignment.Center;
            one.Children.Add(called);
            if (member.Level.Length > 0) one.Children.Add(Text(member.Level, 12, "MutedBrush", align: TextAlignment.Center));
            row.Children.Add(one);
        }
        return row;
    }

    private Border Kept(PcSaveCopies.Copy copy, bool current, bool several)
    {
        var row = new DockPanel();
        var title = CopyView.When(copy.Guardado);
        if (!current && !readOnly)
        {
            var go = new Button { Content = "Volver a ella", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            AutomationProperties.SetName(go, $"Volver a la partida del {title}");
            go.Click += async (_, _) => await Return(copy, title);
            DockPanel.SetDock(go, Dock.Right);
            row.Children.Add(go);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text((several ? PcGame.SlotName(copy.Archivo) + "  ·  " : "") + title, 14.5, "TextBrush", FontWeights.SemiBold));
        var facts = new[] { copy.Medallas is { } badges ? $"{badges} {(badges == 1 ? "medalla" : "medallas")}" : "", copy.Segundos >= 60 ? AzaharRun.Duration(copy.Segundos) : "",
            current ? "Tu partida de ahora" : copy.AntesDeVolver ? $"La que tenías al volver atrás ({CopyView.When(copy.Hecha)})" : "" };
        words.Children.Add(Text(string.Join("  ·  ", facts.Where(fact => fact.Length > 0)), 12.5, "MutedBrush", margin: new Thickness(0, 2, 0, 0)));
        if (copy.Equipo.Count > 0)
            words.Children.Add(Team(copy.Equipo.Select(member => new PokemonProgress.Member(member.Especie, member.Nombre, member.Nivel, member.Clave is { } key ? PcGame.Icon(game, key) : PcGame.Icon(game, member.Especie), member.Clave))
                .Select(member => (member.Name, member.Words, member.Label, PcArt.Sprite(member))), 40));
        row.Children.Add(words);
        return Panel(row);
    }

    private async Task Return(PcSaveCopies.Copy copy, string title)
    {
        if (busy) return;
        // Closing a message activates the window, which would start reading again.
        busy = true;
        try
        {
            if (PcGame.IsOpen(game))
            {
                Dialog.Tell(window, "Copias de la partida", $"Cierra antes {name}", "Si sigue abierto, escribiría encima de la copia al guardar.");
                return;
            }
            if (!Dialog.Yes(window, "Copias de la partida", $"¿Volver a la partida del {title}?",
                "La que tienes ahora en ese hueco se guarda como otra copia, por si te arrepientes.", "_Volver a ella", careful: true)) return;
            try
            {
                await Task.Run(() =>
                {
                    if (PcGame.IsOpen(game)) throw new IOException($"{name} está abierto.");
                    copies.Restore(copy);
                });
                said = $"Listo: la próxima vez que abras el juego seguirás desde el {title}." + (PcGame.HasManySlots(copy.Archivo)
                    ? $" Si «Continuar» te ofrece otra, busca «{Path.GetFileNameWithoutExtension(copy.Archivo)}» con las flechas izquierda y derecha." : "");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                said = $"No se ha podido volver a esa copia, y tu partida sigue como estaba. {error.Message}";
            }
        }
        finally
        {
            busy = false;
        }
        await Draw();
    }
}
