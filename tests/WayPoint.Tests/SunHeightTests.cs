using WayPoint.Core.Insights;

namespace WayPoint.Tests;

public class SunHeightTests
{
    /// <summary>Sunrise and sunset as the almanac's tables have them: the sun then stands 0.833 degrees under the horizon.</summary>
    [Theory]
    [InlineData(0, 0, "2026-03-20T06:04Z")]
    [InlineData(60, 0, "2026-06-21T21:28Z")]
    [InlineData(60.17, 24.94, "2026-12-21T07:24Z")]
    [InlineData(60.17, 24.94, "2026-12-21T13:13Z")]
    public void At_the_sunrise_and_sunset_of_the_tables_the_sun_is_on_the_horizon(double lat, double lon, string utc) =>
        Assert.InRange(SunHeight.Of(lat, lon, DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture)), -0.833 - 0.5, -0.833 + 0.5);
}
