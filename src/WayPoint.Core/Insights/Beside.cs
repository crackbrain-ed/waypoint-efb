using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>The flights one can be put beside, on its type alone: the newest first, six of each at most, older and later ones.</summary>
/// <param name="SameLanding">They landed at the same airport and came from another.</param>
public sealed record BesideView(IReadOnlyList<BesideFlight> SameRoute, IReadOnlyList<BesideFlight> SameLanding);
/// <param name="To">Where it landed.</param>
public sealed record BesideFlight(string Id, DateOnly Date, string? From, string? To) : PageFlight(Id, Date, From, To);

/// <summary>The height from take-off to landing.</summary>
/// <param name="Points">In order and evenly in time, 120 at most; the last one is the landing. Empty with a <paramref name="Reason"/>.</param>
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
            .Select(r => new BesideFlight(r.Flight.Id, r.Date, r.Flight.Departure, r.End)).ToList();
        return new(Newest(r => SameRoute.Is(row, r)),
            row is not { Flight.Departure: { } from, End: { } end, Aircraft: { } type } ? [] : Newest(r => r.End == end && r.Aircraft == type && r.Flight.Departure is { } other && other != from));
    }

    public static HeightLine HeightOf(IReadOnlyList<TrackRow> track, DateTimeOffset? takeOff, DateTimeOffset? landed)
    {
        if (takeOff is not { } off) return new([], Reasons.NoTakeOff);
        if (landed is not { } on || on <= off) return new([], Reasons.NoTimes);
        var minutes = (on - off).TotalMinutes;
        // Told to a tenth of a minute: no two points say the same one.
        var steps = Math.Clamp((int)(minutes * 10), 1, InsightsRules.HeightPoints - 1);
        List<HeightPoint> points = [];
        var before = -1;
        for (var i = 0; i <= steps; i++)
        {
            var left = minutes * (steps - i) / steps;
            var at = on.AddMinutes(-left);
            var newest = FlightMoments.Newest(track, at);
            double? feet = newest >= 0 && (at - track[newest].At).TotalSeconds <= FlightMoments.SampleSeconds ? FlightMoments.ToHundred(track[newest].Sample.AltitudeFt) : null;
            var gap = false;
            for (var k = Math.Max(before, 0) + 1; i > 0 && k <= newest; k++) gap |= (track[k].At - track[k - 1].At).TotalSeconds > FlightMoments.SampleSeconds;
            points.Add(new(Math.Round(0 - left, 1, MidpointRounding.AwayFromZero) + 0.0, feet, gap));
            before = newest;
        }
        return points.All(p => p.Feet is null) ? new([], Reasons.NotRecorded) : new(points, null);
    }
}
