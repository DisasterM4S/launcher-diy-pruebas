using static LauncherDIY.Core.CardAlbum;

namespace LauncherDIY.Core;

// Three errands each week: one of playing, one of the runs and one of the cards. They are the same on every computer, because the week chooses them.
public static class CardMissions
{
    // What there was when the week began. Capturas is also what the runs tell now, that the album does not know by itself.
    public sealed record Marks(int Medallas, int Capturas, int Abiertos, int Cromos, int Victorias);

    public sealed record Week(DateOnly Lunes, Marks Antes, int Capturas);

    // Hours: its numbers are hours, and not things.
    public sealed record Mission(string Id, string Name, int Species, double Goal, ProfileBalance Prize, Func<Facts, double> Value, bool Hours = false);

    public sealed record Status(Mission Mission, double Value, bool Paid)
    {
        public bool Done => Value >= Mission.Goal;
        public bool Ready => Done && !Paid;
    }

    // Of the week only.
    public sealed record Facts(IReadOnlyList<PlayTime.Session> Sessions, Marks Gained);

    private static ProfileBalance Prize(int packs = 0, int tokens = 0, int silver = 0, int dust = 0) => new(packs, tokens, silver, 0, 0, dust);

    private static readonly Mission[] Playing =
    [
        new("horas-3", "Juega 3 horas", 143, 3, Prize(tokens: 1, dust: 60), Hours, true),
        new("consolas-2", "Juega a 2 consolas", 233, 2, Prize(packs: 2), facts => facts.Sessions.Select(session => session.Consola).Distinct().Count()),
        new("dias-3", "Juega 3 días distintos", 196, 3, Prize(packs: 1, tokens: 1), facts => facts.Sessions.Select(session => session.Inicio.Date).Distinct().Count()),
        new("seguida", "Juega 1 hora seguida", 57, 1, Prize(dust: 120), facts => facts.Sessions.Select(session => session.Segundos).DefaultIfEmpty().Max() / 3600, true),
        new("juegos-3", "Juega a 3 juegos distintos", 132, 3, Prize(packs: 1, dust: 80), facts => facts.Sessions.Select(session => session.Juego).Distinct().Count()),
        new("horas-5", "Juega 5 horas", 289, 5, Prize(silver: 1), Hours, true),
    ];

    private static readonly Mission[] Runs =
    [
        new("capturas-5", "Consigue 5 Pokémon en tus partidas", 16, 5, Prize(packs: 1, tokens: 1), facts => facts.Gained.Capturas),
        new("medallas-1", "Gana una medalla", 95, 1, Prize(packs: 2), facts => facts.Gained.Medallas),
        new("capturas-10", "Consigue 10 Pokémon en tus partidas", 128, 10, Prize(packs: 2, tokens: 1), facts => facts.Gained.Capturas),
        new("medallas-2", "Gana 2 medallas", 68, 2, Prize(silver: 1), facts => facts.Gained.Medallas),
    ];

    private static readonly Mission[] Cards =
    [
        new("sobres-5", "Abre 5 sobres", 52, 5, Prize(dust: 100), facts => facts.Gained.Abiertos),
        new("combates-3", "Gana 3 combates de cromos", 448, 3, Prize(packs: 1, tokens: 1), facts => facts.Gained.Victorias),
        new("cromos-10", "Consigue 10 cromos nuevos", 25, 10, Prize(tokens: 2), facts => facts.Gained.Cromos),
        new("combates-6", "Gana 6 combates de cromos", 257, 6, Prize(packs: 2, dust: 100), facts => facts.Gained.Victorias),
    ];

    private static readonly IReadOnlyDictionary<string, Mission> ById = Playing.Concat(Runs).Concat(Cards).ToDictionary(mission => mission.Id);

    private static double Hours(Facts facts) => facts.Sessions.Sum(session => session.Segundos) / 3600;

    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    // Never the same as the week before.
    public static IReadOnlyList<Mission> Of(DateOnly monday)
    {
        var week = monday.DayNumber / 7;
        return [Playing[week % Playing.Length], Runs[week % Runs.Length], Cards[(week + week / 2) % Cards.Length]];
    }

    public static string KeyOf(DateOnly monday, Mission mission) => $"{monday:yyyy-MM-dd}/{mission.Id}";

    // Of an errand already paid. One that does not exist any more is worth nothing.
    internal static ProfileBalance PrizeOf(string key) => ById.GetValueOrDefault(key[(key.IndexOf('/') + 1)..])?.Prize ?? ProfileBalance.Zero;

    internal static Marks MarksOf(State now, int captures) => new(now.Contado.Sum(mark => mark.Medallas), captures, now.Abiertos, now.Cromos.Count, now.Victorias);

    // Empty until the first week has begun.
    public static IReadOnlyList<Status> Of(State now, IReadOnlyList<PlayTime.Session> sessions)
    {
        if (now.Semana is not { } week) return [];
        DateTime from = week.Lunes.ToDateTime(default), to = from.AddDays(7);
        var (after, before) = (MarksOf(now, week.Capturas), week.Antes);
        var facts = new Facts(sessions.Where(session => session.Inicio >= from && session.Inicio < to).ToList(), new(after.Medallas - before.Medallas, after.Capturas - before.Capturas, after.Abiertos - before.Abiertos, after.Cromos - before.Cromos, after.Victorias - before.Victorias));
        return Of(week.Lunes).Select(mission => new Status(mission, Math.Clamp(mission.Value(facts), 0, mission.Goal), now.Encargos.Contains(KeyOf(week.Lunes, mission)))).ToList();
    }

    // The same week on two computers: the later mark, which knew more. Otherwise the last week.
    internal static Week? Join(Week? one, Week? other) => one is null || other is null ? one ?? other : one.Lunes != other.Lunes ? one.Lunes > other.Lunes ? one : other
        : new(one.Lunes, new(Math.Max(one.Antes.Medallas, other.Antes.Medallas), Math.Max(one.Antes.Capturas, other.Antes.Capturas), Math.Max(one.Antes.Abiertos, other.Antes.Abiertos),
            Math.Max(one.Antes.Cromos, other.Antes.Cromos), Math.Max(one.Antes.Victorias, other.Antes.Victorias)), Math.Max(one.Capturas, other.Capturas));
}
