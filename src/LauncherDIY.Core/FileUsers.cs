using System.Runtime.InteropServices;

namespace LauncherDIY.Core;

// Which programs have a file open, asked to Windows.
public static class FileUsers
{
    // Empty when nobody has them, or it cannot be known.
    public static IReadOnlySet<int> Of(IReadOnlyList<string> files)
    {
        var users = new HashSet<int>();
        if (files.Count == 0 || RmStartSession(out var session, 0, new char[33]) != 0) return users;
        try
        {
            if (RmRegisterResources(session, (uint)files.Count, [.. files], 0, 0, 0, null) != 0) return users;
            uint room = 0, reasons = 0;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var found = new Found[room];
                var count = room;
                var answer = RmGetList(session, out var needed, ref count, room == 0 ? null : found, ref reasons);
                if (answer == 0)
                {
                    foreach (var one in found.Take((int)count)) users.Add(one.ProcessId);
                    return users;
                }
                // More programs than room for them.
                if (answer != 234) return users;
                room = needed + 2;
            }
            return users;
        }
        finally
        {
            RmEndSession(session);
        }
    }

    // The one of these files that this program has open. Null: none.
    public static string? OpenIn(int processId, IReadOnlyList<string> files)
    {
        if (!Of(files).Contains(processId)) return null;
        while (files.Count > 1)
        {
            var half = files.Take(files.Count / 2).ToList();
            files = Of(half).Contains(processId) ? half : files.Skip(half.Count).ToList();
        }
        return files[0];
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct Found
    {
        public int ProcessId;
        public long Started;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
        public int Type;
        public uint Status, Session;
        public int Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, int flags, [Out] char[] key);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint files, string[] names, uint applications, nint application, uint services, string[]? service);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] Found[]? found, ref uint reasons);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);
}
