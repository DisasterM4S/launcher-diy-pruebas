using PKHeX.Core;

namespace LauncherDIY.Core;

// The team as it was when the last battle began, for Showdown: neither who fell nor what was spent against the leader is missing.
// While somebody fights, the save goes on having the team that went in; what the battle did to it is written when it ends, before the badge.
internal sealed class BattleStartTeam
{
    // What follows a battle (who evolves, who goes to the box of the dead) is still part of it for this many looks.
    private const int Aftermath = 12;
    private byte[][]? seen, now, start;
    private int since = Aftermath;

    public void Forget() => (seen, now, start, since) = (null, null, null, Aftermath);

    // One look at the team of the save. It may be in the middle of a change: it counts when it is seen twice in a row.
    public void Look(byte[][] team)
    {
        if (since < Aftermath) since++;
        if (seen is null || !Same(seen, team))
        {
            seen = team;
            return;
        }
        if (now is not null && Same(now, team)) return;
        if (now is not null && Fought(now, team))
        {
            start = now;
            since = 0;
        }
        now = team;
    }

    // The team that began the last battle, or the present one if no battle has been seen.
    public byte[][] Take(byte[][] present)
    {
        Look(present);
        Look(present);
        return start ?? present;
    }

    private bool Fought(byte[][] before, byte[][] after)
    {
        var later = after.Select(record => new PK6(record.ToArray())).ToList();
        bool gone = false;
        foreach (var one in before.Select(record => new PK6(record.ToArray())))
        {
            if (later.Find(other => other.PID == one.PID && other.EncryptionConstant == one.EncryptionConstant) is not { } same) gone = true;
            else if (same.EXP > one.EXP || same.Stat_HPCurrent < one.Stat_HPCurrent || Spent(one, same)) return true;
        }
        // Whoever dies may leave at once, and be the only one who fought.
        return gone && since >= Aftermath;
    }

    private static bool Spent(PK6 before, PK6 after) =>
        before.Move1 == after.Move1 && after.Move1_PP < before.Move1_PP || before.Move2 == after.Move2 && after.Move2_PP < before.Move2_PP ||
        before.Move3 == after.Move3 && after.Move3_PP < before.Move3_PP || before.Move4 == after.Move4 && after.Move4_PP < before.Move4_PP;

    private static bool Same(byte[][] one, byte[][] other) =>
        one.Length == other.Length && one.Zip(other).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second));
}
