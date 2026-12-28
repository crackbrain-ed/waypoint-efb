namespace WayPoint.Core.Insights;

/// <summary>
/// How high the sun stands over a place at a time, in degrees above the horizon. The short formulas of the Astronomical Almanac, the
/// same as the page's sky in src/web/src/stage/sun.ts: within a hundredth of a degree for a century around 2000.
/// </summary>
public static class SunHeight
{
    private static readonly DateTimeOffset Epoch = new(2000, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static double Of(double latitude, double longitude, DateTimeOffset utc)
    {
        var n = (utc - Epoch).TotalDays;
        var mean = double.DegreesToRadians(357.528 + 0.9856003 * n);
        var along = double.DegreesToRadians(280.46 + 0.9856474 * n + 1.915 * Math.Sin(mean) + 0.02 * Math.Sin(2 * mean));
        var tilt = double.DegreesToRadians(23.439 - 0.0000004 * n);
        var declination = Math.Asin(Math.Sin(tilt) * Math.Sin(along));
        var ascension = Math.Atan2(Math.Cos(tilt) * Math.Sin(along), Math.Cos(along));
        var hour = double.DegreesToRadians((280.46062 + 360.98564737 * n + longitude) % 360) - ascension;
        var lat = double.DegreesToRadians(latitude);
        var up = Math.Sin(lat) * Math.Sin(declination) + Math.Cos(lat) * Math.Cos(declination) * Math.Cos(hour);
        return double.RadiansToDegrees(Math.Asin(Math.Clamp(up, -1, 1)));
    }
}
