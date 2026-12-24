using WayPoint.Core.Plans;

namespace WayPoint.Core.Session;

/// <summary>Since when each action of wayPoint's stands where it does.</summary>
public sealed partial class FlightSession
{
    /// <summary>The state each open ask was last seen in, and when it was first seen there. In memory only, and nothing is decided by it.</summary>
    private Dictionary<string, (string At, DateTimeOffset Since)> _activities = [];
    private string? _activitiesOf;

    /// <summary>
    /// The asks with the time each state began: the first look that found it, and a look follows every change. After a restart that
    /// is the first look of this run.
    /// </summary>
    private IReadOnlyList<AskView> Timed(string flightId, IReadOnlyList<AskView> asks, DateTimeOffset now)
    {
        var before = _activitiesOf == flightId ? _activities : [];
        (_activitiesOf, _activities) = (flightId, []);
        if (asks.All(a => a.Activity is null)) return asks;
        return asks.Select(ask =>
        {
            if (ask.Activity is not { } activity) return ask;
            var since = before.TryGetValue(ask.Id, out var held) && held.At == activity.At ? held.Since : now;
            _activities[ask.Id] = (activity.At, since);
            return ask with { Activity = activity with { Since = since } };
        }).ToList();
    }
}
