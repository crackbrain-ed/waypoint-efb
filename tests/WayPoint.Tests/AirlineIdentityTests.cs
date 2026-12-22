using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;

using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

public sealed class AirlineIdentityTests
{
    private static FlightRow Row(string? op) => new("XEXB", "XEXA", "XAMPLE101", op, [], null, null, null, null, null, null);

    internal static readonly AirlineCard[] Two = [new("901", "Example Air", "XEXA", "EXA0000"), new("902", "Sample Air", "XEXB", "EXB0001")];

    [Fact]
    public void The_header_in_upper_case_marks_a_card_in_lower_case_current()
    {
        AirlineCard[] lower = [new("901", "Example Air", "XEXA", "exa0000"), new("902", "Sample Air", "XEXB", "exb0001")];
        var id = AirlineIdentity.Judge(lower, null, "EXB0001", []);
        Assert.Equal(("Sample Air", "select"), (id.Name, id.From));
        Assert.Equal([false, true], id.List!.Select(c => c.Current));
    }

    [Fact]
    public void The_current_card_wins_over_the_operator()
    {
        var id = AirlineIdentity.Judge(Two, null, "EXB0001", [Row("Example Air Cargo")]);
        Assert.Equal(new AirlineIdentity("Sample Air", "select", 2)
        {
            List = [new("901", "Example Air", "XEXA", false), new("902", "Sample Air", "XEXB", true)],
        }, id);
    }

    [Fact]
    public void Single_operator_names_the_airline() =>
        Assert.Equal(new("Example Virtual", "operator", null), AirlineIdentity.Judge(null, null, null, [Row("Example Virtual"), Row("example virtual")]));

    [Fact]
    public void Mixed_operators_keep_cant_tell()
    {
        Assert.Null(AirlineIdentity.Judge(null, null, null, [Row("Example Virtual"), Row("Example Air Cargo")]).Name);
        Assert.Null(AirlineIdentity.Judge(null, null, null, [Row("Example Virtual"), Row(null)]).Name);
    }

    [Fact]
    public void Without_a_current_card_the_operator_names_it_and_none_is_marked()
    {
        var id = AirlineIdentity.Judge(Two, null, "EXC0002", [Row("Example Air Cargo")]);
        Assert.Equal(("Example Air Cargo", "operator", 2), (id.Name, id.From, id.Choices));
        Assert.All(id.List!, c => Assert.False(c.Current));
    }

    [Fact]
    public void A_reason_comes_only_without_a_list() =>
        Assert.Equal((null, "noPick"), (AirlineIdentity.Judge(null, "noPick", "EXA0000", []).List, AirlineIdentity.Judge(null, "noPick", "EXA0000", []).Why));
}
