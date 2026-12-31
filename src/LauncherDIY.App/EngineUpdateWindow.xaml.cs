using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

public partial class EngineUpdateWindow : Window
{
    private readonly string? executable;
    private readonly EmulatorUpdateOptions options;
    private readonly CancellationTokenSource lifetime = new();
    private EmulatorUpdateSource? source;
    private EmulatorRelease? latest;
    private Version? installed;
    // Nothing to update: it is installed from the start, in the folder of the app.
    private readonly bool fresh;
    private bool busy;
    private bool installing;

    public EngineUpdateWindow(Platform platform, string? executable)
    {
        this.executable = executable;
        options = EmulatorUpdateCatalog.Resolve(platform, executable);
        fresh = !File.Exists(executable) && options.Sources is [{ } only] && EmulatorUpdates.CanInstall(only);
        InitializeComponent();
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        if (fresh)
        {
            Title = "Instalar emulador";
            InstallButton.Content = "_Instalar";
        }

        UpdateInstalled();
        if (options.Sources.Count == 1)
            SetSource(options.Sources[0]);
        else
        {
            UpdateTitle.Text = "Actualizaciones del emulador";
            ChannelPanel.Visibility = Visibility.Visible;
            ChannelChoices.ItemsSource = options.Sources;
            RefreshActions();
        }
        Loaded += async (_, _) => await QueryLatest();
    }

    public string? UpdatedExecutable { get; private set; }

    protected override void OnClosed(EventArgs e)
    {
        lifetime.Cancel();
        lifetime.Dispose();
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (installing)
            e.Cancel = true;
    }

    private void SelectChannel(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { DataContext: EmulatorUpdateSource selected })
            SetSource(selected);
    }

    private void SetSource(EmulatorUpdateSource selected)
    {
        source = selected;
        latest = null;
        UpdateTitle.Text = fresh ? $"Instalar {selected.Name}" : $"Actualizaciones de {selected.Name}";
        UpdateGuide.Text = options.Recognized && File.Exists(executable)
            ? selected.Instructions
            : fresh ? $"Se descarga de su página oficial y se guarda en la carpeta «Emuladores» de Launcher DIY."
            : $"Consulta las descargas de {selected.Name} para tu consola.";
        RefreshActions();
    }

    private void UpdateInstalled()
    {
        installed = EmulatorUpdateCatalog.InstalledVersion(executable);
        InstalledText.Text = !File.Exists(executable)
            ? "Aún no está instalado"
            : (EmulatorFinder.NameOf(executable) ?? Path.GetFileName(executable)) + (installed is null
                ? " · No se puede saber la versión instalada"
                : $" · Tienes la {EmulatorUpdateCatalog.DisplayVersion(installed)}");
    }

    private void RefreshActions()
    {
        CheckButton.Visibility = source?.LatestReleaseApi is null ? Visibility.Collapsed : Visibility.Visible;
        CheckButton.IsEnabled = !busy;
        DownloadButton.IsEnabled = source is not null && !busy;
        CloseButton.IsEnabled = !installing;
        var canLaunch = latest?.Installs != true && options.Recognized && source?.HasNativeUpdater == true && File.Exists(executable);
        LaunchButton.Visibility = canLaunch ? Visibility.Visible : Visibility.Collapsed;
        LaunchButton.IsEnabled = !busy;
        InstallButton.Visibility = latest?.Installs == true ? Visibility.Visible : Visibility.Collapsed;
        if (latest?.Mgba is not null) UpdateGuide.Text = "Se instala en la misma carpeta: tus ajustes y tus partidas se quedan como están.";
        InstallButton.IsEnabled = !busy;
        ReleaseText.Text = latest is null ? "" : $"Última publicación estable {latest.Tag}";
        ReleaseText.Visibility = latest is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void CheckVersion(object sender, RoutedEventArgs e) => await QueryLatest();

    private async Task QueryLatest()
    {
        if (busy || source is not { LatestReleaseApi: not null } channel)
            return;

        var cancellation = lifetime.Token;
        busy = true;
        latest = null;
        UpdateInstalled();
        ShowStatus("Consultando la última versión estable…");
        RefreshActions();
        try
        {
            latest = await EmulatorUpdates.CheckLatestAsync(channel, options.Recognized ? executable : null, cancellation, install: fresh);
            cancellation.ThrowIfCancellationRequested();
            var message = (options.Recognized, installed, latest.Version) switch
            {
                _ when fresh => !latest.Installs ? "Esta versión no se puede instalar desde aquí. Descárgala de su página." : $"Lista para instalar: son unos {Math.Max(1, (latest.Azahar?.Bytes ?? latest.Package!.Bytes) / 1_000_000)} MB. Antes se comprueba que la descarga es la oficial.",
                (true, { } local, { } stable) when local == stable => "Tu instalación está en la última versión estable.",
                (true, { } local, { } stable) when local > stable => "Tu instalación tiene una versión posterior a la estable.",
                (true, { } local, { } stable) when local < stable && latest.Azahar is not null =>
                    "La actualización de Azahar es compatible. Se instalará en una carpeta nueva y se conservará la anterior.",
                (true, { } local, { } stable) when local < stable && latest is { Package: not null } or { Mgba: not null } =>
                    $"Cierra {channel.Name} antes de instalar. La versión anterior quedará guardada en su carpeta.",
                (true, { } local, { } stable) when local < stable =>
                    "Hay una versión estable más reciente disponible en el proyecto.",
                _ => "Publicación oficial disponible para consulta.",
            };
            ShowStatus(message);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException
            or InvalidDataException or IOException)
        {
            ShowStatus("No se pudo consultar la versión. Puedes abrir las descargas oficiales.", error: true);
        }
        finally
        {
            busy = false;
            if (!cancellation.IsCancellationRequested)
                RefreshActions();
        }
    }

    private void OpenOfficial(object sender, RoutedEventArgs e)
    {
        if (source is { } channel)
            Open(new ProcessStartInfo(channel.Releases.AbsoluteUri) { UseShellExecute = true },
                "No se pudo abrir el navegador.");
    }

    private void OpenEmulator(object sender, RoutedEventArgs e)
    {
        if (!options.Recognized || !File.Exists(executable) || source?.HasNativeUpdater != true)
            return;

        if (EmulatorUpdateCatalog.IsRunning(executable) ||
            (source.Name == "Fritchii" && EmulatorUpdateCatalog.IsRunning(
                Path.Combine(Path.GetDirectoryName(executable)!, "fritchii.exe"))))
        {
            ShowStatus("El emulador ya está abierto. Usa su ventana para buscar actualizaciones.");
            return;
        }

        Open(new ProcessStartInfo(executable)
        {
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            UseShellExecute = false,
        }, "No se pudo abrir el emulador. Comprueba el ejecutable configurado.");
    }

    private void Open(ProcessStartInfo start, string error)
    {
        try
        {
            using var process = Process.Start(start);
        }
        catch (Exception failure) when (failure is Win32Exception or IOException or UnauthorizedAccessException
            or InvalidOperationException)
        {
            ShowStatus(error, error: true);
        }
    }

    private async void InstallUpdate(object sender, RoutedEventArgs e)
    {
        if (busy || !fresh && executable is null || latest is not { Installs: true } release || source is null)
            return;

        var engine = source.Name;
        var details = release.Mgba is not null
            ? "Se instalará en la carpeta actual, sin tocar tus ajustes ni tus partidas. La versión anterior se guarda dentro, en su propia carpeta."
            : release.Azahar is null
            ? "Se instalará en la carpeta actual y se conservará una copia del ejecutable anterior."
            : "Se instalará en una carpeta nueva, se copiarán los datos portátiles y el lanzador usará la nueva versión.";
        // Installing from nothing does not touch anything: there is nothing to ask.
        if (!fresh && !Dialog.Yes(this, $"Instalar {engine}", $"¿Instalar la versión oficial {release.Tag} de {engine}?", details, "_Instalar"))
            return;

        var cancellation = lifetime.Token;
        busy = true;
        installing = true;
        ShowStatus($"Instalando {engine}…");
        var progress = new Progress<EmulatorUpdateProgress>(ShowProgress);
        ShowProgress(new(EmulatorUpdatePhase.Downloading, 0));
        RefreshActions();
        try
        {
            if (fresh)
            {
                UpdatedExecutable = await EmulatorUpdates.InstallNewAsync(release, AppContext.BaseDirectory, cancellation, progress);
            }
            else if (release.Azahar is { } azahar)
            {
                UpdatedExecutable = await EmulatorUpdates.InstallAzaharAsync(executable!, azahar, cancellation, progress);
            }
            else if (release.Mgba is { } mgba)
            {
                UpdatedExecutable = await EmulatorUpdates.InstallMgbaAsync(executable!, mgba, cancellation, progress);
            }
            else if (release.Package is { } melonDs)
            {
                await EmulatorUpdates.InstallMelonDsAsync(executable!, melonDs, cancellation, progress);
                cancellation.ThrowIfCancellationRequested();
                latest = release with { Package = null };
                UpdateInstalled();
                ShowStatus("melonDS está actualizado. La copia anterior está en la carpeta del emulador.");
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
        {
            ShowStatus(error.Message, error: true);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            ShowStatus("No se pudo descargar. Comprueba la conexión e inténtalo de nuevo.", error: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus(fresh ? "No se pudo guardar en la carpeta de Launcher DIY. Comprueba el espacio libre y que puedas escribir en ella."
                : "No se pudo instalar la actualización. Comprueba que el emulador esté cerrado y que puedas escribir en su carpeta.", error: true);
        }
        finally
        {
            busy = false;
            installing = false;
            ProgressPanel.Visibility = Visibility.Collapsed;
            if (!cancellation.IsCancellationRequested)
                RefreshActions();
        }
        if (UpdatedExecutable is not null)
            DialogResult = true;
    }

    private void ShowProgress(EmulatorUpdateProgress progress)
    {
        if (!installing)
            return;

        var phase = progress.Phase switch
        {
            EmulatorUpdatePhase.Downloading => "Descargando",
            EmulatorUpdatePhase.Verifying => "Verificando el paquete",
            EmulatorUpdatePhase.Installing => "Instalando archivos",
            EmulatorUpdatePhase.CopyingData => "Copiando datos portátiles",
            _ => "Instalando",
        };
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = progress.Percent is { } percent ? $"{phase} · {percent} %" : phase;
        UpdateProgressBar.IsIndeterminate = progress.Percent is null;
        UpdateProgressBar.Value = progress.Percent ?? 0;
    }

    private void ShowStatus(string message, bool error = false)
    {
        UpdateStatus.Text = message;
        UpdateStatus.Visibility = Visibility.Visible;
        UpdateStatus.Foreground = (Brush)FindResource(error ? "WarningBrush" : "MutedBrush");
        UIElementAutomationPeer.CreatePeerForElement(UpdateStatus)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
