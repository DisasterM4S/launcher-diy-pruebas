using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;
using TextBlock = System.Windows.Controls.TextBlock;
using UiButton = Wpf.Ui.Controls.Button;

namespace LauncherDIY.App;

// The sets of options that the player keeps with a name.
public partial class PokemonRandomizerPage
{
    private RandomizerTemplates? templates;

    private void OpenTemplates(object sender, RoutedEventArgs e)
    {
        templates = new RandomizerTemplates(DataDirectory());
        TemplateName.Text = "";
        TemplateMessage.Visibility = Visibility.Collapsed;
        if (templates.Unreadable) WarnTemplate("No se han podido leer tus perfiles. Vuelve a abrir este menú en un momento.");
        ShowTemplates();
        TemplatePopup.IsOpen = true;
        var usable = TemplateList.Children.OfType<DockPanel>().Select(row => row.Children.OfType<UiButton>().Last()).FirstOrDefault(button => button.IsEnabled);
        if (usable is null) TemplateName.Focus();
        else usable.Focus();
    }

    private HashSet<PokemonOption> Selection() => boxes.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToHashSet();

    private void ShowTemplates()
    {
        TemplateList.Children.Clear();
        foreach (var template in templates!.All) TemplateList.Children.Add(TemplateRow(template));
        TemplateHint.Text = templates.All.Count == 0 ? "Activa las opciones que quieras y guárdalas aquí con un nombre." : "Elige un perfil para aplicar sus opciones a la semilla actual.";
        var count = Selection().Count;
        TemplateSaveTitle.Text = count switch { 0 => "Activa alguna opción para guardar un perfil", 1 => "Guardar la opción activada", _ => $"Guardar las {count} opciones activadas" };
        TemplateNameChanged(this, null);
    }

    private DockPanel TemplateRow(RandomizerTemplates.Template template)
    {
        var options = RandomizerTemplates.OptionsOf(template);
        var usable = options.Where(boxes.ContainsKey).ToHashSet();
        while (usable.Where(option => !Met(option, usable.Contains)).ToArray() is { Length: > 0 } missingRequirements)
            usable.ExceptWith(missingRequirements);
        var omitted = options.Where(option => !usable.Contains(option)).Select(NameOf).ToArray();
        var delete = new UiButton { Content = "Borrar", Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetName(delete, $"Borrar el perfil {template.Nombre}");
        var sure = false;
        delete.Click += (_, _) =>
        {
            if (!sure)
            {
                sure = true;
                delete.Content = "¿Seguro?";
                AutomationProperties.SetName(delete, $"Confirmar: borrar el perfil {template.Nombre}");
                return;
            }
            if (!Work(() => templates!.Delete(template.Nombre))) return;
            ShowTemplates();
            TemplateName.Focus();
        };
        delete.LostKeyboardFocus += (_, _) =>
        {
            (sure, delete.Content) = (false, "Borrar");
            AutomationProperties.SetName(delete, $"Borrar el perfil {template.Nombre}");
        };
        DockPanel.SetDock(delete, Dock.Right);
        var words = new StackPanel();
        words.Children.Add(new TextBlock { Text = template.Nombre, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)FindResource("TextBrush") });
        var count = usable.Count == 1 ? "1 opción disponible" : $"{usable.Count} opciones disponibles";
        words.Children.Add(new TextBlock { Text = count, FontSize = 12, Foreground = (Brush)FindResource("MutedBrush") });
        var reason = omitted.Length == 0 ? "" : $"En este juego se omiten {string.Join(", ", omitted)}.";
        if (omitted.Length > 0)
            words.Children.Add(new TextBlock
            {
                Text = reason, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 3, 0, 0),
                Foreground = (Brush)FindResource("WarningBrush")
            });
        var apply = new UiButton { Content = words, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 7, 12, 8), IsEnabled = usable.Count > 0 };
        AutomationProperties.SetName(apply, $"Usar el perfil {template.Nombre}");
        AutomationProperties.SetHelpText(apply, $"{count}. {reason}".Trim());
        apply.Click += (_, _) => UseTemplate(template.Nombre, usable, omitted.Length);
        return new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { delete, apply } };
    }

    private void UseTemplate(string name, IReadOnlySet<PokemonOption> options, int omitted)
    {
        Apply(options);
        TemplatePopup.IsOpen = false;
        var message = $"Perfil «{name}» aplicado." + (omitted switch
        {
            0 => "", 1 => " Se ha omitido una opción en este juego.", _ => $" Se han omitido {omitted} opciones en este juego.",
        });
        ValidationMessage.Text = ContinueButton.IsEnabled ? message : $"{message} Revisa la semilla.";
        TemplatesButton.Focus();
    }

    private void SaveTemplate(object sender, RoutedEventArgs e)
    {
        var name = TemplateName.Text.Trim();
        if (name.Length == 0 || Selection() is not { Count: > 0 } options) return;
        if (!Work(() => templates!.Save(name, options))) return;
        TemplateName.Text = "";
        ShowTemplates();
        TemplatePopup.IsOpen = false;
        ValidationMessage.Text = $"Perfil «{name}» guardado." + (ContinueButton.IsEnabled ? "" : " Revisa la semilla.");
        TemplatesButton.Focus();
    }

    private bool Work(Action work)
    {
        try
        {
            work();
            TemplateMessage.Visibility = Visibility.Collapsed;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            WarnTemplate($"No se ha podido guardar. {error.Message}");
            return false;
        }
    }

    private void WarnTemplate(string words)
    {
        TemplateMessage.Text = words;
        TemplateMessage.Visibility = Visibility.Visible;
    }

    private void TemplateNameChanged(object sender, TextChangedEventArgs? e)
    {
        if (templates is null) return;
        var name = TemplateName.Text.Trim();
        SaveTemplateButton.Content = name.Length > 0 && templates.Find(name) is not null ? "Sustituir" : "Guardar";
        SaveTemplateButton.IsEnabled = name.Length > 0 && !templates.Unreadable && Selection().Count > 0;
    }

    private void TemplateNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (SaveTemplateButton.IsEnabled) SaveTemplate(sender, e);
    }
}
