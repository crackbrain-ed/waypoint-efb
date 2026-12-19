using WayPoint.Core.Setup;

namespace WayPoint.Core.Starting;

public enum FrontResult { Brought, Started, NotFound, Failed }

/// <summary>
/// Brings a tool's own window to the front, or starts the tool when it is not running. It takes the tool's id only
/// and writes nothing into the tool.
/// </summary>
public interface IAppFront
{
    Task<FrontResult> BringAsync(ToolId tool, CancellationToken ct);
}
