using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

public partial class MainWindow
{
    // Keep all the rows for file operations and navigation, even while a family is closed.
    private GameRow[] libraryRows = [];
    private IReadOnlyDictionary<Guid, Guid> familyParents = new Dictionary<Guid, Guid>();
    private readonly HashSet<Guid> openedFamilies = [];
    private bool GroupVariants => !File.Exists(SeparateVariantsMark);
    private static string SeparateVariantsMark => Path.Combine(DataRoot, "Variantes separadas.txt");

    private void ToggleVariantGrouping()
    {
        try
        {
            if (GroupVariants)
            {
                Directory.CreateDirectory(DataRoot);
                File.WriteAllText(SeparateVariantsMark, "");
            }
            else File.Delete(SeparateVariantsMark);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus("No se pudo guardar la vista de la biblioteca.", true);
            return;
        }
        RefreshVisibleGames(Selected?.Entry.Id);
    }

    private void ToggleFamilyClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameRow row })
        {
            e.Handled = true;
            ToggleFamily(row);
        }
    }

    private void ToggleFamily(GameRow row)
    {
        if (!openedFamilies.Add(row.Entry.Id)) openedFamilies.Remove(row.Entry.Id);
        RefreshVisibleGames(row.Entry.Id, focus: true);
    }

    private static bool IsFamilyButton(object source)
    {
        for (var element = source as DependencyObject; element is not null && element is not ListBoxItem;
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            if (element is Button) return true;
        return false;
    }

    private Guid RootOf(Guid member)
    {
        while (familyParents.TryGetValue(member, out var parent)) member = parent;
        return member;
    }

    private void RefreshVisibleGames(Guid? preferred, bool focus = false)
    {
        var restoreFocus = focus || Games.IsKeyboardFocusWithin;
        var grouped = GroupVariants;
        var visible = new List<GameRow>(libraryRows.Length);
        foreach (var row in libraryRows) row.SetFamily(0, false, 0);

        if (!grouped || familyParents.Count == 0) visible.AddRange(libraryRows);
        else
        {
            if (preferred is { } id && familyParents.ContainsKey(id)) openedFamilies.Add(RootOf(id));
            var rowsById = libraryRows.ToDictionary(row => row.Entry.Id);
            var children = libraryRows.Where(row => familyParents.ContainsKey(row.Entry.Id)).ToLookup(row => familyParents[row.Entry.Id]);
            // A favourite or recently played copy can bring its whole family closer to the top.
            foreach (var family in libraryRows.GroupBy(row => RootOf(row.Entry.Id)))
            {
                var root = rowsById[family.Key];
                var count = family.Count() - 1;
                var open = openedFamilies.Contains(family.Key);
                root.SetFamily(count, open, 0);
                visible.Add(root);
                if (!open) continue;

                var descendants = new Stack<(GameRow Row, int Depth)>();
                AddChildren(root, 1);
                while (descendants.TryPop(out var child))
                {
                    var source = rowsById[familyParents[child.Row.Entry.Id]].Name;
                    child.Row.SetFamily(0, false, child.Depth, $"De {source}");
                    visible.Add(child.Row);
                    AddChildren(child.Row, child.Depth + 1);
                }

                void AddChildren(GameRow parent, int depth)
                {
                    foreach (var child in children[parent.Entry.Id].Reverse())
                        descendants.Push((child, depth));
                }
            }
        }

        Games.ItemsSource = visible;
        Games.SelectedItem = visible.FirstOrDefault(row => row.Entry.Id == preferred) ?? visible.FirstOrDefault();
        if (Games.SelectedItem is { } selected)
        {
            Games.ScrollIntoView(selected);
            if (restoreFocus)
            {
                Games.UpdateLayout();
                (Games.ItemContainerGenerator.ContainerFromItem(selected) as ListBoxItem)?.Focus();
            }
        }
        _ = ReadFamilyProgress(visible);
    }

    private async Task ReadFamilyProgress(IReadOnlyList<GameRow> visible)
    {
        var rows = visible.Where(row => row.FamilyDepth > 0 && row.Exists && row.Game is not null).ToArray();
        if (rows.Length == 0) return;
        var platform = Current.Platform;
        var saves = Path.Combine(DataRoot, "Partidas 3DS");
        var summaries = await Task.Run(() => rows.Select(row =>
        {
            var seed = row.IsVariant ? PokemonRandomizationCode.OfVariant(row.FilePath)?.Seed : null;
            string? badges = null;
            try
            {
                if (PokemonSaves.FindSave(platform, row.FilePath, EmulatorOf(row.Entry), saves) is { } path)
                {
                    var progress = PokemonProgress.Read(path, PokemonGames.Recognize(row.FilePath));
                    if (progress is { BadgeSlots: > 0 }) badges = $"{progress.Badges}/{progress.BadgeSlots} {ArceusStory.Marks(0, progress.Story)}";
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return (Row: row, Seed: seed, Badges: badges);
        }).ToArray());
        if (!ReferenceEquals(Games.ItemsSource, visible)) return;
        foreach (var summary in summaries) summary.Row.SetFamilyProgress(summary.Seed, summary.Badges);
    }
}
