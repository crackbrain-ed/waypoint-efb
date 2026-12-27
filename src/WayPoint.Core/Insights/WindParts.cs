using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Insights;

/// <summary>
/// A wind against the way flown. Both are from true north: the recorded heading is magnetic and is never asked. Along is plus from
/// behind, across is plus from the left. Pure.
/// </summary>
public static class WindParts
{
    /// <summary>Two places nearer than this say nothing of the way between them.</summary>
    internal const double CourseNm = 0.1;
    /// <summary>The way flown is looked at so long before and after a moment, over no silence longer than the other.</summary>
    private const double CourseSeconds = 15, SilenceSeconds = 10;

    /// <param name="from">Where the wind comes from, and <paramref name="course"/> where the way goes, in degrees from true north.</param>
    public static double Along(double from, double speed, double course) => FlightMetrics.Along(from, speed, course);

    public static double Across(double from, double speed, double course) => speed * -Math.Sin((from - course) * Math.PI / 180);

    /// <summary>The row was flown, or rolled, and says where.</summary>
    internal static bool Placed(TrackRow row) => row is { Paused: false, Sample: { Slew: not true, Latitude: not null, Longitude: not null } };

    /// <summary>The way flown at a row, from true north, by the places about 30 seconds apart around it. Null when they are too near.</summary>
    /// <param name="placed">Rows that are all <see cref="Placed"/>, in order.</param>
    internal static double? Course(IReadOnlyList<TrackRow> placed, int k)
    {
        var (a, b) = (k, k);
        while (a > 0 && (placed[a].At - placed[a - 1].At).TotalSeconds <= SilenceSeconds && (placed[k].At - placed[a - 1].At).TotalSeconds <= CourseSeconds) a--;
        while (b + 1 < placed.Count && (placed[b + 1].At - placed[b].At).TotalSeconds <= SilenceSeconds && (placed[b + 1].At - placed[k].At).TotalSeconds <= CourseSeconds) b++;
        var (s, e) = (placed[a].Sample, placed[b].Sample);
        return Geo.DistanceNm(s.Latitude!.Value, s.Longitude!.Value, e.Latitude!.Value, e.Longitude!.Value) > CourseNm
            ? Geo.BearingDeg(s.Latitude.Value, s.Longitude.Value, e.Latitude.Value, e.Longitude.Value) : null;
    }
}
