using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// Winner: "a", "b" or null when it has not been played.
public sealed partial record TournamentMatch(string Id, string Group, string A, string B, string? Winner = null)
{
    public string? Won => Winner switch { "a" => A, "b" => B, _ => null };

    // What winning it gives. It is written in the title of its group, «Liga (3 puntos)» or «Liga (1,5 puntos)», so it is shared without anything new in the database.
    public decimal Points => Worth().Match(Group) is { Success: true } worth ? decimal.Parse(worth.Groups["points"].Value.Replace(',', '.'), CultureInfo.InvariantCulture) : 1;
    public string Title => Worth().Replace(Group, "");

    [GeneratedRegex(@"(?<=\S)\s*\((?<points>0[.,][1-9]|[1-9][0-9]?(?:[.,][0-9])?)\s+puntos?\)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Worth();
}

// Place: shared by those who cannot be told apart. Within: the points still to be played for.
public sealed record TournamentPlace(int Place, string Player, decimal Points, int Lost, int Left, decimal Within);

// A league between friends: each match won gives the points of its group, one if it does not say.
public sealed partial record Tournament(string Name, IReadOnlyList<TournamentMatch> Matches)
{
    public const int MostMatches = 300, LongestName = 40;

    public int Played => Matches.Count(match => match.Winner is not null);
    public bool Finished => Matches.Count > 0 && Played == Matches.Count;

    public Tournament With(string id, string? winner) => this with { Matches = Matches.Select(match => match.Id == id ? match with { Winner = winner } : match).ToList() };

    // By points and, between equals, by the points of the matches between them.
    public IReadOnlyList<TournamentPlace> Places()
    {
        var players = Matches.SelectMany(match => new[] { match.A, match.B }).Distinct().ToList();
        decimal Wins(string player, Func<TournamentMatch, bool>? only = null) => Matches.Where(match => match.Won == player && (only is null || only(match))).Sum(match => match.Points);
        var points = players.ToDictionary(player => player, player => Wins(player));
        var places = new List<TournamentPlace>();
        foreach (var equals in players.GroupBy(player => points[player]).OrderByDescending(group => group.Key))
        {
            var level = equals.ToHashSet();
            foreach (var same in level.GroupBy(player => Wins(player, match => level.Contains(match.A) && level.Contains(match.B))).OrderByDescending(group => group.Key))
            {
                var place = places.Count + 1;
                places.AddRange(same.Order(StringComparer.CurrentCultureIgnoreCase).Select(player => new TournamentPlace(place, player, points[player],
                    Matches.Count(match => match.Won is { } won && won != player && (match.A == player || match.B == player)),
                    Matches.Count(match => match.Winner is null && (match.A == player || match.B == player)),
                    Matches.Where(match => match.Winner is null && (match.A == player || match.B == player)).Sum(match => match.Points))));
            }
        }
        return places;
    }

    // Who has won it: those of the first place at the end, or before it the one nobody can reach any more.
    public IReadOnlyList<string> Champions()
    {
        var places = Places();
        if (places.Count == 0) return [];
        if (Finished) return places.Where(place => place.Place == 1).Select(place => place.Player).ToList();
        return places.Skip(1).All(other => other.Points + other.Within < places[0].Points) ? [places[0].Player] : [];
    }

    // One line for each match, «A vs B», under the title of its group.
    public static Tournament Read(string name, string text)
    {
        name = name.Trim();
        if (name.Length is 0 or > LongestName) throw new FormatException($"Ponle un nombre al torneo, de {LongestName} letras como mucho.");
        var spelled = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        var matches = new List<TournamentMatch>();
        var group = "Combates";
        foreach (var line in text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            var parts = MatchLine().Match(line);
            if (!parts.Success)
            {
                group = line.TrimEnd(':', ' ');
                if (group.Length > LongestName) throw new FormatException($"No entiendo esta línea: «{line[..LongestName]}…». Escribe cada combate así: Ana vs Luis.");
                continue;
            }
            string Player(string part)
            {
                var player = parts.Groups[part].Value.Trim();
                if (player.Length > LongestName) throw new FormatException($"Este nombre es demasiado largo: «{player[..LongestName]}…».");
                return spelled.TryGetValue(player, out var known) ? known : spelled[player] = player;
            }
            var (a, b) = (Player("a"), Player("b"));
            if (a == b) throw new FormatException($"En «{line}», {a} juega contra sí.");
            matches.Add(new($"c{matches.Count + 1:000}", group, a, b));
        }
        if (matches.Count == 0) throw new FormatException("Escribe al menos un combate, así: Ana vs Luis.");
        if (matches.Count > MostMatches) throw new FormatException($"Caben {MostMatches} combates como mucho.");
        return new(name, matches);
    }

    [GeneratedRegex(@"^(?:\d+\s*[.):-]?\s+)?(?<a>\S.*?)\s+(?:vs\.?|contra)\s+(?<b>\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MatchLine();
}

// What the friends share: the database and the secret name of the tournament in it. Who has it can change the results.
public sealed partial record TournamentCode(Uri Database, string Key)
{
    public override string ToString() => (Database.Scheme == Uri.UriSchemeHttps ? Database.Authority : Database.GetLeftPart(UriPartial.Authority)) + "/" + Key;

    public static TournamentCode Create(string database) => new(Address(database), RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyz23456789", 26));

    public static TournamentCode? Parse(string text)
    {
        text = text.Trim().Trim('«', '»', '"');
        var cut = text.TrimEnd('/').LastIndexOf('/');
        if (cut < 0 || !KeyShape().IsMatch(text[(cut + 1)..].TrimEnd('/'))) return null;
        try { return new(Address(text[..cut]), text[(cut + 1)..].TrimEnd('/')); }
        catch (FormatException) { return null; }
    }

    // Only a database of Firebase: a code of someone else must not take the app anywhere else. This same PC is for the checks.
    private static Uri Address(string text)
    {
        text = text.Trim();
        if (!text.Contains("://")) text = "https://" + text;
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.UserInfo.Length == 0)
        {
            if (uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && (uri.Host.EndsWith(".firebasedatabase.app", StringComparison.Ordinal) || uri.Host.EndsWith(".firebaseio.com", StringComparison.Ordinal))
                || uri.Scheme == Uri.UriSchemeHttp && uri.Host == "127.0.0.1") return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
            if (uri.Host == "console.firebase.google.com")
                throw new FormatException("Esa es la página de Firebase. La dirección de la base de datos está dentro, encima de los datos, y acaba en «firebasedatabase.app» o en «firebaseio.com».");
        }
        throw new FormatException("Esa no parece la dirección de una base de datos de Firebase. Acaba en «firebasedatabase.app» o en «firebaseio.com».");
    }

    [GeneratedRegex("^[a-z0-9]{24,40}$")]
    private static partial Regex KeyShape();
}

// The tournament in its database: Firebase, through its web addresses. Each result has its own, so two people do not tread on each other.
public sealed class TournamentRoom(TournamentCode code)
{
    // Read and write only with the secret name, without a list of them; the matches do not change once created.
    public const string Rules = """
        {
          "rules": {
            "perfiles": {
              "$perfil": {
                ".read": "$perfil.length === 64",
                ".write": "$perfil.length === 64 && newData.exists()",
                ".validate": "newData.hasChildren(['revision','datos'])",
                "revision": { ".validate": "newData.isString() && newData.val().length === 32" },
                "datos": { ".validate": "newData.isString() && newData.val().length <= 4000000" },
                "$otro": { ".validate": false }
              }
            },
            "torneos": {
              "$codigo": {
                ".read": "$codigo.length >= 24",
                ".write": "$codigo.length >= 24 && !data.exists() && newData.exists()",
                ".validate": "newData.hasChildren(['nombre', 'combates'])",
                "nombre": { ".validate": "newData.isString() && newData.val().length <= 40" },
                "combates": {
                  "$combate": {
                    ".validate": "$combate.length == 4 && newData.hasChildren(['grupo', 'a', 'b'])",
                    "grupo": { ".validate": "newData.isString() && newData.val().length <= 40" },
                    "a": { ".validate": "newData.isString() && newData.val().length <= 40" },
                    "b": { ".validate": "newData.isString() && newData.val().length <= 40" },
                    "$otro": { ".validate": false }
                  }
                },
                "resultados": {
                  "$combate": {
                    ".write": "$codigo.length >= 24 && root.child('torneos').child($codigo).child('combates').child($combate).exists()",
                    ".validate": "newData.val() === 'a' || newData.val() === 'b'"
                  }
                },
                "$otro": { ".validate": false }
              }
            }
          }
        }
        """;

    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 512 * 1024 };

    private sealed record StoredMatch(string? grupo, string? a, string? b);
    private sealed record Stored(string? nombre, Dictionary<string, StoredMatch>? combates, Dictionary<string, string>? resultados);

    public TournamentCode Code => code;

    public Task CreateAsync(Tournament tournament, CancellationToken cancellation = default) => SendAsync(HttpMethod.Put, "",
        new { nombre = tournament.Name, combates = tournament.Matches.ToDictionary(match => match.Id, match => new { grupo = match.Group, a = match.A, b = match.B }) }, cancellation);

    public async Task<Tournament> ReadAsync(CancellationToken cancellation = default)
    {
        var text = await SendAsync(HttpMethod.Get, "", null, cancellation).ConfigureAwait(false);
        Stored? stored;
        try { stored = JsonSerializer.Deserialize<Stored>(text); }
        catch (JsonException error) { throw new IOException("La base de datos no ha contestado con un torneo.", error); }
        if (stored is null) throw new IOException("Ese torneo ya no está en la base de datos, o el código no está completo.");
        // What others write is not trusted: only what the page can show.
        static bool Fits(string? words) => words is { Length: > 0 and <= Tournament.LongestName } && !words.Any(char.IsControl);
        var matches = (stored.combates ?? []).Where(match => match.Value is { } value && Fits(value.grupo) && Fits(value.a) && Fits(value.b) && value.a != value.b).OrderBy(match => match.Key, StringComparer.Ordinal)
            .Take(Tournament.MostMatches).Select(match => new TournamentMatch(match.Key, match.Value.grupo!, match.Value.a!, match.Value.b!, stored.resultados?.GetValueOrDefault(match.Key) is "a" or "b" ? stored.resultados[match.Key] : null)).ToList();
        if (matches.Count == 0 || !Fits(stored.nombre)) throw new IOException("La base de datos no ha contestado con un torneo.");
        return new(stored.nombre!, matches);
    }

    public Task SetAsync(string match, string? winner, CancellationToken cancellation = default) =>
        SendAsync(winner is null ? HttpMethod.Delete : HttpMethod.Put, "/resultados/" + Uri.EscapeDataString(match), winner, cancellation);

    // Every failure is an IOException with words for the player.
    private async Task<string> SendAsync(HttpMethod method, string place, object? body, CancellationToken cancellation)
    {
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(code.Database, $"torneos/{code.Key}{place}.json"));
            if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await Http.SendAsync(request, cancellation).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
            throw new IOException(response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "La base de datos no deja hacerlo. Quien la creó tiene que pegar las reglas del torneo en Firebase, en la pestaña «Reglas», y publicarlas.",
                HttpStatusCode.NotFound => "No existe ninguna base de datos con esa dirección.",
                var other => $"La base de datos ha contestado con un error ({(int)other}). Prueba dentro de un rato."
            });
        }
        catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new IOException("No se puede llegar a la base de datos del torneo. Comprueba la conexión a internet.", error);
        }
    }
}

// The tournament of this PC: its code and how it was the last time, to see it without a connection.
public sealed class TournamentStore(string path)
{
    public const string FileName = "Torneo.json";

    public sealed record State(string? Codigo = null, Tournament? Torneo = null, DateTime? Visto = null);

    public State Load()
    {
        try
        {
            var state = File.Exists(path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(path)) : null;
            return state is { Codigo: { } code } && TournamentCode.Parse(code) is not null ? state with { Torneo = state.Torneo is { Name: not null, Matches: not null } ? state.Torneo : null } : new();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(TournamentCode code, Tournament tournament)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new State(code.ToString(), tournament, DateTime.Now), new JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public void Link(TournamentCode code)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new State(code.ToString())));
        File.Move(path + ".tmp", path, true);
    }

    public void Forget() => File.Delete(path);
}
