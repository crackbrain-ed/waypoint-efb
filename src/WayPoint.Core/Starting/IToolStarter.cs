using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

public enum StartResult { Started, AlreadyRunning, CantTell, NeedsAdmin, NoFile, Refused }

/// <summary>
/// Starts one of <see cref="ProgramList.Startable"/>. It takes the tool's id only, so no path, address or argument can be
/// passed. Any other tool answers <see cref="StartResult.NoFile"/> without any call.
/// </summary>
public interface IToolStarter
{
    Task<StartResult> StartAsync(string tool, CancellationToken ct);
}
