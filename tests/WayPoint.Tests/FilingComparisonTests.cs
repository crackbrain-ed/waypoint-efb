using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class FilingComparisonTests
{
    private static readonly PlanSummary Plan = Plans.Read("matching.json").Plan;
    private static readonly Filing Same = new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB XAAAC XAAAD XAAAE", At(40));

    private static FilingVerdict Judge(Filing filed, PlanSummary? plan = null) => FilingComparison.Judge(plan ?? Plan, filed);
    private static FilingVerdict Route(string filed, string? planned = null) =>
        Judge(Same with { Route = filed }, planned is null ? Plan : Plan with { Route = planned });

    [Fact]
    public void The_plan_as_filed_matches() => Assert.Equal("matches", Judge(Same).State);

    [Theory]
    [InlineData("departure", "XEXD")]
    [InlineData("arrival", "XEXD")]
    [InlineData("alternate", "XEXD")]
    [InlineData("level", "FL240")]
    [InlineData("aircraft", "XJET")]
    [InlineData("route", "XAAAB XAAAZ XAAAE")]
    public void Each_field_that_differs_is_named(string field, string value)
    {
        var filed = field switch
        {
            "departure" => Same with { Departure = value },
            "arrival" => Same with { Arrival = value },
            "alternate" => Same with { Alternate = value },
            "level" => Same with { Altitude = value },
            "aircraft" => Same with { Aircraft = value },
            _ => Same with { Route = value },
        };
        var verdict = Judge(filed);
        Assert.Equal("differs", verdict.State);
        Assert.Equal(field, Assert.Single(verdict.Differences).Field);
    }

    [Theory]
    [InlineData("FL250")]
    [InlineData("F250")]
    [InlineData("25000")]
    [InlineData("250")]
    [InlineData(" fl250 ")]
    public void A_level_is_read_in_each_of_its_forms(string level) => Assert.Equal("matches", Judge(Same with { Altitude = level }).State);

    [Theory]
    [InlineData("H/XTWN/L")]
    [InlineData("XTWN/M-SDE2")]
    [InlineData("xtwn")]
    public void The_type_is_taken_out_of_the_equipment_text(string aircraft) =>
        Assert.Equal("matches", Judge(Same with { Aircraft = aircraft }).State);

    [Theory]
    [InlineData("XAAAB XAAAC XAAAD XAAAE")]
    [InlineData("XAMPL1A XAAAB XAAAC XAAAD XAAAE XAMPL2B")]
    [InlineData("XAMPL1A.XAAAB DCT XAAAC XAAAD XAAAE.XAMPL2B")]
    [InlineData("N0450F250 XEXA/16 XAAAB XAAAC/N0440F270 XAAAD XAAAE RW34")]
    public void Procedures_runways_and_speeds_do_not_make_a_difference(string route) => Assert.Equal("matches", Route(route).State);

    [Fact]
    public void A_fix_with_digits_at_an_end_stays_part_of_the_route()
    {
        Assert.Equal("cantTell", Route("DF158 XAAAB XAAAC XAAAD XAAAE").State);
        Assert.Equal("matches", Route("DF158 XAAAB", "DF158 XAAAB").State);
        Assert.Equal("differs", Route("XAAAB", "DF158 XAAAC").State);
    }

    [Fact]
    public void One_token_more_at_an_end_can_not_be_told_and_more_is_a_difference()
    {
        Assert.Equal("cantTell", Route("XAAAA XAAAB XAAAC XAAAD XAAAE").State);
        Assert.Equal("differs", Route("XAAAA XAAAB XAAAC XAAAD XAAAE XAAAF").State);
    }

    [Fact]
    public void What_is_missing_can_not_be_told_but_a_difference_wins()
    {
        var verdict = Judge(Same with { Route = null, Altitude = "VFR" });
        Assert.Equal("cantTell", verdict.State);
        Assert.Equal(["level", "route"], verdict.CantTell);
        Assert.Equal("differs", Judge(Same with { Route = null, Arrival = "XEXD" }).State);
    }

    [Fact]
    public void An_alternate_on_one_side_only_is_a_difference_and_on_neither_is_not()
    {
        Assert.Equal(new Difference("alternate", "no alternate", "XEXC"), Assert.Single(Judge(Same with { Alternate = "" }).Differences));
        Assert.Equal(new Difference("alternate", "XEXC", "no alternate"), Assert.Single(Judge(Same, Plan with { Alternate = "" }).Differences));
        Assert.Equal("matches", Judge(Same with { Alternate = "" }, Plan with { Alternate = "" }).State);
    }

    [Theory]
    [InlineData(null, "XEXC")]
    [InlineData("XEXC", null)]
    [InlineData(null, "")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void An_alternate_that_was_not_told_can_not_be_compared(string? filed, string? planned)
    {
        var verdict = Judge(Same with { Alternate = filed }, Plan with { Alternate = planned });
        Assert.Equal(("cantTell", 0, "alternate"), (verdict.State, verdict.Differences.Count, Assert.Single(verdict.CantTell)));
    }
}
