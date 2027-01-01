using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The icons that open a game from outside the app, and how one copy of the app tells another which game was wanted.
internal static class Shortcuts
{
    // Another desktop, in the tests.
    private static string? OtherDesktop => Environment.GetEnvironmentVariable("LAUNCHER_DIY_DESKTOP") is { Length: > 0 } other ? other : null;

    // A copy of the app with its own library leaves nothing in the taskbar.
    public static bool Taskbar => AppFolders.Custom is null || OtherDesktop is not null;

    // Returns the file it has left on the desktop.
    public static string Create(string name, Guid game, string console, string icon)
    {
        var program = Environment.ProcessPath ?? throw new IOException("No se sabe dónde está el programa.");
        var path = GameLinks.Place(OtherDesktop ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name, game, ArgumentsOf);
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(program);
            link.SetArguments(GameLinks.Arguments(game));
            link.SetWorkingDirectory(Path.GetDirectoryName(program)!);
            link.SetDescription($"Jugar a {name} en {console}, con Launcher DIY");
            link.SetIconLocation(icon, 0);
            ((IPersistFile)link).Save(path, true);
        }
        catch (COMException error)
        {
            throw new IOException(error.Message, error);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
        return path;
    }

    private static string? ArgumentsOf(string path)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(path, 0);
            var text = new StringBuilder(1024);
            link.GetArguments(text, text.Capacity);
            return text.ToString();
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    // The .ico of a game, made from its cover, or from its legend over its colours. Can be called from any thread.
    public static string Icon(string folder, GameEntry game, CoverImages covers)
    {
        var platform = PlatformCatalog.Get(game.PlatformId);
        var cover = covers.LoadTile(game);
        GameLook? look = null;
        BitmapSource? legend = null;
        if (cover is null && File.Exists(game.FilePath)) legend = (look = GameLook.Of(game.FilePath))?.LegendFrame();
        var color = (Color)ColorConverter.ConvertFromString(look?.Accent ?? platform.Accent);
        var icon = GameLinks.Icon([.. new[] { 256, 64, 48, 32, 24, 16 }.Select(size => (size, Picture(size)))]);
        // Another picture gets another name: Windows remembers the icons by theirs.
        var path = Path.Combine(folder, $"{game.Id:N}-{Convert.ToHexString(SHA256.HashData(icon), 0, 4)}.ico");
        if (File.Exists(path)) return path;
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(path, icon);
        return path;

        byte[] Picture(int size)
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, look?.IsPixelArt == true && size > 48 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            using (var context = visual.RenderOpen())
            {
                var round = size * 0.09;
                if (cover is not null)
                {
                    var place = Inside(cover.Width, cover.Height, size);
                    context.PushClip(new RectangleGeometry(place, round, round));
                    context.DrawImage(cover, place);
                }
                else
                {
                    Color Dark(double part) => Color.FromRgb((byte)(color.R * part), (byte)(color.G * part), (byte)(color.B * part));
                    context.DrawRoundedRectangle(new LinearGradientBrush(Dark(0.62), Dark(0.26), 90), null, new Rect(0, 0, size, size), round * 2, round * 2);
                    if (legend is not null) context.DrawImage(legend, Inside(legend.Width, legend.Height, size, 0.9));
                    else
                    {
                        var shape = new DrawingImage(new GeometryDrawing(new SolidColorBrush(color), null, ConsoleShapes.Of(platform.Id)));
                        context.DrawImage(shape, Inside(shape.Width, shape.Height, size, 0.68));
                    }
                }
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
            using var written = new MemoryStream();
            encoder.Save(written);
            return written.ToArray();
        }
    }

    private static Rect Inside(double width, double height, double size, double part = 1)
    {
        var scale = size * part / Math.Max(width, height);
        return new((size - width * scale) / 2, (size - height * scale) / 2, width * scale, height * scale);
    }

    // Only one copy of the app is open for each library. The second one tells the first which game was wanted, and closes.
    private const int CopyData = 0x4A;
    private static readonly nint Mark = 0x4C444959;

    // The window that has this library open carries its key.
    public static void Sign(nint window, string key) => SetProp(window, key, 1);

    // That of a process, or none. The main window may have another over it.
    public static nint Window(int process, string key)
    {
        nint found = 0;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == process && GetProp(window, key) != 0) found = window;
            return found == 0;
        }, 0);
        return found;
    }

    // What a window that is hidden beside the clock understands as «come back».
    public static readonly int Back = RegisterWindowMessage("LauncherDIY.Volver");

    // False when it was not hidden.
    public static bool BringBack(nint window, int process)
    {
        if (IsWindowVisible(window)) return false;
        // This copy has just been opened by the player, and can let the other one go to the front.
        AllowSetForegroundWindow(process);
        return PostMessage(window, Back, 0, 0);
    }

    public static void Ask(nint window, Guid game)
    {
        var bytes = game.ToByteArray();
        var memory = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, memory, bytes.Length);
            var data = new CopyDataStruct { Kind = Mark, Length = bytes.Length, Data = memory };
            // Without waiting for ever if it is busy.
            SendMessageTimeout(window, CopyData, 0, ref data, 2, 5000, out _);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    // Null if the message is not one of these.
    public static Guid? Asked(int message, nint content)
    {
        if (message != CopyData) return null;
        var data = Marshal.PtrToStructure<CopyDataStruct>(content);
        if (data.Kind != Mark || data.Length != 16) return null;
        var bytes = new byte[16];
        Marshal.Copy(data.Data, bytes, 0, 16);
        return new Guid(bytes);
    }

    // False while another window of the app waits for an answer.
    public static bool Free(nint window) => IsWindowEnabled(window);

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyDataStruct
    {
        public nint Kind;
        public int Length;
        public nint Data;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint window, int message, nint first, ref CopyDataStruct second, int flags, int milliseconds, out nint result);

    [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode)]
    private static extern bool SetProp(nint window, string name, nint value);

    [DllImport("user32.dll", EntryPoint = "GetPropW", CharSet = CharSet.Unicode)]
    private static extern nint GetProp(nint window, string name);

    private delegate bool Visit(nint window, nint more);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Visit visit, nint more);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint window, int message, nint first, nint second);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, nint data, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int length);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int length);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int length);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
