using System.Globalization;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// One saved copy of the run, as a row of "Mi partida".
internal sealed class CopyView
{
    public sealed record Member(string Name, string LevelText, ImageSource? Sprite);

    private static readonly CultureInfo Spanish = new("es-ES");

    public CopyView(AzaharSaveCopies.Copy copy, bool current, bool badges = true)
    {
        Copy = copy;
        Current = current;
        Title = When(copy.Guardado);
        Detail = (badges ? $"{copy.Medallas} {(copy.Medallas == 1 ? "medalla" : "medallas")} · " : "") + $"{AzaharRun.Duration(copy.Segundos)}" +
            copy.Caidos.Count switch { 0 => "", 1 => " · 1 caído", var dead => $" · {dead} caídos" };
        Mark = current ? "Tu partida de ahora" : copy.AntesDeVolver ? $"La que tenías al volver atrás ({When(copy.Hecha)})" : "";
        Team = copy.Equipo.Select(member => new Member(member.Nombre, $"Nv. {member.Nivel}", EvolutionPage.Sprite(member.Especie))).ToList();
        ButtonName = $"Volver a la partida del {Title}";
    }

    public AzaharSaveCopies.Copy Copy { get; }
    public bool Current { get; }
    public bool CanReturn => !Current;
    public string Title { get; }
    public string Detail { get; }
    public string Mark { get; }
    public string ButtonName { get; }
    public IReadOnlyList<Member> Team { get; }

    public static string When(DateTime date) =>
        date.ToString(date.Year == DateTime.Now.Year ? "d 'de' MMMM, HH:mm" : "d MMM yyyy, HH:mm", Spanish);
}
