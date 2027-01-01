using System.Text;

namespace LauncherDIY.Core;

// The settings of an Azahar installation: its "user" folder when it is portable, or the one of the account.
public sealed class AzaharConfig(string executable)
{
    private const string RpcSetting = "enable_rpc_server";

    public string UserDirectory { get; } = FindUserDirectory(executable);

    public string FilePath => Path.Combine(UserDirectory, "config", "qt-config.ini");

    private static string FindUserDirectory(string executable)
    {
        var portable = Path.Combine(Path.GetDirectoryName(executable) ?? "", "user");
        return Directory.Exists(portable)
            ? portable
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Azahar");
    }

    // Empty when Azahar has never been opened.
    public string[] ReadLines() => File.Exists(FilePath) ? File.ReadAllLines(FilePath) : [];

    public static string? Value(IEnumerable<string> lines, string name) =>
        lines.FirstOrDefault(line => line.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];

    // The "SD card", with the saves of the games.
    public string SdmcDirectory
    {
        get
        {
            var lines = ReadLines();
            return Value(lines, "use_custom_storage") == "true" && Value(lines, "sdmc_directory") is { Length: > 0 } custom
                ? custom.Replace(@"\\", @"\")
                : Path.Combine(UserDirectory, "sdmc");
        }
    }

    // The app follows the run of a variant through it. Null when Azahar has not written its settings yet.
    public bool? RpcEnabled => ReadLines() is { Length: > 0 } lines ? Value(lines, RpcSetting) == "true" : null;

    // Azahar must be closed: it writes its settings again when it closes. Everything else in the file is left as it was.
    // Before its first start there is no file: Azahar takes this one and fills in the rest.
    public void EnableRpc()
    {
        var lines = ReadLines().ToList();
        // Azahar ignores a value marked as "default", so both lines go together.
        lines.RemoveAll(line => line.StartsWith(RpcSetting + "=", StringComparison.Ordinal) ||
            line.StartsWith(RpcSetting + @"\default=", StringComparison.Ordinal));
        var section = lines.FindIndex(line => line.Trim() == "[Debugging]");
        if (section < 0)
        {
            if (lines.Count > 0 && lines[^1].Length > 0) lines.Add("");
            lines.Add("[Debugging]");
            section = lines.Count - 1;
        }
        lines.InsertRange(section + 1, [RpcSetting + @"\default=false", RpcSetting + "=true"]);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var pending = FilePath + ".launcher-diy";
        File.WriteAllLines(pending, lines, new UTF8Encoding(false));
        File.Move(pending, FilePath, overwrite: true);
    }
}
