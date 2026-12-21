using System.ComponentModel;
using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

namespace WayPoint.App;

/// <summary>
/// Starts a tool's own program file as a double click would: no arguments but an app's start options, its own folder, no rights of wayPoint's
/// choosing, and never waited on.
/// </summary>
public sealed class WindowsToolStarter : IToolStarter, IAppStarter
{
    /// <summary>Windows' answer for a program that asks for administrator rights.</summary>
    private const int ElevationRequired = 740;

    private readonly Func<ToolId, string?> _processName;
    private readonly Func<ToolId, string?> _executable;
    private readonly ISimStart _sim;
    private readonly Func<ProcessStartInfo, Process?> _create;
    private readonly Func<string, DriveType> _driveType;
    private readonly Func<string, string, bool> _samePath;

    public WindowsToolStarter(SimSourceKind kind, Func<ToolId, string?> processName, Func<ToolId, string?> executable, ISimStart sim)
        : this(kind, processName, executable, sim, null) { }

    internal WindowsToolStarter(SimSourceKind kind, Func<ToolId, string?> processName, Func<ToolId, string?> executable, ISimStart sim,
        Func<ProcessStartInfo, Process?>? create, Func<string, DriveType>? driveType = null,
        Func<string, string, bool>? samePath = null)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may start a program.");
        (_processName, _executable, _sim) = (processName, executable, sim);
        _create = create ?? Process.Start;
        _driveType = driveType ?? (root => new DriveInfo(root).DriveType);
        _samePath = samePath ?? ToolProcess.SamePath;
    }

    public Task<StartResult> StartAsync(ToolId tool, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Tools.Startable.Contains(tool)) return Task.FromResult(StartResult.NoFile);
        return Task.FromResult(tool == ToolId.Msfs2024 ? _sim.Start() : Start(tool));
    }

    private StartResult Start(ToolId tool)
    {
        if (Program(tool) is not { } path) return StartResult.NoFile;
        try
        {
            using var started = _create(AsADoubleClick(path));
            return StartResult.Started;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ElevationRequired) { return ThroughWindows(path, "", out _) ? StartResult.Started : StartResult.NeedsAdmin; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return StartResult.Refused;
        }
    }

    /// <summary>
    /// A program that asks for administrator rights is started the way Windows starts it on a double-click: Windows
    /// shows the program's own prompt and the pilot answers it. wayPoint never asks for the rights itself. A "no" to the
    /// prompt, or a prompt Windows could not show, leaves it not started.
    /// </summary>
    /// <param name="run">
    /// The run Windows started, read from the process it handed back while that is still held; null when Windows gave
    /// none or it can't be read. Never looked for afterwards by name, path or time.
    /// </param>
    private bool ThroughWindows(string path, string options, out AppRun? run)
    {
        run = null;
        try
        {
            using var started = _create(new ProcessStartInfo(path) { UseShellExecute = true, Arguments = options, WorkingDirectory = Path.GetDirectoryName(path)! });
            run = RunOf(started, path);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The process's id, start time and path, read through a handle of its own, and only when its image is the app's
    /// own file; otherwise null. Never throws: an app Windows started counts as started whatever can be read of it.
    /// </summary>
    private AppRun? RunOf(Process? started, string path)
    {
        if (started is null) return null;
        try
        {
            var id = started.Id;
            using var handle = ToolProcess.Open(id, out _);
            if (handle.IsInvalid || ToolProcess.PathOf(handle) is not { } image || !_samePath(image, path)) return null;
            return ToolProcess.MadeAt(handle) is { } made ? new AppRun(id, made, path) : null;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static ProcessStartInfo AsADoubleClick(string path, string options = "") =>
        new(path) { UseShellExecute = false, Arguments = options, WorkingDirectory = Path.GetDirectoryName(path)! };

    /// <summary>An app of the pilot's: the file the caller holds open and has checked.</summary>
    Task<AppStarted> IAppStarter.StartAsync(string path, string options, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(StartApp(path, options));
    }

    private AppStarted StartApp(string path, string options)
    {
        if (!OnFixedDrive(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            return new(AppStartResult.Missing);
        try
        {
            using var started = _create(AsADoubleClick(path, options));
            if (started is null) return new(AppStartResult.Started);
            return new(AppStartResult.Started, ToolProcess.MadeAt(started.SafeHandle) is { } made ? new AppRun(started.Id, made, path) : null);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ElevationRequired)
        {
            return ThroughWindows(path, options, out var run) ? new(AppStartResult.Started, run) : new(AppStartResult.NeedsAdmin);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new(AppStartResult.Refused);
        }
    }

    private bool OnFixedDrive(string path)
    {
        if (path.Length < 4 || path[1] != ':') return false;
        try { return _driveType(path[..3]) == DriveType.Fixed; }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The path is judged here again, whatever the lookup says, and only a file on this PC's own disk is taken.</summary>
    private string? Program(ToolId tool)
    {
        if (_processName(tool) is not { } name) return null;
        if (ToolExecutable.Pick(name, [_executable(tool)], File.Exists) is not { } path) return null;
        return OnFixedDrive(path) ? path : null;
    }
}
