using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Plays the melody of the sofa mode, over and over. It comes in and goes away little by little, and waits where it was.
internal static class Music
{
    private const int Rate = 22050, Buffers = 4, Frames = 2048;
    private const double Fade = 0.9;
    private static readonly object Gate = new();
    private static string mark = "";
    private static bool wanted, held, running;
    // As it is heard: from nothing to the volume chosen.
    private static double goal;
    private static float[]? melody;
    private static int place;

    public static bool Enabled { get; private set; } = true;
    // Up to 100.
    public static int Volume { get; private set; } = 50;

    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Música.txt");
        try
        {
            if (!File.Exists(mark)) return;
            // «no» while it is off, and the volume.
            var words = File.ReadAllText(mark).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            Enabled = !words.Contains("no");
            if (words.Length > 0 && int.TryParse(words[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var volume)) Volume = Math.Clamp(volume, 5, 100);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public static void Turn(bool on, int? volume = null)
    {
        (Enabled, Volume) = (on, Math.Clamp(volume ?? Volume, 5, 100));
        Update();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
            File.WriteAllText(mark, (Enabled ? "" : "no ") + Volume.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // The sofa is in front.
    public static bool Wanted
    {
        set { wanted = value; Update(); }
    }

    // A game is open.
    public static bool Held
    {
        set { held = value; Update(); }
    }

    private static void Update()
    {
        lock (Gate)
        {
            goal = Enabled && wanted && !held ? Math.Pow(Volume / 100.0, 2) : 0;
            if (goal == 0 || running) return;
            running = true;
            new Thread(Play) { IsBackground = true, Name = "Música", Priority = ThreadPriority.AboveNormal }.Start();
        }
    }

    private static void Play()
    {
        var headers = new List<GCHandle>();
        var sounds = new List<GCHandle>();
        IntPtr device = 0;
        var size = Marshal.SizeOf<Header>();
        var ended = false;
        try
        {
            melody ??= AmbientMusic.Compose(Rate);
            using var ready = new AutoResetEvent(false);
            var format = new Format { Tag = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * 4, Block = 4, Bits = 16 };
            // Without a sound card there is no music.
            if (waveOutOpen(out device, -1, ref format, ready.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000) != 0) return;
            for (var i = 0; i < Buffers; i++)
            {
                var sound = GCHandle.Alloc(new short[2 * Frames], GCHandleType.Pinned);
                sounds.Add(sound);
                headers.Add(GCHandle.Alloc(new Header { Data = sound.AddrOfPinnedObject(), Length = 4 * Frames }, GCHandleType.Pinned));
                if (waveOutPrepareHeader(device, headers[i].AddrOfPinnedObject(), size) != 0) return;
            }
            double gain = 0, step = 1 / (Fade * Rate);
            var used = new bool[Buffers];
            var quiet = 0;
            while (true)
            {
                for (var i = 0; i < Buffers; i++)
                {
                    if (used[i] && (((Header)headers[i].Target!).Flags & 1) == 0) continue;
                    double to;
                    lock (Gate)
                    {
                        to = goal;
                        // Each buffer has to be heard before it ends. From here on, another one can start.
                        if (to == 0 && gain == 0 && ++quiet > Buffers)
                        {
                            (running, ended) = (false, true);
                            return;
                        }
                    }
                    if (to > 0) quiet = 0;
                    var samples = (short[])sounds[i].Target!;
                    for (var frame = 0; frame < Frames; frame++)
                    {
                        gain = gain < to ? Math.Min(to, gain + step) : Math.Max(to, gain - step);
                        samples[2 * frame] = (short)(melody[place] * gain * short.MaxValue);
                        samples[2 * frame + 1] = (short)(melody[place + 1] * gain * short.MaxValue);
                        if (gain > 0) place = (place + 2) % melody.Length;
                    }
                    if (waveOutWrite(device, headers[i].AddrOfPinnedObject(), size) != 0) return;
                    used[i] = true;
                }
                // The headphones may have been taken away.
                if (!ready.WaitOne(3000)) return;
            }
        }
        finally
        {
            if (device != 0)
            {
                _ = waveOutReset(device);
                foreach (var header in headers) _ = waveOutUnprepareHeader(device, header.AddrOfPinnedObject(), size);
                _ = waveOutClose(device);
            }
            foreach (var handle in headers.Concat(sounds)) handle.Free();
            if (!ended) lock (Gate) running = false;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public short Tag, Channels;
        public int Rate, BytesPerSecond;
        public short Block, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public IntPtr Data;
        public int Length, Recorded;
        public IntPtr User;
        public int Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr device, int which, ref Format format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr device);
}
