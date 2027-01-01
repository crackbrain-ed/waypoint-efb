using WayPoint.Core.Closing;

namespace WayPoint.Core.Apps;

/// <summary>A Start menu shortcut.</summary>
public sealed record AppShortcut(string Name, string Target, string Arguments);

/// <summary>An entry of the uninstall list.</summary>
public sealed record AppRecord(string? DisplayName, string? DisplayIcon, string? InstallLocation, string? DisplayVersion = null);

/// <summary>A process with a visible window.</summary>
public sealed record AppProcess(string Name, string Path);

/// <summary>Read-only: the raw facts about the programs on this PC.</summary>
public interface IAppSources
{
    IReadOnlyList<AppShortcut> Shortcuts();
    IReadOnlyList<AppRecord> Installed();
    /// <summary>The text of exe.xml; null when there is no file. Throws when there is one that can't be read.</summary>
    string? SimStartList();
    IReadOnlyList<AppProcess> RunningNow();
    /// <summary>A file on a fixed local drive.</summary>
    bool Exists(string path);
    /// <summary>The full paths of the folders directly under a folder.</summary>
    IReadOnlyList<string> Folders(string folder);
    /// <summary>The Windows folder: nothing under it is taken.</summary>
    string WindowsFolder { get; }
}

/// <summary>A program's file, hashed and held so that it can't be replaced until disposed.</summary>
public interface IAppFile : IDisposable
{
    string Sha256 { get; }
}

public interface IAppFiles
{
    /// <summary>Null when the file is missing or can't be read.</summary>
    IAppFile? Open(string path);
}

/// <summary>Opens the file window on the PC.</summary>
public interface IAppPicker
{
    /// <summary>The picked path, or null when nothing was picked.</summary>
    Task<string?> PickAsync();

    /// <summary>The name the file gives itself, or null.</summary>
    string? Description(string path) => null;
}

public enum AppStartResult { Started, AlreadyRunning, StartedBySim, Changed, NeedsAdmin, Missing, Refused, CantTell, BadOptions }

/// <summary>One run of a program wayPoint started: the process id and when it was made tell it from any other.</summary>
public sealed record AppRun(int ProcessId, long MadeAt, string Path);

public sealed record AppStarted(AppStartResult Result, AppRun? Run = null);

/// <summary>Starts a program as a double click would: in its own folder, with no rights of wayPoint's choosing.</summary>
public interface IAppStarter
{
    /// <param name="options">What the pilot typed for it, passed on as it is; empty for none.</param>
    Task<AppStarted> StartAsync(string path, string options, CancellationToken ct);

    /// <summary>A start of wayPoint's own, with no press behind it: its window is shown and leaves the front to the sim.</summary>
    Task<AppStarted> StartBehindAsync(string path, string options, CancellationToken ct) => StartAsync(path, options, ct);
}

/// <summary>Read-only: whether programs run. Null means can't tell.</summary>
public interface IAppWatch
{
    IReadOnlyDictionary<string, bool?> Running(IReadOnlyList<string> paths);
    /// <summary>Seen to run as administrator now, with or without a window. False also where Windows doesn't say.</summary>
    bool AsAdministrator(string path) => false;
    /// <summary>Whether that very run is still there.</summary>
    bool? Alive(AppRun run);
}

/// <summary>Asks one run of a program to close, politely. It never forces anything.</summary>
public interface IAppCloser
{
    Task<ToolClosed> CloseAsync(AppRun run, CancellationToken ct);

    /// <summary>Whether Windows must be asked for administrator rights before this run can be closed; null when not known. It only reads.</summary>
    bool? NeedsRights(AppRun run) => null;
}
