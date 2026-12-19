using WayPoint.Core.Network;

namespace WayPoint.Tests;

public sealed class AtisRunwayTests
{
    [Theory]
    [InlineData("RUNWAY IN USE 16.", "16", "16")]
    [InlineData("RWY 16.", "16", "16")]
    [InlineData("RUNWAY 16 IN USE.", "16", "16")]
    [InlineData("LANDING RUNWAY 34.", "34", "")]
    [InlineData("ARRIVAL RWY 34. DEPARTURE RWY 16.", "34", "16")]
    [InlineData("LDG AND DEP RWY 09L.", "09L", "09L")]
    [InlineData("DEPARTING RUNWAYS 25L AND 25R.", "", "25L 25R")]
    [InlineData("RUNWAYS IN USE 25L, 25R.", "25L 25R", "25L 25R")]
    [InlineData("TAKE OFF RUNWAY 07.", "", "07")]
    [InlineData("LANDING RUNWAY 34. RUNWAY IN USE 16.", "34", "16")]
    [InlineData("RWY 27 CLOSED.", "", "")]
    [InlineData("LANDING RWY 27 NOT IN USE.", "", "")]
    [InlineData("RWY 09. RWY 27.", "", "")]
    [InlineData("ARRIVAL RUNWAY 16. ARRIVAL RUNWAY 34.", "", "")]
    [InlineData("TAXIWAY 16 CLOSED. EXPECT VECTORS.", "", "")]
    [InlineData("RUNWAY 99 IN USE.", "", "")]
    [InlineData("", "", "")]
    public void Only_a_plain_form_names_a_runway(string text, string landing, string departure)
    {
        var read = AtisRunway.Read(text);
        Assert.Equal((landing, departure), (string.Join(' ', read.Landing), string.Join(' ', read.Departure)));
    }
}
