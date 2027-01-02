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

    /// <summary>Now is a minute of 10 January in UTC; expected is the day and time in UTC, "unclear", or nothing where no time can be read.</summary>
    [Theory]
    [InlineData("10:10", "time", 0, "10:00", "10 10:10")]
    [InlineData("12:10", "time", 120, "10:00", "10 10:10")]
    [InlineData("2026-01-10T10:10", "datetime-local", 0, "10:00", "10 10:10")]
    [InlineData("2026-01-11 00:05", "text", 0, "23:55", "11 00:05")]
    // Over midnight without a day, on either side of it, also in the form's own zone.
    [InlineData("00:05", "time", 0, "23:55", "11 00:05")]
    [InlineData("23:50", "time", 0, "00:02", "9 23:50")]
    [InlineData("00:05", "time", 120, "21:55", "10 22:05")]
    // Hours ahead is the form's word; gone for hours, or days away, is no time to leave at.
    [InlineData("23:30", "time", 0, "06:00", "10 23:30")]
    [InlineData("08:00", "time", 0, "10:00", "unclear")]
    [InlineData("2026-01-10T08:00", "datetime-local", 0, "10:00", "unclear")]
    [InlineData("2026-01-12T10:10", "datetime-local", 0, "10:00", "unclear")]
    [InlineData("0001-01-01T00:00", "datetime-local", 120, "10:00", "unclear")]
    [InlineData("", "time", 0, "10:00", null)]
    [InlineData("T", "datetime-local", 0, "10:00", null)]
    [InlineData("10.10", "text", 0, "10:00", null)]
    [InlineData("10:10", "number", 0, "10:00", null)]
    public void The_forms_own_time_has_its_day(string shown, string kind, int zone, string now, string? expected)
    {
        var at = FormTime.Own(shown, kind, TimeSpan.FromMinutes(zone), DateTimeOffset.Parse($"2026-01-10T{now}:00Z"), out var unclear);
        Assert.Equal(expected, unclear ? "unclear" : at?.ToString("d HH:mm", System.Globalization.CultureInfo.InvariantCulture));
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
