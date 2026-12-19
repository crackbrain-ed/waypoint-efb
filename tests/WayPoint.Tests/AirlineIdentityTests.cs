using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;

namespace WayPoint.Tests;

public sealed class AirlineIdentityTests
{
    private static FlightRow Row(string? op) => new("XEXB", "XEXA", "XAMPLE101", op, [], null, null, null, null, null, null);

    [Fact]
    public void Select_choice_wins_over_operator()
    {
        var id = AirlineIdentity.Judge(AirlineIdentity.Unknown, "Example Virtual", 2, [Row("Example Air Cargo")]);
        Assert.Equal(new("Example Virtual", "select", 2), id);
    }

    [Fact]
    public void Single_operator_names_the_airline() =>
        Assert.Equal(new("Example Virtual", "operator", null), AirlineIdentity.Judge(AirlineIdentity.Unknown, null, null, [Row("Example Virtual"), Row("example virtual")]));

    [Fact]
    public void Mixed_operators_keep_cant_tell()
    {
        Assert.Null(AirlineIdentity.Judge(AirlineIdentity.Unknown, null, null, [Row("Example Virtual"), Row("Example Air Cargo")]).Name);
        Assert.Null(AirlineIdentity.Judge(AirlineIdentity.Unknown, null, null, [Row("Example Virtual"), Row(null)]).Name);
    }

    [Fact]
    public void Kept_select_name_survives_a_list_read() =>
        Assert.Equal("Example Virtual", AirlineIdentity.Judge(new("Example Virtual", "select", 2), null, null, [Row("Example Air Cargo")]).Name);
}
