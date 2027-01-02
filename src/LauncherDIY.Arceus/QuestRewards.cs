using System.Buffers.Binary;
using System.Text;

namespace LauncherDIY.Arceus;

// The lists of quests have more in them than what is known: only the texts of the rewards are changed, and the rest of the file is left as it is.
internal static class QuestRewards
{
    private const int Rewards = 6;

    public static byte[] Change(byte[] original, ulong command, Func<IReadOnlyList<object>, string[]?> instead)
    {
        var data = new List<byte>(original);
        int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(original.AsSpan(at));
        int Jump(int at) => at + Int(at);
        int Field(int table, int index)
        {
            int layout = table - Int(table);
            int offset = 4 + index * 2 < BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(layout)) ? BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(layout + 4 + index * 2)) : 0;
            return offset == 0 ? -1 : table + offset;
        }
        IEnumerable<int> Items(int field)
        {
            if (field < 0) yield break;
            int list = Jump(field);
            for (int item = 0; item < Int(list); item++) yield return list + 4 + item * 4;
        }

        foreach (var quest in Items(Field(Int(0), 0)).Select(Jump))
            foreach (var reward in Items(Field(quest, Rewards)).Select(Jump))
            {
                if (Field(reward, 0) is var id && (id < 0 || BinaryPrimitives.ReadUInt64LittleEndian(original.AsSpan(id)) != command)) continue;
                var places = Items(Field(reward, 1)).ToList();
                var arguments = places.ConvertAll<object>(place => Encoding.UTF8.GetString(original, Jump(place) + 4, Int(Jump(place))));
                if (instead(arguments) is not { } other) continue;
                foreach (var (place, text) in places.Zip(other))
                {
                    while (data.Count % 4 != 0) data.Add(0);
                    var target = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(target, data.Count - place);
                    for (int part = 0; part < 4; part++) data[place + part] = target[part];
                    BinaryPrimitives.WriteInt32LittleEndian(target, text.Length);
                    data.AddRange([.. target, .. Encoding.ASCII.GetBytes(text), 0]);
                }
            }
        while (data.Count % 4 != 0) data.Add(0);
        return [.. data];
    }
}
