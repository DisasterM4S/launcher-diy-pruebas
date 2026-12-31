namespace LauncherDIY.Core;

// SharedRuns gives the same ROM a different library ID and save key on each PC.
// Use its content identifier on the wire, never the path of a game.
public sealed class ProfileMap
{
    private readonly Dictionary<Guid,Guid> ids = [];
    private readonly Dictionary<string,string> keys = [];
    public ProfileMap(IEnumerable<GameEntry> games, SharedRuns shared)
    {
        foreach (var game in games)
        {
            if (shared.IdOf(game.Id) is not { } hash || !Guid.TryParseExact(hash, "N", out var id)) continue;
            ids[game.Id] = id;
            if (File.Exists(game.FilePath)) keys[AzaharSaves.Key(game.FilePath)] = hash;
        }
    }

    public PlayerProfile Translate(PlayerProfile profile, bool toLocal = false)
    {
        var mapping = toLocal ? ids.GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.First().Key) : ids;
        var saves = toLocal ? keys.GroupBy(x => x.Value).ToDictionary(g => g.Key, g => g.First().Key) : keys;
        Guid Id(Guid id) => mapping.GetValueOrDefault(id, id);
        string Key(string key) => saves.GetValueOrDefault(key, key);
        var album = profile.Album;
        return profile with {
            Games = profile.Games.GroupBy(x => Id(x.Key)).ToDictionary(g => g.Key, g => g.First().Value),
            Sessions = PlayerProfile.SessionsOf(profile.Sessions.Select(x => x with { Juego = Id(x.Juego) })),
            Hall = profile.Hall.Select(x => x with { Clave = Key(x.Clave) }).ToList(),
            Dex = profile.Dex.Select(x => x with { Clave = Key(x.Clave) }).ToList(),
            Album = album with {
                Contado = album.Contado.Select(x => x with { Clave = Key(x.Clave) }).ToList(),
                Recuerdos = album.Recuerdos.Select(x => x with { Clave = Key(x.Clave) }).ToList(),
                PorJuego = album.PorJuego.GroupBy(x => Id(x.Key)).ToDictionary(g => g.Key, g => g.First().Value)
            }
        };
    }
}
