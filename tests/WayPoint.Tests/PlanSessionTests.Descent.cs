using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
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
    private void CruiseOffline(bool planned = true, int until = Before)
    {
        Connect(0);
        if (planned) Picked();
        else Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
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

    [Fact]
    public void Risk_1_without_a_plan_no_top_of_descent_is_told()
    {
        CruiseOffline(planned: false);
        Go(200, t => Air(25000, t));
        Assert.Null(DescentAlert);
    }

    [Fact]
    public void Risk_1_a_plan_without_a_route_tells_no_top_of_descent()
    {
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        _session.PlanArrived(ticket, read with { Plan = read.Plan with { Fixes = [] } }, At(1));
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        var from = _t;
        Go(720, t => Air(500 + (t - from) * 34, t));
        Go(FiveLeft + 60 - _t, t => Air(25000, t));
        Assert.NotNull(Flight(_t).Plan);
        Assert.Null(DescentAlert);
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
