using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.Vamsys;

namespace WayPoint.Tests;

/// <summary>What the airline's words become. A value that can't be told stays null.</summary>
public sealed class AirlineListTextTests
{
    // A Thursday.
    private static readonly DateTimeOffset Today = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    private static AirlineRow Row(string departs = "10:05", string? days = "Daily", params string[] zones) =>
        new("XEXB", "XEXA", "XAMPLE101", "Example Air", "XTWN, XJET", departs, "12:05", "2:00", days, [.. zones]);

    [Theory]
    [InlineData("Daily", true)]
    [InlineData("Mon, Thu", true)]
    [InlineData("Monday Tuesday", false)]
    [InlineData("1234567", null)]
    [InlineData("", null)]
    public void The_days_are_told_only_from_names(string days, bool? today) =>
        Assert.Equal(today, ListText.FliesOn(days, Today.DayOfWeek));

    [Fact]
    public void A_time_with_a_zone_gives_todays_moment()
    {
        var flight = ListText.Flight(Row(zones: "UTC"), Today);
        Assert.Equal((new DateTimeOffset(2026, 12, 17, 10, 5, 0, TimeSpan.Zero), "10:05", true), (flight.ScheduledAt, flight.Departs, flight.Today));
        Assert.Equal(["XTWN", "XJET"], flight.Types);
    }

    [Fact]
    public void A_time_without_a_zone_gives_no_scheduled_moment()
    {
        var flight = ListText.Flight(Row("10:05 local"), Today);
        Assert.Equal((null, "10:05 local"), (flight.ScheduledAt, flight.Departs));
    }

    [Fact]
    public void A_flight_of_another_day_has_no_moment() =>
        Assert.Null(ListText.Flight(Row(days: "Mon", zones: "UTC"), Today).ScheduledAt);

    [Theory]
    [InlineData("X-EXMP | Example twin", "X-EXMP", "Example twin", false)]
    [InlineData("x-othr | Example twin | booked", "X-OTHR", "Example twin", true)]
    [InlineData("X-EXMP XTWN", "X-EXMP", null, false)]
    [InlineData("X-EXMP | booked by another pilot", "X-EXMP", null, true)]
    public void An_aircraft_option_is_split_at_the_bar(string option, string registration, string? type, bool booked) =>
        Assert.Equal(new AirlineAircraft(registration, type, booked), VamsysPlugin.Aircraft(option));
}
