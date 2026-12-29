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

    private string Dispatch(string request, int madeAt, Func<PlanSummary, PlanSummary>? change = null, string to = "XEXB")
    {
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim with { To = to }, At(_t)));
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
}
