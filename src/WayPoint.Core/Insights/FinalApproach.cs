using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>
/// The approach that ended in the touchdown: walking back from the contact, it begins after the last climb of more
/// than <see cref="ScoreDraft.GoAroundClimbFt"/> above a lower point, or <see cref="ApproachNm"/> flown before it.
/// Heights are above the recorded altitude at wheel contact, never above the terrain.
/// </summary>
public sealed class FinalApproach
{
    public const double ApproachNm = 10;

    public sealed record Point(TrackRow Row, double HeightFt, double DistanceNm);

    /// <summary>Unpaused rows with an altitude, oldest first; the last one is the contact.</summary>
    public required IReadOnlyList<Point> Points { get; init; }

    public static FinalApproach? From(IReadOnlyList<TrackRow> rows, DateTimeOffset contact)
    {
        var end = -1;
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].At <= contact) end = i;
        if (end < 0 || rows[end].Sample.AltitudeFt is not { } field) return null;

        var climb = ScoreDraft.Current.GoAroundClimbFt;
        List<Point> points = [];
        var (distance, highest, top) = (0d, double.MinValue, 0);
        TrackRow? later = null;
        for (var i = end; i >= 0; i--)
        {
            var row = rows[i];
            if (row.Paused || row.Sample.AltitudeFt is not { } altitude) continue;
            if (later is { Sample: { Latitude: { } lat1, Longitude: { } lon1 } } && row.Sample is { Latitude: { } lat, Longitude: { } lon })
                distance += Geo.DistanceNm(lat, lon, lat1, lon1);
            if (distance > ApproachNm) break;
            if (altitude < highest - climb)
            {
                // Everything before the top of that climb belongs to what came before.
                points.RemoveRange(top + 1, points.Count - top - 1);
                break;
            }
            if (altitude > highest) (highest, top) = (altitude, points.Count);
            points.Add(new(row, altitude - field, distance));
            later = row;
        }
        points.Reverse();
        return new() { Points = points };
    }

    /// <summary>The indicated speed at the wheel contact, to a tenth of a knot.</summary>
    public double? ContactSpeedKt => Points.Count == 0 ? null : One(Points[^1].Row.Sample.IndicatedSpeedKt);

    private static double? One(double? value) => value is { } v ? Math.Round(v, 1) : null;

    /// <returns>The index of the last point at which the gate was crossed going down, or null.</returns>
    public int? Crossing(double feet)
    {
        for (var i = Points.Count - 1; i > 0; i--)
            if (Points[i - 1].HeightFt > feet && Points[i].HeightFt <= feet) return i;
        return null;
    }

    public const string Method = "approach 1";
    /// <summary>A point every so many miles, and how far from it a sample may be.</summary>
    private const double StepNm = 0.25, NearNm = 0.15;

    /// <summary>The flight's approach on fixed distances, 41 at most, so that several lie on one axis.</summary>
    public static ApproachRecord Record(IReadOnlyList<TrackRow> rows, DateTimeOffset? touchdown, string noTouchdown)
    {
        static ApproachRecord None(string reason) => new(Method, reason, null, null, null, []);
        if (touchdown is not { } contact) return None(noTouchdown);
        if (From(rows, contact) is not { Points: { Count: > 1 } points } final) return None(Reasons.NotRecorded);

        var flaps = FlightMetrics.Undriven(rows, s => s.FlapsIndex);
        var gear = FlightMetrics.Undriven(rows, s => s.GearDown);
        List<Session.ApproachPoint> kept = [];
        var (at, starts) = (0, Math.Min(ApproachNm, points[0].DistanceNm));
        for (var step = (int)Math.Floor((starts + NearNm) / StepNm); step >= 0; step--)
        {
            var distance = step * StepNm;
            while (at + 1 < points.Count && Math.Abs(points[at + 1].DistanceNm - distance) <= Math.Abs(points[at].DistanceNm - distance)) at++;
            var (point, s) = (points[at], points[at].Row.Sample);
            kept.Add(Math.Abs(point.DistanceNm - distance) > NearNm ? new(distance, null, null, null, null, null)
                : new(distance, Math.Round(point.HeightFt), One(s.IndicatedSpeedKt), One(-s.VerticalSpeedFpm),
                    flaps is null ? s.FlapsIndex : null, gear is null ? s.GearDown : null));
        }
        return new(Method, null, final.ContactSpeedKt, flaps, gear, kept);
    }
}
