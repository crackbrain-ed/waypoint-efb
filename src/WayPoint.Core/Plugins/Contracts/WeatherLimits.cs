namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// What is taken of an answer about the weather, and no more. The plugin that reads the answer keeps to it, and the core holds
/// what it is given to the same.
/// </summary>
public static class WeatherLimits
{
    public const int MostForecasts = 12, MostSpells = 30, MostCodes = 6, LongestCodes = 80, MostGustKt = 200, MostClouds = 8, LongestText = 2000;
    public static readonly TimeSpan LongestSpell = TimeSpan.FromHours(48);
    /// <summary>A time of a forecast is not further from now than this.</summary>
    public static readonly TimeSpan ForecastNear = TimeSpan.FromDays(5);

    // Warnings in one list: an answer has two lists at the most, and a warning a few areas.
    public const int MostWarnings = 1500, MostAreas = 12, MostLists = 2, FewestCorners = 3, MostCorners = 400;
    public const double HighestFt = 100_000;
    /// <summary>A time of a warning is not further from now than this.</summary>
    public static readonly TimeSpan WarningNear = TimeSpan.FromDays(2);

    /// <summary>The sim's weather was written no later than this from now: a clock may be put back by a little.</summary>
    public static readonly TimeSpan WrittenAhead = TimeSpan.FromDays(1);

    /// <summary>False for what is no number too.</summary>
    public static bool In(double value, double least, double most) => value >= least && value <= most;

    public static bool Near(DateTimeOffset at, DateTimeOffset now, TimeSpan near) => (at - now).Duration() <= near;
}
