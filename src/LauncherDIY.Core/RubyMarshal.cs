using System.Globalization;
using System.Text;

namespace LauncherDIY.Core;

// Reads what Ruby writes with Marshal.dump (version 4.8), which is how the RPG Maker games keep their saves.
// Symbols come as string, strings as byte[] (Text), integers as long, arrays as List and hashes as a list of pairs.
public sealed class RubyMarshal
{
    public sealed record Thing(string Class, Dictionary<string, object?> Fields)
    {
        public object? this[string field] => Fields.GetValueOrDefault(field);
    }

    // What an object packs on its own (_dump, marshal_dump).
    public sealed record Packed(string Class, object? Content);

    private const int Deepest = 400;

    private readonly byte[] data;
    private readonly List<string> symbols = [];
    private readonly List<object?> things = [];
    private int at, depth;

    private RubyMarshal(byte[] data, int at) => (this.data, this.at) = (data, at);

    // A file can have several, one after another. Anything that is not understood is an InvalidDataException.
    public static List<object?> ReadAll(byte[] data)
    {
        var all = new List<object?>();
        for (var at = 0; at < data.Length;)
        {
            if (at + 2 > data.Length || data[at] != 4 || data[at + 1] != 8) throw new InvalidDataException("No es un archivo de Ruby.");
            var one = new RubyMarshal(data, at + 2);
            all.Add(one.Value());
            at = one.at;
        }
        return all;
    }

    public static string Text(object? value) => value switch { byte[] bytes => Encoding.UTF8.GetString(bytes), string symbol => symbol, _ => "" };

    public static long Number(object? value) => value switch { long whole => whole, double real => (long)real, _ => 0 };

    private byte Next() => at < data.Length ? data[at++] : throw Broken();

    private static InvalidDataException Broken() => new("El archivo de Ruby está dañado.");

    private byte[] Bytes(long count)
    {
        if (count < 0 || count > data.Length - at) throw Broken();
        var bytes = data.AsSpan(at, (int)count).ToArray();
        at += (int)count;
        return bytes;
    }

    private int Integer()
    {
        var first = (sbyte)Next();
        if (first == 0) return 0;
        if (first > 4) return first - 5;
        if (first < -4) return first + 5;
        long value = 0;
        for (var i = 0; i < Math.Abs(first); i++) value |= (long)Next() << 8 * i;
        return (int)(first > 0 ? value : value - (1L << 8 * -first));
    }

    // Each element takes at least one byte: a count that does not fit is a damaged file, not a huge list.
    private int Count()
    {
        var count = Integer();
        return count >= 0 && count <= data.Length - at ? count : throw Broken();
    }

    private string Symbol() => Value() as string ?? throw Broken();

    private T Keep<T>(T thing)
    {
        things.Add(thing);
        return thing;
    }

    private Dictionary<string, object?> Fields(Dictionary<string, object?> into)
    {
        for (var left = Count(); left > 0; left--)
        {
            var name = Symbol();
            into[name] = Value();
        }
        return into;
    }

    private object? Value()
    {
        if (++depth > Deepest) throw Broken();
        try
        {
            return Read((char)Next());
        }
        finally
        {
            depth--;
        }
    }

    private object? Read(char kind)
    {
        switch (kind)
        {
            case '0': return null;
            case 'T': return true;
            case 'F': return false;
            case 'i': return (long)Integer();
            case ':':
                var symbol = Encoding.UTF8.GetString(Bytes(Integer()));
                symbols.Add(symbol);
                return symbol;
            case ';': return Integer() is var old && old >= 0 && old < symbols.Count ? symbols[old] : throw Broken();
            case '@': return Integer() is var link && link >= 0 && link < things.Count ? things[link] : throw Broken();
            case '"' or 'c' or 'm' or 'M': return Keep(Bytes(Integer()));
            case '/':
                var pattern = Keep(Bytes(Integer()));
                Next();
                return pattern;
            case 'f':
                var written = Encoding.ASCII.GetString(Bytes(Integer())).Split('\0')[0];
                return Keep<object>(written switch
                {
                    "inf" => double.PositiveInfinity, "-inf" => double.NegativeInfinity, "nan" => double.NaN,
                    _ => double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out var real) ? real : throw Broken(),
                });
            case 'l':
                var negative = Next() == '-';
                var digits = Bytes(2L * Integer());
                // Nothing that matters here goes beyond 64 bits.
                long big = 0;
                for (var i = 0; i < Math.Min(8, digits.Length); i++) big |= (long)digits[i] << 8 * i;
                return Keep<object>(negative ? -big : big);
            case 'I':
                var plain = Value();
                Fields([]);
                return plain;
            case '[':
                var list = Keep(new List<object?>());
                for (var left = Count(); left > 0; left--) list.Add(Value());
                return list;
            case '{' or '}':
                var pairs = Keep(new List<KeyValuePair<object?, object?>>());
                for (var left = Count(); left > 0; left--)
                {
                    var key = Value();
                    pairs.Add(new(key, Value()));
                }
                if (kind == '}') Value();
                return pairs;
            case 'o' or 'S':
                var thing = Keep(new Thing(Symbol(), []));
                Fields(thing.Fields);
                return thing;
            case 'u':
                var name = Symbol();
                return Keep(new Packed(name, Bytes(Integer())));
            case 'U':
                var own = Symbol();
                var place = things.Count;
                things.Add(null);
                return things[place] = new Packed(own, Value());
            case 'C' or 'e':
                Symbol();
                return Value();
            default: throw Broken();
        }
    }
}
