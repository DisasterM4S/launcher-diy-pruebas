using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LauncherDIY.Core;

// The code contains the encryption key. Only its hash is used as the Firebase path.
public sealed class ProfileCloud
{
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 4100000 };
    private readonly byte[] key;
    private readonly Uri root;
    public string Code { get; }
    public sealed record Device(string Name, Guid Receipt);
    public sealed record Data(int Version, PlayerProfile Profile, Dictionary<Guid,Device> Devices);
    public sealed record Read(Data? Data, string Tag, string? Revision);

    public static ProfileCloud Create(string address) => new(TournamentCode.Create(address).Database, RandomNumberGenerator.GetBytes(32));
    public static ProfileCloud Parse(string code)
    {
        if (code.Trim().Split('#') is not [var address, { Length: 64 } secret]) throw new FormatException("Pega el código completo de «Mi perfil».");
        return new(TournamentCode.Create(address).Database, Convert.FromHexString(secret));
    }

    private ProfileCloud(Uri database, byte[] secret)
    {
        key = secret;
        Code = database.GetLeftPart(UriPartial.Authority) + "#" + Convert.ToHexString(key);
        root = new(database, "perfiles/" + Convert.ToHexString(SHA256.HashData(key)));
    }

    private string Seal(Data data, string revision)
    {
        using var buffer = new MemoryStream();
        using (var zip = new BrotliStream(buffer, CompressionLevel.Fastest, true)) JsonSerializer.Serialize(zip, data);
        var bytes = buffer.ToArray();
        var result = new byte[28 + bytes.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0,12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(result.AsSpan(0,12), bytes, result.AsSpan(28), result.AsSpan(12,16), Encoding.ASCII.GetBytes(revision));
        if (result.Length > 3000000) throw new IOException("El perfil supera el tamaño admitido. Se conserva en este PC.");
        return Convert.ToBase64String(result);
    }

    private Data Open(string text, string revision)
    {
        var bytes = Convert.FromBase64String(text);
        if (bytes.Length < 28) throw new InvalidDataException();
        var plain = new byte[bytes.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(bytes.AsSpan(0,12), bytes.AsSpan(28), bytes.AsSpan(12,16), plain, Encoding.ASCII.GetBytes(revision));
        using var zip = new BrotliStream(new MemoryStream(plain), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Data>(zip) is { Version: 1, Profile: not null, Devices: not null } data
            ? data : throw new IOException("Versión de perfil incompatible. Actualiza el launcher.");
    }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken token)
    {
        using (request)
        {
            var response = await Http.SendAsync(request, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.PreconditionFailed) return response;
            response.Dispose();
            throw new IOException(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
                ? "Firebase ha denegado el acceso. Revisa las reglas de «Mi perfil»." : "Firebase no ha podido sincronizar. Vuelve a intentarlo.");
        }
    }

    public async Task<string?> Revision(CancellationToken token)
    {
        using var response = await Send(new(HttpMethod.Get, root + "/revision.json"), token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<string>(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
    }

    public async Task<Read> Get(CancellationToken token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, root + ".json");
        req.Headers.Add("X-Firebase-ETag", "true");
        using var response = await Send(req, token).ConfigureAwait(false);
        var tag = response.Headers.NonValidated.TryGetValues("ETag", out var tags) ? tags.ToString() : throw new IOException("Falta la versión de Firebase.");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
        var json = doc.RootElement;
        if (json.ValueKind == JsonValueKind.Null) return new(null, tag, null);
        var revision = json.GetProperty("revision").GetString()!;
        return new(Open(json.GetProperty("datos").GetString()!, revision), tag, revision);
    }

    public async Task<string?> Put(Data data, string tag, CancellationToken token)
    {
        var revision = Guid.NewGuid().ToString("N");
        var json = JsonSerializer.Serialize(new { revision, datos = Seal(data, revision) });
        var req = new HttpRequestMessage(HttpMethod.Put, root + ".json") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("if-match", tag);
        using var response = await Send(req, token).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? revision : null;
    }
}

// One checkpoint per installation. The receipt survives a lost PUT response, even
// if the other PC has already published another change before the next retry.
public sealed class ProfileSync(string dataRoot)
{
    public const string Folder = "Perfil privado";
    private string Root => Path.Combine(dataRoot, Folder);
    private string PathOf(string name) => Path.Combine(Root, name + ".json");
    public sealed record Pending(Guid Receipt, PlayerProfile Sent);
    public sealed record Link(string Code, Guid Id, PlayerProfile? Base = null, Pending? Pending = null,
        string? Revision = null, DateTime? Last = null, Dictionary<Guid,ProfileCloud.Device>? Devices = null,
        PlayerProfile? Applying = null, bool UseProfileAlbum = false);
    public bool Active => File.Exists(PathOf("Enlace"));
    public Link? Current => Active ? JsonSerializer.Deserialize<Link>(File.ReadAllText(PathOf("Enlace"))) ?? throw new InvalidDataException() : null;
    public void Disconnect() => File.Delete(PathOf("Enlace"));

    private void Save(string name, object value)
    {
        Directory.CreateDirectory(Root);
        var path = PathOf(name);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value));
        File.Move(path + ".tmp", path, true);
    }

    public void Restore(Action<PlayerProfile> apply, PlayerProfile current)
    {
        var backup = Backup ?? throw new IOException("No hay copia anterior.");
        Save("Antes de recuperar", current);
        Disconnect();
        apply(backup);
    }

    public PlayerProfile? Backup => File.Exists(PathOf("Antes")) ? JsonSerializer.Deserialize<PlayerProfile>(File.ReadAllText(PathOf("Antes"))) : null;

    // Run on the caller's context so capture and apply never cross a UI action.
    public async Task<Link> Run(Func<PlayerProfile> capture, Action<PlayerProfile> apply, ProfileCloud? connect = null,
        bool create = false, CancellationToken token = default, Func<PlayerProfile,PlayerProfile>? normalize = null, bool useProfileAlbum = false)
    {
        var link = connect is null ? Current ?? throw new InvalidOperationException() : new Link(connect.Code, Guid.NewGuid(), UseProfileAlbum: !create && useProfileAlbum);
        var cloud = connect ?? ProfileCloud.Parse(link.Code);
        if (link.Applying is null && link.Pending is null && link.Revision is not null && await cloud.Revision(token) == link.Revision && PlayerProfile.Same(capture(), link.Base))
            return link with { Last = DateTime.Now };

        for (int attempt = 0; attempt < 4; attempt++)
        {
            var read = await cloud.Get(token);
            token.ThrowIfCancellationRequested();
            if (read.Data is null && !create) throw new IOException("No se encuentra el perfil. Comprueba el código.");
            if (read.Data is not null && create) throw new IOException("Ese perfil ya existe.");
            var devices = read.Data?.Devices ?? [];
            var local = capture();
            if (connect is not null && attempt == 0) Save("Antes", local);
            var baseline = link.Pending is { } pending && devices.GetValueOrDefault(link.Id)?.Receipt == pending.Receipt ? pending.Sent : link.Base;
            // The album is written last. If Windows stopped between that and saving
            // the checkpoint, the imported balance must not become a new local gain.
            if (link.Applying is { } applying && PlayerProfile.Same(applying.Album, local.Album)) baseline = applying;
            if (baseline is not null && normalize is not null) baseline = normalize(baseline);
            var merged = read.Data is null ? local : PlayerProfile.Merge(baseline, local, normalize?.Invoke(read.Data.Profile) ?? read.Data.Profile, link.UseProfileAlbum);
            var revision = read.Revision;
            if (read.Data is null || !devices.ContainsKey(link.Id) || !PlayerProfile.Same(read.Data.Profile, merged))
            {
                var receipt = Guid.NewGuid();
                devices[link.Id] = new(Environment.MachineName, receipt);
                link = link with { Base = baseline, Pending = new(receipt, local), Applying = null };
                Save("Enlace", link);
                revision = await cloud.Put(new(1, merged, devices), read.Tag, token);
                if (revision is null) continue;
                token.ThrowIfCancellationRequested();
                // If the player spent something during the request, rebase it on the next pass.
                if (!PlayerProfile.Same(local, capture())) { create = false; continue; }
            }
            // Games not installed here remain in Firebase. When SharedRuns brings
            // one later it should inherit its preferences on the first visit.
            merged = merged with { Games = merged.Games.Where(x => local.Games.ContainsKey(x.Key)).ToDictionary() };
            if (!PlayerProfile.Same(local, merged))
            {
                Save("Anterior", local);
                Save("Enlace", link with { Applying = merged });
                apply(merged);
            }
            link = link with { Base = merged, UseProfileAlbum = false, Applying = null, Pending = null, Devices = devices, Revision = revision, Last = DateTime.Now };
            Save("Enlace", link);
            return link;
        }
        throw new IOException("Los dos equipos han hecho cambios a la vez. Volveré a intentarlo.");
    }
}
