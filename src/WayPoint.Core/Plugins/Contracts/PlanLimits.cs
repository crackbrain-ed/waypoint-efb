namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// What is taken of a plan source's answer, and no more; far above any real plan. The core holds what a plugin gives it to this:
/// a plan without its id, its time or its airports, or with a list or a document that is longer, can't be read. Any other value
/// that is out of bounds is left out.
/// </summary>
public static class PlanLimits
{
    public const int LongestDocument = 32 * 1024 * 1024, MostFixes = 20_000, MostPlans = 200, MostTypes = 5_000, MostAirframes = 2_000;
    /// <summary>Of a plan's id or tag, of a callsign, a type or a runway, of an airport's or airframe's name, of a route, and of a link.</summary>
    public const int LongestId = 200, LongestCode = 40, LongestName = 200, LongestAirframe = 100, LongestRoute = 20_000, LongestLink = 40_000;
    public const int MostFilingLinks = 20;

    // Outside these a figure is not a figure: it would later break a date, a distance or the JSON.
    public const double MostSeconds = 172_800, MostMass = 5_000_000, LeastAltitude = -2_000, MostAltitude = 100_000, MostWind = 500;
    /// <summary>Of a local time against UTC, in minutes: 12 hours behind to 14 ahead.</summary>
    public const int LeastZone = -720, MostZone = 840;
    /// <summary>Less than this many.</summary>
    public const int Passengers = 10_000;
    private const long LastUnixSecond = 32_503_680_000;

    /// <summary>The value itself; null for one that is out of bounds, and for what is no number.</summary>
    public static double? Within(double? value, double least, double most) => value >= least && value <= most ? value : null;

    public static bool IsTime(long unixSeconds) => unixSeconds is > 0 and < LastUnixSecond;
    public static bool IsTime(DateTimeOffset at) => IsTime(at.ToUnixTimeSeconds());
}
