using System.IO;
using System.Runtime.InteropServices;
using LauncherDIY.Core;

namespace LauncherDIY.App;

/// <summary>
/// Azahar fires controller hotkeys once per press. While LB/RB (mapped in Azahar to
/// "Decrease/Increase Speed Limit") stay held, this repeats the keyboard shortcuts
/// (- / +) like holding the key does, only while Azahar's window has focus.
/// </summary>
internal static class AzaharSpeedHold
{
    private const ushort ButtonLb = 0x0100;
    private const ushort ButtonRb = 0x0200;
    private const ushort VkAdd = 0x6B;
    private const ushort VkSubtract = 0x6D;
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(450);
    private static readonly TimeSpan Rate = TimeSpan.FromMilliseconds(70);

    public static async Task WatchAsync(int processId, string executable, CancellationToken cancellation)
    {
        var (lb, rb) = ReadMapping(executable);
        if (!lb && !rb)
            return;

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            DateTime? heldSince = null;
            ushort heldButton = 0;
            var nextRepeat = DateTime.MinValue;
            while (!process.HasExited && !cancellation.IsCancellationRequested)
            {
                await Task.Delay(20, cancellation).ConfigureAwait(false);
                ushort buttons = ReadButtons();
                ushort pressed = rb && (buttons & ButtonRb) != 0 ? ButtonRb
                    : lb && (buttons & ButtonLb) != 0 ? ButtonLb : (ushort)0;
                if (pressed == 0 || (buttons & (ButtonLb | ButtonRb)) == (ButtonLb | ButtonRb))
                {
                    heldSince = null;
                    heldButton = 0;
                    continue;
                }

                var now = DateTime.UtcNow;
                if (pressed != heldButton || heldSince is null)
                {
                    heldButton = pressed;
                    heldSince = now;
                    nextRepeat = now + Delay;
                    continue;
                }

                if (now < nextRepeat)
                    continue;
                nextRepeat = now + Rate;
                if (ForegroundIs(processId))
                    SendKey(pressed == ButtonRb ? VkAdd : VkSubtract);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ArgumentException
            or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    private static (bool Lb, bool Rb) ReadMapping(string executable)
    {
        try
        {
            var lines = new AzaharConfig(executable).ReadLines();
            bool Mapped(string action, string button) => lines.Any(l =>
                l.StartsWith($@"Shortcuts\Main%20Window\{action}%20Speed%20Limit\controller_keyseq=", StringComparison.Ordinal) &&
                l.Contains($"button:{button},", StringComparison.Ordinal) && !l.Contains("||", StringComparison.Ordinal));
            return (Mapped("Decrease", "4"), Mapped("Increase", "5"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (false, false);
        }
    }

    private static ushort ReadButtons()
    {
        ushort all = 0;
        for (uint index = 0; index < 4; index++)
            if (XInputGetState(index, out var state) == 0)
                all |= state.Gamepad.Buttons;
        return all;
    }

    private static bool ForegroundIs(int processId)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero)
            return false;
        GetWindowThreadProcessId(window, out uint owner);
        return owner == (uint)processId;
    }

    private static void SendKey(ushort key)
    {
        var inputs = new Input[2];
        inputs[0].Type = 1;
        inputs[0].Keyboard.Key = key;
        inputs[1].Type = 1;
        inputs[1].Keyboard.Key = key;
        inputs[1].Keyboard.Flags = 2; // KEYEVENTF_KEYUP
        SendInput(2, inputs, Marshal.SizeOf<Input>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Gamepad
    {
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint Packet;
        public Gamepad Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public IntPtr Extra;
    }

    // INPUT is a union; MOUSEINPUT is its largest member, so pad the keyboard variant to match.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyboardInput Keyboard;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);
}
