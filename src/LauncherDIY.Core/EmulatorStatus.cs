namespace LauncherDIY.Core;

// The emulator of a console as it is now: which one, and what is wrong with it if it cannot be used.
public sealed record EmulatorStatus(Platform Platform, EmulatorStatus.Kind State, string Name, string? Executable, Version? Version)
{
    // Lost: it is no longer where it was. OtherConsole: it is a known emulator, but not for this console.
    public enum Kind { Ready, None, Lost, OtherConsole }

    public bool Ready => State == Kind.Ready;

    public string FullName => Version is null ? Name : $"{Name} {EmulatorUpdateCatalog.DisplayVersion(Version)}";

    public string Words => State switch
    {
        Kind.Ready => "Listo",
        Kind.Lost => $"{Name} ya no está donde estaba",
        Kind.OtherConsole => $"{Name} no abre juegos de {Platform.Name}",
        _ => "Falta elegir el emulador",
    };

    public static EmulatorStatus Of(Platform platform, string? configured, string applicationDirectory)
    {
        if (platform.RunsAlone) return new(platform, Kind.Ready, platform.Engine, null, null);
        if (EmulatorLauncher.ResolveExecutable(platform, configured, applicationDirectory) is not { } executable)
            return new(platform, Kind.None, platform.Engine, null, null);
        var name = EmulatorFinder.NameOf(executable) ?? Path.GetFileNameWithoutExtension(executable);
        return !File.Exists(executable) ? new(platform, Kind.Lost, name, executable, null)
            : !EmulatorFinder.Suits(executable, platform.Id) ? new(platform, Kind.OtherConsole, name, executable, null)
            : new(platform, Kind.Ready, name, executable, EmulatorUpdateCatalog.InstalledVersion(executable));
    }
}
