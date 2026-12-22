using WayPoint.Core.Setup;

namespace WayPoint.Core.Closing;

public enum CloseResult { NotRunning, Closed, LeftOpen }

/// <summary>Why a tool stayed open.</summary>
public enum LeftOpen { StillOpen, NoWindow, Asking, OtherPlace, NoPath, CantRead, Refused, CantTell, Declined }

public sealed record ToolClosed(CloseResult Result, LeftOpen? Why = null);

/// <summary>Asks a tool to close, as if the pilot pressed X. It never forces anything.</summary>
public interface IToolCloser
{
    /// <param name="executable">The only program file that may be asked, or null when none could be derived.</param>
    Task<ToolClosed> CloseAsync(string tool, string? executable, CancellationToken ct);
}
