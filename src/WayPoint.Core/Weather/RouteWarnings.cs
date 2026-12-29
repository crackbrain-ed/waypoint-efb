using WayPoint.Core.Plans;

namespace WayPoint.Core.Weather;

/// <summary>A stretch of the planned route that a warning covers at the planned level, at the time the aircraft is to be there.</summary>
/// <param name="Near">The waypoint nearest to where it begins; null on a route without one.</param>
/// <param name="FromNm">Along the route, from its start.</param>
/// <param name="At">When the aircraft is to be there: by the plan, or by the take-off that was asked for.</param>
/// <param name="TopFt">Null where the warning names no upper level.</param>
/// <param name="LevelTold">False: the warning names no level at all, so whether it is at the aircraft's own is not known.</param>
public sealed record RouteWarning(string Kind, string? Near, double FromNm, double ToNm, DateTimeOffset At, DateTimeOffset Until, double? TopFt, bool LevelTold = true);

/// <summary>A warning that lies on the route by place and planned level, whatever the time the plan has the aircraft there.</summary>
/// <param name="Near">The waypoint nearest to where it begins; null on a route without one.</param>
/// <param name="Until">When the warning itself is over.</param>
public sealed record LyingWarning(string Kind, string? Near, double FromNm, double ToNm, DateTimeOffset From, DateTimeOffset Until, double? TopFt, bool LevelTold);

public static class RouteWarnings
{
    /// <summary>The route is looked at every few miles: a stretch may begin and end this much beyond the points found in it.</summary>
    public const double EdgeNm = 3;

    /// <summary>Points of one warning this far apart are one stretch: the route runs along an edge.</summary>
    private const double JoinedNm = 30;

    /// <summary>A level the plan doesn't give is no reason to leave a warning out.</summary>
    private static bool Holds(AreaWarning w, PlanRoute.PlannedPoint p) => !(p.AltitudeFt < w.FromFt) && !(p.AltitudeFt > w.ToFt) && WarningDocument.Holds(w.Area, p.Lat, p.Lon);

    /// <summary>Of all that were read, the few that lie somewhere on the route.</summary>
    public static IReadOnlyList<AreaWarning> Touching(PlanSummary plan, IReadOnlyList<AreaWarning> warnings)
    {
        var points = PlanRoute.Planned(plan);
        return [.. warnings.Where(w => points.Any(p => Holds(w, p)))];
    }

    /// <summary>All that lie on the route, in the order the aircraft meets them. The caller leaves out what is over.</summary>
    public static IReadOnlyList<LyingWarning> Lying(PlanSummary plan, IReadOnlyList<AreaWarning> warnings)
    {
        var points = PlanRoute.Planned(plan);
        List<LyingWarning> found = [];
        foreach (var w in warnings)
        {
            LyingWarning? open = null;
            foreach (var p in points.Where(p => Holds(w, p)))
            {
                if (open is not null && p.Nm - open.ToNm <= JoinedNm) { open = open with { ToNm = p.Nm }; continue; }
                if (open is not null) found.Add(open);
                open = new(w.Kind, p.NearIdent, p.Nm, p.Nm, w.From, w.To, w.ToFt, w.LevelTold);
            }
            if (open is not null) found.Add(open);
        }
        // Given twice, or in areas that touch, it is one line; with other times or another level it is another warning.
        List<LyingWarning> joined = [];
        foreach (var w in found.OrderBy(w => w.FromNm).ThenBy(w => w.Kind, StringComparer.Ordinal))
        {
            var i = joined.FindLastIndex(j => (j.Kind, j.From, j.Until, j.TopFt, j.LevelTold) == (w.Kind, w.From, w.Until, w.TopFt, w.LevelTold) && w.FromNm - j.ToNm <= JoinedNm);
            if (i < 0) joined.Add(w);
            else joined[i] = joined[i] with { ToNm = Math.Max(joined[i].ToNm, w.ToNm) };
        }
        return joined;
    }

    /// <summary>In the order the aircraft meets them. Null when the plan can't place or time them.</summary>
    /// <param name="takeOff">Null: the plan's.</param>
    public static IReadOnlyList<RouteWarning>? On(PlanSummary plan, IReadOnlyList<AreaWarning> warnings, DateTimeOffset? takeOff = null)
    {
        if ((takeOff ?? plan.Times.EstOff) is not { } off) return null;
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
                open = new(warning.Kind, p.NearIdent, p.Nm, p.Nm, at, at, warning.ToFt, warning.LevelTold);
            }
            if (open is not null) found.Add(open);
        }
        // A warning whose level is told says more than one over the same stretch without.
        found.RemoveAll(w => !w.LevelTold && found.Any(k => k.LevelTold && k.Kind == w.Kind && k.FromNm <= w.ToNm && k.ToNm >= w.FromNm));
        // Two warnings of one kind over the same stretch are one line, up to the higher of their levels.
        List<RouteWarning> joined = [];
        foreach (var w in found.OrderBy(w => w.FromNm).ThenBy(w => w.Kind, StringComparer.Ordinal))
        {
            var i = joined.FindLastIndex(j => j.Kind == w.Kind && j.LevelTold == w.LevelTold && w.FromNm - j.ToNm <= JoinedNm);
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
