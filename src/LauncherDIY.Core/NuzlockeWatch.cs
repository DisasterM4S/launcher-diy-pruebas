using PKHeX.Core;
using static LauncherDIY.Core.NuzlockeEncounterDecision;

namespace LauncherDIY.Core;

// «Nuzlocke asistido» where the game is only looked at (SS Link, Pokémon X and Y): the same journal as with Azahar, but it only tells.
// Nothing is locked, so a second catch in a place is told instead of refused.
internal sealed class NuzlockeWatch(string romPath, bool duplicates, AzaharStats stats, Action<string, string> tell)
{
    private sealed record Wild(int Location, string Label, PK6 Pokemon, NuzlockeEncounterDecision Decision);

    private readonly PokemonNuzlockeJournal journal = AzaharNuzlockeTracker.OpenJournal(romPath);
    private readonly Dictionary<uint, PK6> fallen = [];
    private Wild? wild;
    private bool team, begun, loaded;
    private int zone, map, told = -1;

    public bool NeedsBalls => !journal.CapturesEnabled;
    public bool NeedsOwned => duplicates && !team;
    public bool Fighting => begun;
    public bool NeedsLoaded => !loaded;

    public void SeeBag(byte[] pocket)
    {
        if (AzaharNuzlockeTracker.HasBalls(pocket)) journal.EnableCaptures();
    }

    public void SeeTeam(IEnumerable<PK6> members)
    {
        journal.RegisterOwned(members.Where(one => !one.IsEgg).Select(one => one.Species));
        team = true;
    }

    public void SeeLoaded(int saved)
    {
        stats.SeeLoaded(saved);
        loaded = true;
    }

    // Back to the title: that battle never happened, and a save is going to be loaded.
    public void Forget()
    {
        loaded = false;
        Rest();
    }

    private void Rest()
    {
        (begun, wild, map) = (false, null, 0);
        fallen.Clear();
    }

    public void Fight(int place, bool isWild, bool friend, uint player, IReadOnlyList<PK6> foes, IReadOnlyList<(PK6 Pokemon, int Health)> mine)
    {
        map = 0;
        if (!begun)
        {
            (begun, zone) = (true, place);
            var (location, label) = AzaharNuzlockeTracker.LocateKalos(place);
            // The hordes cannot be caught. A wild Pokémon already carries the player's number: another one's is not for the player.
            if (isWild && foes is [var one] && one.ID32 == player && place < AzaharKalosZoneNames.Count) Meet(location, label, one);
        }
        // Falling against a friend is not a loss, and in the Battle Maison everybody gets up again.
        if (friend || AzaharKalosZoneNames.Of(zone).Equals("Mansión Batalla", StringComparison.Ordinal)) return;
        foreach (var (pokemon, health) in mine)
            if (health == 0 && !pokemon.IsEgg && !(stats.Pokemon.TryGetValue(pokemon.PID, out var known) && known.Muerte is not null)) fallen[pokemon.PID] = pokemon;
    }

    private void Meet(int location, string label, PK6 one)
    {
        var decision = journal.CaptureDecision(location, one.Species, duplicates);
        wild = new(location, label, one, decision);
        // Before the first Poké Balls nothing counts yet.
        if (!journal.CapturesEnabled) return;
        var name = Name(one);
        if (one.IsShiny) tell($"{label}: ¡{name} shiny!", "Puedes capturarlo y no gasta la oportunidad de la zona.");
        else if (decision == Eligible) tell($"{label}: {name}", "Es tu primer encuentro aquí: la captura de esta zona.");
        else if (decision == DuplicateFamily) tell($"{label}: {name}, repetido", "Ya tienes uno de su familia: puedes dejarlo sin gastar la oportunidad.");
        // Once for each visit: in a place already spent, it would come out in every battle.
        else if (told != location) tell($"{label}: captura gastada", "Ya usaste tu oportunidad en esta zona. No captures aquí.");
        told = decision == Spent && !one.IsShiny ? location : -1;
    }

    // The map has to be there for a moment, so that the game has put everything in its place.
    public bool Settled() => ++map >= 3;

    // saved: the time that the save has. Null: the game itself takes the fallen ones out of the team.
    public void End(IReadOnlySet<(uint, uint)> owned, int? saved)
    {
        // One notice for everything: the next one would cover it.
        var news = new List<(string Title, string Words)>();
        if (fallen.Count > 0)
        {
            // With the permanent death the game may have put them in their box, and the statistics have them already.
            var place = AzaharNuzlockeTracker.LocateKalos(zone).Label;
            if (saved is { } time) stats.SeeFallen(fallen.Values, place, time);
            else stats.SeeDead(fallen.Values, place);
            var names = fallen.Values.Select(one => one.Nickname).ToArray();
            news.Add(names.Length == 1 ? ($"{names[0]} ha caído", "Según tus reglas, ya no puedes usarlo.") : ($"Han caído {names.Length}", $"{string.Join(", ", names)}. Según tus reglas, ya no puedes usarlos."));
        }
        if (wild is { } met)
        {
            bool caught = owned.Contains((met.Pokemon.EncryptionConstant, met.Pokemon.PID));
            var name = Name(met.Pokemon);
            if (caught) journal.EnableCaptures();
            if (met.Pokemon.IsShiny)
            {
                if (caught) journal.RegisterOwned([met.Pokemon.Species]);
            }
            else if (journal.CapturesEnabled)
            {
                var decision = journal.Record(met.Location, met.Label, met.Pokemon.Species, caught, duplicates);
                if (decision == Eligible) news.Add(($"{met.Label}: {(caught ? "capturado" : "sin captura")}", caught ? $"{name} es tu captura de esta zona." : $"No capturaste a {name}: la oportunidad de esta zona está gastada."));
                else if (decision == Spent && caught)
                {
                    journal.RegisterOwned([met.Pokemon.Species]);
                    news.Add(($"{name} no cuenta", $"Ya habías gastado la captura de {met.Label}: según tus reglas, no puedes usarlo."));
                }
            }
        }
        if (news.Count > 0) tell(string.Join(" · ", news.Select(one => one.Title)), string.Join("\n", news.Select(one => one.Words)));
        Rest();
    }

    private static string Name(PK6 pokemon) => SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish);
}
