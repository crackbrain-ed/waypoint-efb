using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

public enum StartResult { Started, AlreadyRunning, CantTell, NeedsAdmin, NoFile, Refused }

/// <summary>
/// Starts one of <see cref="ProgramList.Startable"/>. It takes the tool's id only, so no path, address or argument can be
/// passed. Any other tool answers <see cref="StartResult.NoFile"/> without any call.
/// </summary>
public interface IToolStarter
{
    /// <summary>On the pilot's press: it may come to the front.</summary>
    Task<StartResult> StartAsync(string tool, CancellationToken ct);

    /// <summary>A start of wayPoint's own: its window is shown and leaves the front to the sim.</summary>
    Task<StartResult> StartBehindAsync(string tool, CancellationToken ct) => StartAsync(tool, ct);
}
