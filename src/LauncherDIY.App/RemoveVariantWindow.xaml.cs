using System.Globalization;
using System.Windows;

namespace LauncherDIY.App;

// Removing from the library a game that this app made, randomized or with a patch, with the choice of deleting its file too.
public partial class RemoveVariantWindow : Window
{
    // What: "randomizado" or "juego con parche".
    public RemoveVariantWindow(string name, string what, long bytes)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        Question.Text = $"¿Quitar «{name}» de la biblioteca?";
        var culture = CultureInfo.GetCultureInfo("es-ES");
        var size = bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", culture) + " GB"
            : Math.Max(1, Math.Round(bytes / (double)(1L << 20))).ToString("0", culture) + " MB";
        DeleteText.Text = $"Borrar también el {what} ({size})";
        ChoiceChanged(this, new RoutedEventArgs());
    }

    public bool DeleteFiles => DeleteBox.IsChecked == true;

    private void ChoiceChanged(object sender, RoutedEventArgs e)
    {
        Note.Text = DeleteFiles
            ? "El juego y sus archivos de datos irán a la papelera. El juego original no se toca, y tu partida guardada tampoco."
            : "El archivo se queda en su carpeta y puedes volver a añadirlo cuando quieras.";
        ConfirmButton.Content = DeleteFiles ? "_Quitar y borrar" : "_Quitar";
    }

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
