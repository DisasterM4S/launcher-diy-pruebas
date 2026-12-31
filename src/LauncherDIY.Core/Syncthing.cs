using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace LauncherDIY.Core;

// What the Syncthing of this computer knows of the others, asked to its own page (always this computer, never outside).
// Its address and its key are in its configuration, which only this user can read.
public sealed class Syncthing
{
    // Received: another computer has every file. Away: none of them is connected, so nothing can leave until one is.
    public enum Reach { Received, OnItsWay, Away }

    public sealed record Answer(Reach Reach, string Where);

    // Without a proxy: it is here. It is asked often and must not hold anything back.
    private static readonly HttpClient Client = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false,
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true } }) { Timeout = TimeSpan.FromSeconds(4) };

    private readonly Uri page;
    private readonly string key, folder, root;
    private readonly IReadOnlyDictionary<string, string> devices;

    private Syncthing(Uri page, string key, string folder, string root, IReadOnlyDictionary<string, string> devices) =>
        (this.page, this.key, this.folder, this.root, this.devices) = (page, key, folder, root, devices);

    // The one that carries this folder. Null when its configuration does not say how to ask it.
    public static Syncthing? Of(string configuration, string root)
    {
        try
        {
            var config = XDocument.Load(configuration).Root!;
            var gui = config.Element("gui");
            if ((string?)gui?.Element("apikey") is not { Length: > 0 } key || (string?)gui.Element("address") is not { } address ||
                address.LastIndexOf(':') is var colon && (colon < 0 || !ushort.TryParse(address[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port))) return null;
            var folder = config.Elements("folder").FirstOrDefault(one => (string?)one.Attribute("path") is { Length: > 0 } path && Path.TrimEndingDirectorySeparator(path).Equals(root, StringComparison.OrdinalIgnoreCase));
            if ((string?)folder?.Attribute("id") is not { } id) return null;
            var names = config.Elements("device").Where(device => (string?)device.Attribute("id") is not null)
                .GroupBy(device => (string)device.Attribute("id")!).ToDictionary(device => device.Key, device => (string?)device.First().Attribute("name") ?? "");
            var sharing = folder!.Elements("device").Select(device => (string?)device.Attribute("id")).OfType<string>().Distinct()
                .ToDictionary(device => device, device => names.GetValueOrDefault(device) is { Length: > 0 } name ? name : "tu otro PC");
            return new(new Uri($"{((string?)gui.Attribute("tls") == "true" ? "https" : "http")}://127.0.0.1:{port}/rest/"), key, id, root, sharing);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Trace.TraceWarning(error.Message);
            return null;
        }
    }

    // Whether another computer already has these files just as they are here. Null when it does not answer.
    public Answer? Look(params string[] files)
    {
        try
        {
            if (Get("system/status") is not { } status || !status.TryGetProperty("myID", out var id) || id.GetString() is not { } me ||
                Get("system/connections") is not { } network || !network.TryGetProperty("connections", out var connections)) return null;
            var others = devices.Where(device => device.Key != me).ToList();
            if (others.Count == 0) return null;
            var near = others.Where(device => connections.TryGetProperty(device.Key, out var one) && one.TryGetProperty("connected", out var connected) && connected.GetBoolean()).ToList();
            if (near.Count == 0) return new(Reach.Away, others[0].Value);
            HashSet<string>? having = null;
            foreach (var file in files)
            {
                var owners = Owners(file);
                if (having is null) having = owners;
                else having.IntersectWith(owners);
            }
            return near.FirstOrDefault(device => having?.Contains(device.Key) == true) is { Value: { } where } ? new(Reach.Received, where) : new(Reach.OnItsWay, near[0].Value);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // The computers that have the last version, if the one it knows is that of the disk: it takes some seconds to notice a new one.
    private HashSet<string> Owners(string file)
    {
        var name = Path.GetRelativePath(root, file).Replace('\\', '/');
        var disk = new FileInfo(file);
        if (!disk.Exists || Get($"db/file?folder={Uri.EscapeDataString(folder)}&file={Uri.EscapeDataString(name)}") is not { } known ||
            !known.TryGetProperty("local", out var local) || !local.TryGetProperty("size", out var size) || size.GetInt64() != disk.Length ||
            !local.TryGetProperty("modified", out var modified) || !DateTimeOffset.TryParse(modified.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ||
            (when.UtcDateTime - disk.LastWriteTimeUtc).Duration() > TimeSpan.FromSeconds(1) ||
            !known.TryGetProperty("availability", out var available) || available.ValueKind != JsonValueKind.Array) return [];
        return [.. available.EnumerateArray().Where(one => !(one.TryGetProperty("fromTemporary", out var half) && half.GetBoolean())).Select(one => one.GetProperty("id").GetString()).OfType<string>()];
    }

    // Null when there is no such thing.
    private JsonElement? Get(string what)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(page, what));
        request.Headers.Add("X-API-Key", key);
        using var response = Client.Send(request);
        if (!response.IsSuccessStatusCode) return null;
        using var body = response.Content.ReadAsStream();
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}
