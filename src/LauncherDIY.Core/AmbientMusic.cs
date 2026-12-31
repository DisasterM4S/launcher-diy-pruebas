namespace LauncherDIY.Core;

// The melody of the sofa mode, written and played here: slow chords, a low note under each one and a music box over them.
// Sixteen bars in D major that go round: what sounds at the end goes on at the beginning, so there is no cut.
public static class AmbientMusic
{
    private const double Beat = 60.0 / 64;
    private const int Bars = 16, BeatsInBar = 4;

    // Notes by their MIDI number: the low one, and the chord.
    private static readonly (int Low, int[] Chord)[] Harmony =
    [
        (38, [57, 61, 64, 66]), (35, [57, 62, 64, 66]), (43, [55, 59, 62, 66]), (33, [57, 59, 62, 64]),
        (38, [57, 61, 64, 66]), (42, [57, 61, 64, 66]), (43, [55, 59, 62, 66]), (40, [55, 59, 62, 66]),
        (35, [57, 62, 64, 66]), (43, [55, 59, 62, 66]), (42, [57, 62, 64, 66]), (33, [57, 61, 64, 66]),
        (43, [55, 59, 62, 66]), (42, [57, 61, 64, 66]), (40, [55, 59, 62, 66]), (33, [57, 59, 62, 64]),
    ];

    // The beat of the bar and the note.
    private static readonly (double Beat, int Note)[][] Melody =
    [
        [(0, 78), (1.5, 76), (2, 73), (3, 69)], [(0, 74), (2.5, 71)], [(0, 74), (1, 78), (2.5, 81)], [(0, 76), (3, 74)],
        [(0, 73), (1.5, 74), (2, 78)], [(0, 76), (2, 73), (3, 69)], [(0, 71), (1.5, 74), (3, 78)], [(0, 76)],
        [(0, 78), (1, 81), (2.5, 78)], [(0, 83), (2, 81), (3, 78)], [(0, 81), (2.5, 74)], [(0, 76), (1.5, 73), (3, 69)],
        [(0, 71), (1, 74), (2, 78), (3, 79)], [(0, 78), (2.5, 73)], [(0, 74), (1.5, 71), (3, 67)], [(0, 69), (2, 71)],
    ];

    // Left and right, one after the other, between -1 and 1; its loudest point is 0.5.
    public static float[] Compose(int rate)
    {
        var frames = (int)(Bars * BeatsInBar * Beat * rate);
        var (left, right) = (new double[frames], new double[frames]);
        void Sound(double start, double length, int note, double volume, double side, Func<double, double> shape, double second, double third)
        {
            var turn = Math.Tau * 440 * Math.Pow(2, (note - 69) / 12.0) / rate;
            int first = (int)(start * rate), count = (int)(length * rate);
            double leftPart = volume * Math.Cos((side + 1) * Math.PI / 4), rightPart = volume * Math.Sin((side + 1) * Math.PI / 4);
            for (var i = 0; i < count; i++)
            {
                var angle = turn * i;
                var value = shape((double)i / rate) * (Math.Sin(angle) + second * Math.Sin(2 * angle) + third * Math.Sin(3 * angle));
                var place = (first + i) % frames;
                left[place] += value * leftPart;
                right[place] += value * rightPart;
            }
        }
        var bar = BeatsInBar * Beat;
        for (var i = 0; i < Bars; i++)
        {
            var (low, chord) = Harmony[i];
            // Each chord comes in while the one before goes away.
            double held = bar + 1.6;
            double Swell(double time) => Smooth(time / 1.6) * Smooth((held - time) / 1.6);
            for (var voice = 0; voice < chord.Length; voice++)
            {
                var side = -0.6 + 0.4 * voice;
                Sound(i * bar, held, chord[voice], 0.075, side, time => Swell(time) * (1 + 0.12 * Math.Sin(Math.Tau * (0.13 + 0.03 * voice) * time)), 0.18, 0.05);
            }
            Sound(i * bar, held, low, 0.13, 0, Swell, 0.25, 0.08);
            foreach (var (beat, note) in Melody[i])
                Sound(i * bar + beat * Beat, 3.2, note, 0.10, i % 2 == 0 ? 0.25 : -0.25, time => Math.Min(1, time / 0.008) * Math.Exp(-1.7 * time) * Smooth((3.2 - time) / 0.4), 0.16, 0.10);
        }
        // An echo that crosses from side to side. The second time round it finds the one of the end.
        var delay = (int)(1.5 * Beat * rate);
        var (echoLeft, echoRight) = (new double[frames], new double[frames]);
        for (var i = 0; i < 2 * frames; i++)
        {
            int now = i % frames, before = (now - delay % frames + frames) % frames;
            (echoLeft[now], echoRight[now]) = (0.36 * (right[before] + echoRight[before]), 0.36 * (left[before] + echoLeft[before]));
        }
        var most = 0.0;
        for (var i = 0; i < frames; i++)
        {
            left[i] += echoLeft[i];
            right[i] += echoRight[i];
            most = Math.Max(most, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
        }
        var samples = new float[2 * frames];
        for (var i = 0; i < frames; i++) (samples[2 * i], samples[2 * i + 1]) = ((float)(left[i] * 0.5 / most), (float)(right[i] * 0.5 / most));
        return samples;
    }

    private static double Smooth(double part)
    {
        part = Math.Clamp(part, 0, 1);
        return part * part * (3 - 2 * part);
    }
}
