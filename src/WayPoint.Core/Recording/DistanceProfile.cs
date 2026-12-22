using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Recording;

/// <summary>A point of an altitude-over-distance line: nautical miles along the line, and the height there.</summary>
public sealed record DistancePoint(double AlongNm, int? AltitudeFt);

/// <summary>The flown, planned and real lines as altitude over distance along each line's own path. Pure.</summary>
public static class DistanceProfile
{
    private const double AtAirportNm = 1;

    /// <summary>A step past a gap or jump adds no distance and breaks the line there (a null altitude).</summary>
    public static IReadOnlyList<DistancePoint> Flown(IReadOnlyList<TrackRow> rows, int maxPoints = 400) =>
        Walk(rows.Where(r => r.Sample is { Latitude: not null, Longitude: not null })
            .Select(r => (r.At, r.Sample.Latitude!.Value, r.Sample.Longitude!.Value, r.Sample.AltitudeFt is { } a ? (int?)(int)Math.Round(a) : null)), maxPoints);

    public static IReadOnlyList<DistancePoint> Real(IReadOnlyList<RealTrackPoint> track, int maxPoints = 400) =>
        Walk(track.OrderBy(p => p.At).Select(p => (p.At, p.Lat, p.Lon, p.AltitudeFt)), maxPoints);

    /// <summary>The plan's fixes, with the airports at both ends when more than 1 nm from the first and last fix.</summary>
    public static IReadOnlyList<DistancePoint> Plan(PlanSummary plan)
    {
        List<PlanFix> fixes = [.. plan.Fixes];
        if (fixes.Count == 0) return [];
        if (plan.Origin is { Lat: { } oy, Lon: { } ox } && Geo.DistanceNm(oy, ox, fixes[0].Lat, fixes[0].Lon) > AtAirportNm)
            fixes.Insert(0, new(plan.Origin.Icao, oy, ox, 0, 0, 0));
        if (plan.Destination is { Lat: { } dy, Lon: { } dx } && Geo.DistanceNm(dy, dx, fixes[^1].Lat, fixes[^1].Lon) > AtAirportNm)
            fixes.Add(new(plan.Destination.Icao, dy, dx, 0, null, null));
        var along = Geo.Along([.. fixes.Select(f => (f.Lat, f.Lon))]);
        return [.. fixes.Select((f, i) => new DistancePoint(along[i], f.AltitudeFt is { } a ? (int)Math.Round(a) : null))];
    }

    private static IReadOnlyList<DistancePoint> Walk(IEnumerable<(DateTimeOffset At, double Lat, double Lon, int? Alt)> points, int maxPoints)
    {
        List<DistancePoint> line = [];
        (DateTimeOffset At, double Lat, double Lon)? from = null;
        var along = 0d;
        foreach (var (at, lat, lon, alt) in points)
        {
            if (from is { } f)
            {
                var leg = Geo.DistanceNm(f.Lat, f.Lon, lat, lon);
                if (FlightFigures.IsBreak((at - f.At).TotalSeconds, leg)) line.Add(new DistancePoint(along, null));
                else along += leg;
            }
            from = (at, lat, lon);
            line.Add(new DistancePoint(along, alt));
        }
        return Thin(line, maxPoints);
    }

    /// <summary>Every nth point, the first and the last always kept.</summary>
    private static IReadOnlyList<DistancePoint> Thin(List<DistancePoint> line, int most)
    {
        if (line.Count <= most || most < 2) return line;
        var step = (line.Count - 1) / (double)(most - 1);
        var kept = Enumerable.Range(0, most).Select(i => line[(int)Math.Round(i * step)]).ToList();
        kept[^1] = line[^1];
        return kept;
    }
}
