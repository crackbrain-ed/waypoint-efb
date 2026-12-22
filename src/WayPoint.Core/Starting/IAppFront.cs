using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

/// <summary>Hidden: the program runs with its window only in the tray; nothing was started or shown.</summary>
public enum FrontResult { Brought, Started, NotFound, Failed, Hidden }

/// <summary>
/// Brings a tool's own window to the front, or starts the tool when it is not running. It takes the tool's id only
/// and writes nothing into the tool.
/// </summary>
public interface IAppFront
{
    Task<FrontResult> BringAsync(string tool, CancellationToken ct);
}
