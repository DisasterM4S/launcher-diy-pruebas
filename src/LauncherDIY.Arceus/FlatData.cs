using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Arceus;

// The tables of the game (FlatBuffers), read with the descriptions of Schemas, which come from pkNX. A field that is not in the
// file has its default value (0, "", empty), and is not written either, so what is not changed stays as it was.
public sealed class FlatTable(string type)
{
    internal string Type { get; } = type;
    internal object?[] Values { get; } = new object?[FlatSchema.Fields(type).Count];

    private int At(string field) => FlatSchema.IndexOf(Type, field);

    public long this[string field]
    {
        get => Values[At(field)] switch { null => 0, float real => (long)real, var number => Convert.ToInt64(number is ulong big ? unchecked((long)big) : number) };
        set
        {
            int at = At(field);
            Values[at] = FlatSchema.Fields(Type)[at].Scalar switch
            {
                "bool" => value != 0, "ubyte" => checked((byte)value), "byte" => checked((sbyte)value), "ushort" => checked((ushort)value), "short" => checked((short)value),
                "uint" => checked((uint)value), "int" => checked((int)value), "ulong" => unchecked((ulong)value), "float" => (float)value,
                var other => throw new InvalidOperationException($"{Type}.{field} es {other}."),
            };
        }
    }

    public int Int(string field) => checked((int)this[field]);
    public ulong Id(string field) => unchecked((ulong)this[field]);
    public float Real(string field) => Values[At(field)] is { } value ? Convert.ToSingle(value) : 0;
    public void SetReal(string field, float value) => Values[At(field)] = value;
    public string Text(string field) => Values[At(field)] as string ?? "";
    public void SetText(string field, string value) => Values[At(field)] = value;
    public FlatTable Table(string field) => (FlatTable)Values[At(field)]!;
    public List<FlatTable> List(string field) => Values[At(field)] as List<FlatTable> ?? [];
    public List<object> Scalars(string field) => Values[At(field)] as List<object> ?? [];
    public void SetList(string field, List<FlatTable> list) => Values[At(field)] = list;
    public void SetScalars(string field, List<object> list) => Values[At(field)] = list;

    public IEnumerable<string> Names() => FlatSchema.Fields(Type).Select(field => field.Name);
    public IReadOnlyList<object?> Raw() => Values;

    public FlatTable Copy()
    {
        var copy = new FlatTable(Type);
        for (int index = 0; index < Values.Length; index++)
            copy.Values[index] = Values[index] switch
            {
                FlatTable table => table.Copy(), List<FlatTable> list => list.ConvertAll(table => table.Copy()), List<object> list => new List<object>(list), var value => value,
            };
        return copy;
    }

    public static FlatTable Read(byte[] data, string root) => FlatSchema.Read(data, BinaryPrimitives.ReadInt32LittleEndian(data), root);

    public byte[] Write() => new FlatWriter().Write(this);
}

internal sealed record FlatField(string Name, string Scalar, string? Table, bool IsList, int StructSize);

internal static partial class FlatSchema
{
    private static readonly Dictionary<string, int> Sizes = new()
    {
        ["bool"] = 1, ["ubyte"] = 1, ["byte"] = 1, ["ushort"] = 2, ["short"] = 2, ["uint"] = 4, ["int"] = 4, ["float"] = 4, ["ulong"] = 8,
    };
    private static readonly Dictionary<string, IReadOnlyList<FlatField>> Tables = Load();
    private static readonly Dictionary<(string, string), int> Indexes = Tables.SelectMany(table => table.Value.Select((field, index) => ((table.Key, field.Name), index))).ToDictionary();

    public static IReadOnlyList<FlatField> Fields(string type) => Tables[type];
    public static int IndexOf(string type, string field) => Indexes.TryGetValue((type, field), out int index) ? index : throw new KeyNotFoundException($"{type}.{field}");
    public static int SizeOf(FlatField field) => field.StructSize > 0 ? field.StructSize : field.IsList || field.Table is not null || field.Scalar == "string" ? 4 : Sizes[field.Scalar];

    private static Dictionary<string, IReadOnlyList<FlatField>> Load()
    {
        var assembly = typeof(FlatSchema).Assembly;
        var text = new StringBuilder();
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".fbs")).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            text.AppendLine(reader.ReadToEnd());
        }
        var all = Comment().Replace(text.ToString(), "");
        var enums = Enum().Matches(all).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value);
        var structs = Struct().Matches(all).ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value.Count(letter => letter == ';') * 4);
        return Table().Matches(all).ToDictionary(match => match.Groups[1].Value, match => (IReadOnlyList<FlatField>)Field().Matches(match.Groups[2].Value).Select(field =>
        {
            var type = field.Groups[2].Value.Trim();
            bool list = type.StartsWith('[');
            type = type.Trim('[', ']');
            type = enums.GetValueOrDefault(type, type);
            return structs.TryGetValue(type, out int size) ? new FlatField(field.Groups[1].Value, type, null, list, size)
                : Sizes.ContainsKey(type) || type == "string" ? new(field.Groups[1].Value, type, null, list, 0) : new FlatField(field.Groups[1].Value, type, type, list, 0);
        }).ToList());
    }

    private static object Scalar(ReadOnlySpan<byte> data, string type) => type switch
    {
        "bool" => data[0] != 0, "ubyte" => data[0], "byte" => (sbyte)data[0], "ushort" => BinaryPrimitives.ReadUInt16LittleEndian(data), "short" => BinaryPrimitives.ReadInt16LittleEndian(data),
        "uint" => BinaryPrimitives.ReadUInt32LittleEndian(data), "int" => BinaryPrimitives.ReadInt32LittleEndian(data), "float" => BinaryPrimitives.ReadSingleLittleEndian(data),
        "ulong" => BinaryPrimitives.ReadUInt64LittleEndian(data), _ => throw new InvalidDataException(type),
    };

    private static string Text(byte[] data, int at) => Encoding.UTF8.GetString(data, at + 4, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)));

    public static FlatTable Read(byte[] data, int at, string type)
    {
        var table = new FlatTable(type);
        int layout = at - BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)), count = (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(layout)) - 4) / 2;
        var fields = Fields(type);
        for (int index = 0; index < count; index++)
        {
            int offset = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(layout + 4 + index * 2));
            if (offset == 0) continue;
            if (index >= fields.Count) throw new InvalidDataException($"{type} tiene más campos de los conocidos.");
            var field = fields[index];
            int place = at + offset, target = field.IsList || field.Table is not null || field.Scalar == "string" ? place + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(place)) : 0;
            if (!field.IsList)
                table.Values[index] = field.StructSize > 0 ? data.AsSpan(place, field.StructSize).ToArray() : field.Table is { } inner ? Read(data, target, inner)
                    : field.Scalar == "string" ? Text(data, target) : Scalar(data.AsSpan(place), field.Scalar);
            else
            {
                int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(target)), first = target + 4;
                int Jump(int item) => first + item * 4 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(first + item * 4));
                if (field.Table is { } inner) table.Values[index] = Enumerable.Range(0, length).Select(item => Read(data, Jump(item), inner)).ToList();
                else table.Values[index] = Enumerable.Range(0, length).Select(item => field.StructSize > 0 ? data.AsSpan(first + item * field.StructSize, field.StructSize).ToArray()
                    : field.Scalar == "string" ? Text(data, Jump(item)) : Scalar(data.AsSpan(first + item * Sizes[field.Scalar]), field.Scalar)).ToList<object>();
            }
        }
        return table;
    }

    [GeneratedRegex("//[^\n]*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"enum\s+(\w+)\s*:\s*(\w+)")]
    private static partial Regex Enum();

    [GeneratedRegex(@"struct\s+(\w+)[^{]*\{([^}]*)\}")]
    private static partial Regex Struct();

    [GeneratedRegex(@"table\s+(\w+)[^{]*\{([^}]*)\}")]
    private static partial Regex Table();

    [GeneratedRegex(@"(\w+)\s*:\s*([\[\]\w]+)[^;]*;")]
    private static partial Regex Field();
}

// From the front to the back: each table, and then what hangs from it. Two equal texts are written twice, as the game only looks forward.
internal sealed class FlatWriter
{
    private byte[] data = new byte[1 << 16];
    private int length;
    private readonly Dictionary<string, int> layouts = [];

    public byte[] Write(FlatTable root)
    {
        length = 4;
        int at = Table(root);
        BinaryPrimitives.WriteInt32LittleEndian(data, at);
        Align(4);
        return data[..length];
    }

    private void Align(int size) => Grow((size - length % size) % size);

    private int Grow(int size)
    {
        int at = length;
        length += size;
        if (length > data.Length) Array.Resize(ref data, Math.Max(length, data.Length * 2));
        return at;
    }

    private int Table(FlatTable table)
    {
        var fields = FlatSchema.Fields(table.Type);
        int count = fields.Count;
        while (count > 0 && table.Values[count - 1] is null) count--;
        // The biggest first, so each one is aligned with no gaps.
        var offsets = new ushort[count];
        int size = 4, biggest = 4;
        foreach (int index in Enumerable.Range(0, count).Where(index => table.Values[index] is not null).OrderByDescending(index => Alignment(fields[index])).ThenBy(index => index))
        {
            int alignment = Alignment(fields[index]);
            biggest = Math.Max(biggest, alignment);
            size += (alignment - size % alignment) % alignment;
            offsets[index] = checked((ushort)size);
            size += FlatSchema.SizeOf(fields[index]);
        }
        var key = $"{size}:{string.Join(',', offsets)}";
        if (!layouts.TryGetValue(key, out int layout))
        {
            Align(2);
            layout = layouts[key] = Grow(4 + count * 2);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(layout), (ushort)(4 + count * 2));
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(layout + 2), (ushort)size);
            for (int index = 0; index < count; index++) BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(layout + 4 + index * 2), offsets[index]);
        }
        Align(biggest);
        int at = Grow(size);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), at - layout);
        for (int index = 0; index < count; index++)
        {
            int place = at + offsets[index];
            switch (table.Values[index])
            {
                case null: break;
                case byte[] raw: raw.CopyTo(data, place); break;
                case string text: Point(place, Text(text)); break;
                case FlatTable inner: Point(place, Table(inner)); break;
                case List<FlatTable> list:
                    int first = Vector(list.Count, 4, 4);
                    Point(place, first - 4);
                    for (int item = 0; item < list.Count; item++) Point(first + item * 4, Table(list[item]));
                    break;
                case List<object> list: Point(place, Scalars(fields[index], list)); break;
                case var value: Scalar(place, value); break;
            }
        }
        return at;
    }

    private static int Alignment(FlatField field) => field.StructSize > 0 ? 4 : FlatSchema.SizeOf(field);

    private int Scalars(FlatField field, List<object> list)
    {
        int size = field.StructSize > 0 ? field.StructSize : field.Scalar == "string" ? 4 : FlatSchema.SizeOf(field with { IsList = false });
        int first = Vector(list.Count, size, Math.Min(8, field.StructSize > 0 ? 4 : size));
        for (int item = 0; item < list.Count; item++)
            switch (list[item])
            {
                case string text: Point(first + item * 4, Text(text)); break;
                case byte[] raw: raw.CopyTo(data, first + item * size); break;
                case var value: Scalar(first + item * size, value); break;
            }
        return first - 4;
    }

    // The place of the first item, with its count before it.
    private int Vector(int count, int size, int alignment)
    {
        Align(4);
        while ((length + 4) % alignment != 0) Grow(4);
        int at = Grow(4 + count * size);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), count);
        return at + 4;
    }

    private int Text(string text)
    {
        Align(4);
        var bytes = Encoding.UTF8.GetBytes(text);
        int at = Grow(4 + bytes.Length + 1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), bytes.Length);
        bytes.CopyTo(data, at + 4);
        return at;
    }

    private void Point(int place, int target) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(place), target - place);

    private void Scalar(int place, object value)
    {
        var at = data.AsSpan(place);
        switch (value)
        {
            case bool yes: at[0] = yes ? (byte)1 : (byte)0; break;
            case byte number: at[0] = number; break;
            case sbyte number: at[0] = (byte)number; break;
            case ushort number: BinaryPrimitives.WriteUInt16LittleEndian(at, number); break;
            case short number: BinaryPrimitives.WriteInt16LittleEndian(at, number); break;
            case uint number: BinaryPrimitives.WriteUInt32LittleEndian(at, number); break;
            case int number: BinaryPrimitives.WriteInt32LittleEndian(at, number); break;
            case float number: BinaryPrimitives.WriteSingleLittleEndian(at, number); break;
            case ulong number: BinaryPrimitives.WriteUInt64LittleEndian(at, number); break;
            default: throw new InvalidOperationException(value.GetType().Name);
        }
    }
}
