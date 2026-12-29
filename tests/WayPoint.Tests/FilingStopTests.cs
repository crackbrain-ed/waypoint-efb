using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The press that files outlives the Stop of its flight: the same flight is not filed a second time.</summary>
public sealed class FilingStopTests : PlanSessionSetUp
{
    /// <summary>One second as the worker runs it, with a feed that shows what the network has by then.</summary>
    private void Turns(int seconds, Filing? shown = null)
    {
        for (var i = 0; i < seconds; i++, _t++)
        {
            _session.Tick(At(_t));
            if (_session.NetworkRequest() is null) continue;
            Feed(null, (double?)_t);
            Filings([.. shown is null ? [] : new[] { shown }]);
            Turn();
        }
    }

    private string Dispatch(string request, int madeAt, Func<PlanSummary, PlanSummary>? change = null, string to = "XEXB", bool chosen = false)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim with { To = to, PlanId = chosen ? request : null }, At(_t)));
        var ticket = _session.PressedTicket();
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId));
        var plan = read.Plan with { RequestId = request, MadeAt = At(madeAt) };
        _session.PlanArrived(ticket, read with { Plan = change?.Invoke(plan) ?? plan }, At(_t));
        return ticket.FlightId;
    }

    /// <summary>Filed by a press, with no answer read yet, and stopped 2 s later.</summary>
    private int PressedAndStopped()
    {
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        Turns(3);
        Assert.True(_session.MayFile(id, Assert.Single(_jobs).PlanId, At(_t)));
        var pressed = _t;
        _t += 2;
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(_t)));
        _t++;
        return pressed;
    }

    /// <summary>The plan was made again after the press, so its filing is older than the plan.</summary>
    [Theory]
    [InlineData(21, false)]
    [InlineData(21, true)]
    [InlineData(85, false)]
    [InlineData(85, true)]
    [InlineData(null, false)]
    [InlineData(null, true)]
    public void A_flight_dispatched_again_after_its_filing_was_pressed_is_not_filed_again(int? shownAfter, bool restarted)
    {
        OnTheProgramsFile();
        var pressed = PressedAndStopped();
        if (restarted) Reopen();
        var id = Dispatch("900000102", _t);
        if (restarted)
        {
            _session.Shutdown(At(_t));
            Reopen();
        }
        Turns((shownAfter ?? 170) - (_t - pressed));
        Assert.Equal(("current", "working"), (Ask().State, Ask().Window));
        if (shownAfter is not null)
        {
            Turns(2, Filed with { FiledAt = At(pressed + 1) });
            Assert.Equal("seen", AskState("submitFiling"));
        }
        else
        {
            Turns(20);
            Assert.Equal(("current", "stopped", true), (Ask().State, Ask().Window, Ask().MayBeFiled));
        }
        Assert.Single(_jobs);
        Assert.False(_session.MayFile(id, "900000102", At(_t)));

        AskView Ask() => Flight(_t).Asks.Single(a => a.Id == "submitFiling");
    }

    /// <summary>What the press filed is not known, or its route alone: it is no flight's, and holds none back.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("route", false)]
    [InlineData("callsign", true)]
    public void A_kept_press_holds_back_only_the_flight_it_names(string? kept, bool holds)
    {
        var plan = Plans.Read("matching.json", "wp-test").Plan;
        var of = kept is null ? null : FiledFlight.Of(plan) with { Departure = null, Callsign = kept == "callsign" ? plan.Callsign : null };
        var flow = new PlanFlow("f1", new(Tools.SimBriefVatsim, "XEXA", "XEXB", At(0)), [], plugins: BuiltIns(),
            cancelled: [new(At(0), "wp-test", false, ["900000101"]) { Filing = new("900000101", At(0)) { Of = of } }]);
        Assert.Equal(holds, flow.PressedBefore(plan) is not null);
    }

    [Theory]
    [InlineData("route")]
    [InlineData("day")]
    [InlineData("callsign")]
    public void Another_flight_after_the_stop_is_filed_as_ever(string other)
    {
        PressedAndStopped();
        var id = Dispatch("900000102", _t, p => other switch
        {
            "route" => p with { Destination = p.Destination with { Icao = "XEXC" } },
            "day" => p with { Times = p.Times with { EstOut = p.Times.EstOut!.Value.AddDays(1) } },
            _ => p with { Callsign = "XMP999" },
        }, other == "route" ? "XEXC" : "XEXB");
        Assert.Equal((id, false), (_session.FilingRecordOf!.Of is null ? id : "", _session.FilingRecordOf.Before));
        Turns(3);
        Assert.Null(_session.FilingRecordOf!.PressedAt);
    }

    /// <summary>The plan of a flight that was filed, or may have been, and has ended by any road: the flight dispatched again looks and asks.</summary>
    [Theory]
    [InlineData("end", 0, "late", true)]
    [InlineData("end", 0, "gone", true)]
    [InlineData("end", 0, "unread", true)]
    [InlineData("end", 30, "late", false)]
    [InlineData("end", 30, "gone", false)]
    [InlineData("end", 180, "gone", true)]
    [InlineData("end", 180, "late", true)]
    [InlineData("stop", 30, "gone", true)]
    [InlineData("restart, end", 0, "late", true)]
    [InlineData("restart, end", 30, "gone", false)]
    [InlineData("end, restart", 0, "gone", true)]
    [InlineData("interrupted", 0, "late", true)]
    [InlineData("interrupted", 30, "gone", false)]
    [InlineData("end", 0, "late", true, "by hand")]
    [InlineData("end", 30, "gone", false, "by hand")]
    [InlineData("stop", 0, "gone", true, "by hand")]
    [InlineData("restart, end", 0, "gone", true, "by hand")]
    [InlineData("restart", 0, "gone", true, "by hand")]
    public void A_plan_that_may_be_filed_for_a_flight_that_ended_is_not_filed_again(string road, int after, string feed, bool samePlan, string how = "pressed")
    {
        OnTheProgramsFile();
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        if (how == "pressed")
        {
            Turns(3);
            Assert.True(_session.MayFile(id, Assert.Single(_jobs).PlanId, At(_t)));
        }
        else Assert.Equal(CommandResult.Ok, _session.OpenFilingWindow(id, site: true, new NotTold()).Result);
        var (jobs, filed) = (_jobs.Count, _t++);
        if (after > 0) Turns(after);
        foreach (var step in road.Split(", ")) Step(step);
        _t++;
        if (road != "restart") id = Dispatch(samePlan ? "900000101" : "900000102", samePlan ? 1 : _t, chosen: samePlan);
        if (feed == "unread") for (var i = 0; i < 200; i++) { _session.Tick(At(++_t)); Turn(); }
        else Turns(200);
        Assert.Equal(jobs, _jobs.Count);
        Assert.Equal("current", AskState("submitFiling"));
        Assert.True(road == "restart" || Flight(_t).Asks.Single(a => a.Id == "submitFiling").MayBeFiled);
        Assert.False(_session.MayFile(id, samePlan ? "900000101" : "900000102", At(_t)));
        if (feed == "late") Turns(2, Filed with { FiledAt = At(filed + 1) });
        Assert.Equal(feed == "late" ? "seen" : "current", AskState("submitFiling"));
        Assert.Equal(jobs, _jobs.Count);

        void Step(string step)
        {
            if (step == "stop") Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(_t)));
            else if (step == "end") Assert.Equal(CommandResult.Ok, _session.End(id, At(_t)));
            else
            {
                if (step == "interrupted") Taxi();
                _session.Shutdown(At(++_t));
                Reopen();
                if (step == "interrupted") Assert.Equal(CommandResult.Ok, _session.EndAsIncomplete(id, At(++_t)));
                // Kept for the aircraft that stands there still.
                Connect(++_t);
            }
        }
    }

    /// <summary>wayPoint stopped at the form and filed nothing. Looked at by the pilot, the form is theirs to send.</summary>
    [Theory]
    [InlineData(FilingAt.PageError)]
    [InlineData(FilingAt.NoAnswer)]
    [InlineData(FilingAt.ButtonOff)]
    [InlineData(FilingAt.Differs)]
    [InlineData(FilingAt.Closed)]
    public void A_form_looked_at_after_a_stop_is_the_pilots_and_its_plan_is_not_filed_again(FilingAt stop)
    {
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        Turns(3);
        Assert.Single(_jobs);
        _session.FilingStepped(id, new(stop));
        Assert.NotNull(_session.OpenFilingWindow(id, site: false, new NotTold()).Job);
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_t++)));
        Dispatch("900000101", 1, chosen: true);
        Turns(60);
        Assert.Single(_jobs);
        Assert.True(Flight(_t).Asks.Single(a => a.Id == "submitFiling").MayBeFiled);
    }

    /// <summary>What was seen on the network for a flight that ended holds no new plan back: what stands there is looked at.</summary>
    [Fact]
    public void A_new_plan_after_a_flight_whose_filing_was_seen_is_filed_as_ever()
    {
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        Turns(3);
        Assert.True(_session.MayFile(id, Assert.Single(_jobs).PlanId, At(_t)));
        Turns(30, Filed with { FiledAt = At(_t) });
        Assert.Equal("seen", AskState("submitFiling"));
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_t++)));
        Dispatch("900000102", _t);
        Turns(3);
        Assert.Equal(2, _jobs.Count);
    }

    /// <summary>A store whose finished flights can't be read.</summary>
    public class Unreadable : System.Reflection.DispatchProxy
    {
        internal IFlightStore Inner = null!;
        internal bool Fails = true;
        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) =>
            Fails && method!.Name == nameof(IFlightStore.LoadNewest) ? throw new StoreException("store-unreadable", "it can't be read") : method!.Invoke(Inner, args);
    }

    [Fact]
    public void While_the_flights_that_ended_cant_be_read_nothing_is_filed()
    {
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        var store = System.Reflection.DispatchProxy.Create<IFlightStore, Unreadable>();
        ((Unreadable)store).Inner = _store;
        _session = New(store);
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        Turns(60);
        Assert.Empty(_jobs);
        Assert.False(_session.MayFile(id, "900000101", At(_t)));
        Assert.Equal("current", AskState("submitFiling"));
        ((Unreadable)store).Fails = false;
        Turns(3);
        Assert.Single(_jobs);
    }

    [Fact]
    public void Filed_by_hand_while_the_flights_that_ended_cant_be_read_the_plan_is_not_filed_later()
    {
        WithVatsim();
        _setup = _setup with { FileForMe = true };
        var store = System.Reflection.DispatchProxy.Create<IFlightStore, Unreadable>();
        ((Unreadable)store).Inner = _store;
        _session = New(store);
        Connect(0);
        _t = 1;
        var id = Dispatch("900000101", 1);
        Turns(3);
        Assert.Equal(CommandResult.Ok, _session.OpenFilingWindow(id, site: true, new NotTold()).Result);
        ((Unreadable)store).Fails = false;
        Turns(3);
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_t++)));
        Dispatch("900000101", 1, chosen: true);
        Turns(60);
        Assert.Empty(_jobs);
        Assert.Equal("current", AskState("submitFiling"));
    }
}
