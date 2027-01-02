using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace LauncherDIY.App;

// From LeftTrigger on, the app does nothing with them: they only count for the combination that leaves a game.
public enum PadButton { Left, Right, Up, Down, Accept, Back, Favorite, Previous, Next, Menu, Search, Sofa, LeftTrigger, RightTrigger, LeftStick, RightStick }

// Whose drawings go beside each action.
public enum PadKind { Keyboard, Xbox, PlayStation }

// Buttons of an Xbox-compatible controller (XInput) or a PlayStation one, as presses that repeat while a direction is held.
internal sealed class GamePad
{
    private const int Dead = 16000;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Dictionary<PadButton, DateTime> held = [];
    private bool primed;

    public GamePad() => timer.Tick += (_, _) => Look();

    public event Action<PadButton>? Pressed;
    // The right stick, from -1 (down) to 1 (up), all the time it is moved.
    public event Action<double>? Scrolled;
    private double stick;
    // The tests write here the buttons that are down.
    private static readonly string? Test = Environment.GetEnvironmentVariable("LAUNCHER_DIY_PAD");

    public static bool Simulated => Test is not null;

    // The controller of the last button pressed.
    public PadKind Kind { get; private set; }

    // From 0 (almost empty) to 3 (full). Null with a cable, without a controller or when it does not tell.
    public static int? Battery()
    {
        try
        {
            for (uint pad = 0; pad < 4; pad++)
                if (XInputGetState(pad, out _) == 0) return XInputGetBatteryInformation(pad, 0, out var battery) == 0 && battery.Type is (2 or 3) ? Math.Min(battery.Level, (byte)3) : null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
        return null;
    }

    public void Listen(bool on)
    {
        if (on == timer.IsEnabled) return;
        held.Clear();
        // What is already down when it starts (the button that closed the game) is not a press.
        primed = false;
        timer.IsEnabled = on;
    }

    private void Look()
    {
        var down = Down();
        down.RemoveWhere(button => button > PadButton.Sofa);
        var now = DateTime.UtcNow;
        foreach (var button in held.Keys.Where(button => !down.Contains(button)).ToList()) held.Remove(button);
        foreach (var button in down)
        {
            if (!held.TryGetValue(button, out var next))
            {
                held[button] = now.AddMilliseconds(420);
                if (primed) Pressed?.Invoke(button);
            }
            else if (button <= PadButton.Down && now >= next)
            {
                held[button] = now.AddMilliseconds(130);
                Pressed?.Invoke(button);
            }
            if (!timer.IsEnabled) return;
        }
        primed = true;
        if (stick != 0) Scrolled?.Invoke(stick);
    }

    // The buttons that are down right now, whoever is in front.
    public IReadOnlySet<PadButton> Held() => Down();

    // LT and RT, which the app does not use.
    public (bool Left, bool Right) Triggers()
    {
        try
        {
            if (Test is { Length: > 0 }) return System.IO.File.ReadAllText(Test).Split(' ', StringSplitOptions.RemoveEmptyEntries) is var words ? (words.Contains("LT"), words.Contains("RT")) : default;
            var (left, right) = (false, false);
            for (uint pad = 0; pad < 4; pad++)
            {
                if (XInputGetState(pad, out var state) == 0) (left, right) = (left || state.LeftTrigger > 100, right || state.RightTrigger > 100);
                var info = new JoyInfo { Size = (uint)Marshal.SizeOf<JoyInfo>(), Flags = 0xFF };
                if (joyGetPosEx(pad, ref info) == 0 && joyGetDevCapsW(pad, out var caps, (uint)Marshal.SizeOf<JoyCaps>()) == 0 && caps.Maker == 0x054C) (left, right) = (left || (info.Buttons & 64) != 0, right || (info.Buttons & 128) != 0);
            }
            return (left, right);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or System.IO.IOException or UnauthorizedAccessException) { return default; }
    }

    private HashSet<PadButton> Down()
    {
        var down = new HashSet<PadButton>();
        stick = 0;
        if (Test is { Length: > 0 })
        {
            try { foreach (var word in System.IO.File.ReadAllText(Test).Split(' ', StringSplitOptions.RemoveEmptyEntries)) if (word == "StickDown") stick = -1; else if (Enum.TryParse<PadButton>(word.Trim(), out var one)) down.Add(one); }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
            Kind = PadKind.Xbox;
            return down;
        }
        void Add(bool pressed, PadButton button) { if (pressed) down.Add(button); }
        try
        {
            for (uint pad = 0; pad < 4; pad++)
            {
                if (XInputGetState(pad, out var state) != 0) continue;
                Add((state.Buttons & 0x0004) != 0 || state.LeftX < -Dead, PadButton.Left);
                Add((state.Buttons & 0x0008) != 0 || state.LeftX > Dead, PadButton.Right);
                Add((state.Buttons & 0x0001) != 0 || state.LeftY > Dead, PadButton.Up);
                Add((state.Buttons & 0x0002) != 0 || state.LeftY < -Dead, PadButton.Down);
                Add((state.Buttons & 0x1000) != 0, PadButton.Accept);
                Add((state.Buttons & 0x2000) != 0, PadButton.Back);
                Add((state.Buttons & 0x8000) != 0, PadButton.Favorite);
                Add((state.Buttons & 0x4000) != 0, PadButton.Menu);
                Add((state.Buttons & 0x0010) != 0, PadButton.Search);
                Add((state.Buttons & 0x0020) != 0, PadButton.Sofa);
                if (Math.Abs((int)state.RightY) > Dead / 2) stick = state.RightY / 32768.0;
                Add((state.Buttons & 0x0100) != 0, PadButton.Previous);
                Add((state.Buttons & 0x0200) != 0, PadButton.Next);
                Add(state.LeftTrigger > 100, PadButton.LeftTrigger);
                Add(state.RightTrigger > 100, PadButton.RightTrigger);
                Add((state.Buttons & 0x0040) != 0, PadButton.LeftStick);
                Add((state.Buttons & 0x0080) != 0, PadButton.RightStick);
            }
            if (down.Count > 0 || stick != 0)
            {
                Kind = PadKind.Xbox;
                return down;
            }
            // PlayStation controllers without a program that turns them into an Xbox one.
            for (uint pad = 0; pad < 4; pad++)
            {
                var info = new JoyInfo { Size = (uint)Marshal.SizeOf<JoyInfo>(), Flags = 0xFF };
                if (joyGetPosEx(pad, ref info) != 0 || joyGetDevCapsW(pad, out var caps, (uint)Marshal.SizeOf<JoyCaps>()) != 0 || caps.Maker != 0x054C) continue;
                var pov = info.Pov;
                Add(info.X < 0x4000 || pov is >= 22500 and <= 31500, PadButton.Left);
                Add(info.X > 0xC000 || pov is >= 4500 and <= 13500, PadButton.Right);
                Add(info.Y < 0x4000 || pov is <= 4500 or (>= 31500 and < 36000), PadButton.Up);
                Add(info.Y > 0xC000 || pov is >= 13500 and <= 22500, PadButton.Down);
                Add((info.Buttons & 1) != 0, PadButton.Menu);
                Add((info.Buttons & 512) != 0, PadButton.Search);
                Add((info.Buttons & 256) != 0, PadButton.Sofa);
                if (Math.Abs((int)info.R - 0x8000) > 0x2000) stick = (0x8000 - (int)info.R) / 32768.0;
                Add((info.Buttons & 2) != 0, PadButton.Accept);
                Add((info.Buttons & 4) != 0, PadButton.Back);
                Add((info.Buttons & 8) != 0, PadButton.Favorite);
                Add((info.Buttons & 16) != 0, PadButton.Previous);
                Add((info.Buttons & 32) != 0, PadButton.Next);
                Add((info.Buttons & 64) != 0, PadButton.LeftTrigger);
                Add((info.Buttons & 128) != 0, PadButton.RightTrigger);
                Add((info.Buttons & 1024) != 0, PadButton.LeftStick);
                Add((info.Buttons & 2048) != 0, PadButton.RightStick);
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { }
        if (down.Count > 0) Kind = PadKind.PlayStation;
        return down;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfo
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort Maker, Product;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 19)] public uint[] Limits;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Key;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Driver;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out XState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct XBattery
    {
        public byte Type, Level;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint index, byte device, out XBattery battery);

    [DllImport("winmm.dll")]
    private static extern uint joyGetPosEx(uint index, ref JoyInfo info);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint joyGetDevCapsW(nuint index, out JoyCaps caps, uint size);
}
