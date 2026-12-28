using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>The flights one can be put beside, on its type alone: the newest first, six of each at most, older and later ones.</summary>
/// <param name="SameLanding">They landed at the same airport and came from another.</param>
public sealed record BesideView(IReadOnlyList<BesideFlight> SameRoute, IReadOnlyList<BesideFlight> SameLanding);
/// <param name="To">Where it landed.</param>
/// <param name="At">When it started: two of one day are told apart by it.</param>
public sealed record BesideFlight(string Id, DateOnly Date, DateTimeOffset At, string? From, string? To) : PageFlight(Id, Date, From, To);

/// <summary>The height from take-off to landing.</summary>
/// <param name="Points">In order, 120 at most, spread evenly over the time that was recorded, with the highest one among them. The last one is the landing. Empty with a <paramref name="Reason"/>.</param>
public sealed record HeightLine(IReadOnlyList<HeightPoint> Points, string? Reason);
/// <param name="Minute">To the landing: 0 there, and minus before it.</param>
/// <param name="Feet">Above sea level, to 100. Null: can't tell.</param>
/// <param name="Gap">Something between the point before and this one was not recorded: no line joins them.</param>
public sealed record HeightPoint(double Minute, double? Feet, bool Gap);

/// <summary>What a flight is put beside. Pure.</summary>
public static class Beside
{
    /// <param name="rows">Oldest first.</param>
    public static BesideView Of(IReadOnlyList<BookRow> rows, BookRow row)
    {
        IReadOnlyList<BesideFlight> Newest(Func<BookRow, bool> fits) => rows.Reverse().Where(r => !ReferenceEquals(r, row) && fits(r)).Take(InsightsRules.BesideFlights)
            .Select(r => new BesideFlight(r.Flight.Id, r.Date, r.Flight.At, r.Flight.Departure, r.End)).ToList();
        return new(Newest(r => SameRoute.Is(row, r)),
            row is not { Flight.Departure: { } from, End: { } end, Aircraft: { } type } ? [] : Newest(r => r.End == end && r.Aircraft == type && r.Flight.Departure is { } other && other != from));
    }

    public static HeightLine HeightOf(IReadOnlyList<TrackRow> track, DateTimeOffset? takeOff, DateTimeOffset? landed)
    {
        if (takeOff is not { } off) return new([], Reasons.NoTakeOff);
        if (landed is not { } on || on <= off) return new([], Reasons.NoTimes);
        var rows = track.Where(r => r.At >= off && r.At <= on).ToList();
        if (rows.All(r => r.Sample.AltitudeFt is null)) return new([], Reasons.NotRecorded);

        // The seconds recorded up to each row: the time of a break counts for nothing, so a flight that was broken off for days keeps its points.
        static bool Broken(DateTimeOffset from, DateTimeOffset to) => (to - from).TotalSeconds > FlightMoments.SampleSeconds;
        var recorded = new double[rows.Count];
        for (var i = 1; i < rows.Count; i++) recorded[i] = recorded[i - 1] + (Broken(rows[i - 1].At, rows[i].At) ? 0 : (rows[i].At - rows[i - 1].At).TotalSeconds);
        var unseen = Broken(rows[^1].At, on);
        // One every six seconds at most: they are told to a tenth of a minute.
        var steps = Math.Clamp((int)(recorded[^1] / 6), 2, InsightsRules.HeightPoints - (unseen ? 2 : 1));
        var picked = new int[steps + 1];
        for (int k = 1, i = 0; k < steps; k++)
        {
            while (recorded[i] < recorded[^1] * k / steps) i++;
            picked[k] = i;
        }
        picked[steps] = rows.Count - 1;
        // The highest one takes the place of the point nearest to it, never that of the first or the last.
        var highest = Enumerable.Range(0, rows.Count).MaxBy(i => rows[i].Sample.AltitudeFt ?? double.MinValue);
        if (!picked.Any(i => rows[i].Sample.AltitudeFt == rows[highest].Sample.AltitudeFt))
            picked[recorded[^1] > 0 ? Math.Clamp((int)Math.Round(recorded[highest] / recorded[^1] * steps), 1, steps - 1) : 1] = highest;

        List<HeightPoint> points = [];
        var before = 0;
        foreach (var at in picked.Order().Distinct())
        {
            var gap = Enumerable.Range(before + 1, at - before).Any(i => Broken(rows[i - 1].At, rows[i].At));
            points.Add(new(Math.Round((rows[at].At - on).TotalMinutes, 1, MidpointRounding.AwayFromZero) + 0.0, FlightMoments.ToHundred(rows[at].Sample.AltitudeFt), gap));
            before = at;
        }
        if (unseen) points.Add(new(0, null, true));
        else points[^1] = points[^1] with { Minute = 0 };
        return new(points, null);
    }
}
