using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The top of descent told by the session. The plan has it at 22.54 W, and 5 minutes before it at 300 kt is 23.05 W.</summary>
public sealed partial class PlanSessionTests
{
    /// <summary>The second at which <see cref="Air"/> has 5 minutes left, and one a little before.</summary>
    private const int FiveLeft = 1952, Before = 1900;

    private FlightAlert? DescentAlert => (Flight(_t).Alerts ?? []).SingleOrDefault(a => a.Kind == ToastKind.TopOfDescent);

    /// <summary>In cruise with the plan, before the 5 minutes.</summary>
    private void CruiseOffline(int until = Before, Func<PlanSummary, PlanSummary>? change = null)
    {
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        _session.PlanArrived(ticket, change is null ? read : read with { Plan = change(read.Plan) }, At(1));
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var from = _t;
        Go(720, t => Air(500 + (t - from) * 34, t));
        Go(until - _t, t => Air(25000, t));
        Assert.Equal(FlightStage.Cruise, At_(_t).Stage.Id);
        Assert.Null(DescentAlert);
    }

    [Fact]
    public void Top_of_descent_is_told_once_5_minutes_before_it_and_goes_with_the_descent()
    {
        CruiseOffline();
        List<Toast> on = [], off = [];
        var (rules, without) = (new ToastRules(), new ToastRules());
        int? told = null;
        void Look()
        {
            var now = At_(_t);
            on.AddRange(rules.Look(now, new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
            off.AddRange(without.Look(now, new() { TopOfDescent = false }, inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast));
            if (DescentAlert is not null) told ??= _t;
        }
        for (var i = 0; i < 120; i++)
        {
            Go(1, t => Air(25000, t));
            Look();
        }
        Assert.InRange(told!.Value, FiveLeft - 5, FiveLeft + 5);
        var toast = Assert.Single(on);
        Assert.Equal((ToastKind.TopOfDescent, "Top of descent in 5 min"), (toast.Kind, toast.Title));
        Assert.Matches(@"^By your plan and your speed now, about \d\d:\d\dZ\.$", toast.Body);
        Assert.Empty(off);
        var from = _t;
        Go(200, t => Air(25000 - (t - from) * 30, t));
        Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
        Assert.Null(DescentAlert);
    }

    /// <summary>High ground makes the first steps down the descent. Past it the aircraft is high again, and still far away.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void A_change_of_level_told_as_the_descent_is_taken_back_and_the_real_one_has_its_all(int changes)
    {
        CruiseOffline(until: 1000, change: Far);
        _session.ToolsSeen(Support.Programs.All.ToDictionary(t => t, _ => (bool?)true));
        Forecasts(1);
        var id = _session.FlightId!;
        var feet = 25000d;
        var (rules, told) = (new ToastRules(), 0);
        void Fly(int seconds, double feetPerSecond, double height = 20000)
        {
            for (var end = _t + seconds; _t < end;)
            {
                Go(Math.Min(10, end - _t), t => Air(feet += feetPerSecond, t, height));
                told += rules.Look(At_(_t), new(), inFront: false).OfType<ToastChange.Show>().Count(c => c.Toast.Kind == ToastKind.TopOfDescent);
            }
        }
        void Down(int seconds)
        {
            _session.SkyRead(new(At(_t), new Dictionary<string, string> { ["XEXB"] = "XEXB 100950Z 22012KT 9999 07/04 Q1001" }), At(_t));
            Fly(seconds, -30, 9000);
        }
        FlightStage[] Shown() => [.. Flight(_t).Stages.Select(s => s.Id)];
        FlightStage[] before = [FlightStage.Prepare, FlightStage.TaxiOut, FlightStage.Climb, FlightStage.Cruise];
        void Arrives()
        {
            Assert.Equal([.. before, FlightStage.Descent], Shown());
            Assert.Equal("arrival", Flight(_t).Brief!.Kind);
            Assert.NotNull(_store.LoadBriefing(id)!.Report);
        }
        for (var i = 1; i <= changes; i++)
        {
            Down(50);
            Arrives();
            Forecasts(1);
            var level = _t;
            Fly(125, 0);
            Assert.Equal(before, Shown());
            Assert.InRange((At_(_t).Stage.Since!.Value - At(level)).TotalSeconds, -15, 5);
            Assert.Null(Flight(_t).Brief);
            Assert.NotNull(Flight(_t).Sector);
            Assert.Null(_store.LoadBriefing(id)!.Report);
            Forecasts(0);
            Fly(50, 30);
            Fly(125, 0);
        }
        Assert.Equal(changes, _store.Load(id)!.Stages.Count(s => s.Stage == FlightStage.Descent));
        Fly(2480 - _t, 0);
        var leaving = _t;
        Down(120);
        Arrives();
        Assert.Null(DescentAlert);
        Assert.InRange((Flight(_t).Stages[^1].At!.Value - At(leaving)).TotalSeconds, -5, 5);
        // At the real one and at one more after a climb, and at four in all.
        foreach (var read in changes < 4 ? new[] { 1, 1, 0 } : [0, 0, 0])
        {
            Forecasts(read);
            Fly(50, 30);
            Assert.Equal(FlightStage.Climb, At_(_t).Stage.Id);
            Forecasts(0);
            Down(60);
            Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
        }
        Assert.Equal(1, told);
    }

    /// <summary>105 miles to go are not far for 25,000 ft. Without the route the first 2,000 ft down could still be a level change.</summary>
    [Fact]
    public void The_plans_route_tells_a_first_step_down_near_the_airport_as_the_descent()
    {
        CruiseOffline();
        var from = _t;
        Go(60, t => Air(25000 - (t - from) * 34, t));
        Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
    }

    [Fact]
    public void Risk_1_without_a_plan_a_position_or_the_route_near_no_top_of_descent_is_told()
    {
        CruiseOffline(until: 1700);
        // Over to 60 miles north of the route, and past the 5 minutes there.
        Go(100, t => Air(25000, t) with { Latitude = -35 + (t - 1700) * 0.01 });
        Go(200, t => Air(25000, t) with { Latitude = -34 });
        Assert.Null(DescentAlert);
        Go(20, t => Air(25000, t) with { Latitude = null, Longitude = null });
        Assert.Null(DescentAlert);
        // Back near the route: without a speed there are no minutes.
        var from = _t;
        Go(100, t => Air(25000, t) with { Latitude = -34 - (t - from) * 0.01, GroundSpeedKt = null });
        Assert.Equal(WayPoint.Core.Recording.FlightStatus.Open, Flight(_t).Status);
        Assert.Null(DescentAlert);
        // All of it read again, it is told with the minutes left.
        Go(2, t => Air(25000, t));
        Assert.Equal("Top of descent in 3 min", DescentAlert?.Title);
    }

    /// <summary>One waypoint is no route, also when it is the top of descent.</summary>
    [Fact]
    public void Risk_1_a_plan_without_a_route_tells_no_top_of_descent()
    {
        CruiseOffline(change: p => p with { Fixes = [.. p.Fixes.Where(f => f.Ident == "TOD")] });
        Go(FiveLeft + 30 - _t, t => Air(25000, t));
        Assert.Single(Flight(_t).Plan!.Fixes);
        Assert.Null(DescentAlert);
    }

    /// <summary>The landing is where the top of descent was: its minutes are not told instead.</summary>
    [Fact]
    public void Risk_1_a_route_without_a_top_of_descent_tells_none()
    {
        CruiseOffline(change: p =>
        {
            var tod = p.Fixes.Single(f => f.Ident == "TOD");
            return p with { Fixes = [.. p.Fixes.TakeWhile(f => f != tod)], Destination = p.Destination with { Lat = tod.Lat, Lon = tod.Lon } };
        });
        Go(FiveLeft + 30 - _t, t => Air(25000, t));
        Assert.Null(DescentAlert);
    }

    /// <summary>At 4 times the speed the 5 minutes begin 20 minutes of the sim before it, still in the climb.</summary>
    [Fact]
    public void In_a_faster_sim_the_5_minutes_and_the_time_are_the_pilots()
    {
        Connect(0);
        Picked();
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var from = _t;
        while (DescentAlert is null && _t < 720) Go(1, t => Air(500 + (t - from) * 34, t) with { SimRate = 4 });
        // 100 miles before 22.54 W.
        Assert.InRange(_t, 425, 440);
        Assert.Equal(4d, _session.Snapshot(At(_t)).Values["simRate"].Value);
        var place = Assert.IsType<RoutePlace>(Flight(_t).Place);
        Assert.InRange(place.TodMinutes!.Value, 4.8, 5.1);
        var told = DescentAlert!;
        Assert.Equal("Top of descent in 5 min", told.Title);
        Assert.Contains(told.Body, new[] { 4.9, 5 }.Select(m => $"By your plan and your speed now, about {told.At.AddMinutes(m).UtcDateTime:HH:mm}Z."));
    }

    /// <summary>At half the speed the 5 minutes begin 2 and a half minutes of the sim before it, 12.5 miles before 22.54 W.</summary>
    [Fact]
    public void In_a_slower_sim_the_5_minutes_and_the_time_are_the_pilots()
    {
        CruiseOffline(until: 1700);
        while (DescentAlert is null && _t < 2400) Go(1, t => Air(25000, t) with { SimRate = 0.5 });
        Assert.InRange(_t, 2200, 2212);
        var told = DescentAlert!;
        Assert.Equal("Top of descent in 5 min", told.Title);
        Assert.Contains(told.Body, new[] { 4.9, 5 }.Select(m => $"By your plan and your speed now, about {told.At.AddMinutes(m).UtcDateTime:HH:mm}Z."));
    }

    /// <summary>No rate the sim can run at: as when it can't be read.</summary>
    [Fact]
    public void A_sim_rate_of_0_counts_as_the_normal_speed()
    {
        CruiseOffline();
        while (DescentAlert is null && _t < 2100) Go(1, t => Air(25000, t) with { SimRate = 0 });
        Assert.InRange(_t, FiveLeft - 5, FiveLeft + 5);
    }

    [Fact]
    public void A_sim_rate_that_changes_tells_the_minutes_at_the_new_one_and_only_once()
    {
        CruiseOffline(until: 1700);
        // 7.5 minutes at the sim's normal speed, 3.7 at twice that.
        Go(5, t => Air(25000, t) with { SimRate = 1 });
        Assert.Null(DescentAlert);
        Go(1, t => Air(25000, t) with { SimRate = 2 });
        var told = DescentAlert!;
        Assert.Equal("Top of descent in 4 min", told.Title);
        Go(5, t => Air(25000, t) with { SimRate = 4 });
        Go(FiveLeft + 30 - _t, t => Air(25000, t) with { SimRate = 1 });
        Assert.Equal(told, DescentAlert);
    }

    [Fact]
    public void Risk_2_after_a_restart_past_the_5_minutes_it_is_not_told_again()
    {
        OnTheProgramsFile();
        CruiseOffline();
        Go(FiveLeft + 30 - _t, t => Air(25000, t));
        Assert.NotNull(DescentAlert);
        var id = _session.FlightId!;
        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Go(3, t => Air(25000, t));
        if (Flight(_t).Status == WayPoint.Core.Recording.FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Go(30, t => Air(25000, t));
        Assert.Equal((id, FlightStage.Cruise), (_session.FlightId, At_(_t).Stage.Id));
        Assert.Null(DescentAlert);
    }

    [Fact]
    public void Away_only_the_alert_of_the_time_away_tells_the_top_of_descent()
    {
        Cruise();
        Leave();
        while (_t < FiveLeft + 30)
        {
            Second(15);
            Feed(null);
        }
        Assert.Contains(Told, t => t.StartsWith("Top of descent in ", StringComparison.Ordinal));
        Assert.Null(DescentAlert);
    }

    [Fact]
    public void After_a_connection_that_ended_by_itself_the_pilot_is_there_and_is_told()
    {
        Cruise();
        _plugin = Off;
        Second(3);
        Assert.True(_session.IsAway);
        while (_t < FiveLeft + 30)
        {
            Second(15);
            Feed(null);
        }
        Assert.Empty(Told);
        Assert.NotNull(DescentAlert);
    }
}
