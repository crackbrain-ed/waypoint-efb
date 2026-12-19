using WayPoint.Core.Booking;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class FormTimeTests
{
    // T0 is 10 Jan 2026 10:00 UTC.
    private static readonly DateTimeOffset Departure = At(3600);

    [Theory]
    [InlineData("UTC", 0)]
    [InlineData("z", 0)]
    [InlineData("Zulu", 0)]
    [InlineData("GMT+2", 120)]
    [InlineData("UTC-05:30", -330)]
    public void A_zone_gives_its_offset(string zone, int minutes) => Assert.Equal(TimeSpan.FromMinutes(minutes), FormTime.Offset([zone]));

    [Fact]
    public void No_zone_or_two_that_disagree_cannot_be_told()
    {
        Assert.Null(FormTime.Offset([]));
        Assert.Null(FormTime.Offset(["UTC", "UTC+1"]));
        Assert.Null(FormTime.Offset(["local"]));
        Assert.Null(FormTime.Offset(["UTC+99"]));
        Assert.Equal(TimeSpan.Zero, FormTime.Offset(["UTC", "Z"]));
    }

    [Fact]
    public void The_time_is_typed_in_the_fields_own_zone_and_form()
    {
        var two = TimeSpan.FromHours(2);
        Assert.Equal("13:00", FormTime.ToType(Departure, "time", two, At(0)));
        Assert.Equal("11:00", FormTime.ToType(Departure, "text", TimeSpan.Zero, At(0)));
        Assert.Equal("2026-01-10T11:00", FormTime.ToType(Departure, "datetime-local", TimeSpan.Zero, At(0)));
        Assert.Null(FormTime.ToType(Departure, "number", TimeSpan.Zero, At(0)));
        // Across midnight in that zone a time without a day can't be told.
        Assert.Null(FormTime.ToType(Departure, "time", TimeSpan.FromHours(13), At(0)));
        Assert.Equal("2026-01-11T00:00", FormTime.ToType(Departure, "datetime-local", TimeSpan.FromHours(13), At(0)));
    }

    [Theory]
    [InlineData("11:00", "time", true)]
    [InlineData("11:00:00", "time", true)]
    [InlineData("11:01", "time", false)]
    [InlineData("2026-01-10T11:00", "datetime-local", true)]
    [InlineData("2026-01-11T11:00", "datetime-local", false)]
    [InlineData("2026-01-10 11:00", "text", true)]
    [InlineData("11:00", "text", true)]
    [InlineData("11.00", "text", false)]
    [InlineData("", "time", false)]
    public void Shown_and_flight_are_compared_to_the_minute(string shown, string kind, bool same) =>
        Assert.Equal(same, FormTime.Same(shown, kind, TimeSpan.Zero, Departure, At(0)));
}
