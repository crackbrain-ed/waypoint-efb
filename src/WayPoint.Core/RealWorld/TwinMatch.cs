using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>Which real flight is the twin: pure rules of the day windows and of the closest take-off.</summary>
public static class TwinMatch
{
    public const int DaysBack = 14;

    /// <summary>
    /// The planned UTC day first, then one day back at a time, 14 back at most. Each window runs from 00:00Z to
    /// 23:59:59Z, its end clamped to the system's now; a window that starts after now is left out.
    /// </summary>
    public static IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> Days(DateTimeOffset plannedOff, DateTimeOffset systemNow)
    {
        var first = RealWorldBudget.Day(plannedOff);
        List<(DateTimeOffset, DateTimeOffset)> windows = [];
        for (var back = 0; back <= DaysBack; back++)
        {
            var from = first.AddDays(-back);
            if (from > systemNow) continue;
            var to = from.AddDays(1).AddSeconds(-1);
            windows.Add((from, to > systemNow ? systemNow : to));
        }
        return windows;
    }

    /// <summary>The flight whose time of day is nearest the planned one; a tie goes to the earlier take-off, then the flight number.</summary>
    public static RealFlightSummary? Closest(IEnumerable<RealFlightSummary> flights, DateTimeOffset plannedOff)
    {
        var planned = plannedOff.UtcDateTime.TimeOfDay;
        return flights.Where(f => f.TakeOff is not null)
            .OrderBy(f => Math.Abs((f.TakeOff!.Value.UtcDateTime.TimeOfDay - planned).TotalMinutes))
            .ThenBy(f => f.TakeOff!.Value.UtcDateTime.TimeOfDay)
            .ThenBy(f => f.Flight, StringComparer.Ordinal)
            .FirstOrDefault();
    }
}
