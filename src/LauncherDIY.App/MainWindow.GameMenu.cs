using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Everything that can be done with a game, in one menu: right click, the Menu key, «Más opciones» and the controller.
public partial class MainWindow
{
    private static bool On(UIElement button) => button is { Visibility: Visibility.Visible, IsEnabled: true };

    private static MenuItem Entry(string words, RoutedEventHandler action, string keys = "", bool can = true)
    {
        var item = new MenuItem { Header = words, InputGestureText = keys, IsEnabled = can };
        AutomationProperties.SetName(item, words.Replace("_", ""));
        item.Click += action;
        return item;
    }

    // Groups of options with a line between them. The empty ones are not seen.
    private static void Fill(ItemsControl menu, params IEnumerable<MenuItem?>[] groups)
    {
        foreach (var group in groups.Select(group => group.OfType<MenuItem>().ToList()).Where(group => group.Count > 0))
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            foreach (var item in group) menu.Items.Add(item);
        }
    }

    // The options that go together, under one name. With a single one, that one alone; with none, nothing.
    private static MenuItem? Group(string words, params IEnumerable<MenuItem?>[] groups)
    {
        var options = groups.SelectMany(group => group).OfType<MenuItem>().ToList();
        if (options.Count < 2) return options.FirstOrDefault();
        var menu = new MenuItem { Header = words };
        Fill(menu, groups);
        return menu;
    }

    // Beside: opened from the card, where playing, the run and the star are already in sight.
    private ContextMenu GameMenu(GameRow row, bool beside = false)
    {
        var platform = Current.Platform;
        var edit = !initialLoad.IsReadOnly;
        var shares = row.Exists && SharedRuns.Supports(row.Entry.PlatformId);
        var both = shares && shared.Active && shared.IdOf(row.Entry.Id) is not null;
        var reads = row is { Exists: true, Game: not null } && PokemonRandomizer.Reads(platform, row.FilePath);
        var variant = row.Exists && File.Exists(PokemonRandomizationCode.SidecarPath(row.FilePath));
        var catalog = GameCovers.HasCatalog(row.Entry.PlatformId);
        MenuItem? If(bool can, string words, RoutedEventHandler action, string keys = "") => can ? Entry(words, action, keys) : null;
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu") };
        Fill(menu,
        [
            If(edit && !row.Exists, "_Localizar archivo", LocateGame),
            If(!beside && On(PlayButton), "_Jugar", PlayGame, "Intro"),
            If(!beside && On(RunButton), "_Mi partida", OpenRun),
            If(!beside && On(RandomizeButton), "_Randomizar", RandomizeGame),
            If(row.FamilyCount > 0, row.FamilyOpen ? "_Ocultar variantes" : "_Ver variantes", (_, _) => ToggleFamily(row)),
            Group("_Pokémon",
            [
                If(!beside && On(EvolutionButton), "E_voluciones y movimientos", OpenEvolutions),
                If(On(RunButton) && row.Game is not null, "_Tus cajas", (_, _) => OpenBoxes(row, platform)),
                If(On(RunButton) && row.Game is { IsArceus: false }, "_Editar Pokémon de las cajas", (_, _) => OpenBoxes(row, platform, editing: true)),
                If(On(RunButton) && row.Game is { IsArceus: false }, "¿Qué _Ball lanzo?", (_, _) => OpenCatch(row, platform, null)),
                If(row is { Exists: true, Game: not null } && LiveTeam.Supports(row.FilePath), "E_quipo en directo", (_, _) => OpenLive(row, platform)),
                If(reads, "¿_Dónde sale?", (_, _) => OpenWhere(row, platform)),
                If(reads, "_Ficha de Pokémon", (_, _) => OpenSheet(row, platform)),
            ],
            [
                If(edit && variant && activeRandomization is null && OriginalOf(row) is not null, "_Randomizar otra vez", RandomizeAgain),
                If(variant, "_Copiar código", CopyVariantCode),
            ]),
        ],
        [
            If(edit && !beside, row.Favorite ? "Quitar de _favoritos" : "Marcar como _favorito", ToggleFavorite),
            edit ? CollectionsMenu(row) : null,
            edit ? Group("Perso_nalizar",
            [
                Entry("Cambiar _nombre", RenameGame, "F2"),
                Entry("_Elegir carátula…", ChooseCover),
                catalog ? Entry("_Buscar su carátula", FindCover, can: !manualCoverSearchPending && row.Cover is null) : null,
                catalog ? Entry("Buscar las carátulas que faltan en la _consola", FindPlatformCovers, can: !manualCoverSearchPending) : null,
            ],
            [
                AspectMenu(row, AspectKind.Marco, "_Marco", "Ninguno"),
                AspectMenu(row, AspectKind.Arranque, "Animación al ab_rir", "La de su consola"),
            ],
            [
                If(row.Entry.LastPlayed is not null, row.Entry.SetAside ? "Volver a poner en «Se_guir jugando»" : "Quitar de «Se_guir jugando»", (_, _) => SetAside(row.Entry.Id, !row.Entry.SetAside)),
            ]) : null,
            Group("_Archivo",
            [
                If(edit && shares, both ? "Seguir en otro _PC: activado" : "Seguir en otro _PC", ToggleShared),
                If(edit && row.Exists && (row.Entry.SsLink || SsLinkApp.Plays(row.FilePath)), row.Entry.SsLink ? "Jugar con SS _Link: activado" : "Jugar con SS _Link", (_, _) => TurnSsLink(row)),
                If(edit && row.Exists && RomPatch.CanChange(row.FilePath) && activeRandomization is null, "Aplicar un pa_rche de fans…", async (_, _) => await ChoosePatch(row)),
                If(edit && row.Patch is not null && PatchedGame.CanBeSame(row.FilePath), row.Patch?.Same == true ? "Usar «_Mi partida»: activado" : "Usar «_Mi partida»", (_, _) => TurnPatchedRun(row)),
                If(edit && row.Exists, "Crear acceso directo en el _escritorio", (_, _) => CreateShortcut(row)),
                If(row.Exists, "_Abrir carpeta", (_, _) => { if (!Folders.Show(row.FilePath)) ShowStatus("No se pudo abrir la carpeta del juego.", true); }),
            ]),
        ],
        [
            If(edit, "_Quitar de la biblioteca", RemoveGame, "Supr"),
        ]);
        return menu;
    }

    // What this game wears of what came in the capsules. Null: nothing of that has been won yet.
    private MenuItem? AspectMenu(GameRow row, AspectKind kind, string title, string none)
    {
        var won = WonAspects();
        var offered = CardAlbum.Aspects.Where(aspect => aspect.Kind == kind && won.Contains(aspect.Id)).ToList();
        if (offered.Count == 0) return null;
        var worn = cards.Now.PorJuego.GetValueOrDefault(row.Entry.Id)?.GetValueOrDefault(kind);
        var menu = new MenuItem { Header = title };
        AutomationProperties.SetName(menu, title.Replace("_", ""));
        void Add(string? id, string name)
        {
            var on = worn == id;
            var item = new MenuItem { Header = new TextBlock { Text = (on ? "✓  " : "     ") + name } };
            AutomationProperties.SetName(item, name + (on ? ", puesto" : ""));
            item.Click += (_, _) => WearOn(row, kind, id);
            menu.Items.Add(item);
        }
        Add(null, "Como los demás juegos");
        Add(CardAlbum.None, none);
        menu.Items.Add(new Separator());
        foreach (var aspect in offered) Add(aspect.Id, aspect.Name);
        return menu;
    }

    private MenuItem CollectionsMenu(GameRow row)
    {
        if (state.CollectionNames() is not { Count: > 0 } names) return Entry("Añadir a una _colección…", (_, _) => EditCollection(null, row.Entry.Id));
        var menu = new MenuItem { Header = "_Colecciones" };
        foreach (var name in names)
        {
            var on = LibraryState.IsIn(row.Entry, name);
            // The text apart: a low line in the name is not a key.
            var item = new MenuItem { Header = new TextBlock { Text = (on ? "✓  " : "     ") + name } };
            AutomationProperties.SetName(item, name + (on ? ", está dentro" : ""));
            item.Click += (_, _) =>
            {
                if (KeepCollections(state.PutInCollection(row.Entry.Id, name, !on))) ShowStatus(on ? $"«{row.Name}» ya no está en «{name}»." : $"«{row.Name}» está en «{name}».");
            };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(Entry("     Nueva colección…", (_, _) => EditCollection(null, row.Entry.Id)));
        return menu;
    }

    private void OpenMore(object sender, RoutedEventArgs e)
    {
        if (Selected is { } row) OpenMenu(GameMenu(row, beside: true), MoreButton, PlacementMode.Bottom);
    }

    // With the controller, beside the game.
    private void OpenPadMenu()
    {
        if (Selected is not { } row) return;
        Sounds.Play(Sounds.Kind.Choose);
        OpenMenu(GameMenu(row), Games.ItemContainerGenerator.ContainerFromItem(row) as UIElement ?? Games, PlacementMode.Right);
    }

    // On a game, its menu. On the empty part of the library, that of adding.
    private void OpenGameMenu(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        var keyboard = e.CursorLeft < 0 && e.CursorTop < 0;
        var over = e.OriginalSource is DependencyObject source ? ItemsControl.ContainerFromElement(Games, source) as ListBoxItem : null;
        if (keyboard && Selected is not null) OpenPadMenu();
        else if (!keyboard && over is not null && Selected is { } row && ReferenceEquals(over.DataContext, row)) OpenMenu(GameMenu(row), over, PlacementMode.MousePoint);
        else if (!initialLoad.IsReadOnly) OpenMenu(ImportMenu(), Games, keyboard ? PlacementMode.Center : PlacementMode.MousePoint);
    }

    private void OpenMenu(ContextMenu menu, UIElement place, PlacementMode mode)
    {
        if (menu.Items.Count == 0) return;
        (menu.PlacementTarget, menu.Placement) = (place, mode);
        menu.Opened += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => (menu.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem)?.Focus());
        menu.IsOpen = true;
    }
}
