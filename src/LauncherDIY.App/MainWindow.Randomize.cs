using System.IO;
using System.Windows;
using LauncherDIY.Arceus;
using LauncherDIY.Core;
using Microsoft.Win32;

namespace LauncherDIY.App;

// Making a randomized copy, from its options to the library.
public partial class MainWindow
{
    // What was chosen for each game and not used, until the app closes.
    private readonly Dictionary<Guid, PokemonRandomizerOptions> drafts = [];

    private static PokemonRandomizer NewEngine() => new(Path.Combine(AppContext.BaseDirectory, "RandomizadorPokemon"));

    private void CopyVariantCode(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row || PokemonRandomizationCode.OfVariant(row.FilePath) is not { } code) return;
        if (PokemonRandomizerPage.TryCopy(code.ToString()))
            ShowStatus($"Código copiado. Tu amigo debe elegir {PokemonGames.HackTitle(code.Rom) ?? GameLook.TitleOf(code.Game) ?? "el mismo juego"} original, pulsar Randomizar y pegarlo en el botón de compartir, junto a la semilla.");
        else
            ShowStatus("Otra aplicación está usando el portapapeles. Inténtalo de nuevo.", true);
    }

    private async void RandomizeGame(object sender, RoutedEventArgs e)
    {
        if (RandomizeButton.IsEnabled && Selected is { } row) await Randomize(row, null);
    }

    // The original of a variant or of a game with a patch: the same game, and never a randomized copy.
    private GameRow? OriginalOf(GameRow variant)
    {
        if (variant.Badge is null || variant is { Game: null, IsVariant: false }) return null;
        var candidates = libraryRows.Where(row => row is { Exists: true, IsVariant: false } && row.Game?.Title == variant.Game?.Title &&
            row.Hack == variant.Hack && PokemonGames.CanRandomize(row.View.Platform, row.Entry));
        if (familyParents.TryGetValue(variant.Entry.Id, out var source))
            return candidates.FirstOrDefault(row => row.Entry.Id == source);
        return candidates.FirstOrDefault();
    }

    // With the same options and another seed: for the next try after losing a run.
    private async void RandomizeAgain(object sender, RoutedEventArgs e)
    {
        if (activeRandomization is not null || Selected is not { } variant || OriginalOf(variant) is not { } original || PokemonRandomizationCode.OfVariant(variant.FilePath) is not { } code) return;
        await Randomize(original, new(Random.Shared.NextInt64(1, long.MaxValue), code.Options), $"Las mismas opciones de «{variant.Name}», con otra semilla.");
    }

    private async Task Randomize(GameRow row, PokemonRandomizerOptions? preset, string? message = null)
    {
        var platform = Current.Platform;
        if (PokemonRandomizer.OutputExtension(platform, row.FilePath) is null)
            return;

        using var cancellation = new CancellationTokenSource();
        activeRandomization = cancellation;
        UpdateActions();
        ShowStatus($"Consultando opciones para {row.Name}…");
        try
        {
            var engine = NewEngine();
            var inspection = await engine.InspectAsync(platform, row.Entry, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (inspection.Result != PokemonRandomizerResult.Success)
            {
                ShowRandomizerError(inspection.Result, engine.LastLogPath);
                return;
            }

            ShowStatus(null);
            var page = new PokemonRandomizerPage(row.Name, inspection.Available, platform.Id == "3ds", row.FilePath, options => PickVariantPath(platform, row.FilePath, options.Seed, PokemonRandomizer.OutputExtension(platform, row.FilePath, options.Selected)!));
            if (preset is not null) page.Resume(preset, message!);
            else if (drafts.TryGetValue(row.Entry.Id, out var draft)) page.Resume(draft, "Tus opciones de antes siguen puestas.");
            PokemonRandomizerPage.Order? order;
            // Closing the app with the page open cancels the randomization, which also leaves the page.
            using (cancellation.Token.Register(page.Cancel))
            {
                ShowPage(page, page.CaptionColor);
                order = await page.Result;
                HidePage();
            }
            if (order is null)
            {
                if (page.Draft is { } left) drafts[row.Entry.Id] = left;
                else drafts.Remove(row.Entry.Id);
                return;
            }

            var (options, destination) = order;
            ShowStatus($"Randomizando {row.Name}…");
            var reels = new RandomizingPage(row.Name, GameLook.Of(row.FilePath), platform.Id == "3ds");
            reels.BackRequested += HidePage;
            ShowPage(reels, reels.CaptionColor);
            PokemonRandomizerResult result;
            try
            {
                result = await engine.GenerateAsync(platform, row.Entry, destination, options, cancellation.Token);
                if (result == PokemonRandomizerResult.Success && ReferenceEquals(PageHost.Content, reels))
                    await reels.Finish();
            }
            finally
            {
                // The player may have gone back, and even opened something else.
                if (ReferenceEquals(PageHost.Content, reels)) HidePage();
            }
            if (result != PokemonRandomizerResult.Success)
            {
                // Whatever failed, the options are still there for the next try.
                drafts[row.Entry.Id] = options;
                ShowRandomizerError(result, engine.LastLogPath);
                return;
            }
            drafts.Remove(row.Entry.Id);

            // So the code of this variant can be shared later. The variant is fine without it.
            try
            {
                await File.WriteAllTextAsync(PokemonRandomizationCode.SidecarPath(destination), $"{await page.CodeOf(options)}\n");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning(error.Message);
            }
            AddVariant(platform, row.Entry.Id, destination, options);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (GameUnreadableException error)
        {
            ShowStatus(error.Message, true);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            ShowStatus($"No se pudo guardar la variante. {error.Message}", true);
        }
        finally
        {
            activeRandomization = null;
            UpdateActions();
            if (cancellation.IsCancellationRequested)
                Close();
        }
    }

    private void AddVariant(Platform platform, Guid source, string destination, PokemonRandomizerOptions options)
    {
        var next = state.AddGames(platform, [destination], out var added,
            options.Selected.Contains(PokemonOption.ShowdownExport),
            options.Selected.Contains(PokemonOption.NuzlockeAssist),
            options.Selected.Contains(PokemonOption.NuzlockeDuplicates),
            options.Selected.Contains(PokemonOption.SaveReminder),
            options.Selected.Contains(PokemonOption.BothBikes));
        var entry = added > 0 ? next.Games[^1] : state.Games.FirstOrDefault(game =>
            game.PlatformId == platform.Id && StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, destination));
        // Made for SS Link, it opens there.
        if (entry is not null && options.Selected.Contains(PokemonOption.SsLink) && SsLinkApp.Find() is not null) next = next.SetSsLink(entry.Id, true);
        if (entry is null || !Persist(next.LinkSource(entry.Id, source)))
        {
            ShowStatus($"Variante guardada en «{destination}». Puedes añadirla desde la biblioteca.", true);
            return;
        }
        if (!atHome && Current.Platform.Id == platform.Id)
        {
            RefreshGames(entry.Id);
            // Ready to play, unless the player has gone on to something else.
            if (Workspace.IsVisible) PlayButton.Focus();
        }
        ShowStatus($"«{GameRow.Title(entry)}» está en {platform.Name}, listo para jugar. Semilla {options.Seed}.");
    }

    private string? PickVariantPath(Platform platform, string source, long seed, string extension)
    {
        var stem = Path.GetFileNameWithoutExtension(source);
        var picker = new SaveFileDialog
        {
            Title = "Guardar la variante de Pokémon",
            InitialDirectory = Path.GetDirectoryName(source),
            FileName = $"{(stem.Length <= 120 ? stem : "Pokémon")} - Randomizado {seed}{extension}",
            Filter = $"{platform.Name}|*{extension}",
            DefaultExt = extension,
            OverwritePrompt = false,
        };
        picker.FileOk += (_, args) =>
        {
            var problem = !string.Equals(Path.GetExtension(picker.FileName), extension, StringComparison.OrdinalIgnoreCase) ? $"La variante debe acabar en {extension}"
                : Path.Exists(picker.FileName) ? "Ya hay un archivo o carpeta con ese nombre"
                : (platform.Id == "switch" ? PokemonRandomizer.MissingSpace(ArceusVariant.MaximumSize, picker.FileName) : PokemonRandomizer.MissingSpace(source, picker.FileName)) is > 0 and var missing ? $"Falta espacio en esa unidad: hay que liberar {Math.Max(1, missing / 1_000_000):N0} MB"
                : null;
            if (problem is null) return;
            args.Cancel = true;
            Dialog.Tell(this, picker.Title, problem, "Elige otro nombre u otra carpeta.");
        };
        return picker.ShowDialog(this) == true ? Path.GetFullPath(picker.FileName) : null;
    }

    private void ShowRandomizerError(PokemonRandomizerResult result, string? logPath)
    {
        var message = result switch
        {
            PokemonRandomizerResult.EngineMissing => "Falta el motor del randomizador. La carpeta RandomizadorPokemon tiene que estar junto a Launcher DIY.exe.",
            PokemonRandomizerResult.UnsupportedGame => "Este juego de Pokémon no se puede randomizar.",
            PokemonRandomizerResult.InvalidRom => "Esta revisión del juego no es válida. Usa el juego original sin modificar y, en 3DS, un archivo descifrado.",
            PokemonRandomizerResult.UnsupportedOptions => "Alguna de las opciones no está disponible para este archivo. Vuelve a abrir Randomizar.",
            PokemonRandomizerResult.NoSpace => "No hay espacio suficiente en la unidad para guardar la variante.",
            _ => "No se pudo crear la variante.",
        };
        ShowStatus(logPath is null ? message : $"{message} Registro: {logPath}", true);
        if (logPath is not null && Dialog.Yes(this, "Randomizar", message, $"El detalle del error está en este archivo, que puedes enviar para saber qué ha fallado:\n{logPath}", "_Abrir carpeta", "_Cerrar"))
            Folders.Show(logPath);
    }
}
