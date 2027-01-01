using System.Diagnostics;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Top of climb and top of descent: one calculation for the debrief and the flight screen.</summary>
public class FlightTopsTests
{
    private static (Rig Rig, int Level) Cruising()
    {
        var rig = new Rig().Connect().Parked().Taxi().Climb(560);
        var level = rig.T;
        rig.Level(300, 500 + 560 * 35);
        return (rig, level);
    }

    private const double Cruise = 500 + 560 * 35;

    private static Rig Down(Rig rig, double from, double to)
    {
        var start = rig.T;
        var seconds = (int)((from - to) / 30);
        return rig.Run(seconds, t => Air(from - (t - start + 1) * 30, t, Math.Max(100, from - (t - start + 1) * 30 - 500)));
    }

    private static DateTimeOffset? At(Snapshot s, S stage) => s.Flight!.Stages.Single(e => e.Id == stage).At;

    [Fact]
    public void The_flight_screen_shows_the_debriefs_top_of_descent_live()
    {
        var (rig, _) = Cruising();
        using var _r = rig;
        var leaving = rig.T - 1;
        Down(rig, Cruise, Cruise - 6000);

        var now = rig.Now;
        Assert.Equal(S.Descent, now.Stage.Id);
        var top = FlightDebrief.From(rig.Store.Load(rig.Id)!, rig.Store.LoadTrack(rig.Id)).TopOfDescentAt;
        Assert.NotNull(top);
        Assert.InRange((top!.Value - Support.At(leaving)).TotalSeconds, 0, 5);
        Assert.Equal(top, At(now, S.Descent));
        Assert.Equal(top, now.Stage.Since);
    }

    [Fact]
    public void Level_since_is_the_top_of_climb()
    {
        var (rig, level) = Cruising();
        using var _r = rig;
        Assert.InRange((rig.Now.Stage.Since!.Value - Support.At(level)).TotalSeconds, -15, 0);
        Assert.Equal(rig.Now.Stage.Since, At(rig.Now, S.Cruise));
    }

    [Fact]
    public void After_a_step_climb_level_since_is_the_new_level_not_the_first()
    {
        var (rig, _) = Cruising();
        using var _r = rig;
        var first = rig.Now.Stage.Since;
        rig.Run(180, Climbing(rig.T, Cruise));
        var level = rig.T;
        rig.Level(300, Cruise + 180 * 35);
        Assert.Equal(2, rig.Store.Load(rig.Id)!.Stages.Count(s => s.Stage == S.Cruise));

        var now = rig.Now;
        Assert.Equal(S.Cruise, now.Stage.Id);
        var row = rig.Store.Load(rig.Id)!.Stages.Last(s => s.Stage == S.Cruise).At;
        Assert.Equal(row, now.Stage.Since);
        Assert.NotEqual(first, now.Stage.Since);
        Assert.InRange((now.Stage.Since!.Value - Support.At(level)).TotalSeconds, -30, 30);
    }

    /// <summary>A level held above the cruise for some minutes does not become the cruise. On the way down the level of before is one on the way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_higher_level_the_top_of_descent_is_the_last_leaving_of_a_level_in_cruise(bool descends)
    {
        var (rig, level) = Cruising();
        using var _r = rig;
        rig.Run(125, Climbing(rig.T, Cruise));
        var high = Cruise + 125 * 35;
        rig.Level(150, high);
        var higher = rig.T;
        // Low over the ground a way down is the descent at once.
        rig.Run(125, t => Air(high - (t - higher + 1) * 35, t, descends ? 5000 : 20000));
        rig.Run(300, t => Air(Cruise, t, descends ? 5000 : 20000));
        var leaving = rig.T;
        rig.Run(200, t => Air(Cruise - (t - leaving + 1) * 30, t, 5000));

        Assert.Equal(S.Descent, rig.Now.Stage.Id);
        Assert.InRange((At(rig.Now, S.Descent)!.Value - Support.At(descends ? higher : leaving)).TotalSeconds, -2, 5);
        var stages = rig.Store.Load(rig.Id)!.Stages;
        var top = FlightTops.From(rig.Store.LoadTrack(rig.Id), stages, FlightFigures.Times(stages).TakeOff, null);
        Assert.InRange((top.Climb!.Value - Support.At(descends ? higher - 150 : level)).TotalSeconds, -15, 5);

        // A descent whose start was not seen takes the top away, unless it was a change of level.
        var told = stages[^1];
        StageRow unseen = told with { At = null, Basis = StageBasis.Inferred, NoticedAt = Support.At(higher) }, cruise = unseen with { Stage = S.Cruise, NoticedAt = Support.At(higher + 100) };
        DateTimeOffset? With(params StageRow[] more) => FlightTops.From(rig.Store.LoadTrack(rig.Id), [.. stages.SkipLast(1), .. more, told], FlightFigures.Times(stages).TakeOff, null).Descent;
        Assert.Null(With(unseen));
        Assert.Equal(top.Descent, With(unseen, cruise));
        Assert.Equal(S.Cruise, WayPoint.Core.Insights.Gaps.StageAt([.. stages.SkipLast(1), unseen, cruise], Support.At(higher + 50)));
    }

    /// <summary>A level-off on the way up is long enough for a top. The cruise told after half a minute has its own time, from then on.</summary>
    [Fact]
    public void The_cruise_at_the_planned_level_has_the_time_it_began_from_its_first_moment()
    {
        using var rig = new Rig(setup: Plans.Setup).Connect();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(Plans.Start(Tools.SimBriefOffline), Support.At(0)));
        var ticket = rig.Session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        rig.Session.PlanArrived(ticket, read with { Plan = read.Plan with { InitialAltitudeFt = 36000 } }, Support.At(1));
        rig.Parked().Taxi().Climb(558).Level(150, 20000);
        rig.Run(458, Climbing(rig.T, 20000)).Level(40, 36000);

        StageRow[] Rows() => [.. rig.Store.Load(rig.Id)!.Stages];
        DateTimeOffset? FromTheFile(StageRow[] rows) => FlightTops.From(rig.Store.LoadTrack(rig.Id), rows, FlightFigures.Times(rows).TakeOff, null).Climb;
        Assert.Equal([S.Prepare, S.TaxiOut, S.Climb, S.Cruise], rig.Now.Flight!.Stages.Select(e => e.Id));
        var began = Rows()[^1].At;
        Assert.InRange((began!.Value - Support.At(rig.T - 40)).TotalSeconds, -15, 5);
        Assert.Equal((began, began, began), (At(rig.Now, S.Cruise), rig.Now.Stage.Since, FromTheFile(Rows())));
        Assert.Null(FlightTops.From(rig.Store.LoadTrack(rig.Id), Rows(), null, null).Climb);
        // A cruise that began unseen has no time, and not the level-off's.
        Assert.Null(FromTheFile([.. Rows()[..^1], Rows()[^1] with { At = null }]));

        rig.Level(110, 36000);
        Assert.Equal(began, At(rig.Now, S.Cruise));
        Assert.InRange((FromTheFile(Rows())!.Value - began.Value).TotalSeconds, -5, 5);
    }

    private static Func<int, WayPoint.Core.Sim.SimSample> Climbing(int start, double from) => t => Air(from + (t - start + 1) * 35, t);

    [Fact]
    public void After_a_go_around_the_descent_since_is_its_own_row()
    {
        var (rig, _) = Cruising();
        using var _r = rig;
        Down(rig, Cruise, 2000);
        rig.Run(60, t => Air(2000, t, 1500) with { VerticalSpeedFpm = -700 });
        rig.Run(200, Climbing(rig.T, 2000));
        rig.Level(30, 9000);
        Down(rig, 9000, 6000);

        var now = rig.Now;
        var rows = rig.Store.Load(rig.Id)!.Stages;
        Assert.Contains(rows, s => s.Stage == S.Approach);
        Assert.Equal(S.Descent, now.Stage.Id);
        Assert.Equal(rows.Last(s => s.Stage == S.Descent).At, now.Stage.Since);
    }

    [Fact]
    public void A_flight_without_a_cruise_has_no_top_and_one_joined_in_the_cruise_no_top_of_climb()
    {
        using var low = new Rig().Connect().Parked().Taxi().Climb(60);
        Assert.DoesNotContain(low.Now.Flight!.Stages, e => e.Id is S.Cruise or S.Descent);

        using var joined = new Rig().Connect().Level(400, 30000);
        Assert.Equal(S.Cruise, joined.Now.Stage.Id);
        Assert.Null(joined.Now.Stage.Since);
        Assert.Null(At(joined.Now, S.Cruise));
    }

    [Fact]
    public void Live_and_from_the_file_are_the_same()
    {
        var (rig, _) = Cruising();
        using var _r = rig;
        Down(rig, Cruise, 2000);
        var stages = rig.Store.Load(rig.Id)!.Stages;
        var (takeOff, landed) = (FlightFigures.Times(stages).TakeOff, FlightFigures.Times(stages).Landed);
        var file = FlightTops.From(rig.Store.LoadTrack(rig.Id), stages, takeOff, landed);
        Assert.Equal((At(rig.Now, S.Cruise), At(rig.Now, S.Descent)), (file.Climb, file.Descent));
    }

    [Fact]
    public void A_ten_hour_cruise_is_quick()
    {
        var rows = Enumerable.Range(0, 36_000)
            .Select(i => new TrackRow(i, Support.At(i), false, 0, Air(30000 + i % 50, i))).ToList();
        var watch = Stopwatch.StartNew();
        FlightTops.From(rows, [], Support.At(0), null);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), watch.Elapsed.ToString());
    }
}
