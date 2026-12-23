using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a plugin is. The kind decides its group in the Plugins section and what it may ask for.</summary>
public enum PluginKind
{
    /// <summary>An aircraft profile: data only.</summary>
    Aircraft,
    /// <summary>A program on this PC.</summary>
    App,
    /// <summary>An online service.</summary>
    Network,
}

/// <summary>
/// All a manifest may ask for. A capability of the first group has a host service (HostServices.cs), which only a plugin that
/// declared it is handed. The core itself starts and closes programs and calls the actions, so those hand out nothing.
/// There is none for writing to the sim, commanding another program, cancelling a booking or unpausing.
/// </summary>
public static class Capability
{
    public const string SimRead = "sim.read", LoopbackGet = "loopback.get", OutsideHttp = "outside.http", PageWindow = "page.window",
        FilesRead = "files.read", InstallRead = "install.read", ProcessWatch = "process.watch", WindowRead = "window.read",
        WindowPress = "window.press", Secret = "secret", PluginFile = "plugin.file", PipeOwn = "pipe.own";

    public const string ProgramStart = "program.start", ProgramClose = "program.close";

    /// <summary>The fixed list of what a plugin can do outside, each called by the core alone.</summary>
    public const string Book = "action.book", Jumpseat = "action.jumpseat", SwitchAirline = "action.switchAirline", MakePlan = "action.makePlan", File = "action.file",
        Connect = "action.connect", Disconnect = "action.disconnect",
        TrackerStart = "action.trackerStart", TrackerComplete = "action.trackerComplete", TrackerSubmit = "action.trackerSubmit";

    public static ImmutableList<string> Actions { get; } =
        [Book, Jumpseat, SwitchAirline, MakePlan, File, Connect, Disconnect, TrackerStart, TrackerComplete, TrackerSubmit];

    public static ImmutableList<string> All { get; } =
    [
        SimRead, LoopbackGet, OutsideHttp, PageWindow, FilesRead, InstallRead, ProcessWatch, WindowRead, WindowPress, Secret, PluginFile, PipeOwn,
        ProgramStart, ProgramClose, .. Actions,
    ];

    /// <summary>What a plugin of this kind may ask for.</summary>
    public static ImmutableList<string> For(PluginKind kind) => kind switch
    {
        PluginKind.App => All,
        // Nothing of this PC's programs, files or the sim.
        PluginKind.Network => [OutsideHttp, PageWindow, Secret, .. Actions],
        _ => [],
    };
}
