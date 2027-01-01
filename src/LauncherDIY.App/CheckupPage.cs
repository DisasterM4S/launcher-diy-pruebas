using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «Algo no funciona»: what has been looked at, how to fix it, and the report to ask for help.
internal sealed class CheckupPage : UserControl
{
    // Look: does it all again. Repair: what the button of a line does.
    public sealed record Links(Func<Task<IReadOnlyList<Checkup.Item>>> Look, Func<Checkup.Item, Task> Repair, Func<IReadOnlyList<Checkup.Item>, string> Report, bool ReadOnly);

    private readonly Links links;
    private readonly StackPanel all = new() { Margin = new Thickness(0, 0, 10, 14), MaxWidth = 900 };
    private bool looking;

    public event Action? BackRequested;

    public CheckupPage(Links links)
    {
        this.links = links;
        AutomationProperties.SetName(this, "Algo no funciona");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (Content, var back) = Page("Algo no funciona", Theme.Shade(Color.FromRgb(0x3A, 0x3A, 0x5E)), all);
        back.Click += (_, _) => BackRequested?.Invoke();
        Loaded += async (_, _) =>
        {
            back.Focus();
            await Draw();
        };
    }

    private async Task Draw()
    {
        if (looking) return;
        looking = true;
        try
        {
            if (all.Children.Count == 0) all.Children.Add(Panel(Text("Revisando…", 14, "MutedBrush")));
            var items = await links.Look();
            all.Children.Clear();
            var wrong = items.Where(item => !item.Good).ToList();
            all.Children.Add(Panel(new StackPanel
            {
                Children =
                {
                    Text(wrong.Count switch { 0 => "No encuentro nada raro", 1 => "Hay 1 cosa que revisar", _ => $"Hay {wrong.Count} cosas que revisar" }, 18, "TextBrush", FontWeights.SemiBold),
                    Text(wrong.Count == 0 ? "Si algo sigue fallando, copia el informe y envíaselo a quien te ayude, contando qué hacías." : "Empieza por ellas. Si no se arregla, copia el informe y envíaselo a quien te ayude.", 13, "MutedBrush", margin: new Thickness(0, 3, 0, 0)),
                    Buttons(items),
                },
            }));
            if (wrong.Count > 0) all.Children.Add(Heading("Para revisar"));
            foreach (var item in wrong) all.Children.Add(Line(item));
            all.Children.Add(Heading("Está bien"));
            all.Children.Add(Panel(List(items.Where(item => item.Good))));
        }
        finally
        {
            looking = false;
        }
    }

    private WrapPanel Buttons(IReadOnlyList<Checkup.Item> items)
    {
        var copy = new Button { Content = "_Copiar informe", Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(copy, "Copiar informe");
        var said = Text("No lleva tu nombre, tus carpetas ni los nombres de tus juegos.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 0));
        said.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(links.Report(items));
                said.Text = "Copiado. Pégalo en el mensaje con Ctrl + V.";
            }
            // Another program has the clipboard.
            catch (System.Runtime.InteropServices.ExternalException)
            {
                said.Text = "No se pudo copiar. Inténtalo otra vez.";
            }
        };
        var again = new Button { Content = "_Revisar otra vez", Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetName(again, "Revisar otra vez");
        again.Click += async (_, _) => await Draw();
        return new WrapPanel { Margin = new Thickness(0, 12, 0, 0), Children = { copy, again, said } };
    }

    private Border Line(Checkup.Item item)
    {
        var row = new DockPanel();
        if (item.Fix is not Checkup.Fix.None && !links.ReadOnly)
        {
            var words = item.Fix switch { Checkup.Fix.Runtime => "Descargar", Checkup.Fix.Rpc => "Activar", _ => "Configurar…" };
            var button = new Button { Content = words, MinWidth = 128, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            AutomationProperties.SetName(button, $"{words}: {item.Title}");
            button.Click += async (_, _) =>
            {
                await links.Repair(item);
                await Draw();
            };
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
        }
        row.Children.Add(Words(item));
        return Panel(row);
    }

    private static StackPanel List(IEnumerable<Checkup.Item> items)
    {
        var list = new StackPanel();
        foreach (var item in items)
        {
            var words = Words(item);
            words.Margin = new Thickness(0, 5, 0, 5);
            list.Children.Add(words);
        }
        return list;
    }

    private static StackPanel Words(Checkup.Item item)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text((item.Good ? "✓  " : "!  ") + item.Title, 14.5, item.Good ? "TextBrush" : "WarningBrush", FontWeights.SemiBold), Text(item.Words, 12.5, "MutedBrush", margin: new Thickness(0, 1, 0, 0)) } };
        if (item.Private is { } names) words.Children.Add(Text(names, 12.5, "TextBrush", margin: new Thickness(0, 2, 0, 0)));
        return words;
    }
}
