namespace LauncherDIY.Core;

// What changed in a run between opening the game and closing it.
public sealed record PlaySummary(double Seconds, int NewBadges, int Badges, int BadgeSlots, IReadOnlyList<PlaySummary.Growth> Grown, IReadOnlyList<AzaharRun.Member> Joined, IReadOnlyList<AzaharRun.Member> Fallen, bool Saved)
{
    public sealed record Growth(AzaharRun.Member Pokemon, int From);

    // Without a Pokémon run, only the time. Before is null when there was no save yet.
    public static PlaySummary Of(double seconds, AzaharRun? before, AzaharRun? after)
    {
        if (after is null || after.IsEmpty) return new(seconds, 0, 0, 0, [], [], [], false);
        // Another trainer or an older save put back: there is nothing to compare with.
        var known = before is { IsEmpty: false } && before.Badges <= after.Badges ? before : null;
        var saved = after.SavedAt is not null && after.SavedAt != before?.SavedAt;
        if (known is null) return new(seconds, 0, after.Badges, after.BadgeSlots, [], [], [], saved);
        var team = known.Team.Where(member => member.Key.Length > 0).GroupBy(member => member.Key).ToDictionary(same => same.Key, same => same.First());
        var now = after.Team.Where(member => !member.Egg && member.Key.Length > 0).ToList();
        var dead = known.Deaths.Select(Mark).ToList();
        return new(seconds, after.Badges - known.Badges, after.Badges, after.BadgeSlots,
            now.Where(member => team.TryGetValue(member.Key, out var old) && !old.Egg && old.Level < member.Level).Select(member => new Growth(member, team[member.Key].Level)).ToList(),
            now.Where(member => !team.TryGetValue(member.Key, out var old) || old.Egg).ToList(),
            // Two may share everything that is known of them: each one before takes away one of now.
            after.Deaths.Where(death => !dead.Remove(Mark(death))).Select(death => death.Pokemon).ToList(), saved);
    }

    private static string Mark(AzaharRun.Death death) => death.Pokemon.Key.Length > 0 ? death.Pokemon.Key : $"{death.Pokemon.Species} {death.Pokemon.Name}";
}
