using WayPoint.Core.Setup;

namespace WayPoint.Core.Closing;

public enum CloseResult { NotRunning, Closed, LeftOpen }

/// <summary>Why a tool stayed open. NoHelper: wayPoint's helper for apps that run as administrator is missing or was changed.</summary>
public enum LeftOpen { StillOpen, NoWindow, Asking, OtherPlace, NoPath, CantRead, Refused, CantTell, Declined, NoHelper }

public sealed record ToolClosed(CloseResult Result, LeftOpen? Why = null)
{
    /// <summary>It was seen to run as administrator, right before it was asked. Never set on a guess.</summary>
    public bool Administrator { get; init; }
}

/// <summary>Asks a tool to close, as if the pilot pressed X. It never forces anything.</summary>
public interface IToolCloser
{
    /// <param name="executable">The only program file that may be asked, or null when none could be derived.</param>
    Task<ToolClosed> CloseAsync(string tool, string? executable, CancellationToken ct);

    /// <summary>Whether Windows must be asked for administrator rights before this tool can be closed; null when not known. False for one that can't be asked now: without a window, or while it asks something. It only reads.</summary>
    bool? NeedsRights(string tool, string? executable) => null;
}
