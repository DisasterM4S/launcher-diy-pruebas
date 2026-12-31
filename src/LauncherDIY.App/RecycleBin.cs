using System.Runtime.InteropServices;

namespace LauncherDIY.App;

internal static class RecycleBin
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Operation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr Mappings;
        public string? Title;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref Operation operation);

    // Undo allowed, without asking again, except when Windows cannot keep it in the bin: then it warns first.
    private const ushort Flags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000;

    public static bool Send(IntPtr window, IEnumerable<string> paths)
    {
        var operation = new Operation { Window = window, Function = 3, From = string.Join('\0', paths) + "\0\0", Flags = Flags };
        return SHFileOperationW(ref operation) == 0 && !operation.Aborted;
    }
}
