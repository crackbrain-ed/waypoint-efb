using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>
/// The approach that ended in the touchdown: walking back from the contact, it begins after the last climb of more
/// than <see cref="ScoreDraft.GoAroundClimbFt"/> above a lower point, or <see cref="ApproachNm"/> flown before it.
/// Heights are above the recorded altitude at wheel contact, never above the terrain.
/// </summary>
internal sealed class FinalApproach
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

    /// <returns>The index of the last point at which the gate was crossed going down, or null.</returns>
    public int? Crossing(double feet)
    {
        for (var i = Points.Count - 1; i > 0; i--)
            if (Points[i - 1].HeightFt > feet && Points[i].HeightFt <= feet) return i;
        return null;
    }
}
