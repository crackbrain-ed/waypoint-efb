namespace WayPoint.Core.Plugins.Contracts;

/// <param name="Because">Why, by the word the page has its sentence for; null when the program may be closed.</param>
public sealed record ClosingWait(string? Because);

/// <summary>
/// "Do not close my program yet, because ...". Asked while the sim has gone and before the program is asked to close. It can
/// only hold its own program back, and no other waits for it. No answer is no leave: the program stays open.
/// </summary>
public interface IClosingGuard : IContract
{
    /// <param name="reportProven">The core has seen that the flight's report was sent.</param>
    Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct);
}
