using WayPoint.Core.Plans;

namespace WayPoint.Core.Weather;

/// <summary>A stretch of the planned route that a warning covers at the planned level and time.</summary>
/// <param name="Near">The waypoint nearest to where it begins; null on a route without one.</param>
/// <param name="FromNm">Along the route, from its start.</param>
/// <param name="At">When the plan has the aircraft there.</param>
/// <param name="TopFt">Null where the warning names no upper level.</param>
public sealed record RouteWarning(string Kind, string? Near, double FromNm, double ToNm, DateTimeOffset At, DateTimeOffset Until, double? TopFt);

public static class RouteWarnings
{
    /// <summary>Points of one warning this far apart are one stretch: the route runs along an edge.</summary>
    private const double JoinedNm = 30;

    /// <summary>In the order the aircraft meets them. Null when the plan can't place or time them.</summary>
    public static IReadOnlyList<RouteWarning>? On(PlanSummary plan, IReadOnlyList<AreaWarning> warnings)
    {
        if (plan.Times.EstOff is not { } off) return null;
        var points = PlanRoute.Planned(plan).Where(p => p.SecondsFromTakeOff is not null && p.AltitudeFt is not null).ToList();
        if (points.Count == 0) return null;
        List<RouteWarning> found = [];
        foreach (var warning in warnings)
        {
            RouteWarning? open = null;
            foreach (var p in points)
            {
                var at = off.AddSeconds(p.SecondsFromTakeOff!.Value);
                if (at < warning.From || at > warning.To || p.AltitudeFt < (warning.FromFt ?? double.MinValue) || p.AltitudeFt > (warning.ToFt ?? double.MaxValue)
                    || !WarningDocument.Holds(warning.Area, p.Lat, p.Lon)) continue;
                if (open is not null && p.Nm - open.ToNm <= JoinedNm) { open = open with { ToNm = p.Nm, Until = at }; continue; }
                if (open is not null) found.Add(open);
                open = new(warning.Kind, p.NearIdent, p.Nm, p.Nm, at, at, warning.ToFt);
            }
            if (open is not null) found.Add(open);
        }
        // Two warnings of one kind over the same stretch are one line, up to the higher of their levels.
        List<RouteWarning> joined = [];
        foreach (var w in found.OrderBy(w => w.FromNm).ThenBy(w => w.Kind, StringComparer.Ordinal))
        {
            var i = joined.FindLastIndex(j => j.Kind == w.Kind && w.FromNm - j.ToNm <= JoinedNm);
            if (i < 0) joined.Add(w);
            else joined[i] = joined[i] with
            {
                ToNm = Math.Max(joined[i].ToNm, w.ToNm), Until = joined[i].Until > w.Until ? joined[i].Until : w.Until,
                TopFt = joined[i].TopFt is { } a && w.TopFt is { } b ? Math.Max(a, b) : null,
            };
        }
        return joined;
    }
}
