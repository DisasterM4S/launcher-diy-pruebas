using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The settings page, and the collections of the player.
public partial class MainWindow
{
    private Color PageColor => ((SolidColorBrush)FindResource("CanvasBrush")).Color;

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var page = new SettingsPage(new(LastColor, WonAspects, id =>
        {
            ChooseTheme(id);
            // The consoles, painted again behind, had put their own.
            WindowAppearance.ApplyCaption(this, PageColor);
        }, () => StartsInSofa, on => StartsInSofa = on, CopyWords, OpenSafety, SharedWords, () => OpenShared(), ProfileWords, OpenProfile, EveryEngine, () => FindEmulators(),
            () => $"Versión {AppUpdates.Current.ToString(3)}", () => ShowChangelog(this, e), OpenCheckup, () => TestVersions.Read(DataRoot) == true, on => TestVersions.Write(DataRoot, on), initialLoad.IsReadOnly));
        page.BackRequested += HidePage;
        ShowPage(page, PageColor);
    }

    private static string CopyWords()
    {
        var settings = AutoCopy.Load(DataRoot);
        return !settings.Activa ? "Guarda todo lo tuyo en un archivo, cuando quieras o solo cada semana. La semanal está desactivada."
            : $"Cada semana, sola, en {settings.Carpeta}." + (settings.Ultima is { } last ? $" Última: {last.ToString("d 'de' MMMM, HH:mm", Pieces.Spanish)}." : "");
    }

    private string SharedWords()
    {
        var count = shared.Active ? state.Games.Count(game => shared.IdOf(game.Id) is not null) : 0;
        return !shared.Active ? "La misma partida en tus dos ordenadores. Desactivado."
            : !shared.Reachable ? $"No encuentro la carpeta compartida ({shared.Now.Carpeta})."
            : count == 1 ? "1 juego en tus dos PC." : $"{count} juegos en tus dos PC.";
    }

    private void OpenCollections(object sender, RoutedEventArgs e)
    {
        var page = new CollectionsPage(() =>
        {
            var games = EveryGame();
            return state.CollectionNames().Select(name => new CollectionsPage.Collection(name, Sorted(games.Where(row => LibraryState.IsIn(row.Entry, name)).ToList()).ToList())).Where(one => one.Games.Count > 0).ToList();
        }, (DataTemplate)FindResource("GameTile"), initialLoad.IsReadOnly);
        page.BackRequested += HidePage;
        page.GameRequested += row =>
        {
            HidePage();
            SelectGame(row.Entry);
            Motion.Enter(LibraryArea, 10, 200);
        };
        page.EditRequested += name => { if (EditCollection(name)) page.Refresh(); };
        page.RemoveRequested += name =>
        {
            if (!Dialog.Yes(this, "Borrar colección", $"¿Borrar la colección «{name}»?", "Sus juegos siguen en la biblioteca.", "_Borrar", careful: true)) return;
            if (KeepCollections(state.SetCollection(name, name, new HashSet<Guid>()))) page.Refresh();
        };
        ShowPage(page, PageColor);
    }

    // With no name, a new one: with this game already in it.
    private bool EditCollection(string? name, Guid? with = null)
    {
        var inside = state.Games.Where(game => game.Id == with || name is not null && LibraryState.IsIn(game, name)).Select(game => game.Id).ToHashSet();
        // The ones it already has go first.
        var games = EveryGame().OrderByDescending(row => inside.Contains(row.Entry.Id)).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var window = new CollectionWindow(name, games, inside, state.CollectionNames().Where(other => !other.Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList()) { Owner = this };
        return window.ShowDialog() == true && KeepCollections(state.SetCollection(name, window.Chosen, window.Games));
    }

    private bool KeepCollections(LibraryState next)
    {
        if (!Persist(next)) return false;
        Sounds.Play(Sounds.Kind.Choose);
        RefreshGames(Selected?.Entry.Id);
        return true;
    }

    private static string CollectionsOf(GameEntry game) => string.Join(", ", game.Collections ?? []);

    // From the sofa: marks one after another, until it is left.
    private async void CollectionsFromSofa(Guid id, int start)
    {
        while (sofa is { } page && state.Games.FirstOrDefault(game => game.Id == id) is { } game)
        {
            var names = state.CollectionNames();
            var options = names.Select(name => new SofaMenu.Option((LibraryState.IsIn(game, name) ? "✓  " : "") + name, LibraryState.IsIn(game, name) ? "Está dentro" : "")).Append(new("+  Nueva colección", "Con este juego")).ToList();
            var chosen = await page.Choose("Colecciones", GameRow.Title(game), options, start);
            if (chosen < 0 || !ReferenceEquals(sofa, page)) return;
            start = chosen;
            if (chosen == names.Count)
            {
                NameFromSofa(page, id);
                return;
            }
            if (KeepCollections(state.PutInCollection(id, names[chosen], !LibraryState.IsIn(game, names[chosen])))) page.Refresh();
        }
    }

    private void NameFromSofa(SofaPage page, Guid id)
    {
        var letters = new SofaKeyboard("¿Cómo se llama la colección?", "Escribe un nombre o elige uno", Current.Accent, text =>
        {
            var known = state.CollectionNames();
            var typed = LibraryState.CollectionName(text);
            if (typed.Length > 0) typed = typed[..1].ToUpper(Pieces.Spanish) + typed[1..].ToLower(Pieces.Spanish);
            var names = typed.Length > 0 ? [typed] : new[] { "Nuzlockes", "Pendientes", "Con amigos", "Terminados" }.Where(name => !known.Contains(name, StringComparer.CurrentCultureIgnoreCase));
            return names.Select(name => new SofaKeyboard.Found(name, known.Contains(name, StringComparer.CurrentCultureIgnoreCase) ? "Ya existe: el juego irá ahí" : "Crear la colección", null, null, name)).ToList();
        });
        letters.Chosen += name =>
        {
            if (!KeepCollections(state.PutInCollection(id, (string)name, true))) return;
            page.Refresh();
            page.Say($"Colección «{name}» guardada: ya tiene su fila.", false);
        };
        page.Open(letters);
    }
}
