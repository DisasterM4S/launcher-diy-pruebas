using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

internal sealed class ProfileWindow : Window
{
    private readonly ProfileSync profile;
    private readonly Func<ProfileSync.Link?> link;
    private readonly Func<string> words;
    private readonly Func<ProfileCloud?,bool,bool,Task> run;
    private readonly RadioButton useProfile = new() { Content = "Usar el progreso del perfil", IsChecked = true };
    private readonly Action<bool> disconnect;
    private readonly TextBox address = new() { Margin = new(0,8,0,10) };
    private readonly PasswordBox secret = new() { Margin = new(0,8,0,10), Padding = new(8,6,8,6) };
    private readonly TextBlock notice = Text("", 13, "MutedBrush", margin: new(4,10,4,0));
    private bool busy;

    public ProfileWindow(ProfileSync profile, Func<ProfileSync.Link?> link, Func<string> words,
        Func<ProfileCloud?,bool,bool,Task> run, Action<bool> disconnect)
    {
        (this.profile,this.link,this.words,this.run,this.disconnect) = (profile,link,words,run,disconnect);
        Title = "Mi perfil";
        Width = 580;
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height - 30;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        foreach (var box in new Control[] { address, secret })
        {
            box.SetResourceReference(BackgroundProperty, "CanvasBrush");
            box.SetResourceReference(ForegroundProperty, "TextBrush");
            box.SetResourceReference(BorderBrushProperty, "MutedBrush");
            box.Padding = new Thickness(8,6,8,6);
        }
        address.CaretBrush = secret.CaretBrush = (Brush)FindResource("TextBrush");
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        Closing += (_, e) => e.Cancel = busy;
        AutomationProperties.SetName(address, "Dirección de Firebase");
        AutomationProperties.SetName(secret, "Código privado de perfil");
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        Draw();
    }

    private Button ActionButton(string title, Action click, bool primary = false)
    {
        var b = new Button { Content = title, Margin = new(0,3,8,3) };
        if (primary)
        {
            b.SetResourceReference(BackgroundProperty, "MintBrush");
            var accent = ((SolidColorBrush)FindResource("MintBrush")).Color;
            b.Content = new TextBlock { Text = title, Foreground = accent.ScR * .21 + accent.ScG * .72 + accent.ScB * .07 > .18 ? Brushes.Black : Brushes.White };
            AutomationProperties.SetName(b, title);
        }
        b.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception) { notice.Text = "No se pudo completar la operación. Revisa el portapapeles y el acceso a la carpeta."; }
        };
        return b;
    }

    private void Copy(string value, string message) { Clipboard.SetText(value); notice.Text = message; }

    private async void Sync(bool? create)
    {
        if (busy) return;
        try
        {
            var cloud = create switch { true => ProfileCloud.Create(address.Text), false => ProfileCloud.Parse(secret.Password), null => null };
            if (cloud is not null && !cloud.Code.StartsWith("https://", StringComparison.Ordinal) && AppFolders.Custom is null)
                throw new FormatException();
            busy = true;
            IsEnabled = false;
            notice.Text = "Sincronizando…";
            await run(cloud, create == true, create == false && useProfile.IsChecked == true);
            notice.Text = profile.Active ? "" : words();
            if (profile.Active) { secret.Clear(); Draw(); }
        }
        catch (FormatException) { notice.Text = create == true ? "Pega la dirección de Realtime Database." : "Pega el código completo de «Mi perfil»."; }
        catch (Exception) { notice.Text = "No se pudo sincronizar el perfil."; }
        finally { busy = false; IsEnabled = true; }
    }

    private void Leave(bool restore)
    {
        if (!Dialog.Yes(this, restore ? "Recuperar copia" : "Desvincular este PC",
            restore ? "¿Volver al perfil anterior a la vinculación?" : "¿Dejar de sincronizar en este PC?",
            restore ? "Desvincula este PC y recupera su álbum, actividad y preferencias. Se guarda una copia del perfil actual."
                : "Conservarás tus datos en ambos equipos. El código seguirá dando acceso al perfil.", "_Continuar", careful: true)) return;
        disconnect(restore);
        Close();
    }

    private void Draw()
    {
        (notice.Parent as Panel)?.Children.Remove(notice);
        var all = new StackPanel { Margin = new(22,16,22,18) };
        all.Children.Add(Text("Mi perfil", 23, "TextBrush", FontWeights.SemiBold));
        all.Children.Add(Text("Cromos, fichas, Pokédex, actividad, aspecto y torneo se guardan cifrados en tu Firebase. Para juegos y partidas usa «Seguir en otro PC».", 14, "TextBrush", margin: new(4,6,4,12)));
        if (profile.Active)
        {
            var body = new StackPanel();
            body.Children.Add(Text(words(), 15, "TextBrush", FontWeights.SemiBold));
            if (link()?.Base?.Album.Adelantos is { } due)
            {
                var debt = new[] { (due.Packs,"sobres"), (due.Tokens,"fichas"), (due.Silver,"de plata"), (due.Gold,"de oro"), (due.Golden,"sobres dorados"), (due.Dust,"polvos") };
                body.Children.Add(Text("Gastaste el mismo saldo sin conexión en dos equipos. Conservas los premios. Se descontará de lo próximo que ganes " +
                    string.Join(", ", debt.Where(x => x.Item1 > 0).Select(x => $"{x.Item1} {x.Item2}")) + ".", 13, "WarningBrush", margin: new(0,8,0,4)));
            }
            body.Children.Add(Text("Equipos que han usado este perfil", 13, "MutedBrush", margin: new(0,12,0,4)));
            if (link() is { } current)
                foreach (var (id, device) in current.Devices ?? [])
                    body.Children.Add(Text(device.Name + (id == current.Id ? "   ·   Este PC" : ""), 14, "TextBrush"));
            body.Children.Add(Text("Pega el código en «Mi perfil» del otro equipo. Guárdalo en privado. Quien lo tenga puede leer y modificar el perfil y acceder al torneo.", 13, "MutedBrush", margin: new(0,10,0,8)));
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Sincronizar ahora", () => Sync(null), true));
            actions.Children.Add(ActionButton("Copiar código privado", () => Copy(profile.Current!.Code, "Código copiado. Pégalo solo en tu otro equipo.")));
            body.Children.Add(actions);
            all.Children.Add(Panel(body));
            var extra = new WrapPanel { Margin = new(4,8,0,0) };
            extra.Children.Add(ActionButton("Desvincular este PC", () => Leave(false)));
            extra.Children.Add(ActionButton("Recuperar copia anterior", () => Leave(true)));
            all.Children.Add(extra);
        }
        else
        {
            var join = new StackPanel();
            join.Children.Add(Text("Ya tengo un perfil", 16, "TextBrush", FontWeights.SemiBold));
            join.Children.Add(Text("Pega tu código privado. Guardaré una copia antes de vincular. Tus partidas se conservan en ambos casos.", 13, "MutedBrush", margin: new(0,4,0,0)));
            join.Children.Add(secret);
            void Option(RadioButton radio, string detail)
            {
                radio.SetResourceReference(ForegroundProperty, "TextBrush");
                radio.FontWeight = FontWeights.SemiBold;
                radio.VerticalContentAlignment = VerticalAlignment.Center;
                join.Children.Add(radio);
                join.Children.Add(Text(detail, 13, "MutedBrush", margin: new(20,2,0,10)));
            }
            Option(useProfile, "Sustituye el álbum, las fichas, los sobres y los premios de este PC por los del perfil. Solo se sumarán los premios que ganes a partir de ahora.");
            Option(new RadioButton { Content = "Combinar progreso" }, "Une las dos colecciones y conserva el saldo mayor de cada tipo, sin repetir la bienvenida.");
            join.Children.Add(ActionButton("Vincular este PC", () => Sync(false), true));
            all.Children.Add(Panel(join));
            var start = new StackPanel();
            start.Children.Add(Text("Crear un perfil en este PC", 16, "TextBrush", FontWeights.SemiBold));
            start.Children.Add(Text("En tu Realtime Database publica las reglas de perfiles y torneos. Puedes usar la base del torneo. Si tienes otras reglas, consérvalas. Pega aquí la dirección de «Datos».", 13, "MutedBrush", margin: new(0,4,0,0)));
            address.Text = TournamentCode.Parse(new TournamentStore(System.IO.Path.Combine(AppFolders.Root, TournamentStore.FileName)).Load().Codigo ?? "")?.Database.AbsoluteUri ?? "";
            start.Children.Add(address);
            var actions = new WrapPanel();
            actions.Children.Add(ActionButton("Copiar reglas", () => Copy(TournamentRoom.Rules, "Reglas copiadas. Pégalas en «Reglas» y pulsa «Publicar».")));
            actions.Children.Add(ActionButton("Crear perfil", () => Sync(true)));
            start.Children.Add(actions);
            all.Children.Add(Panel(start));
        }
        all.Children.Add(notice);
        all.Children.Add(new Button { Content = "_Cerrar", IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0,8,4,0) });
        Content = new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
