using WayPoint.Core.Aircraft;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

public sealed class PlanBookingMatchTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-01-10T10:00:00Z");

    private static PlanSummary Plan(string? callsign = "XAMPLE101", string to = "XEXB", string? type = "XTWN", string? reg = "X-EXMP") => new(
        "1", null, Now, "kgs", new("XEXA", null, null), new(to, null, null), null, callsign, type, reg, null,
        new(null, null, null, null, null, null), new(null, null, null), null, []);

    private static FlightPick Pick(string callsign = "XAMPLE101", string reg = "X-EXMP", string? type = "XTWN") =>
        new(reg, type, null, Now, new RowKey("XEXB", callsign, "10:00"));

    private static readonly StartInfo Start = new("vamsysVatsim", "XEXA", "XEXB", Now);

    [Fact]
    public void Matches() => Assert.Empty(PlanBookingMatch.Judge(Plan(), Start, Pick()));

    [Fact]
    public void Callsign_differs()
    {
        var d = Assert.Single(PlanBookingMatch.Judge(Plan("XAMPLE102"), Start, Pick()));
        Assert.Equal(("callsign", "XAMPLE101", "XAMPLE102"), (d.Field, d.Booked, d.Planned));
    }

    [Fact]
    public void Destination_differs() =>
        Assert.Equal("to", Assert.Single(PlanBookingMatch.Judge(Plan(to: "XEXC"), Start, Pick())).Field);

    [Fact]
    public void Aircraft_type_differs() =>
        Assert.Equal("aircraft", Assert.Single(PlanBookingMatch.Judge(Plan(type: "XOTH"), Start, Pick())).Field);

    [Fact]
    public void Registration_missing_is_cant_tell()
    {
        var d = Assert.Single(PlanBookingMatch.Judge(Plan(reg: null), Start, Pick()));
        Assert.True(d.CantCompare);
        Assert.Equal("nothing", d.Planned);
    }

    [Fact]
    public void Hyphens_and_case_ignored() =>
        Assert.Empty(PlanBookingMatch.Judge(Plan("xample-101", reg: "xexmp"), Start, Pick()));
}
