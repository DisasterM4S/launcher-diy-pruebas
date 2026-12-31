using static LauncherDIY.Core.CardAlbum;

namespace LauncherDIY.Core;

public enum AchievementGroup { Partidas, Tiempo, Coleccion }

// Medals of the app for what was really done. Once won they stay, although the run or the game is deleted.
public static class Achievements
{
    // Rarity: how hard it is, and what it gives.
    public sealed record Achievement(string Id, AchievementGroup Group, string Name, string About, int Species, CardRarity Rarity, double Goal, Func<Facts, double> Value)
    {
        public ProfileBalance Prize => PrizeOf(Rarity);
    }

    public sealed record Status(Achievement Achievement, double Value, DateTime? Won);

    public sealed class Facts
    {
        public State Album { get; }
        public int Badges { get; }
        public int MostBadges { get; }
        public int Leagues { get; }
        public bool Unhurt { get; }
        public bool Kept { get; }
        public int Level { get; }
        public int Had { get; }
        public int Shinies { get; }
        public double Hours { get; }
        public double OneConsole { get; }
        public int Consoles { get; }
        public int Games { get; }
        public int Streak { get; }
        public double Longest { get; }
        public bool Late { get; }

        // Runs: those of PersonalDex.Together.
        public Facts(State album, IReadOnlyList<PersonalDex.Run> runs, IReadOnlyList<RunHall.Entry> hall, IReadOnlyList<PlayTime.Session> sessions)
        {
            Album = album;
            Badges = runs.Sum(run => run.Medallas);
            MostBadges = runs.Select(run => run.Medallas).DefaultIfEmpty().Max();
            Leagues = runs.Count(run => run.Campeones.Count > 0);
            // Without the names it is not known whether anyone fell.
            Unhurt = runs.Any(run => run is { Campeones.Count: > 0, Caidos.Count: 0, Muertos.Count: 0 });
            Kept = hall.Any(entry => entry.Final == RunEnd.Terminada && entry.Retos is { Count: > 0 } rules && rules.All(rule => rule.Cumplido));
            Level = runs.SelectMany(run => run.Equipo.Values).DefaultIfEmpty().Max();
            Had = runs.SelectMany(run => run.Tenidos).Distinct().Count();
            Shinies = runs.SelectMany(run => run.Variocolores).Distinct().Count();
            Hours = sessions.Sum(session => session.Segundos) / 3600;
            var consoles = sessions.GroupBy(session => session.Consola).ToList();
            Consoles = consoles.Count;
            OneConsole = consoles.Select(console => console.Sum(session => session.Segundos)).DefaultIfEmpty().Max() / 3600;
            Games = sessions.Select(session => session.Juego).Distinct().Count();
            Longest = sessions.Select(session => session.Segundos).DefaultIfEmpty().Max() / 3600;
            Late = sessions.Any(session => session.Inicio.Hour is >= 2 and < 6);
            var (row, last) = (0, default(DateTime));
            foreach (var day in sessions.Select(session => session.Inicio.Date).Distinct().Order())
            {
                row = day == last.AddDays(1) ? row + 1 : 1;
                last = day;
                Streak = Math.Max(Streak, row);
            }
        }
    }

    public static readonly IReadOnlyList<Achievement> All =
    [
        new("medalla", AchievementGroup.Partidas, "La primera medalla", "Gana una medalla", 95, CardRarity.Comun, 1, facts => facts.Badges),
        new("ocho", AchievementGroup.Partidas, "Las ocho", "Ocho medallas en una partida", 18, CardRarity.Raro, 8, facts => facts.MostBadges),
        new("medallas-30", AchievementGroup.Partidas, "Coleccionista de medallas", "30 medallas entre todas tus partidas", 217, CardRarity.Epico, 30, facts => facts.Badges),
        new("liga", AchievementGroup.Partidas, "Salón de la Fama", "Gana una Liga", 6, CardRarity.Epico, 1, facts => facts.Leagues),
        new("ligas-3", AchievementGroup.Partidas, "Tricampeón", "Gana tres Ligas", 149, CardRarity.Legendario, 3, facts => facts.Leagues),
        new("intacta", AchievementGroup.Partidas, "Nadie se queda atrás", "Gana una Liga sin ningún caído", 242, CardRarity.Legendario, 1, facts => facts.Unhurt ? 1 : 0),
        new("palabra", AchievementGroup.Partidas, "Palabra cumplida", "Gana una Liga sin romper tus retos", 448, CardRarity.Epico, 1, facts => facts.Kept ? 1 : 0),
        new("nivel-100", AchievementGroup.Partidas, "Hasta el tope", "Un Pokémon de tu equipo al nivel 100", 248, CardRarity.Raro, 100, facts => facts.Level),
        new("variocolor", AchievementGroup.Partidas, "Un brillo distinto", "Consigue un variocolor en una partida", 130, CardRarity.Raro, 1, facts => facts.Shinies),
        new("especies-50", AchievementGroup.Partidas, "Buen comienzo", "50 especies en tu Pokédex", 25, CardRarity.Comun, 50, facts => facts.Had),
        new("especies-200", AchievementGroup.Partidas, "De investigación", "200 especies en tu Pokédex", 137, CardRarity.Raro, 200, facts => facts.Had),
        new("especies-500", AchievementGroup.Partidas, "Enciclopedia", "500 especies en tu Pokédex", 151, CardRarity.Legendario, 500, facts => facts.Had),

        new("horas-10", AchievementGroup.Tiempo, "Ya es costumbre", "Juega 10 horas", 133, CardRarity.Comun, 10, facts => facts.Hours),
        new("horas-50", AchievementGroup.Tiempo, "Mando gastado", "Juega 50 horas", 143, CardRarity.Raro, 50, facts => facts.Hours),
        new("horas-200", AchievementGroup.Tiempo, "Toda una vida", "Juega 200 horas", 251, CardRarity.Legendario, 200, facts => facts.Hours),
        new("consola-100", AchievementGroup.Tiempo, "Fiel a una consola", "100 horas en la misma consola", 474, CardRarity.Epico, 100, facts => facts.OneConsole),
        new("consolas-3", AchievementGroup.Tiempo, "De todo un poco", "Juega a tres consolas", 133, CardRarity.Comun, 3, facts => facts.Consoles),
        new("juegos-10", AchievementGroup.Tiempo, "Estantería llena", "Juega a 10 juegos distintos", 132, CardRarity.Raro, 10, facts => facts.Games),
        new("racha-7", AchievementGroup.Tiempo, "Siete de siete", "Juega siete días seguidos", 196, CardRarity.Epico, 7, facts => facts.Streak),
        new("maraton", AchievementGroup.Tiempo, "Maratón", "Tres horas seguidas", 59, CardRarity.Raro, 3, facts => facts.Longest),
        new("madrugada", AchievementGroup.Tiempo, "Ave nocturna", "Empieza a jugar entre las 2 y las 6", 164, CardRarity.Comun, 1, facts => facts.Late ? 1 : 0),

        new("cromos-100", AchievementGroup.Coleccion, "Primeras páginas", "100 cromos en el álbum", 52, CardRarity.Comun, 100, facts => facts.Album.Cromos.Count),
        new("cromos-400", AchievementGroup.Coleccion, "Álbum gordo", "400 cromos en el álbum", 479, CardRarity.Epico, 400, facts => facts.Album.Cromos.Count),
        new("cromos-todos", AchievementGroup.Coleccion, "Hazte con todos", "El álbum completo", 493, CardRarity.Legendario, PersonalDex.LastOfAll, facts => facts.Album.Cromos.Count),
        new("dorada", AchievementGroup.Coleccion, "Fiebre del oro", "Consigue una carta dorada", 1000, CardRarity.Raro, 1, facts => facts.Album.Versiones.Values.Count(versions => versions.Contains(CardVersion.Dorada))),
        new("conjunto", AchievementGroup.Coleccion, "A juego", "Completa un conjunto de cápsulas", 351, CardRarity.Raro, 1, facts => facts.Album.Conjuntos.Count),
        new("capsulas-50", AchievementGroup.Coleccion, "Giros de muñeca", "50 cápsulas abiertas", 175, CardRarity.Epico, 50, facts => facts.Album.Aspectos.Count),
        new("encargo", AchievementGroup.Coleccion, "Recadero", "Cobra un encargo", 225, CardRarity.Comun, 1, facts => facts.Album.Encargos.Count),
        new("encargos-15", AchievementGroup.Coleccion, "De confianza", "Cobra 15 encargos", 663, CardRarity.Epico, 15, facts => facts.Album.Encargos.Count),
        new("combate", AchievementGroup.Coleccion, "Primer duelo", "Gana un combate de cromos", 56, CardRarity.Comun, 1, facts => facts.Album.Victorias),
        new("region", AchievementGroup.Coleccion, "Campeón de cartón", "Vence al campeón de una región con tus cromos", 373, CardRarity.Epico, 1, facts => CardBattle.Rivals.Count(rival => rival.Champion && facts.Album.Derrotados.Contains(rival.Id))),
        new("regiones", AchievementGroup.Coleccion, "Leyenda del cartón", "Vence a todos los líderes y campeones", 384, CardRarity.Legendario, CardBattle.Rivals.Count, facts => facts.Album.Derrotados.Count),
    ];

    public static ProfileBalance PrizeOf(CardRarity rarity) => rarity switch
    {
        CardRarity.Comun => new(0, 1, 0, 0, 0, 0), CardRarity.Raro => new(1, 0, 1, 0, 0, 0), CardRarity.Epico => new(2, 0, 0, 1, 0, 0), _ => new(0, 0, 0, 1, 1, 0),
    };

    internal static ProfileBalance PrizeOf(string id) => All.FirstOrDefault(one => one.Id == id)?.Prize ?? ProfileBalance.Zero;

    public static IReadOnlyList<Status> Of(Facts facts) => All.Select(one => new Status(one, Math.Min(one.Goal, one.Value(facts)), facts.Album.Logros.TryGetValue(one.Id, out var won) ? won : null)).ToList();
}
