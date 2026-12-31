using System.Text.Json;

namespace LauncherDIY.Core;

// Sets of options of the randomizer that the player keeps with a name. They serve for any game: those it does not have are left out.
public sealed class RandomizerTemplates
{
    // Opciones: by name, so a template outlives changes in the order of the options.
    public sealed record Template(string Nombre, IReadOnlyList<string> Opciones);

    public const string FileName = "Plantillas del randomizador.json";
    public const int LongestName = 40;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly string path;
    private List<Template> all = [];

    public RandomizerTemplates(string dataRoot)
    {
        path = Path.Combine(dataRoot, FileName);
        try
        {
            if (File.Exists(path))
                all = (JsonSerializer.Deserialize<List<Template?>>(File.ReadAllText(path)) ?? []).OfType<Template>().Where(one => !string.IsNullOrWhiteSpace(one.Nombre) && one.Opciones is not null).ToList();
        }
        catch (JsonException)
        {
            // It is kept aside instead of being written over.
            File.Move(path, path + $".dañado-{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Unreadable = true; }
    }

    // It exists but could not be read: saving would lose what it has.
    public bool Unreadable { get; }

    public IReadOnlyList<Template> All => all;

    public Template? Find(string name) => all.FirstOrDefault(one => Same(one.Nombre, name));

    // One with the same name is replaced.
    public void Save(string name, IEnumerable<PokemonOption> options)
    {
        name = name.Trim();
        if (name.Length is 0 or > LongestName) throw new ArgumentException("Nombre no válido.", nameof(name));
        var next = all.Where(one => !Same(one.Nombre, name)).Append(new Template(name, options.Order().Select(option => option.ToString()).ToList()))
            .OrderBy(one => one.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        Write(next);
    }

    public void Delete(string name) => Write(all.Where(one => !Same(one.Nombre, name)).ToList());

    public static IReadOnlyList<PokemonOption> OptionsOf(Template template) =>
        PokemonRandomizerOptions.Current(template.Opciones.Select(name => Enum.TryParse<PokemonOption>(name, out var option) && Enum.IsDefined(option) ? option : (PokemonOption?)null).OfType<PokemonOption>()).ToList();

    private void Write(List<Template> next)
    {
        if (Unreadable) throw new IOException("No se pudieron leer las plantillas que ya tenías.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(next, Json));
        File.Move(temporary, path, overwrite: true);
        all = next;
    }

    private static bool Same(string one, string other) => one.Trim().Equals(other.Trim(), StringComparison.CurrentCultureIgnoreCase);
}
