using System.IO;
using System.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Short, soft notes for the interface, made here rather than recorded.
internal static class Sounds
{
    public enum Kind { Move, Choose, Back, Launch, Medal, Tear, Rip, Flip, Land, Epic, Gather, Gold, Coin, Notch, Pop }

    private const int Rate = 22050;
    private static readonly Dictionary<(Kind, string), SoundPlayer> Ready = [];
    private static readonly Dictionary<(int, bool), SoundPlayer> Cries = [];
    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    // An empty file remembers that they were turned off.
    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Sin sonidos.txt");
        Enabled = !File.Exists(mark);
    }

    public static void Turn(bool on)
    {
        Enabled = on;
        try
        {
            if (on) File.Delete(mark);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
                File.WriteAllText(mark, "");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Voice: one in particular. Without it, the one that is worn.
    public static void Play(Kind kind, string? voice = null)
    {
        if (!Enabled) return;
        voice ??= Worn.Of(AspectKind.Sonido) ?? "";
        try
        {
            if (!Ready.TryGetValue((kind, voice), out var player))
            {
                player = new SoundPlayer(Wave(kind switch
                {
                    Kind.Move => [(660, 0, 0.05, 0.05)],
                    Kind.Choose => [(587, 0, 0.09, 0.08), (880, 0.05, 0.13, 0.08)],
                    Kind.Back => [(587, 0, 0.09, 0.07), (440, 0.05, 0.13, 0.07)],
                    Kind.Launch => [(392, 0, 0.5, 0.07), (494, 0.09, 0.5, 0.07), (587, 0.18, 0.55, 0.07), (784, 0.27, 0.75, 0.08)],
                    Kind.Tear => [(0, 0, 0.2, 0.1)],
                    Kind.Rip => [(0, 0, 0.42, 0.16), (988, 0.12, 0.5, 0.04), (1319, 0.2, 0.6, 0.04)],
                    Kind.Flip => [(0, 0, 0.12, 0.05), (494, 0.02, 0.1, 0.05)],
                    Kind.Coin => [(1319, 0, 0.12, 0.07), (1760, 0.07, 0.4, 0.07)],
                    Kind.Notch => [(0, 0, 0.03, 0.12), (330, 0, 0.05, 0.05)],
                    Kind.Pop => [(0, 0, 0.09, 0.2), (587, 0.02, 0.2, 0.07), (880, 0.07, 0.3, 0.07), (1175, 0.12, 0.45, 0.06)],
                    Kind.Gather => [(196, 0, 0.5, 0.05), (247, 0.12, 0.5, 0.05), (294, 0.24, 0.5, 0.06), (370, 0.36, 0.5, 0.06), (440, 0.48, 0.5, 0.06)],
                    Kind.Land => [(659, 0, 0.14, 0.06), (988, 0.03, 0.2, 0.05)],
                    Kind.Epic => [(523, 0, 0.4, 0.07), (784, 0.06, 0.45, 0.07), (1175, 0.12, 0.6, 0.07)],
                    Kind.Gold => [(523, 0, 0.9, 0.05), (659, 0.07, 0.9, 0.05), (784, 0.14, 0.9, 0.05), (1047, 0.21, 1.1, 0.06), (1568, 0.32, 1, 0.05), (2093, 0.44, 1, 0.04), (1568, 0.56, 0.9, 0.03), (2637, 0.68, 1, 0.03)],
                    _ => [(523, 0, 0.18, 0.09), (659, 0.11, 0.18, 0.09), (784, 0.22, 0.18, 0.09), (1047, 0.33, 0.7, 0.1)],
                }, voice));
                player.Load();
                Ready[(kind, voice)] = player;
            }
            player.Play();
        }
        // Without a sound card the interface is just silent.
        catch (Exception error) when (error is InvalidOperationException or IOException or TimeoutException) { }
    }

    // The cry of a Pokémon that walks around, by its number. Quiet: when nobody has touched it.
    public static void Cry(int species, bool quiet = false)
    {
        if (!Enabled) return;
        try
        {
            if (!Cries.TryGetValue((species, quiet), out var player))
            {
                var found = System.Windows.Application.GetResourceStream(new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Gritos/{species}.wav"));
                using var from = found.Stream;
                var whole = new MemoryStream();
                from.CopyTo(whole);
                if (quiet)
                {
                    // After the header, samples of 16 bits.
                    var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(whole.GetBuffer().AsSpan(44, (int)whole.Length - 44));
                    foreach (ref var sample in samples) sample = (short)(sample * 0.45);
                }
                whole.Position = 0;
                player = new SoundPlayer(whole);
                player.Load();
                Cries[(species, quiet)] = player;
            }
            player.Play();
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or TimeoutException) { }
    }

    // Every voice won in a capsule: how much higher it sings, how much longer, how fast it fades and how loud.
    private static (double Higher, double Longer, double Fade, double Loud) Manner(string voice) => voice switch
    {
        "sonido-8bits" => (1, 1, 1, 0.42), "sonido-xilofono" => (1.5, 1.3, 5, 1.25), "sonido-burbujas" => (0.75, 1.1, 1.6, 1.15),
        "sonido-caja" => (2, 2.4, 4, 0.85), "sonido-campanas" => (1, 3, 3.4, 0.8), "sonido-espacio" => (0.75, 1.7, 1.5, 0.9),
        "sonido-guitarra" => (0.5, 2.4, 3.2, 1), "sonido-flauta" => (1, 1.7, 1.1, 0.95), "sonido-robot" => (0.75, 1.2, 1.2, 0.75), "sonido-organo" => (0.5, 1.8, 0.9, 0.7), "sonido-coro" => (0.5, 3, 1.2, 0.8), _ => (1, 1, 2, 1),
    };

    // The wave of a voice at a moment of a note, that goes from 0 to 1.
    public static double Shape(string voice, double tone, double time, double part)
    {
        var turn = Math.Tau * tone * time;
        return voice switch
        {
            "sonido-8bits" => Math.Sin(turn) >= 0.35 ? 1 : -0.7,
            "sonido-xilofono" => Math.Sin(turn) + 0.45 * Math.Sin(3.93 * turn) * Math.Exp(-part * 14),
            // It goes up as it comes out of the water.
            "sonido-burbujas" => Math.Sin(turn * (1 + 0.45 * part)),
            "sonido-caja" => Math.Sin(turn) + 0.3 * Math.Sin(3 * turn) * Math.Exp(-part * 6) + 0.12 * Math.Sin(5.4 * turn) * Math.Exp(-part * 12),
            "sonido-campanas" => 0.8 * Math.Sin(turn) + 0.45 * Math.Sin(2.76 * turn) * Math.Exp(-part * 3) + 0.3 * Math.Sin(5.4 * turn) * Math.Exp(-part * 8) + 0.25 * Math.Sin(0.5 * turn),
            "sonido-espacio" => Math.Sin(turn + 2.6 * Math.Sin(turn * 0.5) * (1 - part) + 0.9 * Math.Sin(Math.Tau * 7 * time)),
            // A string: the highest of its notes fade first.
            "sonido-guitarra" => Enumerable.Range(1, 8).Sum(n => Math.Sin(n * turn) / n * Math.Exp(-part * n * 1.6)) * 0.8,
            "sonido-flauta" => Math.Sin(turn + 0.35 * Math.Sin(Math.Tau * 5.5 * time) * Math.Min(1, part * 3)) + 0.12 * Math.Sin(2 * turn) + 0.05 * Math.Sin(3 * turn),
            "sonido-robot" => (Math.Sin(turn) + 0.4 * Math.Sign(Math.Sin(turn))) * (0.55 + 0.45 * Math.Sign(Math.Sin(Math.Tau * 32 * time))),
            "sonido-organo" => 0.6 * Math.Sin(turn) + 0.45 * Math.Sin(2 * turn) + 0.3 * Math.Sin(3 * turn) + 0.25 * Math.Sin(4 * turn) + 0.12 * Math.Sin(6 * turn),
            // Several at once, none of them quite in tune. They come in softly.
            "sonido-coro" => Math.Min(1, part * 7) * new[] { 0.993, 1, 1.006, 2.004 }.Sum(off => Math.Sin(turn * off + 0.25 * Math.Sin(Math.Tau * (4.5 + off) * time)) + 0.35 * Math.Sin(2 * turn * off)) * 0.38,
            _ => Math.Sin(turn) + 0.22 * Math.Sin(2 * turn),
        };
    }

    // Notes of frequency, start, length and volume that fade away: a sine with a touch of its octave, or another voice.
    // Without frequency, the noise of paper, the same in all of them.
    private static MemoryStream Wave((double Tone, double Start, double Length, double Volume)[] notes, string voice)
    {
        var (higher, longer, fade, loud) = Manner(voice);
        notes = [.. notes.Select(note => note.Tone == 0 ? note : (note.Tone * higher, note.Start, note.Length * longer, note.Volume * loud))];
        var samples = new double[(int)(notes.Max(note => note.Start + note.Length) * Rate)];
        var noise = new Random(7);
        foreach (var (tone, start, length, volume) in notes)
        {
            int first = (int)(start * Rate), count = (int)(length * Rate);
            for (var i = 0; i < count && first + i < samples.Length; i++)
            {
                double time = (double)i / Rate, part = (double)i / count;
                var shape = Math.Min(1, time / 0.006) * Math.Pow(1 - part, tone == 0 ? 2 : fade);
                samples[first + i] += volume * shape * (tone == 0 ? (noise.NextDouble() * 2 - 1) * (0.55 + 0.45 * Math.Sin(time * 210)) : Shape(voice, tone, time, part));
            }
        }
        var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + samples.Length * 2); writer.Write("WAVEfmt "u8); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(samples.Length * 2);
            foreach (var sample in samples) writer.Write((short)(Math.Clamp(sample, -1, 1) * short.MaxValue));
        }
        stream.Position = 0;
        return stream;
    }
}
