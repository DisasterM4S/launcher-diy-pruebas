using System.Text;
using System.Text.Json;
using PKHeX.Core;

namespace LauncherDIY.Core;

public static class PokemonShowdownExport
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal const int PartyRecordSize = 260;

    public static string WriteCheckpoint(string directory, string checkpoint, IReadOnlyList<byte[]> records, bool boundless = false, bool hisui = false)
    {
        if (records.Count is < 1 or > 6)
            throw new InvalidDataException("El equipo debe tener entre uno y seis Pokémon.");

        var target = Path.Combine(directory, checkpoint);
        if (Directory.Exists(target))
            return target;

        var team = records.Select(record => ReadPokemon(record, boundless, hisui)).ToArray();
        var sets = team.Where(pokemon => !pokemon.IsEgg).Select(pokemon => boundless ? BoundlessText(pokemon) : hisui ? HisuiText(pokemon) : ShowdownText(pokemon));
        var details = new
        {
            hito = checkpoint,
            fechaUtc = DateTimeOffset.UtcNow,
            equipo = team.Select((pokemon, index) => new
            {
                especie = pokemon.Species,
                forma = pokemon.Form,
                mote = pokemon.Nickname,
                nivel = pokemon.Stat_Level,
                objeto = pokemon.HeldItem,
                habilidad = boundless ? BoundlessNumbers.AbilityOf(pokemon) : pokemon.Ability,
                naturaleza = pokemon.Nature.ToString(),
                amistad = pokemon.CurrentFriendship,
                sexo = pokemon.Gender,
                variocolor = pokemon.IsShiny,
                huevo = pokemon.IsEgg,
                iv = new[] { pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE },
                ev = new[] { pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE },
                psActuales = pokemon.Stat_HPCurrent,
                estadisticas = new
                {
                    ps = pokemon.Stat_HPMax,
                    ataque = pokemon.Stat_ATK,
                    defensa = pokemon.Stat_DEF,
                    ataqueEspecial = pokemon.Stat_SPA,
                    defensaEspecial = pokemon.Stat_SPD,
                    velocidad = pokemon.Stat_SPE,
                },
                movimientos = new[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 },
                pp = new[] { pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP },
                pk6 = records[index],
            }),
        };

        Directory.CreateDirectory(directory);
        var pending = Path.Combine(directory, $".pendiente-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pending);
        try
        {
            File.WriteAllText(Path.Combine(pending, "showdown.txt"), string.Join("\n\n", sets) + "\n");
            File.WriteAllText(Path.Combine(pending, "equipo.json"), JsonSerializer.Serialize(details, Json), Encoding.UTF8);
            try
            {
                Directory.Move(pending, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // Another watcher already stored this milestone.
            }
        }
        finally
        {
            if (Directory.Exists(pending))
            {
                File.Delete(Path.Combine(pending, "showdown.txt"));
                File.Delete(Path.Combine(pending, "equipo.json"));
                Directory.Delete(pending);
            }
        }
        return target;
    }

    internal static PK6 ReadPokemon(byte[] record) => ReadPokemon(record, false);

    private static PK6 ReadPokemon(byte[] record, bool boundless, bool hisui = false)
    {
        if (record.Length != PartyRecordSize)
            throw new InvalidDataException("El registro de equipo PK6 está incompleto.");
        var pokemon = new PK6(record.ToArray());
        if (!pokemon.ChecksumValid || pokemon.Species == 0 || pokemon.Species > (boundless ? BoundlessNumbers.LastSpecies : hisui ? 905 : 721) ||
            pokemon.Stat_Level is 0 or > 100)
            throw new InvalidDataException("El registro del Pokémon aún no está listo.");
        return pokemon;
    }

    private static string ShowdownText(PK6 pokemon)
    {
        if (pokemon.CurrentLevel != pokemon.Stat_Level)
        {
            // ShowdownSet uses the level derived from experience. Export the active party level instead.
            pokemon = pokemon.Clone();
            pokemon.CurrentLevel = pokemon.Stat_Level;
        }
        return new ShowdownSet(pokemon).Text;
    }

    // PKHeX does not know the species, the abilities and the items that Boundless brings from later games.
    private static string BoundlessText(PK6 pokemon) => Text(pokemon, BoundlessNumbers.AbilityName(BoundlessNumbers.AbilityOf(pokemon), "en"));

    // There are no abilities there, and its effort levels give more than the 510 points that Showdown takes.
    private static string HisuiText(PK6 pokemon)
    {
        int total = pokemon.EV_HP + pokemon.EV_ATK + pokemon.EV_DEF + pokemon.EV_SPA + pokemon.EV_SPD + pokemon.EV_SPE;
        pokemon = pokemon.Clone();
        int Fit(int points) => (total > 508 ? points * 508 / total : points) / 4 * 4;
        (pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE) =
            (Fit(pokemon.EV_HP), Fit(pokemon.EV_ATK), Fit(pokemon.EV_DEF), Fit(pokemon.EV_SPA), Fit(pokemon.EV_SPD), Fit(pokemon.EV_SPE));
        return Text(pokemon, null);
    }

    private static string Text(PK6 pokemon, string? ability)
    {
        var strings = GameInfo.GetStrings("en");
        var species = strings.Species[pokemon.Species];
        if (FormName(pokemon, strings) is { Length: > 0 } form) species += "-" + form.Replace(' ', '-');
        var text = new StringBuilder(pokemon.IsNicknamed ? $"{pokemon.Nickname} ({species})" : species);
        if (pokemon.Gender < 2) text.Append(pokemon.Gender == 0 ? " (M)" : " (F)");
        if (pokemon.HeldItem > 0) text.Append(" @ ").Append(BoundlessNumbers.ItemName(pokemon.HeldItem, "en"));
        if (ability is not null) text.Append("\nAbility: ").Append(ability);
        text.Append("\nLevel: ").Append(pokemon.Stat_Level);
        if (pokemon.IsShiny) text.Append("\nShiny: Yes");
        text.Append("\nFriendship: ").Append(pokemon.CurrentFriendship);
        string[] stats = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];
        void Spread(string name, int usual, params int[] values)
        {
            var told = values.Zip(stats).Where(one => one.First != usual).Select(one => $"{one.First} {one.Second}").ToList();
            if (told.Count > 0) text.Append($"\n{name}: ").AppendJoin(" / ", told);
        }
        Spread("EVs", 0, pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE);
        text.Append($"\n{strings.Natures[(int)pokemon.Nature]} Nature");
        Spread("IVs", 31, pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE);
        foreach (int move in new[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 })
            if (move > 0) text.Append("\n- ").Append(strings.Move[move]).Append(move == (int)Move.HiddenPower ? $" [{strings.Types[pokemon.HPType + 1]}]" : "");
        return text.ToString();
    }

    // The newest game that knows that form has its name.
    private static string FormName(PK6 pokemon, GameStrings strings)
    {
        if (pokemon.Form == 0) return "";
        foreach (var context in new[] { EntityContext.Gen9, EntityContext.Gen8a, EntityContext.Gen8, EntityContext.Gen7, EntityContext.Gen6 })
            if (ShowdownParsing.GetStringFromForm(pokemon.Form, strings, pokemon.Species, context) is { Length: > 0 } name)
                return ShowdownParsing.GetShowdownFormName(pokemon.Species, name);
        return "";
    }
}
