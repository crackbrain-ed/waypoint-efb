using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The top of descent told by the session. The plan has it at 22.54 W, and 5 minutes before it by the plan's times is 23.28 W.</summary>
public sealed partial class PlanSessionTests
{
    /// <summary>The second at which <see cref="Air"/> has 5 minutes left, and one a little before.</summary>
    private const int FiveLeft = 1720, Before = 1668;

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
        Assert.Equal((ToastKind.TopOfDescent, "Top of descent in about 5 min"), (toast.Kind, toast.Title));
        Assert.Matches(@"^By your plan, about \d\d:\d\dZ\.$", toast.Body);
        Assert.Empty(off);
        var from = _t;
        Go(200, t => Air(25000 - (t - from) * 30, t));
        Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
        Assert.Null(DescentAlert);
    }

    /// <summary>Level for two minutes past the planned top of descent, then down. It took off at the 300 kt of the replay.</summary>
    [Fact]
    public void The_landing_time_stands_when_the_descent_is_told_and_after_a_restart_in_the_air()
    {
        OnTheProgramsFile();
        CruiseOffline();
        static SimSample Fast(SimSample s) => s with { GroundSpeedKt = 420 };
        DateTimeOffset Lands() => Assert.IsType<RoutePlace>(Flight(_t).Place).LandingAbout!.Value;
        while (Flight(_t).Place is RoutePlace { TodNm: not null }) Go(10, t => Fast(Air(25000, t)));
        Go(120, t => Fast(Air(25000, t)));
        var from = _t;
        var before = Lands();
        while (At_(_t).Stage.Id == FlightStage.Cruise)
        {
            before = Lands();
            Go(1, t => Fast(Air(25000 - (t - from) * 30, t)));
        }
        Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
        Assert.InRange((Lands() - before).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(20));
        var place = Assert.IsType<RoutePlace>(Flight(_t).Place);
        Assert.Equal(place.ToGoNm / 360 * 60, place.ToGoMinutes!.Value, 1);

        var id = _session.FlightId!;
        before = Lands();
        _session.Shutdown(At(_t));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Connect(_t);
        Go(5, t => Fast(Air(25000 - (t - from) * 30, t)));
        Assert.InRange((Lands() - before).Duration(), TimeSpan.Zero, TimeSpan.FromSeconds(20));
    }

    /// <summary>The plan is 141 minutes in the air. In one replay the flight turns back low in the climb, in the other it goes on.</summary>
    [Theory]
    [InlineData("returned-flight", true)]
    [InlineData("returned-flight-second", false)]
    public void On_a_flight_that_turns_back_no_time_at_the_destination_is_told_and_no_notification_fires_early(string name, bool back)
    {
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        var from = At(0);
        var signals = Flown.Fixture(name + ".jsonl").Signals().ToList();
        // The replay's own day, on the clock of this session.
        var shift = from.AddSeconds(5) - signals[0].At;
        var off = signals.OfType<SimSampled>().First(s => s.Sample.OnGround == false).At + shift;
        _session.PlanArrived(ticket, read with { Plan = read.Plan with
        {
            Origin = new("XEXA", -35, -25), Destination = new("XEXB", -35, -7.226), Times = read.Plan.Times with { EstOff = from.AddMinutes(10), EstOn = from.AddMinutes(151) },
            Fixes = [new("XAAAA", -35, -24.9, 1500, 40, null), new("TOC", -35, -22.5, 35000, 1200, null), new("XAAAB", -35, -16, 35000, 4000, null), new("TOD", -35, -10, 35000, 6600, null), new("XAAAC", -35, -7.5, 3000, 8100, null)],
        } }, At(1));
        HashSet<string> seen = [];
        foreach (var signal in signals.OfType<SimSampled>())
        {
            var now = signal.At + shift;
            _session.Handle(new SimSampled(now, signal.Sample));
            _session.Tick(now);
            if (_session.Snapshot(now) is not { Flight: { } flight } shown || flight.Place is not RoutePlace place) continue;
            if (shown.Stage.Id is FlightStage.Climb or FlightStage.Cruise && now > off.AddSeconds(20) && (place.ToGoNm > 300 || back))
            {
                Assert.InRange((place.LandingAbout!.Value - off).TotalMinutes, back ? 136 : 120, back ? 146 : 165);
                Assert.DoesNotContain(flight.Alerts ?? [], a => a.Kind is ToastKind.TopOfDescent or ToastKind.Landing);
                seen.Add("climb");
            }
            if (back && shown.Stage.Id is FlightStage.Descent or FlightStage.Approach) Assert.Equal((back, back, back), (flight.NotHeadingThere, place.LandingAbout is null, place.TodAbout is null));
            if (flight.NotHeadingThere) seen.Add("not there");
        }
        Assert.Equal(back ? ["climb", "not there"] : ["climb"], seen);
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
            Assert.Equal(_store.Load(id)!.Stages[^1].At, At_(_t).Stage.Since);
            Forecasts(0);
            Down(60);
            Assert.Equal(FlightStage.Descent, At_(_t).Stage.Id);
        }
        Assert.Equal(1, told);
    }

    /// <summary>Over its level and back down to it, without a plan: for a while that is told as the descent.</summary>
    [Fact]
    public void A_descent_told_in_the_climb_leaves_the_list_once_it_climbs_on_and_the_climb_keeps_its_time()
    {
        OnTheProgramsFile();
        Connect(0);
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var feet = 500d;
        void Fly(int seconds, double feetPerSecond) => Go(seconds, t => Air(feet += feetPerSecond, t));
        FlightStage[] Shown() => [.. Flight(_t).Stages.Select(s => s.Id)];
        FlightStage[] climbs = [FlightStage.Prepare, FlightStage.TaxiOut, FlightStage.Climb];
        Fly(1140, 35);
        var takeOff = Flight(_t).Stages[^1].At;
        Assert.NotNull(takeOff);
        Fly(180, -35);
        Assert.Equal([.. climbs, FlightStage.Descent], Shown());
        void ClimbsOn()
        {
            Assert.Equal(climbs, Shown());
            Assert.Equal((FlightStage.Climb, takeOff, takeOff), (At_(_t).Stage.Id, At_(_t).Stage.Since, Flight(_t).Stages[^1].At));
        }
        Fly(55, 35);
        ClimbsOn();
        var id = _session.FlightId!;
        Assert.Equal(FlightStage.Descent, _store.Load(id)!.Stages[^2].Stage);

        _session.Shutdown(At(_t));
        Reopen();
        Connect(_t);
        Fly(3, 0);
        if (Flight(_t).Status == WayPoint.Core.Recording.FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Fly(3, 0);
        ClimbsOn();
        Fly(150, 0);
        Assert.Equal([.. climbs, FlightStage.Cruise], Shown());
    }

    [Fact]
    public void A_climb_after_a_long_gap_does_not_count_from_the_climb_before_it()
    {
        Connect(0);
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var feet = 500d;
        Go(300, t => Air(feet += 35, t));
        Assert.NotNull(At_(_t).Stage.Since);
        _t += 31 * 60;
        Go(60, t => Air(feet += 35, t));
        var rows = _store.Load(_session.FlightId!)!.Stages;
        Assert.Equal([FlightStage.Climb, null, FlightStage.Climb], rows.TakeLast(3).Select(r => r.Stage));
        Assert.Equal((FlightStage.Climb, rows[^1].At), (At_(_t).Stage.Id, At_(_t).Stage.Since));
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
        CruiseOffline(until: 1600);
        // Over to 60 miles north of the route, and past the 5 minutes there.
        Go(100, t => Air(25000, t) with { Latitude = -35 + (t - 1600) * 0.01 });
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
        Assert.Equal("Top of descent in about 3 min", DescentAlert?.Title);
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

    /// <summary>At 3 times the speed the 5 minutes begin 15 minutes of the sim before it, still in the climb.</summary>
    [Fact]
    public void In_a_faster_sim_the_5_minutes_and_the_time_are_the_pilots()
    {
        Connect(0);
        Picked();
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var from = _t;
        while (DescentAlert is null && _t < 720) Go(1, t => Air(500 + (t - from) * 34, t) with { SimRate = 3 });
        Assert.InRange(_t, 640, 655);
        Assert.Equal(3d, _session.Snapshot(At(_t)).Values["simRate"].Value);
        var place = Assert.IsType<RoutePlace>(Flight(_t).Place);
        Assert.InRange(place.TodMinutes!.Value, 4.8, 5.1);
        var told = DescentAlert!;
        Assert.Equal("Top of descent in about 5 min", told.Title);
        Assert.Contains(told.Body, new[] { 4.9, 5 }.Select(m => $"By your plan, about {told.At.AddMinutes(m).UtcDateTime:HH:mm}Z."));
    }

    /// <summary>At half the speed the 5 minutes begin 2 and a half minutes of the sim before it, at 22.93 W.</summary>
    [Fact]
    public void In_a_slower_sim_the_5_minutes_and_the_time_are_the_pilots()
    {
        CruiseOffline(until: 1700);
        while (DescentAlert is null && _t < 2400) Go(1, t => Air(25000, t) with { SimRate = 0.5 });
        Assert.InRange(_t, 2069, 2081);
        var told = DescentAlert!;
        Assert.Equal("Top of descent in about 5 min", told.Title);
        Assert.Contains(told.Body, new[] { 4.9, 5 }.Select(m => $"By your plan, about {told.At.AddMinutes(m).UtcDateTime:HH:mm}Z."));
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
        CruiseOffline(until: 1500);
        // 6.6 minutes at the sim's normal speed, 3.3 at twice that.
        Go(5, t => Air(25000, t) with { SimRate = 1 });
        Assert.Null(DescentAlert);
        Go(1, t => Air(25000, t) with { SimRate = 2 });
        var told = DescentAlert!;
        Assert.Equal("Top of descent in about 3 min", told.Title);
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
