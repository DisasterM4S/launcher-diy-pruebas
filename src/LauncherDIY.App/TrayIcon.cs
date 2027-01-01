using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LauncherDIY.App;

// An icon beside the clock, for a window that is hidden. Windows tells it what happens through that window.
internal sealed class TrayIcon : IDisposable
{
    private const int Told = 0x8001; // WM_APP + 1
    private const uint Add = 0, Delete = 2, SetVersion = 4;
    // When Explorer starts again, the icons have to be put back.
    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private readonly HwndSource window;
    private readonly string words;
    private readonly nint icon;
    private bool gone;

    // Chosen: with the mouse or the keyboard. Asked: its menu is wanted.
    public event Action? Chosen, Asked;

    public TrayIcon(nint handle, string words)
    {
        this.words = words;
        window = HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("The window has no handle yet.");
        if (Environment.ProcessPath is { } program) _ = ExtractIconEx(program, 0, 0, out icon, 1);
        window.AddHook(Listen);
        Put();
    }

    private void Put()
    {
        var data = Data();
        Shell_NotifyIcon(Add, ref data);
        data.Version = 4;
        Shell_NotifyIcon(SetVersion, ref data);
    }

    private IconData Data() => new()
    {
        Size = Marshal.SizeOf<IconData>(), Window = window.Handle, Id = 1, Message = Told, Icon = icon, Tip = words, Info = "", InfoTitle = "",
        // The message, the picture, and the words with the look of Windows.
        Flags = 0x1 | 0x2 | 0x4 | 0x80,
    };

    private nint Listen(nint handle, int message, nint first, nint second, ref bool handled)
    {
        if (message == TaskbarCreated) Put();
        if (message != Told) return 0;
        handled = true;
        switch ((int)second & 0xFFFF)
        {
            case 0x400 or 0x401: // NIN_SELECT, NIN_KEYSELECT
                Chosen?.Invoke();
                break;
            case 0x7B: // WM_CONTEXTMENU
                // Without this the menu would stay open when something else is clicked.
                SetForegroundWindow(handle);
                Asked?.Invoke();
                break;
        }
        return 0;
    }

    public void Dispose()
    {
        if (gone) return;
        gone = true;
        var data = Data();
        Shell_NotifyIcon(Delete, ref data);
        if (!window.IsDisposed) window.RemoveHook(Listen);
        if (icon != 0) DestroyIcon(icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public nint Window;
        public uint Id, Flags;
        public int Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint what, ref IconData data);

    [DllImport("shell32.dll", EntryPoint = "ExtractIconExW", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, nint large, out nint small, uint count);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);
}
