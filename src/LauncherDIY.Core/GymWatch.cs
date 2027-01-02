using System.Numerics;

namespace LauncherDIY.Core;

// What the player sees and answers after a Gym Badge, over the paused game (GymWindow in the app).
public interface IGymScreen
{
    // Sends the key that pauses and resumes the emulator. False when there is no way to do it.
    bool PressPause();
    // Whether the player wants the wheel to turn.
    Task<bool> OfferAsync(AzaharGymRun.Offer offer, CancellationToken cancellation);
    // The wheel turns until it stops at what has already been done to the game.
    Task SpinAsync(AzaharGymRun.Spin spin, CancellationToken cancellation);
    // The place of the card the player keeps, or null to let them pass.
    Task<int?> DealAsync(AzaharGymRun.Hand hand, CancellationToken cancellation);
    // Who changes of ability and to which one, or null to go back to the cards.
    Task<AzaharGymRun.Talent?> AbilityAsync(AzaharGymRun.Talents talents, CancellationToken cancellation);
    // The key of the one the player chooses, or null to go back.
    Task<string?> AskAsync(AzaharGymRun.Question question, CancellationToken cancellation);
    Task<IReadOnlyList<AzaharGymRun.Choice>> RotateAsync(AzaharGymRun.Plan plan, CancellationToken cancellation);
    // Who has been sent back to the boxes, until the player has read it.
    Task SentBackAsync(IReadOnlyList<AzaharGymRun.Rest> gone, CancellationToken cancellation);
    // Something that has happened, until the player has read it.
    Task TellAsync(string title, string words, IReadOnlyList<int> species, CancellationToken cancellation) => Task.CompletedTask;
    // The same in a corner, without stopping anything.
    void Notice(string title, string words) { }
    // In front of the game before it stops: a program that is stopped does not give its place away.
    Task CoverAsync();
    // The player goes back to the game. Resume: what makes it go on, between letting the buttons go and giving it the place.
    Task CloseAsync(Action? resume = null);
}

// The player in the world: zone, place, trainer, badges and time of play in seconds.
internal record GymPlace(int Zone, float X, float Z, uint Trainer, byte Medals, int Played)
{
    public int Badges => BitOperations.PopCount(Medals);
}

// The running game, as the rules of the badges need it: Omega Ruby and Pokémon Y in Azahar, Platinum in melonDS.
internal abstract class GymGame(string romPath, IGymScreen screen)
{
    public string RomPath => romPath;
    protected IGymScreen Screen => screen;
    // The level caps by badges, only if the game itself enforces them ("Tope de nivel").
    public abstract int[]? Caps { get; }
    // Null when there is no game going on, or it cannot be read now.
    public abstract Task<GymPlace?> WhereAsync(CancellationToken cancellation);
    public abstract Task<IReadOnlyList<PKHeX.Core.PK6>?> TeamAsync(GymPlace now, CancellationToken cancellation);
    public abstract Task<bool> ChampionAsync(GymPlace now, CancellationToken cancellation);
    public abstract Task<AzaharGymSave?> ReadAsync(GymPlace now, CancellationToken cancellation);
    // Writes what is different, unless the game changed something meanwhile, and makes sure of it.
    public abstract Task<bool> WriteAsync(GymPlace now, AzaharGymSave before, AzaharGymSave after, CancellationToken cancellation);
    // What the cards have done to the level caps.
    public abstract Task SetCapsAsync(AzaharGymRun run, GymPlace now, CancellationToken cancellation);
    // False when there is no way to do it.
    public abstract Task<bool> PauseAsync(CancellationToken cancellation);
    // Takes the window away and, if the game was paused, makes it go on. False when it could not.
    public abstract Task<bool> ResumeAsync(bool paused);
    // What to do when it could not.
    public abstract string StillPaused { get; }
}

// "Equipo rotatorio", "Ruleta de medallas" and "Cartas de medalla" (AzaharGymRun) in the running game, whichever the emulator is.
internal sealed class GymWatch(GymGame game, AzaharGymRun run, IGymScreen screen, IProgress<string> status)
{
    private GymPlace? last;
    private int steps, check;

    // One look at the game. Only while the player walks: no menu, PC, battle or conversation is open then.
    public async Task LookAsync(CancellationToken cancellation)
    {
        var now = await game.WhereAsync(cancellation).ConfigureAwait(false);
        steps = now is not null && last is not null && Walked(last, now) ? steps + 1 : 0;
        last = now;
        if (now is null || steps < 2) return;
        run.Observe(now.Trainer, now.Badges, now.Played);
        // They are set again each time the game is opened or another save is loaded.
        if (check % 6 == 0) await game.SetCapsAsync(run, now, cancellation).ConfigureAwait(false);
        if (run.Pending(now.Badges) is null && (++check % 6 != 0 || !await RestingInTeam(now, cancellation).ConfigureAwait(false))) return;
        await HoldGame(cancellation).ConfigureAwait(false);
        (last, steps) = (null, 0);
    }

    internal static bool Walked(GymPlace before, GymPlace now) =>
        before.Zone == now.Zone && (before.X != now.X || before.Z != now.Z) && now.Trainer != 0 && before.Trainer == now.Trainer &&
        before.Medals == now.Medals && now.Played - before.Played is >= 0 and <= 5;

    // Somebody who has to rest is back in the team, and there is a way to send them away.
    private async Task<bool> RestingInTeam(GymPlace now, CancellationToken cancellation)
    {
        if (run.Resting(now.Badges).Count == 0 || await game.TeamAsync(now, cancellation).ConfigureAwait(false) is not { } team) return false;
        bool champion = now.Badges >= 8 && await game.ChampionAsync(now, cancellation).ConfigureAwait(false);
        return run.AnyResting(team, now.Badges, champion) &&
            await game.ReadAsync(now, cancellation).ConfigureAwait(false) is { } save &&
            (run.Prepare(0, now.Badges, champion, save) is not null || run.SendBack(now.Badges, champion, save).Count > 0);
    }

    private async Task HoldGame(CancellationToken cancellation)
    {
        bool paused = await game.PauseAsync(cancellation).ConfigureAwait(false);
        // It could not be paused: the window makes way, because the player has to be walking when something changes.
        async Task<bool> Steady()
        {
            if (paused) return true;
            await screen.CloseAsync().ConfigureAwait(false);
            return await WaitForSteps(cancellation).ConfigureAwait(false);
        }
        try
        {
            int? accepted = null;
            // The one chosen while the game went on, to look for it again.
            (int Number, GymPrize Good, GymPrize Bad, AzaharGymRun.Talent? Talent, IReadOnlyList<string> Answers)? kept = null;
            // A game that does not answer, or that changes while it is written, is tried again only a few times.
            for (int failures = 0; failures < 3;)
            {
                if (!await Steady().ConfigureAwait(false)) return;
                var now = await game.WhereAsync(cancellation).ConfigureAwait(false);
                var save = now is null ? null : await game.ReadAsync(now, cancellation).ConfigureAwait(false);
                if (now is null || save is null)
                {
                    failures++;
                    continue;
                }
                int? pending = run.Pending(now.Badges);
                var after = save.Copy();
                if (pending is int spinning && run.NeedsSpin(spinning))
                {
                    var slices = run.Slices(spinning, save);
                    if (accepted != spinning)
                    {
                        if (await screen.OfferAsync(new AzaharGymRun.Offer(spinning, slices, run.CanPass(spinning)), cancellation).ConfigureAwait(false))
                            accepted = spinning;
                        else
                        {
                            run.Pass(spinning, now.Played);
                            status.Report(run.Words($"Medalla {spinning} · Has pasado de la ruleta."));
                        }
                        // The game may have gone on: it is read again.
                        continue;
                    }
                    var chosen = run.Draw(spinning, slices);
                    var outcome = run.Apply(spinning, chosen.Prize, after, AzaharLevelCaps.LastLeader(game.RomPath, now.Medals));
                    // Noted first: if the file cannot be written, the prize would come again and again.
                    run.Spun(spinning, now.Played, chosen.Prize, outcome.Out);
                    if (!await game.WriteAsync(now, save, after, cancellation).ConfigureAwait(false))
                    {
                        run.Undo(spinning, chosen.Prize);
                        failures++;
                        continue;
                    }
                    if (outcome.Revived is { } back) run.Forgive(back);
                    status.Report(run.Words($"Medalla {spinning} · {outcome.Title}. {outcome.Detail}"));
                    var next = run.NeedsCard(spinning) ? AzaharGymRun.Next.Cards
                        : run.NeedsRotation(spinning) && run.Prepare(spinning, now.Badges, false, after) is not null ? AzaharGymRun.Next.Team
                        : run.Pending(now.Badges) is int other && run.NeedsSpin(other) ? AzaharGymRun.Next.Medal : AzaharGymRun.Next.Game;
                    await screen.SpinAsync(new AzaharGymRun.Spin(spinning, slices, chosen, outcome, next), cancellation).ConfigureAwait(false);
                    continue;
                }
                if (pending is int dealing && run.NeedsCard(dealing))
                {
                    int level = AzaharLevelCaps.LastLeader(game.RomPath, now.Medals);
                    var cards = run.Deal(dealing, save, level, game.Caps);
                    var card = kept is { } wanted && wanted.Number == dealing ? cards.FirstOrDefault(one => one.Good == wanted.Good && one.Bad == wanted.Bad) : null;
                    if (card is not null && kept?.Talent is { } talent) card = AzaharGymRun.Teach(card, talent);
                    if (card is not null) card = run.Walk(dealing, level, card, kept!.Value.Answers).Done;
                    if (card is null)
                    {
                        int? chosen = cards.Count == 0 ? null : await screen.DealAsync(run.HandOf(dealing, cards), cancellation).ConfigureAwait(false);
                        if (chosen is int which && which >= 0 && which < cards.Count)
                        {
                            AzaharGymRun.Talent? taught = null;
                            // Nothing is done yet: they can look at the abilities and go back to the cards.
                            if (AzaharGymRun.Asks(cards[which].Good) &&
                                (taught = await screen.AbilityAsync(new AzaharGymRun.Talents(dealing, AzaharGymRun.Abilities(cards[which].After, cards[which].Good), cards[which].Good), cancellation).ConfigureAwait(false)) is null) continue;
                            if (await Choose(dealing, level, taught is null ? cards[which] : AzaharGymRun.Teach(cards[which], taught) ?? cards[which], cancellation).ConfigureAwait(false) is not { } answers) continue;
                            kept = (dealing, cards[which].Good, cards[which].Bad, taught, answers);
                        }
                        else
                        {
                            run.Dealt(dealing, now.Played, null);
                            status.Report(run.Words($"Medalla {dealing} · {(cards.Count == 0 ? "No hay cartas que darte esta vez." : "Has dejado pasar las cartas.")}"));
                        }
                        // The game may have gone on: it is read again.
                        continue;
                    }
                    run.Dealt(dealing, now.Played, card);
                    if (!await game.WriteAsync(now, save, card.After, cancellation).ConfigureAwait(false))
                    {
                        run.Undeal(dealing, card);
                        failures++;
                        continue;
                    }
                    if (card.Gain.Revived is { } alive) run.Forgive(alive);
                    if (card.Gain.Other?.Revived is { } too) run.Forgive(too);
                    await game.SetCapsAsync(run, now, cancellation).ConfigureAwait(false);
                    status.Report(run.Words($"Medalla {dealing} · {card.Gain.Title}. {(card.Bad == GymPrize.Spared ? "Sin nada a cambio." : $"A cambio: {string.Join(" y, además: ", card.Prices.Select(price => price.Loss.Title))}.")}"));
                    continue;
                }

                bool champion = now.Badges >= 8 && await game.ChampionAsync(now, cancellation).ConfigureAwait(false);
                if (run.Prepare(pending ?? 0, now.Badges, champion, save) is not { } plan)
                {
                    if (pending is not int alone)
                    {
                        if (run.SendBack(now.Badges, champion, after) is not { Count: > 0 } gone) return;
                        if (!await game.WriteAsync(now, save, after, cancellation).ConfigureAwait(false))
                        {
                            failures++;
                            continue;
                        }
                        status.Report($"{string.Join(" y ", gone.Select(one => one.Name))} no puede{(gone.Count > 1 ? "n" : "")} luchar todavía: vuelve{(gone.Count > 1 ? "n" : "")} a las cajas.");
                        // What is said in the app stays behind the game.
                        await screen.SentBackAsync(gone, cancellation).ConfigureAwait(false);
                        continue;
                    }
                    run.Rotated(alone, now.Played, []);
                    status.Report(run.Words($"Medalla {alone} · No tienes a nadie en las cajas para el equipo rotatorio: sigues con los mismos."));
                    continue;
                }
                var choices = await screen.RotateAsync(plan, cancellation).ConfigureAwait(false);
                if (!AzaharGymRun.Valid(plan, choices)) return;
                if (!await Steady().ConfigureAwait(false)) return;
                // The game may have gone on: walking alone makes them friendlier. The same ones, as they are now.
                now = await game.WhereAsync(cancellation).ConfigureAwait(false);
                save = now is null ? null : await game.ReadAsync(now, cancellation).ConfigureAwait(false);
                if (now is null || save is null || run.Prepare(pending ?? 0, now.Badges, champion, save) is not { } latest ||
                    AzaharGymRun.Again(plan, choices, latest) is not { } current)
                {
                    failures++;
                    continue;
                }
                after = save.Copy();
                var leaving = AzaharGymRun.Rotate(latest, current, after);
                if (pending is int number) run.Rotated(number, now.Played, leaving);
                if (!await game.WriteAsync(now, save, after, cancellation).ConfigureAwait(false))
                {
                    if (pending is int undone) run.Unrotate(undone);
                    failures++;
                    continue;
                }
                status.Report((pending is null ? "Descanso obligatorio" : "Equipo rotatorio") + " · Entran " + string.Join(" y ", choices.Select(choice => plan.Entering[choice.Enters].Name)) + ".");
            }
            status.Report("No se pudo cambiar la partida después de la medalla. Se volverá a intentar mientras juegas.");
        }
        finally
        {
            // Also when the app is closing: the game must not stay paused.
            if (!await game.ResumeAsync(paused).ConfigureAwait(false) && !cancellation.IsCancellationRequested)
                status.Report(game.StillPaused);
        }
    }

    // One question after another. Going back undoes the last answer; from the first one, null: to the cards.
    private async Task<IReadOnlyList<string>?> Choose(int number, int level, AzaharGymRun.Bargain card, CancellationToken cancellation)
    {
        var answers = new List<string>();
        while (run.Walk(number, level, card, answers).Ask is { } question)
        {
            if (await screen.AskAsync(question, cancellation).ConfigureAwait(false) is { } key) answers.Add(key);
            else if (answers.Count == 0) return null;
            else answers.RemoveAt(answers.Count - 1);
        }
        return answers;
    }

    // Without a pause, only while the player walks.
    private async Task<bool> WaitForSteps(CancellationToken cancellation)
    {
        GymPlace? last = null;
        for (int tries = 0; tries < 2000; tries++)
        {
            var now = await game.WhereAsync(cancellation).ConfigureAwait(false);
            if (now is not null && last is not null && Walked(last, now)) return true;
            last = now;
            await Task.Delay(150, cancellation).ConfigureAwait(false);
        }
        return false;
    }
}
