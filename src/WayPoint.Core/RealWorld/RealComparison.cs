using System.Globalization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.RealWorld;

/// <summary>What the pilot's own flight did, in the units the words use. A null is a value that could not be read.</summary>
public sealed record FlownFacts(double? AirMinutes, double? DistanceNm, double? ClimbMinutes, double? DescentMinutes, string? PlanRunwayOff, string? PlanRunwayOn);

/// <summary>
/// Five sentences on how the flight differed from the real one. Pure. The words hold durations, distances and the pilot's
/// own plan runways only: no time of day, registration, position, id or real runway ident, so they can outlive the raw rows.
/// </summary>
public static class RealComparison
{
    public static RealComparisonRecord Make(FlownFacts flown, RealFlightSummary? full, IReadOnlyList<RealTrackPoint>? track, DateTimeOffset now)
    {
        var (climb, descent) = track is { Count: > 1 } ? Tops(track) : (null, null);
        double? realAir = full?.FlightTimeSeconds is { } s ? s / 60
            : full is { TakeOff: { } t, Landed: { } l } ? (l - t).TotalMinutes
            : track is { Count: > 1 } && track.Where(p => p.AltitudeFt is > 0).ToList() is { Count: > 1 } air ? (air[^1].At - air[0].At).TotalMinutes : null;
        double? realDistance = full?.DistanceKm is { } km ? km / 1.852 : null;
        return new RealComparisonRecord(
        [
            new("airTime", Pair("In the air", flown.AirMinutes, realAir, Minutes)),
            new("distance", Pair("Distance flown", flown.DistanceNm, realDistance, Nm)),
            new("runway", Runway(flown)),
            new("climb", Pair("Time to top of climb", flown.ClimbMinutes, climb, Minutes)),
            new("descent", Pair("Time from top of descent", flown.DescentMinutes, descent, Minutes)),
        ], now);
    }

    /// <summary>Top of climb is the first airborne point within 500 ft of the highest; top of descent the last such point.</summary>
    public static (double? ClimbMinutes, double? DescentMinutes) Tops(IReadOnlyList<RealTrackPoint> track)
    {
        var air = track.Where(p => p.AltitudeFt is > 0).ToList();
        if (air.Count < 2) return (null, null);
        var top = air.Max(p => p.AltitudeFt!.Value) - 500;
        var high = air.Where(p => p.AltitudeFt >= top).ToList();
        return ((high[0].At - air[0].At).TotalMinutes, (air[^1].At - high[^1].At).TotalMinutes);
    }

    private static string Runway(FlownFacts f)
    {
        var plan = new[] { f.PlanRunwayOff, f.PlanRunwayOn }.Where(r => r is not null).ToList();
        var ours = plan.Count == 0 ? "the plan names none" : $"plan {string.Join(", ", plan)} (plan)";
        return $"wayPoint doesn't record which runway you used; {ours}. The real flight's runways show in its summary while it is kept.";
    }

    private static string Pair(string what, double? yours, double? real, Func<double, string> say) =>
        yours is { } y && real is { } r ? $"{what}: yours {say(y)}, the real flight {say(r)}."
        : yours is { } only ? $"{what}: yours {say(only)}, the real flight's not known."
        : real is { } theirs ? $"{what}: yours not recorded, the real flight {say(theirs)}."
        : $"{what}: yours not recorded, the real flight's not known.";

    private static string Minutes(double m) => $"{Math.Round(m).ToString(CultureInfo.InvariantCulture)} min";

    private static string Nm(double d) => $"{Math.Round(d).ToString(CultureInfo.InvariantCulture)} nm";
}
