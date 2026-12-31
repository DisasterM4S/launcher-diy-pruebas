using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Core;

// The Visual C++ runtime of Microsoft, that some emulators (Azahar, Dolphin) need and not every computer has. Without it
// Windows only shows an error about a DLL, and the emulator looks as if it had opened.
public static partial class VisualRuntime
{
    public const string Name = "Visual C++ de Microsoft";

    // Always the newest one: it has to be at least as new as the compiler of the emulator.
    public static readonly Uri Download = new("https://aka.ms/vc14/vc_redist.x64.exe");

    // The files of the runtime that this program, or the libraries beside it, ask for and are nowhere to be found.
    // Empty when nothing is missing or it cannot be known.
    public static IReadOnlyList<string> Missing(string executable, string? systemDirectory = null)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(executable))!;
        var system = systemDirectory ?? Environment.SystemDirectory;
        var missing = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>([Path.GetFileName(executable)]);
        while (pending.TryDequeue(out var file))
        {
            if (!seen.Add(file)) continue;
            foreach (var needed in Imports(Path.Combine(folder, file)))
            {
                if (File.Exists(Path.Combine(folder, needed))) pending.Enqueue(needed);
                else if (Runtime().IsMatch(needed) && !File.Exists(Path.Combine(system, needed))) missing.Add(needed);
            }
        }
        return missing.ToList();
    }

    [GeneratedRegex(@"^(vcruntime|msvcp|concrt|vccorlib|vcomp)140(_\w+)?\.dll$", RegexOptions.IgnoreCase)]
    private static partial Regex Runtime();

    // The libraries that a 64-bit program loads when it starts.
    private static List<string> Imports(string file)
    {
        var names = new List<string>();
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new PEReader(stream);
            if (reader.PEHeaders is not { CoffHeader.Machine: Machine.Amd64, PEHeader.ImportTableDirectory: { RelativeVirtualAddress: > 0 } table }) return names;
            var entries = reader.GetSectionData(table.RelativeVirtualAddress).GetReader();
            while (entries.RemainingBytes >= 20)
            {
                entries.Offset += 12;
                var place = entries.ReadInt32();
                entries.Offset += 4;
                if (place == 0) break;
                var text = reader.GetSectionData(place).GetReader();
                var name = new StringBuilder();
                while (text.RemainingBytes > 0 && text.ReadByte() is var letter and not 0) name.Append((char)letter);
                names.Add(name.ToString());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException) { }
        return names;
    }
}
