using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

public partial class MainWindow
{
    private readonly ProfileSync profile = new(DataRoot);
    private readonly DispatcherTimer profileTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly CancellationTokenSource profileStop = new();
    private ProfileSync.Link? linked;
    private bool syncing, profileOpen, flushing, flushed;
    private string? profileError;

    private string ProfileWords() => profileError ?? (linked?.Last is { } time
        ? $"Última sincronización el {time:dd/MM} a las {time:HH:mm}."
        : "Comparte tus cromos, fichas, Pokédex y actividad entre tus equipos.");

    private async Task FlushProfile()
    {
        flushing = true;
        await Dispatcher.Yield();
        IsEnabled = false;
        profileStop.CancelAfter(TimeSpan.FromSeconds(4));
        while (syncing && !profileStop.IsCancellationRequested) await Task.Delay(50);
        if (!profileStop.IsCancellationRequested) await SyncProfile(manual: true);
        flushed = true;
        Close();
    }

    private void StartProfile()
    {
        if (initialLoad.IsReadOnly) return;
        profileTimer.Tick += (_, _) => { profileTimer.Interval = TimeSpan.FromMinutes(1); _ = SyncProfile(); };
        if (profile.Active) QueueProfile();
    }

    private void QueueProfile()
    {
        if (initialLoad.IsReadOnly || !profile.Active || profileStop.IsCancellationRequested || flushing) return;
        ProfileStatus.Visibility = Visibility.Visible;
        ProfileStatus.Content = "Perfil · Pendiente";
        profileTimer.Stop();
        profileTimer.Interval = TimeSpan.FromSeconds(1);
        profileTimer.Start();
    }

    private PlayerProfile CaptureProfile()
    {
        var games = state.Games.ToDictionary(x => x.Id, x => new ProfileGame(x.Favorite, x.LastPlayed, x.SetAside, x.Collections));
        var tournament = new TournamentStore(Path.Combine(DataRoot, TournamentStore.FileName)).Load();
        return new ProfileMap(state.Games, shared).Translate(new(cards.Now, playTime.Sessions.ToList(), dex.Note([], false).ToList(),
            hall.Entries.ToList(), games, Theme.Chosen, tournament.Codigo));
    }

    private void ApplyProfile(PlayerProfile incoming, bool restore = false)
    {
        if (PageHost.Content is TournamentPage && !restore && !flushing) throw new IOException("Vuelve a Inicio para recibir los cambios.");
        var data = new ProfileMap(state.Games, shared).Translate(incoming, true);
        var next = state with { Games = state.Games.Select(x => data.Games.TryGetValue(x.Id, out var game)
            ? x with { Favorite = game.Favorite, LastPlayed = game.LastPlayed, SetAside = game.SetAside, Collections = game.Collections } : x).ToList() };
        if (!PlayerProfile.Same(state, next) && !Persist(next)) throw new IOException("No se pudo guardar la biblioteca.");
        if (!PlayerProfile.Same(hall.Entries, data.Hall)) hall.ReplaceProfile(data.Hall);
        if (!PlayerProfile.Same(dex.Note([], false), data.Dex)) dex.ReplaceProfile(data.Dex);
        playTime.Import(data.Sessions, restore);
        var tournament = new TournamentStore(Path.Combine(DataRoot, TournamentStore.FileName));
        if (data.Tournament != tournament.Load().Codigo)
        {
            if (data.Tournament is null) tournament.Forget();
            else if (TournamentCode.Parse(data.Tournament) is { } code && code.Database.Scheme == "https") tournament.Link(code);
        }
        if (Theme.Chosen != data.Theme) ChooseTheme(data.Theme);
        if (!PlayerProfile.Same(cards.Now, data.Album)) cards.RestoreProfile(data.Album);
        TellCards();
        (PageHost.Content as CardsPage)?.Refresh();
        shownHome = "";
        sofa?.Forget();
        sofa?.Refresh();
        if (atHome) RefreshHome();
        else RefreshGames();
    }

    private async Task SyncProfile(ProfileCloud? connect = null, bool create = false, bool manual = false, bool useProfileAlbum = false)
    {
        if (syncing || profileStop.IsCancellationRequested) return;
        if (!manual && (profileOpen || !profile.Active || (!Workspace.IsVisible && PageHost.Content is not CardsPage))) return;
        syncing = true;
        ProfileStatus.Content = "Sincronizando…";
        try
        {
            await cardGate.WaitAsync(profileStop.Token);
            try
            {
                linked = await profile.Run(CaptureProfile, p => ApplyProfile(p), connect, create, profileStop.Token,
                    p => new ProfileMap(state.Games, shared).Translate(p), useProfileAlbum);
                profileError = null;
            }
            finally { cardGate.Release(); }
        }
        catch (Exception ex)
        {
            profileError = ex switch {
                IOException => ex.Message,
                HttpRequestException or OperationCanceledException => "Sin conexión. Tus cambios siguen aquí. Volveré a intentarlo.",
                _ => "No se pudo leer o guardar el perfil. Revisa el código, la conexión y la carpeta de datos."
            };
        }
        finally
        {
            syncing = false;
            ProfileStatus.Visibility = profile.Active ? Visibility.Visible : Visibility.Collapsed;
            ProfileStatus.Content = profileError is null ? "✓  Perfil al día" : "Perfil · Pendiente";
            ProfileStatus.ToolTip = ProfileWords();
            if (profile.Active && !flushing && !profileTimer.IsEnabled && !profileStop.IsCancellationRequested) profileTimer.Start();
        }
    }

    private void ProfileClick(object sender, RoutedEventArgs e) => OpenProfile();

    private void OpenProfile()
    {
        if (syncing) { ShowStatus("Sincronizando el perfil. Espera un momento."); return; }
        profileOpen = true;
        try
        {
            var saved = profile.Current;
            if (linked?.Id != saved?.Id) linked = saved;
            var dialog = new ProfileWindow(profile, () => linked, ProfileWords,
                (cloud, create, useProfileAlbum) => SyncProfile(cloud, create, true, useProfileAlbum),
                restore =>
                {
                    if (restore) profile.Restore(p => ApplyProfile(p, true), CaptureProfile());
                    else profile.Disconnect();
                    linked = null;
                    profileError = null;
                    profileTimer.Stop();
                    ProfileStatus.Visibility = Visibility.Collapsed;
                }) { Owner = this };
            dialog.ShowDialog();
        }
        catch (Exception) { ShowStatus("No se pudo leer el enlace de este equipo.", true); }
        finally { profileOpen = false; }
    }
}
