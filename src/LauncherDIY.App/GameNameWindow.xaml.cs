using System.Windows;

namespace LauncherDIY.App;

public partial class GameNameWindow : Window
{
    public GameNameWindow(string currentName)
    {
        InitializeComponent();
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        NameField.Text = currentName;
        Loaded += (_, _) =>
        {
            NameField.Focus();
            NameField.SelectAll();
        };
    }

    public string GameTitle => NameField.Text;

    private void SaveName(object sender, RoutedEventArgs e) => DialogResult = true;
}
