using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// The covers of the games: choosing them, finding them and the one behind the list.
public partial class MainWindow
{
    private async void UpdateCoverBackdrop()
    {
        var revision = ++backdropRevision;
        CoverBackdrop.Visibility = Visibility.Collapsed;
        CoverBackdropImage.Source = null;
        LibraryPanel.ClearValue(Border.BackgroundProperty);
        // Behind the cards the cover would only add noise: there the panel keeps the colours of the console.
        if (showCovers || Selected is not { } row || SystemParameters.HighContrast || coverCancellation.IsCancellationRequested)
            return;

        var cancellation = coverCancellation.Token;
        try
        {
            await Task.Delay(65, cancellation);
            if (revision != backdropRevision)
                return;

            var backdrop = await Task.Run(() => coverImages.LoadBackdrop(row.Entry), cancellation);
            if (revision != backdropRevision || cancellation.IsCancellationRequested || backdrop is not { } art)
                return;

            if (art.Background is { } color)
                LibraryPanel.Background = new SolidColorBrush(color);
            CoverBackdropImage.Source = art.Image;
            CoverBackdropImage.Opacity = art.Opacity;
            CoverBackdrop.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
    }

    private void ChooseCover(object sender, RoutedEventArgs e)
    {
        if (initialLoad.IsReadOnly || Selected is not { } row)
            return;

        var picker = new OpenFileDialog
        {
            Title = "Elegir carátula para " + row.Name,
            Filter = "Imágenes PNG y JPEG|*.png;*.jpg;*.jpeg",
            CheckFileExists = true,
            AddExtension = false,
        };
        if (picker.ShowDialog(this) != true)
            return;

        BitmapSource artwork;
        try
        {
            artwork = CoverImages.ReadFile(picker.FileName);
        }
        catch (Exception error) when (CoverImages.IsImageError(error))
        {
            ShowStatus("No se pudo abrir la imagen. Elige un PNG o JPEG válido de hasta 8 MB.", error: true);
            return;
        }

        try
        {
            ShowCover(row.Entry, coverImages.Save(row.Entry, artwork));
            ShowStatus("Se guardó la carátula.");
        }
        catch (Exception error) when (CoverImages.IsImageError(error))
        {
            ShowStatus("No se pudo guardar la carátula. Comprueba el acceso a la carpeta de datos.", error: true);
        }
    }

    private async void FindCover(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row)
            await FindCovers(Current.Platform, [row.Entry]);
    }

    private async void FindPlatformCovers(object sender, RoutedEventArgs e) =>
        await FindCovers(Current.Platform, libraryRows
            .Where(row => !row.HasCover).Select(row => row.Entry).ToArray());

    private async Task FindCovers(Platform platform, IReadOnlyList<GameEntry> pending, bool reportStatus = true)
    {
        if (initialLoad.IsReadOnly || !GameCovers.HasCatalog(platform.Id) ||
            (reportStatus && manualCoverSearchPending))
            return;

        if (pending.Count == 0)
        {
            if (reportStatus)
                ShowStatus("Los juegos seleccionados ya tienen carátula.");
            return;
        }

        var cancellation = coverCancellation.Token;
        if (reportStatus)
        {
            manualCoverSearchPending = true;
            ShowStatus(CoverSearchNotice);
        }

        var acquired = false;
        var attempted = 0;
        var saved = 0;
        string? errorMessage = null;
        try
        {
            await coverLookupGate.WaitAsync(cancellation);
            acquired = true;

            foreach (var entry in pending)
            {
                if (!StillInLibrary(entry) || await Task.Run(() => coverImages.Load(entry) is not null, cancellation))
                    continue;

                attempted++;
                var artwork = await coverImages.DownloadAsync(entry, cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (artwork is null || !StillInLibrary(entry))
                    continue;

                if (coverImages.Load(entry) is { } existing)
                {
                    ShowCover(entry, existing);
                    continue;
                }

                ShowCover(entry, coverImages.Save(entry, artwork));
                saved++;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            errorMessage = "La búsqueda se interrumpió. Comprueba la conexión e inténtalo de nuevo.";
        }
        catch (Exception error) when (CoverImages.IsImageError(error))
        {
            errorMessage = "No se pudo guardar una carátula. Comprueba el acceso a la carpeta de datos.";
        }
        finally
        {
            if (acquired)
                coverLookupGate.Release();
            if (reportStatus)
                manualCoverSearchPending = false;
        }

        if (!reportStatus || cancellation.IsCancellationRequested || Current.Platform.Id != platform.Id ||
            StatusText.Text != CoverSearchNotice)
            return;

        var summary = saved switch
        {
            0 when attempted == 0 => "Los juegos seleccionados ya tienen carátula.",
            0 => "No se encontraron carátulas para estos nombres. Puedes elegir una imagen.",
            1 => "Se guardó 1 carátula.",
            _ => $"Se guardaron {saved} carátulas.",
        };
        if (errorMessage is not null)
            summary = saved == 0 ? errorMessage : summary + " " + errorMessage;
        else if (saved > 0 && saved < attempted)
            summary += " Puedes elegir una imagen para los juegos restantes.";
        ShowStatus(summary, error: errorMessage is not null);
    }

    private bool StillInLibrary(GameEntry entry) =>
        state.Games.Any(game => game.Id == entry.Id && game.FilePath == entry.FilePath);

    private void ShowCover(GameEntry entry, BitmapSource thumbnail)
    {
        libraryRows.FirstOrDefault(row => row.Entry.Id == entry.Id)?.SetCover(thumbnail);
        if (Selected?.Entry.Id != entry.Id) return;
        UpdateCoverBackdrop();
        // Its box carries the cover too.
        UpdateDetails();
    }
}
