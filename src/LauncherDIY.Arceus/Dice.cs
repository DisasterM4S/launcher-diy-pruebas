using System.Text;

namespace LauncherDIY.Arceus;

// The same seed always gives the same numbers, on any PC and any version of .NET. Each part of the game has its own, by its name, so
// turning one option on does not change what the others give.
internal sealed class Dice
{
    private ulong state;

    public Dice(long seed, string part)
    {
        state = unchecked((ulong)seed);
        foreach (var letter in Encoding.UTF8.GetBytes(part)) state = (state ^ letter) * 0x100000001B3;
        Next();
    }

    private ulong Next()
    {
        ulong value = state += 0x9E3779B97F4A7C15;
        value = (value ^ value >> 30) * 0xBF58476D1CE4E5B9;
        value = (value ^ value >> 27) * 0x94D049BB133111EB;
        return value ^ value >> 31;
    }

    // From 0 to one less than the limit.
    public int Below(int limit) => (int)(Next() % (ulong)limit);
    public int Between(int low, int high) => low + Below(high - low + 1);
    public bool Chance(int percent) => Below(100) < percent;
    public T Pick<T>(IReadOnlyList<T> list) => list[Below(list.Count)];

    public List<T> Shuffle<T>(IEnumerable<T> items)
    {
        var list = items.ToList();
        for (int index = list.Count - 1; index > 0; index--)
        {
            int other = Below(index + 1);
            (list[index], list[other]) = (list[other], list[index]);
        }
        return list;
    }
}
