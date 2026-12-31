using System.Text.Json;
using static LauncherDIY.Core.CardAlbum;

namespace LauncherDIY.Core;

// Negative amounts are advances. Keep the two rewards if both computers spent
// the last token offline, but settle the difference before issuing another.
public sealed record ProfileBalance(int Packs, int Tokens, int Silver, int Gold, int Golden, int Dust)
{
    public static readonly ProfileBalance Zero = new(0, 0, 0, 0, 0, 0);

    public static ProfileBalance Of(State s) =>
        new ProfileBalance(s.Sobres, s.Fichas, s.FichasPlata, s.FichasOro, s.Dorados, s.Polvos) - (s.Adelantos ?? Zero);

    public ProfileBalance Zip(ProfileBalance b, Func<int,int,int> f) =>
        new(f(Packs,b.Packs), f(Tokens,b.Tokens), f(Silver,b.Silver), f(Gold,b.Gold), f(Golden,b.Golden), f(Dust,b.Dust));

    public static ProfileBalance operator +(ProfileBalance a, ProfileBalance b) => a.Zip(b, (x,y) => checked(x+y));
    public static ProfileBalance operator -(ProfileBalance a, ProfileBalance b) => a.Zip(b, (x,y) => checked(x-y));

    public State Apply(State s)
    {
        var positive = Zip(Zero, Math.Max);
        var due = positive - this;
        return s with { Sobres = positive.Packs, Fichas = positive.Tokens, FichasPlata = positive.Silver,
            FichasOro = positive.Gold, Dorados = positive.Golden, Polvos = positive.Dust, Adelantos = due == Zero ? null : due };
    }

    // Only differences since the common checkpoint count, so older welcome caps cancel.
    public static ProfileBalance Earned(State s)
    {
        var badges = s.Contado.Sum(m => m.Medallas);
        var leagues = s.Contado.Count(m => m.Liga);
        int hours = (int)(s.Segundos / 3600);
        return new ProfileBalance(badges + leagues * PacksPerLeague + hours, badges + leagues * TokensPerLeague + hours / HoursPerToken,
            s.Contado.Sum(m => m.Medallas / BadgesPerSilver) + hours / HoursPerSilver, leagues, s.Conjuntos.Count, 0)
            + s.Logros.Keys.Select(Achievements.PrizeOf).Concat(s.Encargos.Select(CardMissions.PrizeOf)).Concat(s.Derrotados.Select(CardBattle.PrizeOf)).Aggregate(Zero, (all, one) => all + one);
    }
}

public sealed record ProfileGame(bool Favorite, DateTime? LastPlayed, bool SetAside, IReadOnlyList<string>? Collections);
public sealed record PlayerProfile(State Album, List<PlayTime.Session> Sessions, List<PersonalDex.Run> Dex,
    List<RunHall.Entry> Hall, Dictionary<Guid, ProfileGame> Games, string Theme, string? Tournament)
{
    public static bool Same<T>(T a, T b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

    public static List<PlayTime.Session> SessionsOf(IEnumerable<PlayTime.Session> sessions) =>
        sessions.GroupBy(s => (s.Juego, s.Inicio)).Select(g => g.MaxBy(s => s.Segundos)!).OrderBy(s => s.Inicio).ThenBy(s => s.Juego).ToList();

    // Remote first on initial pairing. Afterwards only explicitly changed settings travel back.
    public static PlayerProfile Merge(PlayerProfile? before, PlayerProfile local, PlayerProfile remote, bool useProfileAlbum = false)
    {
        var first = before is null;
        before ??= remote;
        var (b, l, r) = (before.Album, local.Album, remote.Album);
        // A computer with an older version sends back the profile without what it does not know. None of it is ever undone.
        State Whole(State s) => s with { Logros = First(s.Logros.Concat(b.Logros)), Encargos = s.Encargos.Union(b.Encargos).ToList(), Derrotados = s.Derrotados.Union(b.Derrotados).ToList(), Victorias = Math.Max(s.Victorias, b.Victorias) };
        static IReadOnlyDictionary<string, DateTime> First(IEnumerable<KeyValuePair<string, DateTime>> all) => all.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Min(x => x.Value));
        (l, r) = (Whole(l), Whole(r));
        T Pick<T>(T old, T here, T there) => first || Same(old, here) ? there : here;
        Dictionary<K,V> Settings<K,V>(IReadOnlyDictionary<K,V> old, IReadOnlyDictionary<K,V> here, IReadOnlyDictionary<K,V> there) where K : notnull
        {
            var result = there.ToDictionary();
            foreach (var (key, value) in here)
                if (!old.TryGetValue(key, out var previous) || (!first && !Same(previous, value))) result[key] = value;
            if (!first)
                foreach (var key in old.Keys.Except(here.Keys)) result.Remove(key);
            return result;
        }

        var games = remote.Games.ToDictionary();
        foreach (var (id, game) in local.Games)
        {
            if (!games.TryGetValue(id, out var other)) { games[id] = game; continue; }
            var old = before.Games.GetValueOrDefault(id);
            var fresh = first || old is null;
            games[id] = other with {
                Favorite = fresh ? game.Favorite || other.Favorite : Pick(old!.Favorite, game.Favorite, other.Favorite),
                Collections = fresh ? (other.Collections ?? []).Union(game.Collections ?? []).ToList() : Pick(old!.Collections, game.Collections, other.Collections),
                LastPlayed = Nullable.Compare(game.LastPlayed, other.LastPlayed) > 0 ? game.LastPlayed : other.LastPlayed,
                SetAside = fresh ? other.SetAside : Pick(old!.SetAside, game.SetAside, other.SetAside)
            };
        }
        var sessions = SessionsOf(remote.Sessions.Concat(local.Sessions));
        var dex = remote.Dex.Concat(local.Dex).GroupBy(x => (x.Juego, x.Entrenador)).Select(g => g.Aggregate(PersonalDex.Join)).ToList();
        var hall = first
            ? remote.Hall.Concat(local.Hall).GroupBy(x => x.Clave).Select(g => g.MaxBy(x => x.Fecha)!).OrderByDescending(x => x.Fecha).ToList()
            : Settings(before.Hall.DistinctBy(x => x.Clave).ToDictionary(x => x.Clave), local.Hall.DistinctBy(x => x.Clave).ToDictionary(x => x.Clave),
                remote.Hall.DistinctBy(x => x.Clave).ToDictionary(x => x.Clave)).Values.OrderByDescending(x => x.Fecha).ToList();
        var aspects = r.Aspectos.Union(l.Aspectos).ToList();
        var sets = r.Conjuntos.Union(l.Conjuntos).Union(Sets.Where(s => s.Prizes.All(aspects.Contains)).Select(s => s.Id)).ToList();
        var marks = r.Contado.Concat(l.Contado).GroupBy(m => (m.Juego, m.Entrenador, Key: m.Entrenador == "" ? m.Clave : ""))
            .Select(g => g.First() with { Medallas = g.Max(m => m.Medallas), Liga = g.Any(m => m.Liga) }).ToList();
        // Import activity, but never award old play time or badges again when replacing the local album.
        var album = r with
        {
            Cromos = r.Cromos.Concat(l.Cromos).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Any(x => x.Value)),
            Versiones = r.Versiones.Concat(l.Versiones).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => (IReadOnlyList<CardVersion>)g.SelectMany(x => x.Value).Distinct().Order().ToList()),
            Aspectos = aspects, Conjuntos = sets, Contado = marks,
            Recuerdos = Settings(b.Recuerdos.ToDictionary(x => x.Id), l.Recuerdos.ToDictionary(x => x.Id), r.Recuerdos.ToDictionary(x => x.Id)).Values.ToList(),
            Segundos = sessions.Sum(x => x.Segundos),
            Logros = First(r.Logros.Concat(l.Logros)), Encargos = r.Encargos.Union(l.Encargos).ToList(), Derrotados = r.Derrotados.Union(l.Derrotados).ToList(),
            Semana = CardMissions.Join(r.Semana, l.Semana), Equipo = Pick(b.Equipo,l.Equipo,r.Equipo),
            Victorias = first ? Math.Max(l.Victorias,r.Victorias) : checked(r.Victorias + l.Victorias - b.Victorias),
            Combates = new[] { r.Combates, l.Combates }.OfType<Today>().OrderByDescending(x => x.Dia).ThenByDescending(x => x.Premiados).FirstOrDefault(),
            Vitrina = Pick(b.Vitrina,l.Vitrina,r.Vitrina), Puestos = Settings(b.Puestos,l.Puestos,r.Puestos),
            PorJuego = Settings(b.PorJuego,l.PorJuego,r.PorJuego), Lucidos = Settings(b.Lucidos,l.Lucidos,r.Lucidos),
            Maquina = Pick(b.Maquina,l.Maquina,r.Maquina), Sobre = Pick(b.Sobre,l.Sobre,r.Sobre),
            SinLegendario = Pick(b.Abiertos,l.Abiertos,r.Abiertos) == r.Abiertos ? r.SinLegendario : l.SinLegendario,
            Abiertos = first ? Math.Max(l.Abiertos,r.Abiertos) : checked(r.Abiertos + l.Abiertos - b.Abiertos)
        };
        // No common history on first pairing. Never add two copies of the same wallet.
        var starter = l.Abiertos == 0 && l.Cromos.Count == 0 && l.Aspectos.Count == 0 && l.Contado.Count == 0 && l.Segundos == 0 &&
            l.Fichas == WelcomeTokens && l.Sobres == WelcomePacks && l.FichasOro + l.FichasPlata + l.Dorados + l.Polvos == 0;
        var balance = first && starter ? ProfileBalance.Of(r) : first ? ProfileBalance.Of(r).Zip(ProfileBalance.Of(l), Math.Max) with
            { Golden = Math.Max(l.Dorados,r.Dorados) + sets.Except(l.Conjuntos).Except(r.Conjuntos).Count() }
            : ProfileBalance.Of(r) + ProfileBalance.Of(l) - ProfileBalance.Of(b)
                + ProfileBalance.Earned(album) - ProfileBalance.Earned(r) - ProfileBalance.Earned(l) + ProfileBalance.Earned(b);
        var result = useProfileAlbum ? r with { Contado = marks, Segundos = album.Segundos, Logros = album.Logros, Encargos = album.Encargos } : balance.Apply(album);
        return new(result, sessions, dex, hall, games, Pick(before.Theme,local.Theme,remote.Theme),
            first ? remote.Tournament ?? local.Tournament : Pick(before.Tournament,local.Tournament,remote.Tournament));
    }
}
