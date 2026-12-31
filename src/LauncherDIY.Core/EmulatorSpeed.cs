using System.Globalization;
using System.Text;

namespace LauncherDIY.Core;

// The speed of mGBA and melonDS, changed with the controller while playing. Neither has a "faster" and a "slower" of its own:
// mGBA has a key for each speed and melonDS one that turns on the fast one and another the slow one, all without a key until
// somebody gives them one. They get here keys that no keyboard has (F13 to F24). Azahar has its own way: AzaharSpeedHold.
public sealed class EmulatorSpeed
{
    // Keys: what is pressed to be in it. In melonDS the ones that are on; pressing again turns them off.
    public sealed record Step(string Name, IReadOnlyList<ushort> Keys);

    // Before the first number: that of the key F1, for Windows and for Qt.
    private const int WindowsF1 = 0x70, QtF1 = 0x01000030;
    // Mode, name and key of each speed of mGBA. The normal one is another when the player prefers it.
    private static readonly (string Mode, string Name, int Key)[] Mgba = [("30", "×0,5", 13), ("45", "×0,75", 14), ("60", "Velocidad normal", 15), ("90", "×1,5", 16), ("120", "×2", 17), ("240", "×4", 18)];
    private const string MgbaNative = "59.72750056960583";
    // The fast one of melonDS comes at 1000 frames: as fast as it can. Three times the normal one can still be followed.
    private const string MelonFast = "180.0";

    private readonly bool toggles;
    private readonly (string File, string? Rate)? rate;

    private EmulatorSpeed(IReadOnlyList<Step> steps, int normal, bool triggers, bool toggles, (string, string?)? rate) =>
        (Steps, Normal, Triggers, this.toggles, this.rate) = (steps, normal, triggers, toggles, rate);

    public IReadOnlyList<Step> Steps { get; }
    public int Normal { get; }
    // LB and RB are already buttons of the game: LT and RT are used instead.
    public bool Triggers { get; }

    public static bool Supports(string platformId) => platformId is "gb" or "gbc" or "gba" or "ds" or "dsi";

    // The keys to go from one speed to another.
    public IReadOnlyList<ushort> Keys(int from, int to) => from == to ? []
        : toggles ? [.. Steps[from].Keys.Except(Steps[to].Keys), .. Steps[to].Keys.Except(Steps[from].Keys)] : Steps[to].Keys;

    // Gives the emulator its keys, if it is closed and has none, and tells what can be done with it. Null when there is nothing to do:
    // it has never been opened, or its keys belong to something else.
    public static EmulatorSpeed? Prepare(string platformId, string executable, bool running)
    {
        if (!Supports(platformId)) return null;
        var folder = Path.GetDirectoryName(executable)!;
        return Path.GetFileName(executable).ToLowerInvariant() switch
        {
            "mgba.exe" => OfMgba(File.Exists(Path.Combine(folder, "portable.ini")) ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "mGBA"), platformId == "gba", running),
            "melonds.exe" => new[] { Path.Combine(folder, "portable"), folder, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "melonDS") }
                .Select(place => Path.Combine(place, "melonDS.toml")).FirstOrDefault(File.Exists) is { } file ? OfMelon(file, running) : null,
            _ => null,
        };
    }

    private static EmulatorSpeed? OfMgba(string folder, bool shoulders, bool running)
    {
        string look = Path.Combine(folder, "qt.ini"), core = Path.Combine(folder, "config.ini");
        if (!File.Exists(look) || !File.Exists(core)) return null;
        var (keys, options) = (Settings.Read(look), Settings.Read(core));
        // Left at another speed the last time: it always starts at the normal one.
        var kept = options.Get("ports.qt", "fpsTarget");
        var native = kept is not null && double.TryParse(kept, NumberStyles.Float, CultureInfo.InvariantCulture, out var frames) && Math.Abs(frames - 59.7275) < 0.01;
        if (!native && kept is not (null or "60") && Mgba.Any(step => step.Mode == kept))
        {
            if (running) return null;
            options.Set("ports.qt", "fpsTarget", null);
            options.Write();
            kept = null;
        }
        // The player's own one, such as 75: there would be no key to go back to it.
        if (!native && kept is not (null or "60")) return null;
        var steps = new List<Step>();
        foreach (var (mode, name, key) in Mgba)
        {
            var action = "fpsTarget." + (mode == "60" && native ? MgbaNative : mode);
            var now = keys.Get("shortcutKey", action);
            if (string.IsNullOrEmpty(now))
            {
                if (running) continue;
                keys.Set("shortcutKey", action, now = $"F{key}");
            }
            if (WindowsKey(now) is { } code) steps.Add(new(name, [code]));
        }
        keys.Write();
        var normal = steps.FindIndex(step => step.Name == Mgba[2].Name);
        if (normal < 0 || steps.Count < 2) return null;
        // By number: 4 and 5, or 8 and 9 as some drivers count them. They are 4 and 5 until something is written.
        bool Taken(string key) => options.Get("gba.input.SDLB", key) is null or "4" or "5" or "8" or "9";
        return new(steps, normal, shoulders && (Taken("keyL") || Taken("keyR")), false, (core, kept));
    }

    private static EmulatorSpeed? OfMelon(string file, bool running)
    {
        var options = Settings.Read(file);
        const string keyboard = "Instance0.Keyboard", fast = "HK_FastForwardToggle", slow = "HK_SlowMoToggle";
        // Only until somebody chooses another.
        ushort? KeyOf(string action, int own)
        {
            if (options.Get(keyboard, action) is { } now && now != "-1") return int.TryParse(now, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var code) ? FromQt(code) : null;
            if (running) return null;
            options.Set(keyboard, action, (QtF1 + own - 1).ToString(CultureInfo.InvariantCulture));
            if (action == fast && options.Get("", "FastForwardFPS") is null or "1000.0" or "1000") options.Set("", "FastForwardFPS", MelonFast);
            return (ushort)(WindowsF1 + own - 1);
        }
        var steps = new List<Step>();
        if (KeyOf(slow, 19) is { } slower) steps.Add(new("Lento", [slower]));
        steps.Add(new(Mgba[2].Name, []));
        var normal = steps.Count - 1;
        if (KeyOf(fast, 20) is { } faster) steps.Add(new("Rápido", [faster]));
        options.Write();
        if (steps.Count < 2) return null;
        bool Taken(string key) => options.Get("Instance0.Joystick", key) is "4" or "5" or "8" or "9";
        return new(steps, normal, Taken("L") || Taken("R"), true, null);
    }

    // mGBA keeps the last speed: with the game closed, the one the player had is put back.
    public void Restore()
    {
        if (rate is not var (file, value)) return;
        var options = Settings.Read(file);
        if (options.Get("ports.qt", "fpsTarget") == value) return;
        options.Set("ports.qt", "fpsTarget", value);
        options.Write();
    }

    // Null for a shortcut of several keys, or one that is not a letter, a number or an F.
    private static ushort? WindowsKey(string name) => name switch
    {
        ['F', .. { Length: > 0 } number] when int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var f) && f is >= 1 and <= 24 => (ushort)(WindowsF1 + f - 1),
        [>= 'A' and <= 'Z' or >= '0' and <= '9'] => name[0],
        _ => null,
    };

    private static ushort? FromQt(int code) => code switch
    {
        >= QtF1 and < QtF1 + 24 => (ushort)(code - QtF1 + WindowsF1), >= 'A' and <= 'Z' or >= '0' and <= '9' => (ushort)code, _ => null,
    };

    // The two kinds of settings, line by line: whatever is not touched stays as it was, byte by byte.
    private sealed class Settings(string path, List<string> lines, string end)
    {
        private bool changed;

        public static Settings Read(string path)
        {
            var text = File.ReadAllText(path, Encoding.Latin1);
            var end = text.Contains("\r\n") ? "\r\n" : "\n";
            return new(path, [.. text.Replace("\r\n", "\n").Split('\n')], end);
        }

        private (int First, int After)? Section(string section)
        {
            var head = section.Length == 0 ? -1 : lines.FindIndex(line => line.Trim() == $"[{section}]");
            if (head < 0 && section.Length > 0) return null;
            var after = lines.FindIndex(head + 1, line => line.TrimStart().StartsWith('['));
            return (head + 1, after < 0 ? lines.Count : after);
        }

        private int Find(string section, string key) => Section(section) is var (first, after)
            ? lines.FindIndex(first, after - first, line => line.IndexOf('=') is > 0 and var at && line[..at].Trim() == key) : -1;

        public string? Get(string section, string key) => Find(section, key) is >= 0 and var at ? lines[at][(lines[at].IndexOf('=') + 1)..].Trim() : null;

        public void Set(string section, string key, string? value)
        {
            changed = true;
            var at = Find(section, key);
            // Each one writes them its own way: « = » in melonDS.
            var line = $"{key}{(path.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? " = " : "=")}{value}";
            if (at >= 0 && value is null) lines.RemoveAt(at);
            else if (at >= 0) lines[at] = line;
            else if (value is null) return;
            else if (Section(section) is var (first, _)) lines.Insert(first, line);
            else lines.AddRange([.. lines is [.., { Length: > 0 }] ? new[] { "" } : [], $"[{section}]", line, ""]);
        }

        public void Write()
        {
            if (!changed) return;
            var temporary = path + ".diy.tmp";
            File.WriteAllText(temporary, string.Join(end, lines), Encoding.Latin1);
            File.Move(temporary, path, overwrite: true);
            changed = false;
        }
    }
}
