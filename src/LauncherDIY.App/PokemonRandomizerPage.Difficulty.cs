using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.Core.PokemonOption;

namespace LauncherDIY.App;

// How hard the rivals are: one card with four choices in place of three switches that cannot go together. For the rest of
// the page it is the option HardRivals, on with any choice but the normal one.
public partial class PokemonRandomizerPage
{
    private static readonly (PokemonOption? Option, string Name)[] Difficulties = [(EasyRivals, "Suave"), (null, "Normal"), (HardRivals, "Difícil"), (ExtremeRivals, "Extrema")];
    private readonly List<RadioButton> difficultyChoices = [];
    private TextBlock? difficultyText;
    private Func<PokemonOption?, string> difficultyHint = _ => "";

    private void RegisterDifficulty(GameLook? look)
    {
        const string label = "Dificultad de los rivales";
        if (!available.Contains(HardRivals)) return;
        // The trainers of the first two generations only have a level.
        var onlyLevels = look?.Platform is "Game Boy" or "Game Boy Color";
        var cap = available.Contains(LevelCap) ? $" Tu límite de nivel por {(arceus ? "hitos" : "medallas")} no cambia." : "";
        difficultyHint = option => option switch
        {
            EasyRivals when onlyLevels => "Los Pokémon de todos los entrenadores tienen un 10 % menos de nivel.",
            HardRivals when onlyLevels => "Los Pokémon de todos los entrenadores tienen un 10 % más de nivel." + cap,
            ExtremeRivals when onlyLevels => "Los Pokémon de todos los entrenadores tienen un 20 % más de nivel." + cap,
            EasyRivals when arceus => "Los rivales tienen un 10 % menos de nivel y sus Pokémon están poco entrenados.",
            HardRivals when arceus => "Un 10 % más de nivel. Los personajes de la historia tienen Pokémon entrenados al máximo." + cap,
            ExtremeRivals when arceus => "Un 20 % más de nivel y todos entrenados al máximo." + cap,
            EasyRivals => "Los rivales tienen un 10 % menos de nivel, no llevan objetos y sus Pokémon están poco entrenados.",
            HardRivals => "Un 10 % más de nivel. Líderes, rivales y Liga tienen Pokémon entrenados al máximo, cada uno con un objeto que le va bien." + cap,
            ExtremeRivals => "Un 20 % más de nivel y todos entrenados al máximo. Líderes, rivales y Liga llevan objetos y buenos movimientos; los demás entrenadores, un objeto en su Pokémon más fuerte." + cap,
            _ => "Los rivales se quedan como en el juego original o como los dejen tus otras opciones.",
        };

        var row = new UniformGrid { Rows = 1, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (option, name) in Difficulties)
        {
            if (option is { } own) boxes.Add(own, new ToggleButton());
            var choice = new RadioButton { Content = name, GroupName = "Dificultad", Style = (Style)FindResource("DifficultyChoice"), IsChecked = option is null };
            AutomationProperties.SetAutomationId(choice, "Dificultad" + (option?.ToString() ?? "Normal"));
            AutomationProperties.SetName(choice, $"{label}: {name}");
            AutomationProperties.SetHelpText(choice, difficultyHint(option));
            choice.Checked += (_, _) =>
            {
                if (updating) return;
                updating = true;
                foreach (var (other, _) in Difficulties) if (other is { } box) boxes[box].IsChecked = box == option;
                updating = false;
                Recompute(null);
            };
            difficultyChoices.Add(choice);
            row.Children.Add(choice);
        }
        difficultyText = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 9, 0, 0), LineHeight = 18, Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap };
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = label, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextBrush"), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(row);
        body.Children.Add(difficultyText);
        var card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 13), Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1), Child = body };
        entries[HardRivals] = new Entry(HardRivals, label, "", boxes[HardRivals], card, Pill("", "#BEC1D5"), Fold($"{label} {string.Join(" ", Difficulties.Select(one => $"{one.Name} {difficultyHint(one.Option)}"))}"));
        ShowDifficulty();
    }

    // The choice follows the options, whoever changed them: a code, a template or «Recomendado».
    private void ShowDifficulty()
    {
        if (difficultyText is null) return;
        var chosen = Difficulties.FirstOrDefault(one => one.Option is { } option && IsSelected(option));
        var before = updating;
        updating = true;
        foreach (var (choice, one) in difficultyChoices.Zip(Difficulties)) choice.IsChecked = one.Option == chosen.Option;
        updating = before;
        difficultyText.Text = difficultyHint(chosen.Option);
    }

    // With a card on: that of the difficulty, with any of its options.
    private bool IsOn(PokemonOption option) => option == HardRivals ? IsSelected(EasyRivals) || IsSelected(HardRivals) || IsSelected(ExtremeRivals) : IsSelected(option);
}
