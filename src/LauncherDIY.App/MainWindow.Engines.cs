using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The updates of the app, and the emulator of each console.
public partial class MainWindow
{
    private string? GetEngineExecutable(Platform platform) =>
        EmulatorLauncher.ResolveExecutable(platform, state.GetEmulator(platform.Id), AppContext.BaseDirectory);

    private EmulatorStatus EngineOf(Platform platform) => EmulatorStatus.Of(platform, state.GetEmulator(platform.Id), AppContext.BaseDirectory);

    private void UpdateEngineStatus()
    {
        var engine = EngineOf(Current.Platform);
        EngineStatus.Text = engine.Platform.RunsAlone ? "No necesita emulador" : engine.Ready ? engine.FullName : engine.Words;
        EngineStatus.ToolTip = engine.Executable;
        EngineStatus.Foreground = engine.Ready ? new SolidColorBrush(Color.FromRgb(0xE2, 0xE7, 0xF4)) : (Brush)FindResource("WarningBrush");
        ConfigureButton.Visibility = engine.Platform.RunsAlone ? Visibility.Collapsed : Visibility.Visible;
        ConfigureButton.IsEnabled = !initialLoad.IsReadOnly;
        RefreshUpdateIndicator();
        RefreshSteps();
    }

    // The emulator of each console, for the settings page.
    private IReadOnlyList<SettingsPage.Emulator> EveryEngine() => Platforms.Items.OfType<PlatformView>().Where(view => !view.Platform.RunsAlone).Select(view => new SettingsPage.Emulator(view, EngineOf(view.Platform),
        NewerEngine(view.Platform) is { } newer ? EmulatorUpdateCatalog.DisplayVersion(newer.Latest) : null, () => ShowEngineSetup(view.Platform))).ToList();

    private async void CheckEmulatorUpdatesOnLoad(object sender, RoutedEventArgs e)
    {
        Loaded -= CheckEmulatorUpdatesOnLoad;
        if (!changelogWaits) ShowChangelogIfNew();
        _ = CheckAppUpdateAsync();
        await CheckEmulatorUpdatesAsync();
    }

    private AppUpdates.Release? appUpdate;

    private static Version CurrentVersion => new(AppUpdates.Current.Major, AppUpdates.Current.Minor,
        Math.Max(0, AppUpdates.Current.Build));

    // The first time a version opens, its news (and those of any version skipped since the last one seen) show up.
    private void ShowChangelogIfNew()
    {
        var current = CurrentVersion;
        var seen = AppChangelog.ReadSeen(DataRoot);
        if (seen is not null && seen >= current) return;
        AppChangelog.WriteSeen(DataRoot, current);
        // A first install only marks this version; an update marks every version since the one seen.
        var unseen = seen is null
            ? AppChangelog.Entries.Where(entry => entry.Version == current).Select(entry => entry.Version).ToHashSet()
            : AppChangelog.Since(seen, current).Select(entry => entry.Version).ToHashSet();
        if (unseen.Count == 0) return;
        new ChangelogWindow(current, unseen) { Owner = this }.Show();
    }

    private void ShowChangelog(object sender, RoutedEventArgs e) =>
        new ChangelogWindow(CurrentVersion, new HashSet<Version>()) { Owner = this }.ShowDialog();

    // Launcher DIY itself: a button in the sidebar when GitHub has a newer version.
    private async Task CheckAppUpdateAsync()
    {
        AppVersionText.Text = $"Versión {AppUpdates.Current.ToString(3)}";
        appUpdate = await AppUpdates.CheckAsync(DataRoot, updateCancellation.Token);
        if (appUpdate is null) return;
        AppUpdateButton.Content = $"⬇  Actualizar a {appUpdate.Version.ToString(3)}";
        AppUpdateButton.ToolTip = "Descarga la nueva versión de Launcher DIY y la instala. Tus juegos, partidas y ajustes se conservan.";
        AppUpdateButton.Visibility = Visibility.Visible;
        AppVersionText.Text = $"Versión {AppUpdates.Current.ToString(3)} · hay una nueva";
        sofa?.Say($"Hay una versión nueva de Launcher DIY, la {appUpdate.Version.ToString(3)}: sal del modo sofá para instalarla.", false);
    }

    private async void UpdateApp(object sender, RoutedEventArgs e)
    {
        if (appUpdate is not { } release) return;
        if (activeRandomization is not null)
        {
            ShowStatus("Espera a que termine la randomización antes de actualizar.", error: true);
            return;
        }
        var notes = string.IsNullOrWhiteSpace(release.Notes) ? "" : "\n\nNovedades:\n" + release.Notes.Trim();
        if (notes.Length > 1500) notes = notes[..1500] + "…";
        if (!Dialog.Yes(this, "Actualizar Launcher DIY", $"¿Actualizar a la versión {release.Version.ToString(3)}?",
                $"Se descargan unos {Math.Max(1, release.Weight / 1_000_000)} MB y la app se cierra para instalarla. Cierra antes los emuladores que tengas abiertos. Tus juegos, partidas y ajustes no se tocan." + notes, "_Actualizar"))
            return;
        AppUpdateButton.IsEnabled = false;
        try
        {
            var progress = new Progress<double>(part =>
            {
                AppUpdateButton.Content = $"Descargando… {part:P0}";
                AppVersionText.Text = $"Descargando la versión {release.Version.ToString(3)}";
            });
            var program = await AppUpdates.DownloadAsync(release, CurrentVersion, AppContext.BaseDirectory, AppFolders.Root, progress, updateCancellation.Token);
            AppUpdateButton.Content = "Instalando…";
            AppUpdates.Install(program, AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), Environment.ProcessId);
            leaving = true;
            Application.Current.Shutdown();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            ShowStatus($"No se pudo actualizar: {error.Message}", error: true);
            AppUpdateButton.Content = $"⬇  Reintentar actualización a {release.Version.ToString(3)}";
            AppUpdateButton.IsEnabled = true;
        }
    }

    private async Task CheckEmulatorUpdatesAsync()
    {
        var cancellation = updateCancellation.Token;
        var sources = PlatformCatalog.All.Select(FindComparableEmulator)
            .Where(engine => engine.HasValue)
            .Select(engine => engine!.Value.Source)
            .DistinctBy(source => source.LatestReleaseApi);

        await Task.WhenAll(sources.Select(LoadVersionAsync));
        if (!cancellation.IsCancellationRequested)
            RefreshUpdateIndicator();

        async Task LoadVersionAsync(EmulatorUpdateSource source)
        {
            try
            {
                var release = await EmulatorUpdates.CheckLatestAsync(source, null, cancellation);
                if (!cancellation.IsCancellationRequested && release.Version is { } version)
                    latestEmulatorVersions[source.LatestReleaseApi!] = version;
            }
            catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException
                or System.Text.Json.JsonException or InvalidDataException)
            {
                // The affected source can still be checked from its update dialog.
            }
        }
    }

    private (EmulatorUpdateSource Source, Version Installed)? FindComparableEmulator(Platform platform)
    {
        var executable = GetEngineExecutable(platform);
        var options = EmulatorUpdateCatalog.Resolve(platform, executable);
        if (options is not { Recognized: true, Sources.Count: 1 } ||
            options.Sources[0] is not { LatestReleaseApi: not null } source ||
            EmulatorUpdateCatalog.InstalledVersion(executable) is not { } installed)
            return null;

        return (source, installed);
    }

    private (EmulatorUpdateSource Source, Version Latest)? NewerEngine(Platform platform) =>
        FindComparableEmulator(platform) is { } engine && latestEmulatorVersions.TryGetValue(engine.Source.LatestReleaseApi!, out var latest) && latest > engine.Installed ? (engine.Source, latest) : null;

    private void RefreshUpdateIndicator()
    {
        if (Platforms.SelectedItem is not PlatformView view || NewerEngine(view.Platform) is not var (source, latest))
        {
            EngineUpdateWarning.Visibility = Visibility.Collapsed;
            return;
        }

        var label = $"Actualizar {source.Name} a {EmulatorUpdateCatalog.DisplayVersion(latest)}";
        EngineUpdateWarning.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(EngineUpdateWarning, label);
        EngineUpdateWarning.Visibility = Visibility.Visible;
        EngineUpdateWarning.IsEnabled = !initialLoad.IsReadOnly;
    }

    private void OpenEngineUpdate(object sender, RoutedEventArgs e)
    {
        var platform = Current.Platform;
        var previous = GetEngineExecutable(platform);
        var updates = new EngineUpdateWindow(platform, previous) { Owner = this };
        if (updates.ShowDialog() == true && updates.UpdatedExecutable is { } executable)
            SaveEngineConfiguration(platform, previous, executable, updated: true);
        RefreshUpdateIndicator();
    }

    private void ConfigureEngine(object sender, RoutedEventArgs e) => ShowEngineSetup(Current.Platform);

    private bool ShowEngineSetup(Platform platform)
    {
        if (initialLoad.IsReadOnly || platform.RunsAlone)
            return false;

        var previous = GetEngineExecutable(platform);
        var setup = new EngineWindow(EngineOf(platform), state.OtherEmulators(platform.Id)) { Owner = this };
        var saved = setup.ShowDialog() == true && setup.Executable is { } executable &&
            SaveEngineConfiguration(platform, previous, executable, setup.EmulatorUpdated);
        if (setup.SearchRequested) saved = FindEmulators() && EngineOf(platform).Ready;
        RefreshUpdateIndicator();
        return saved;
    }

    private bool SaveEngineConfiguration(Platform platform, string? previous, string executable, bool updated)
    {
        try
        {
            var next = state.WithEmulator(platform.Id, executable);
            if (updated)
            {
                foreach (var (platformId, path) in state.Emulators)
                {
                    if (string.Equals(path, previous, StringComparison.OrdinalIgnoreCase))
                        next = next.WithEmulator(platformId, executable);
                }
            }

            if (!Persist(next))
                return false;

            UpdateEngineStatus();
            var name = EngineOf(platform).FullName;
            ShowStatus(updated ? $"{name} ya está instalado." : $"{platform.Name} se abre ahora con {name}.");
            return true;
        }
        catch (ArgumentException error)
        {
            ShowStatus(error.Message, true);
            return false;
        }
    }
}
