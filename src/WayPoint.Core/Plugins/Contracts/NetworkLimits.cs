namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// What is taken of a flying network's answer, and no more. The core holds what a plugin gives it to this: a list that is longer
/// is no answer, an entry that is out of bounds is left out, and so is a value of the pilot's own.
/// </summary>
public static class NetworkLimits
{
    public const int MostOnline = 50_000, MostStations = 10_000, MostAtis = 5_000, MostFilings = 20_000, MostFlights = 20_000, MostEvents = 300;
    /// <summary>Of a callsign or a station's name, of a code or a frequency, of a route, and of an ATIS.</summary>
    public const int LongestName = 40, LongestCode = 20, LongestRoute = 8_000, LongestAtis = 16_000;
    /// <summary>Of an event. A longer text is cut.</summary>
    public const int LongestEventName = 120, LongestEventText = 400, LongestLink = 2_000;
    /// <summary>Far above any real event. One with more is left out: cut, it would say too little.</summary>
    public const int MostPlacesOfAnEvent = 5_000;
    public const int MostOutlines = 200, MostAreas = 5_000, FewestCorners = 3, MostCorners = 100_000;
    public const double MostHours = 1_000_000;

    /// <summary>False for what is no number too.</summary>
    public static bool In(double value, double least, double most) => value >= least && value <= most;
}
