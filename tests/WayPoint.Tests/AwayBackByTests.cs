using System.Reflection;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>By when a pilot who is away is needed again. Invented areas, a degree of 60 miles each, flown at 6 miles a minute.</summary>
public sealed class AwayBackByTests
{
    private static readonly PlanSummary NoTop = Plans.Read("matching.json").Plan with
    {
        Origin = new("XEXA", 0, 0.1), Destination = new("XEXB", 0, 4.9), Alternate = "XEXC",
        Fixes = [new("XAAAB", 0, 0.2, null, null, null), new("XAAAC", 0, 4.8, null, null, null)],
    };
    /// <summary>The top of descent is 3 degrees from where most cases look, 30 minutes.</summary>
    private static readonly PlanSummary Plan = NoTop with { Fixes = [NoTop.Fixes[0], new("TOD", 0, 3.5, null, null, null), NoTop.Fixes[1]] };

    private static SimSample Sample(double lon, double speed = 360) => Ground(speed, true, 0, lon) with { OnGround = false };

    private static AtcAheadView Ahead(double lon, string[] online, double speed = 360, PlanSummary? plan = null) =>
        new AtcAhead([.. online.Select(c => SectorsTests.On(c))], plan ?? Plan, 0, lon, speed, false, SectorsTests.Made().Areas).View;

    private static AwayBackBy? Look(double lon, params string[] online) => Of(Sample(lon), Ahead(lon, online));

    private static AwayBackBy? Of(SimSample? sample, AtcAheadView? atc, PlanSummary? plan = null, FlightStage? stage = FlightStage.Cruise, bool cruised = true, int age = 0) =>
        AwayBackBy.Of(plan ?? Plan, sample, stage, cruised, atc, At(-age), At(0));

    private static double Minutes(AwayBackBy? back) => (back!.About - At(0)).TotalMinutes;

    [Fact]
    public void The_earlier_of_the_two_counts_and_ATC_that_comes_online_nearer_moves_it_earlier()
    {
        var none = Look(0.5)!;
        Assert.Equal(("topOfDescent", 180, 30, false), (none.By, Math.Round(none.Nm), Math.Round(Minutes(none)), none.MayBeEarlier));
        var far = Look(0.5, "XEZZ_CTR")!;
        Assert.Equal(("atc", 150, 25, false), (far.By, Math.Round(far.Nm), Math.Round(Minutes(far)), far.MayBeEarlier));
        var near = Look(0.5, "XEZZ_CTR", "XEYY_CTR")!;
        Assert.Equal(("atc", 90, 15), (near.By, Math.Round(near.Nm), Math.Round(Minutes(near))));
        // Behind the top of descent it is the top of descent.
        Assert.Equal(none, Look(0.5, "XEXB_APP"));
    }

    [Fact]
    public void It_is_never_later_than_the_border_or_the_top_of_descent()
    {
        for (var lon = 0.3; lon < 3.45; lon += 0.013)
            foreach (var (station, border) in new[] { ("XEYY_CTR", 2d), ("XEZZ_CTR", 3d) })
            {
                var back = Look(lon, station)!;
                var need = Math.Max(0, Math.Min(lon < border ? border - lon : lon < border + 1 ? 0 : 9, 3.5 - lon)) * 60.05 / 6;
                Assert.True(Minutes(back) <= need + 0.01, $"{station} from {lon}: {Minutes(back)} for {need}");
                Assert.True(Minutes(back) >= need - 0.35, $"{station} from {lon}: {Minutes(back)} for {need}");
            }
    }

    [Theory]
    [InlineData(FlightStage.Descent, 0.5, "topOfDescent")]
    [InlineData(FlightStage.Approach, 0.5, "topOfDescent")]
    // Past the planned top, and still level.
    [InlineData(FlightStage.Cruise, 3.6, "topOfDescent")]
    [InlineData(FlightStage.Cruise, 0.5, "atc")]
    public void A_pilot_who_is_needed_already_is_needed_now(FlightStage stage, double lon, string by)
    {
        var atc = Ahead(lon, by == "atc" ? ["XEXX_CTR"] : []);
        Assert.Equal(new(At(0), by, 0, false), Of(Sample(lon), atc, stage: stage));
        // Whatever the speed, and in the climb too.
        Assert.Equal(new(At(0), by, 0, false), Of(Sample(lon, 0), atc, stage: stage, cruised: false));
    }

    [Fact]
    public void Where_the_ATC_before_it_is_not_known_the_time_says_that_it_may_be_earlier()
    {
        Assert.Equal((true, "topOfDescent"), (Of(Sample(0.5), null)!.MayBeEarlier, Of(Sample(0.5), null)!.By));
        Assert.True(Of(Sample(0.5), AtcAheadView.Unread("VATSIM"))!.MayBeEarlier);
        // Online without a place: it may be anywhere on the route.
        Assert.True(Look(0.5, "XEQQ_CTR")!.MayBeEarlier);
        // Before a station that is known, too.
        Assert.Equal((true, "atc"), (Look(0.5, "XEYY_CTR", "XEQQ_CTR")!.MayBeEarlier, Look(0.5, "XEYY_CTR", "XEQQ_CTR")!.By));
        // What is unknown only after it changes nothing.
        Assert.Contains(Ahead(0.5, []).Spans, s => s.Kind == "unknown");
        Assert.False(Look(0.5)!.MayBeEarlier);
    }

    [Fact]
    public void A_plan_without_a_top_of_descent_gives_the_ATC_and_says_that_it_may_be_earlier()
    {
        var back = Of(Sample(0.5), Ahead(0.5, ["XEYY_CTR"], plan: NoTop), NoTop)!;
        Assert.Equal(("atc", true), (back.By, back.MayBeEarlier));
        Assert.Null(Of(Sample(0.5), Ahead(0.5, [], plan: NoTop), NoTop));
    }

    [Fact]
    public void What_the_last_look_measured_is_shorter_by_what_was_flown_since()
    {
        var atc = Ahead(0.5, ["XEYY_CTR"]);
        Assert.Equal(Minutes(Of(Sample(0.5), atc)) - 0.5, Minutes(Of(Sample(0.5), atc, age: 30)), 6);
        // Never behind the aircraft.
        Assert.Equal(new(At(0), "atc", 0, false), Of(Sample(1.9), Ahead(1.9, ["XEYY_CTR"]), age: 600));
    }

    [Fact]
    public void A_sim_that_runs_faster_than_the_clock_brings_it_nearer_and_a_slower_one_does_not_put_it_off()
    {
        var atc = Ahead(0.5, []);
        Assert.Equal(7.5, Minutes(Of(Sample(0.5) with { SimRate = 4 }, atc)), 1);
        Assert.Equal(30, Minutes(Of(Sample(0.5) with { SimRate = 0.5 }, atc)), 0);
    }

    /// <summary>The plan's 40 minutes to 3.5 E are at a slower speed than now.</summary>
    [Fact]
    public void By_the_plans_times_where_it_has_them_and_a_faster_sim_counts_once()
    {
        PlanFix[] fixes = [NoTop.Fixes[0] with { SecondsFromTakeOff = 120 }, new("TOD", 0, 3.5, null, 2700, null), NoTop.Fixes[1] with { SecondsFromTakeOff = 3600 }];
        var timed = NoTop with { Fixes = fixes };
        var whole = (2700 - (120 + 0.3 / 3.3 * 2580)) / 60;
        Assert.Equal(whole, Minutes(Of(Sample(0.5), Ahead(0.5, [], plan: timed), timed)), 2);
        Assert.Equal(whole / 4, Minutes(Of(Sample(0.5) with { SimRate = 4 }, Ahead(0.5, [], plan: timed), timed)), 2);
        var atc = Ahead(0.5, ["XEZZ_CTR"], 160, timed);
        Assert.Equal(atc.Next[0].DistanceNm!.Value / 60.04 * 2580 / 3.3 / 60, atc.Next[0].Minutes!.Value, 0.2);
    }

    [Fact]
    public void Nothing_is_said_where_neither_is_known()
    {
        Assert.Null(Of(null, Ahead(0.5, ["XEYY_CTR"])));
        // Too slow for a time, and a speed that still grows.
        Assert.Null(Of(Sample(0.5, 30), Ahead(0.5, ["XEYY_CTR"], 30)));
        Assert.Null(Of(Sample(0.5) with { GroundSpeedKt = null }, Ahead(0.5, ["XEYY_CTR"])));
        Assert.Null(Of(Sample(0.5), Ahead(0.5, ["XEYY_CTR"]), stage: FlightStage.Climb, cruised: false));
        // Off the route.
        Assert.Null(Of(Sample(0.5) with { Latitude = 5 }, AtcAheadView.CantTell("")));
        Assert.Null(AwayBackBy.Of(null, Sample(0.5), FlightStage.Cruise, true, null, null, At(0)));
    }

    /// <summary>It goes to every device that may read a debrief: a new field here needs a second look.</summary>
    [Fact]
    public void A_kept_stretch_holds_times_and_shares_only()
    {
        Assert.Equal(["From DateTimeOffset", "To DateTimeOffset", "FromShare Double", "ToShare Double", "SinceUnknown Boolean"],
            typeof(AwayStretch).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => $"{p.Name} {(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType).Name}"));
    }
}
