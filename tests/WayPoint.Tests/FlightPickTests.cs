using WayPoint.Core.Aircraft;

namespace WayPoint.Tests;

public sealed class FlightPickTests
{
    private static DateTimeOffset Z(int h, int m, int day = 10) => new(2026, 1, day, h, m, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(10, 0, 10, 40)]
    [InlineData(10, 1, 10, 45)]
    [InlineData(10, 5, 10, 45)]
    [InlineData(23, 50, 0, 30)]
    public void Default_departure(int h, int m, int eh, int em)
    {
        var d = FlightPick.DefaultDeparture(Z(h, m));
        Assert.Equal((eh, em), (d.Hour, d.Minute));
        Assert.Equal(TimeSpan.Zero, d.Offset);
    }

    [Fact]
    public void A_time_past_midnight_is_tomorrow() => Assert.Equal(Z(0, 30, 11), FlightPick.ParseDeparture("00:30", Z(23, 50)));

    [Fact]
    public void A_time_just_gone_is_today() => Assert.Equal(Z(23, 55, 9), FlightPick.ParseDeparture("23:55", Z(0, 5)));

    [Theory]
    [InlineData("1040")]
    [InlineData("24:00")]
    [InlineData("10:60")]
    [InlineData("")]
    [InlineData(null)]
    public void Only_hours_and_minutes_parse(string? text) => Assert.Null(FlightPick.ParseDeparture(text, Z(10, 0)));

    [Fact]
    public void Shapes()
    {
        Assert.Equal("X-EXMP", FlightPick.ParseRegistration(" x-exmp "));
        Assert.Null(FlightPick.ParseRegistration("-X"));
        Assert.Null(FlightPick.ParseRegistration("A"));
        Assert.Equal("XTWN", FlightPick.ParseType("xtwn"));
        Assert.Null(FlightPick.ParseType("A"));
        Assert.Null(FlightPick.ParseType("ABCDE"));
        Assert.Equal("", FlightPick.ParseCallsign("  "));
        Assert.Equal("XMP123", FlightPick.ParseCallsign("xmp123"));
        Assert.Null(FlightPick.ParseCallsign("X"));
        Assert.Null(FlightPick.ParseCallsign("ABCDEFGH"));
    }

    [Fact]
    public void A_callsign_splits_only_as_three_letters_and_digits()
    {
        Assert.Equal(("XMP", "123"), FlightPick.SplitCallsign("XMP123"));
        Assert.Null(FlightPick.SplitCallsign("N12AB"));
        Assert.Null(FlightPick.SplitCallsign("XMP12345"));
        Assert.Null(FlightPick.SplitCallsign(null));
    }
}
