using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Pokémon X and Y in SS Link, to play them with friends. Launcher DIY opens the game there and looks at it; the Vials are all it changes.
public partial class MainWindow
{
    private void TurnSsLink(GameRow row)
    {
        var on = !row.Entry.SsLink;
        if (on && !Dialog.Yes(this, "SS Link", $"¿Jugar a «{row.Name}» con SS Link?",
                "Jugar lo abrirá en SS Link, y seguirás teniendo tu equipo en directo, tus cajas, las estadísticas, el tiempo de juego y las copias de la partida.\n\n" +
                "La partida va aparte de la de Azahar: no se mezclan, y «Seguir en otro PC» solo lleva la de Azahar. " +
                "El Nuzlocke asistido solo avisa: no bloquea las Poké Balls. Los Viales curativos funcionan, pero no el resto de lo que cambia el juego mientras juegas: ruleta, cartas, equipo rotatorio, topes de la Liga, velocidad y pausa con el mando.\n\n" +
                "SS Link es una aplicación de otra persona y envía estadísticas anónimas de uso a su autor.", "_Usar SS Link", "_Cancelar")) return;
        if (!Persist(state.SetSsLink(row.Entry.Id, on))) return;
        RefreshGames(row.Entry.Id);
        if (!on) ShowStatus($"«{row.Name}» vuelve a abrirse en {Current.Platform.Engine}, con la partida que tenías allí.");
        else if (SsLinkApp.Find() is null) OfferSsLink();
        else ShowStatus($"«{row.Name}» se abrirá en SS Link.");
    }

    private const string SsLinkMissing = "SS Link no está instalado", SsLinkWords = "Descárgalo de su página, ábrelo para instalarlo, ciérralo y pulsa Jugar.";

    private void OfferSsLink()
    {
        if (Dialog.Yes(this, "SS Link", SsLinkMissing, SsLinkWords, "_Ir a su página", "_Ahora no")) OpenSsLinkPage();
    }

    private void OpenSsLinkPage()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(SsLinkApp.Page) { UseShellExecute = true });
            ShowStatus("Se ha abierto la página de SS Link en tu navegador.");
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
        {
            ShowStatus($"No se pudo abrir el navegador. Descárgalo de {SsLinkApp.Page}", true);
        }
    }

    // False when it is not there, or is already open: then it would come to the front with the game it had.
    private async Task<bool> CanOpenSsLink()
    {
        if (SsLinkApp.Find() is null)
        {
            if (sofa is not { } page) OfferSsLink();
            else if (await page.Choose(SsLinkMissing, SsLinkWords, [new("Ir a su página"), new("Ahora no")]) == 0) OpenSsLinkPage();
            return false;
        }
        if (!SsLinkApp.IsOpen()) return true;
        ShowStatus("SS Link ya está abierto. Ciérralo y pulsa Jugar otra vez.", true);
        return false;
    }

    private void FollowSsLink(int processId, GameRow row, string executable)
    {
        var progress = new Progress<string>(message => ShowStatus(message));
        _ = Task.Run(() => AzaharShowdownSession.WatchSsLinkAsync(processId, row.FilePath, progress, row.Entry.ExportShowdown,
            row.Entry.NuzlockeAssist ? (title, words) => Dispatcher.BeginInvoke(() => SaveReminderWindow.ShowNotice(title, words)) : null, row.Entry.NuzlockeDuplicates, showdownCancellation.Token));
        if (row.Game is null) return;
        _ = Task.Run(async () =>
        {
            // The first time, there is nowhere to look until SS Link has opened the game.
            string? save;
            while ((save = SsLinkApp.SaveFile(row.FilePath)) is null)
            {
                if (!SsLinkApp.IsOpen()) return;
                await Task.Delay(TimeSpan.FromSeconds(3), showdownCancellation.Token);
            }
            await new AzaharSaveCopies(row.FilePath, save, Path.Combine(DataRoot, CopiesFolder)).WatchAsync(processId, progress, showdownCancellation.Token);
        });
    }
}
