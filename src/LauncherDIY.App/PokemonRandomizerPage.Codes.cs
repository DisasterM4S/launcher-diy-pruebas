using System.Globalization;
using System.Windows;
using System.Windows.Input;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Shared codes: the seed and options of this page as a short text, and the other way round.
public partial class PokemonRandomizerPage
{
    private byte gameNumber;
    private Task<uint>? fingerprint;

    // Reading a whole DS game takes a moment: it starts with the page.
    private void PrepareCode(string? romPath, GameLook? look)
    {
        gameNumber = GameLook.Number(look);
        fingerprint = romPath is null ? Task.FromResult(0u) : Task.Run(() => PokemonRandomizationCode.Fingerprint(romPath));
    }

    public async Task<PokemonRandomizationCode> CodeOf(PokemonRandomizerOptions options) =>
        new(PokemonRandomizationCode.CurrentRevision, gameNumber, await fingerprint!, options.Seed, options.Selected);

    private async void OpenCodes(object sender, RoutedEventArgs e)
    {
        CodeMessage.Visibility = Visibility.Collapsed;
        FriendCode.Text = "";
        CodePopup.IsOpen = true;
        FriendCode.Focus();
        await ShowOwnCode();
    }

    private async Task ShowOwnCode()
    {
        var selected = boxes.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToHashSet();
        var ready = TryReadSeed(out var seed) && selected.Count > 0;
        CopyCodeButton.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        OwnCode.Text = "";
        OwnCodeHint.Text = ready
            ? "Lleva tu semilla y tus opciones. La otra persona debe elegir el mismo juego original y pulsar Randomizar."
            : "Aparecerá aquí cuando actives alguna opción.";
        if (ready) OwnCode.Text = (await CodeOf(new PokemonRandomizerOptions(seed, selected))).ToString();
    }

    private void CopyCode(object sender, RoutedEventArgs e)
    {
        if (OwnCode.Text.Length == 0) return;
        OwnCodeHint.Text = TryCopy(OwnCode.Text) ? "Copiado. Pégalo en un chat con Ctrl + V."
            : "Otra aplicación está usando el portapapeles. Inténtalo de nuevo.";
    }

    public static bool TryCopy(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    }

    private void FriendCodeKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        UseCode(sender, e);
    }

    private async void UseCode(object sender, RoutedEventArgs e)
    {
        void Warn(string text)
        {
            CodeMessage.Text = text;
            CodeMessage.Visibility = Visibility.Visible;
        }

        if (PokemonRandomizationCode.Parse(FriendCode.Text) is not { } code)
        {
            Warn(FriendCode.Text.Trim().Length == 0 ? "Pega el código que te han pasado."
                : "Ese código no es válido: puede faltar un trozo o haber una letra cambiada. Cópialo entero.");
            return;
        }
        if (code.Game != gameNumber)
        {
            Warn((PokemonGames.HackTitle(code.Rom) ?? GameLook.TitleOf(code.Game)) is { } title
                ? $"Ese código es de {title}. Vuelve a la biblioteca, elige ese juego y pulsa Randomizar."
                : "Ese código es de un juego que esta versión no conoce. Actualiza Launcher DIY.");
            return;
        }
        var rom = await fingerprint!;
        SeedField.Text = code.Seed.ToString(CultureInfo.InvariantCulture);
        Apply(code.Options.ToList());

        var missing = PokemonRandomizerOptions.Current(code.Options).Count(option => !IsSelected(option));
        var problems = new List<string>();
        if (code.Rom != 0 && rom != 0 && code.Rom != rom)
            problems.Add("tu juego no es idéntico al suyo (otra región o revisión, o ya randomizado)");
        if (code.Revision != PokemonRandomizationCode.CurrentRevision)
            problems.Add("se creó con otra versión del randomizador: actualizad los dos Launcher DIY");
        if (missing > 0)
            problems.Add(missing == 1 ? "una de sus opciones no está disponible en tu juego" : $"{missing} de sus opciones no están disponibles en tu juego");
        if (problems.Count > 0)
        {
            Warn($"Código aplicado, pero la variante puede salir distinta: {string.Join("; ", problems)}.");
            await ShowOwnCode();
            return;
        }
        CodePopup.IsOpen = false;
        ValidationMessage.Text = "Código aplicado. Pulsa Randomizar.";
        ContinueButton.Focus();
    }
}
