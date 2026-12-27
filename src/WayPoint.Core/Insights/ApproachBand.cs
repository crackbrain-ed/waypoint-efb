using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <param name="Flights">Of the range; an approach that was not recorded is in neither lane.</param>
/// <param name="ToGo">Of them, those not read yet.</param>
public sealed record BandOfApproaches(string Range, int Flights, int ToGo, BandLane Height, BandLane Speed);
/// <param name="Approaches">The approaches with a line in it. No points while they are too few for a band.</param>
public sealed record BandLane(int Approaches, IReadOnlyList<BandPoint> Points);
/// <param name="From">Feet over a 3 degree path, or knots over the flight's own touchdown speed. Null, as <paramref name="To"/>: too few have a value there.</param>
public sealed record BandPoint(double Nm, double? From, double? To);

/// <summary>Where the approaches of a longer range were, by the rule the page has for the usual of twenty (usualOf in approach.ts).</summary>
public static class ApproachBand
{
    private static readonly double FeetPerNm = Math.Tan(3 * Math.PI / 180) * 6076.12;

    /// <param name="flights">Of the range. Read with no approach: it can't be read.</param>
    public static BandOfApproaches Of(string range, IEnumerable<(bool Read, ApproachRecord? Approach)> flights)
    {
        SortedDictionary<double, List<double>> height = [], speed = [];
        var (count, toGo, high, fast) = (0, 0, 0, 0);
        foreach (var (read, approach) in flights)
        {
            count++;
            if (!read) toGo++;
            if (approach is not { } a) continue;
            high += Add(height, a.Points.Where(p => p.HeightFt is not null).Select(p => (p.DistanceNm, p.HeightFt!.Value - p.DistanceNm * FeetPerNm)).ToList());
            if (a.TouchdownSpeedKt is { } own && a.Points.Any(p => p.SpeedKt is not null))
                fast += Add(speed, [.. a.Points.Where(p => p.DistanceNm > 0 && p.SpeedKt is not null).Select(p => (p.DistanceNm, p.SpeedKt!.Value - own)), (0, 0)]);
        }
        return new(range, count, toGo, Lane(high, height), Lane(fast, speed));
    }

    // One value alone is no line.
    private static int Add(SortedDictionary<double, List<double>> at, List<(double Nm, double Value)> line)
    {
        if (line.Count < 2) return 0;
        foreach (var (nm, value) in line)
        {
            if (!at.TryGetValue(nm, out var values)) at[nm] = values = [];
            values.Add(value);
        }
        return 1;
    }

    private static BandLane Lane(int approaches, SortedDictionary<double, List<double>> at) => new(approaches, approaches < InsightsRules.UsualFrom ? [] : at.Reverse().Select(p =>
    {
        var (nm, values) = p;
        if (values.Count < InsightsRules.UsualFrom) return new BandPoint(nm, null, null);
        values.Sort();
        var drop = values.Count < InsightsRules.UsualWindow ? InsightsRules.UsualDrop : InsightsRules.UsualDropFull;
        return new BandPoint(nm, Math.Round(values[drop], 1), Math.Round(values[^(drop + 1)], 1));
    }).ToList());
}
