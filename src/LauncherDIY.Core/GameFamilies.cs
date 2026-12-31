namespace LauncherDIY.Core;

// Links within a console. Older entries can be linked when the file names identify their source.
public static class GameFamilies
{
    public sealed record Member(GameEntry Entry, string? Pokemon, bool Variant, PokemonHack Hack, string? PatchSource);

    public static IReadOnlyDictionary<Guid, Guid> Parents(IReadOnlyList<Member> members)
    {
        var byId = members.ToDictionary(member => member.Entry.Id);
        var byName = members.ToLookup(member => Path.GetFileName(member.Entry.FilePath), StringComparer.OrdinalIgnoreCase);
        var byStem = members.ToLookup(member => Path.GetFileNameWithoutExtension(member.Entry.FilePath), StringComparer.OrdinalIgnoreCase);
        var direct = new Dictionary<Guid, Guid>();
        foreach (var member in members)
        {
            Member? parent = null;
            bool Other(Member candidate) => candidate.Entry.Id != member.Entry.Id && candidate.Entry.PlatformId == member.Entry.PlatformId;
            if (member.Entry.SourceGameId is { } source && byId.TryGetValue(source, out var saved) && Other(saved))
                parent = saved;
            else if (!string.IsNullOrEmpty(member.PatchSource))
                parent = UniqueSource(member, byName[member.PatchSource].Where(Other));
            else if (member.Variant)
            {
                bool Compatible(Member candidate) => Other(candidate) && !candidate.Variant && (member.Pokemon is not null || member.Hack != PokemonHack.None) &&
                    candidate.Pokemon == member.Pokemon && candidate.Hack == member.Hack;
                if (PokemonVariantFiles.SourceStem(member.Entry.FilePath) is { } stem)
                    parent = UniqueSource(member, byStem[stem].Where(Compatible));
                // A renamed variant without a saved origin (before 0.3.71, or added by hand) goes with the only original it can come from.
                if (parent is null)
                    parent = UniqueSource(member, members.Where(Compatible));
            }

            if (parent is not null) direct[member.Entry.Id] = parent.Entry.Id;
        }

        // A malformed library or patch note must not make a whole group disappear.
        return direct.Where(link => HasRoot(link.Key, direct)).ToDictionary();
    }

    private static Member? UniqueSource(Member child, IEnumerable<Member> candidates)
    {
        var matches = candidates.ToArray();
        if (matches.Length <= 1) return matches.FirstOrDefault();
        var folder = Path.GetDirectoryName(child.Entry.FilePath);
        var nearby = matches.Where(candidate => StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(candidate.Entry.FilePath), folder)).ToArray();
        return nearby.Length == 1 ? nearby[0] : null;
    }

    private static bool HasRoot(Guid member, Dictionary<Guid, Guid> direct)
    {
        var seen = new HashSet<Guid>();
        while (direct.TryGetValue(member, out var parent))
        {
            if (!seen.Add(member)) return false;
            member = parent;
        }
        return true;
    }
}
