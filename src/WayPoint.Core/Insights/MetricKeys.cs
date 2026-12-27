namespace WayPoint.Core.Insights;

/// <summary>
/// The names of a flight's values that are counted over many flights and that <see cref="FlightMetrics"/> does not
/// work out yet, or only as "can't tell". A flight without the value counts as one that can't be told.
/// </summary>
public static class MetricKeys
{
    /// <summary>Feet past the threshold.</summary>
    public const string LandingPoint = "landing.point";
    /// <summary>Feet from the centreline, plus to the right of it.</summary>
    public const string LandingCentreline = "landing.centreline";
    /// <summary>The indicated speed at the wheel contact, in knots.</summary>
    public const string LandingSpeed = "landing.speed";
}
